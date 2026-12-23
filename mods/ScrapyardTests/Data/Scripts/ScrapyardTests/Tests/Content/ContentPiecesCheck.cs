using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Game;
using Scrapyard.Game.Spawning;
using VRage.Game.ModAPI;
using VRage.ModAPI;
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

        private const int AtOnce = 16;
        private const int SettleTicks = 900;
        private const int MostTicksToSpawn = 6000;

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
        private readonly HashSet<long> _before = new HashSet<long>();
        private readonly StringBuilder _text = new StringBuilder();
        private readonly Stopwatch _clock = new Stopwatch();
        private readonly List<Placed> _placed = new List<Placed>();
        private readonly HashSet<int> _taken = new HashSet<int>();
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

            Sweep();
            Write();
            return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        public void Abandon()
        {
            Sweep();
            Write();
        }

        // Gives null to be called again in the next tick, or what makes going on pointless.
        private IEnumerable<string> Run()
        {
            foreach (IMyEntity grid in Grids())
                _before.Add(grid.EntityId);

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
                Sweep();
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
            for (int i = 0; i < jobs.Count && _placed.Count < AtOnce;)
            {
                _waits = false;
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
            var watch = new PieceWatch(plans, _before);
            int running = plans.Count;
            foreach (ClusterPlan plan in plans)
                ScrapyardSession.Spawns.Spawn(plan, _founder, job => running--);

            while (running > 0)
            {
                if (_tick - planned > MostTicksToSpawn)
                {
                    yield return name + ": " + running + " of its spawns have not ended after " + MostTicksToSpawn + " ticks";
                    yield break;
                }

                yield return null;
                watch.Look(_tick);
            }

            int spawned = _tick;
            for (int i = 0; i < SettleTicks; i++)
            {
                yield return null;
                watch.Look(_tick);
            }

            IList<PieceStanding> stands = watch.Now();
            for (int i = 0; i < _placed.Count; i++)
            {
                Placed placed = _placed[i];
                foreach (PieceStanding stand in stands)
                {
                    if (stand.Plan == i)
                        Line(CheckLines.Stood(_request.Mod, placed.Job.Structure, placed.Place, placed.Slope, stand));
                }

                foreach (DroppedPiece dropped in placed.Plan.Dropped)
                    Line(CheckLines.Dropped(_request.Mod, placed.Job.Structure, dropped));
            }

            Log(name + ": " + plans.Count + " spawns, planned in " + (planned - start) + " ticks, spawned in " + (spawned - planned)
                + ", took " + (int)whole.Elapsed.TotalSeconds + " s, " + jobs.Count + " left");
            if (watch.Strangers > 0)
                yield return name + ": " + watch.Strangers + " grids came into the world that are no piece's";
        }

        // Plans the job at one place after the other until one takes all of it. Sets _waits when
        // only places that other jobs of the group have would do, or do better than none.
        private IEnumerable<string> Place(CheckJob job)
        {
            Placed found = null, partly = null;
            string rejection = null;
            bool takenDoes = false, takenDoesPartly = false;
            for (int i = 0; i < CheckPlaces.Count; i++)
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
                if (planning.State != PlanState.Planned)
                {
                    rejection = planning.Rejection;
                    continue;
                }

                if (_taken.Contains(place))
                {
                    takenDoes |= planning.Plan.Dropped.Count == 0;
                    takenDoesPartly = true;
                    continue;
                }

                var placed = new Placed { Job = job, Place = place, Plan = planning.Plan, Slope = SlopeOf(planning.Plan) };
                if (placed.Plan.Dropped.Count > 0)
                {
                    if (partly == null)
                        partly = placed;
                    continue;
                }

                if (found == null || placed.Slope > found.Slope)
                    found = placed;
                if (!job.Steepest)
                    break;
            }

            if (found == null && (takenDoes || (partly == null && takenDoesPartly)))
            {
                _waits = true;
                yield break;
            }

            found = found ?? partly;
            if (found != null)
            {
                _placed.Add(found);
                _taken.Add(found.Place);
            }
            else
            {
                Line(CheckLines.NoPlace(_request.Mod, job.Structure, job.Candidate, rejection));
            }
        }

        // Of the ground under the structure itself.
        private double SlopeOf(ClusterPlan plan)
        {
            PlannedPiece anchor = plan.Pieces[0];
            return PieceStand.At(_world.Terrain, new MapFrame(_world.Terrain, plan.Site), anchor.Structure, anchor.Spot, anchor.Heading, false).Slope;
        }

        private static HashSet<IMyEntity> Grids()
        {
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities, entity => entity is IMyCubeGrid);
            return entities;
        }

        // Closes every grid that was not in the world when the case began.
        private void Sweep()
        {
            foreach (IMyEntity entity in Grids())
            {
                if (!_before.Contains(entity.EntityId) && !entity.MarkedForClose)
                    entity.Close();
            }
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
