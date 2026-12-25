using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Game;
using Scrapyard.Game.Spawning;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Content
{
    /// <summary>
    /// Spawns every structure of the mod under check with everything its pinned slots can
    /// give, leaves it alone for a while and writes to Pieces.txt in the mod's storage what
    /// each piece did. The script judges what is over a limit. The spawns stand far apart,
    /// several at once, and are removed before the next ones come.
    /// </summary>
    public sealed class ContentPiecesCheck : IGameTest, IAbandonableGameTest
    {
        private const string PiecesFile = "Pieces.txt";
        private const string LogPrefix = "ScrapyardTests: content-pieces: ";

        // The planning of one update: in milliseconds, and the samples before the clock is read again.
        private const double MostWork = 40;
        private const int SamplesAtOnce = 2000;

        private sealed class Placed
        {
            public CheckJob Job;
            public int Place;
            public ClusterPlan Plan;
            public double Slope;
        }

        private readonly ContentRequest _request;
        private readonly StringBuilder _text = new StringBuilder();
        private readonly Stopwatch _clock = new Stopwatch();
        private readonly List<Placed> _placed = new List<Placed>();
        private readonly HashSet<int> _taken = new HashSet<int>();
        private HashSet<long> _before;
        private IEnumerator<string> _run;
        private CheckWorld _world;
        private long _founder;
        private int _tick;
        private bool _waits;

        public ContentPiecesCheck(ContentRequest request)
        {
            _request = request;
        }

        public string Name
        {
            get { return "content-pieces"; }
        }

        // The script has a time limit of its own.
        public int TimeoutTicks
        {
            get { return int.MaxValue; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            _clock.Restart();
            _tick = context.Tick;
            try
            {
                if (_run == null)
                    _run = Run().GetEnumerator();
                if (_run.MoveNext())
                {
                    if (_run.Current == null)
                        return GameTestStatus.Running;
                    context.Message = _run.Current;
                }
            }
            catch (Exception e)
            {
                context.Message = e.ToString();
            }

            Abandon();
            return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        public void Abandon()
        {
            if (_before != null)
                SpawnGroup.Sweep(_before);
            Write();
        }

        // Gives null to be called again in the next tick, or what makes going on pointless.
        private IEnumerable<string> Run()
        {
            _before = SpawnGroup.GridsNow();

            string problem;
            _world = CheckWorld.Open(_request, out problem);
            if (_world == null)
            {
                yield return problem;
                yield break;
            }

            if (ScrapyardSession.Spawns == null)
            {
                yield return "the session has no spawn runner";
                yield break;
            }

            long? founder = new GameFactions().FounderOf("SCRAP");
            if (founder == null || founder == 0)
            {
                yield return "the world has no faction SCRAP with a founder";
                yield break;
            }

            _founder = founder.Value;
            var jobs = new List<CheckJob>();
            foreach (StructureDef structure in _world.Structures)
                jobs.AddRange(CheckJobs.For(ScrapyardSession.Content, structure, _world.Terrain.Info));

            Log(jobs.Count + " spawns of " + _world.Structures.Count + " structures");
            for (int group = 1; jobs.Count > 0; group++)
            {
                foreach (string step in Group("group " + group, jobs))
                    yield return step;

                // What is measured so far is there even if the server is ended.
                Write();
                SpawnGroup.Sweep(_before);
                for (int i = 0; i < 5; i++)
                    yield return null;
            }
        }

        // Spawns as many of the jobs at once as there may be, takes them off the list and measures
        // them. A job that finds no place because others of the group have those that would take it
        // stays on the list. The first has every place to itself, so each group takes one at least.
        private IEnumerable<string> Group(string name, List<CheckJob> jobs)
        {
            var whole = Stopwatch.StartNew();
            int start = _tick;
            _placed.Clear();
            _taken.Clear();
            for (int i = 0; i < jobs.Count && _placed.Count < SpawnGroup.AtOnce;)
            {
                foreach (string step in Place(jobs[i]))
                    yield return step;
                if (_waits)
                    i++;
                else
                    jobs.RemoveAt(i);
            }

            if (_placed.Count == 0)
                yield break;

            int planned = _tick;
            var plans = new List<ClusterPlan>();
            foreach (Placed placed in _placed)
                plans.Add(placed.Plan);
            var spawns = new SpawnGroup(plans, _founder, _before);
            foreach (string step in spawns.Run())
                yield return step == null ? null : name + ": " + step;

            for (int i = 0; i < _placed.Count; i++)
            {
                Placed placed = _placed[i];
                foreach (PieceStanding stand in spawns.Stands)
                {
                    if (stand.Plan == i)
                        Line(CheckLines.Stood(_request.Mod, placed.Job.Structure, placed.Place, placed.Slope, stand));
                }

                foreach (LineJoins line in LineJoins.Of(placed.Plan))
                    Line(CheckLines.Line(_request.Mod, ContentIds.Shown(placed.Job.Structure.Key, _request.Mod) + ", place " + placed.Place, line));
                foreach (DroppedPiece dropped in placed.Plan.Dropped)
                    Line(CheckLines.Dropped(_request.Mod, placed.Job.Structure, dropped));
            }

            Log(name + ": " + plans.Count + " spawns, planned in " + (planned - start) + " ticks, spawned in " + spawns.SpawnTicks
                + ", took " + (int)whole.Elapsed.TotalSeconds + " s, " + jobs.Count + " left");
            if (spawns.Strangers > 0)
                yield return name + ": " + spawns.Strangers + " grids came into the world that are no piece's";
        }

        // Plans the job at one place after the other until its place is known. Sets _waits when
        // it is one that another job of the group has.
        private IEnumerable<string> Place(CheckJob job)
        {
            var choice = new PlaceChoice(job.Steepest);
            for (int i = 0; i < CheckPlaces.Count && !choice.IsMade; i++)
            {
                int place = (job.FirstPlace + i) % CheckPlaces.Count;
                var planning = new PlanJob(job.Rolled, _world.Terrain, _world.Site(CheckPlaces.At(place, CheckPlaces.Count)));
                while (planning.Step(SamplesAtOnce) == PlanState.Running)
                {
                    if (_clock.Elapsed.TotalMilliseconds > MostWork)
                        yield return null;
                }

                if (_clock.Elapsed.TotalMilliseconds > MostWork)
                    yield return null;
                if (planning.State == PlanState.Planned)
                    choice.Planned(place, planning.Plan, SlopeOf(planning.Plan), _taken.Contains(place));
                else
                    choice.Rejected(planning.Rejection);
            }

            _waits = choice.Waits;
            if (_waits)
                yield break;
            if (choice.Plan == null)
            {
                Line(CheckLines.NoPlace(_request.Mod, job.Structure, job.Candidate, choice.Rejection));
                yield break;
            }

            _placed.Add(new Placed { Job = job, Place = choice.Place, Plan = choice.Plan, Slope = choice.Slope });
            _taken.Add(choice.Place);
        }

        // Of the ground under the structure itself.
        private double SlopeOf(ClusterPlan plan)
        {
            PlannedPiece anchor = plan.Pieces[0];
            return PieceStand.At(_world.Terrain, new MapFrame(_world.Terrain, plan.Site), anchor.Structure, anchor.Spot, anchor.Heading, false).Slope;
        }

        private void Line(string line)
        {
            _text.Append(line).Append('\n');
        }

        private void Write()
        {
            using (TextWriter writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(PiecesFile, typeof(ContentPiecesCheck)))
                writer.Write(_text.ToString());
        }

        private static void Log(string line)
        {
            MyLog.Default.WriteLineAndConsole(LogPrefix + line);
        }
    }
}
