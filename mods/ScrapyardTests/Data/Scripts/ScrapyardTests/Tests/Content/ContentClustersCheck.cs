using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Game;
using Scrapyard.Game.Spawning;
using VRage.Utils;

namespace Scrapyard.Tests.Content
{
    /// <summary>
    /// Spawns whole clusters of every theme of the mod under check, as many as it takes for
    /// each structure to stand once, and writes to Clusters.txt in the mod's storage what each
    /// piece did. The script judges what is over a limit. Several stand at once, far apart,
    /// and are removed before the next ones come.
    /// </summary>
    public sealed class ContentClustersCheck : IGameTest, IAbandonableGameTest
    {
        private const string ClustersFile = "Clusters.txt";
        private const string LogPrefix = "ScrapyardTests: content-clusters: ";

        // The planning of one update: in milliseconds, and the samples before the clock is read again.
        private const double MostWork = 40;
        private const int SamplesAtOnce = 2000;

        private sealed class Placed
        {
            public int Place;
            public ClusterPlan Plan;
        }

        private readonly ContentRequest _request;
        private readonly StringBuilder _text = new StringBuilder();
        private readonly Stopwatch _clock = new Stopwatch();
        private readonly List<Placed> _placed = new List<Placed>();
        private HashSet<long> _before;
        private IEnumerator<string> _run;
        private CheckWorld _world;
        private ThemeJobs _jobs;
        private ClusterCover _cover;

        public ContentClustersCheck(ContentRequest request)
        {
            _request = request;
        }

        public string Name
        {
            get { return "content-clusters"; }
        }

        // The script has a time limit of its own.
        public int TimeoutTicks
        {
            get { return int.MaxValue; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            _clock.Restart();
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

        private bool TimeIsUp
        {
            get { return _clock.Elapsed.TotalMilliseconds > MostWork; }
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

            List<StructureDef> structures = Structures();
            _jobs = new ThemeJobs(_world);
            _cover = new ClusterCover(ScrapyardSession.Content, _world.Themes, structures, _world.Terrain.Info);
            int clusters = 0;
            for (int group = 1; ; group++)
            {
                var whole = Stopwatch.StartNew();
                foreach (string step in Place())
                    yield return step;
                if (_placed.Count == 0)
                    break;

                clusters += _placed.Count;
                var plans = new List<ClusterPlan>();
                foreach (Placed placed in _placed)
                    plans.Add(placed.Plan);
                var spawns = new SpawnGroup(plans, founder.Value, _before);
                foreach (string step in spawns.Run())
                    yield return step == null ? null : "group " + group + ": " + step;

                for (int i = 0; i < _placed.Count; i++)
                    Tell(_placed[i], i, spawns.Stands);
                Log("group " + group + ": " + plans.Count + " clusters, spawned in " + spawns.SpawnTicks + " ticks, took " + (int)whole.Elapsed.TotalSeconds + " s, "
                    + _cover.Never.Count + " structures have not stood yet");

                // What is measured so far is there even if the server is ended.
                Write();
                SpawnGroup.Sweep(_before);
                if (spawns.Strangers > 0)
                {
                    yield return "group " + group + ": " + spawns.Strangers + " grids came into the world that are no piece's";
                    yield break;
                }

                for (int i = 0; i < 5; i++)
                    yield return null;
            }

            foreach (StructureDef structure in _cover.Never)
                Line(CheckLines.NeverStood(_request.Mod, structure));
            Log(clusters + " clusters of " + _world.Themes.Count + " themes for " + structures.Count + " structures");
            if (_jobs.Errors.Count > 0)
                yield return "a job wrote: " + _jobs.Errors[0];
        }

        // Those that are to stand: all of the mod's, or those of the themes asked for.
        private List<StructureDef> Structures()
        {
            if (_request.Only.Count == 0)
                return _world.Structures;

            var structures = new List<StructureDef>();
            foreach (ThemeDef theme in _world.Themes)
            {
                foreach (StructureDef structure in ClusterCover.Given(ScrapyardSession.Content, theme))
                {
                    if (structure.Mod == _request.Mod && !structures.Contains(structure))
                        structures.Add(structure);
                }
            }

            return structures;
        }

        // Finds sites for the clusters of one group.
        private IEnumerable<string> Place()
        {
            _placed.Clear();
            var reservations = new Reservations();
            ThemeDef theme;
            int seed;
            while (_placed.Count < SpawnGroup.AtOnce && _cover.Next(out theme, out seed))
            {
                // From the theme and the seed, so that a cluster comes to the same ground in every run.
                int first = (int)(CheckJobs.Hash(theme.Key + "|" + seed) % CheckPlaces.Count);
                ClusterPlan plan = null;
                PlacementJob job = null;
                int place = 0;
                for (int i = 0; i < CheckPlaces.Count && plan == null; i++)
                {
                    place = (first + i) % CheckPlaces.Count;
                    job = _jobs.Start(theme, seed, place, reservations, found => plan = found);
                    while (job.State == PlacementState.Running)
                    {
                        job.Step(SamplesAtOnce);
                        if (TimeIsUp)
                            yield return null;
                    }

                    if (plan == null && !JobEnd.WithoutSite(job))
                    {
                        yield return "theme " + theme.Key + ", seed " + seed + ": " + job.Failure;
                        yield break;
                    }
                }

                if (plan == null)
                {
                    Line(CheckLines.NoSite(_request.Mod, theme, seed, job.Failure));
                    continue;
                }

                // The job has given its site free, as it spawned nothing. Its ids are above 0.
                reservations.Reserve(-1 - _placed.Count, plan.Centre, PlanExtent.Of(plan));
                _cover.Stood(plan);
                _placed.Add(new Placed { Place = place, Plan = plan });
            }
        }

        private void Tell(Placed placed, int number, IList<PieceStanding> stands)
        {
            foreach (PieceStanding stand in stands)
            {
                if (stand.Plan == number)
                    Line(CheckLines.StoodInCluster(_request.Mod, placed.Plan, placed.Place, SlopeUnder(placed.Plan, stand.Index), stand));
            }

            foreach (LineJoins line in LineJoins.Of(placed.Plan))
                Line(CheckLines.Line(_request.Mod, CheckLines.HeadOfCluster(_request.Mod, placed.Plan, Math.Max(line.Parent, 0), placed.Place), line));
            foreach (DroppedPiece dropped in placed.Plan.Dropped)
                Line(CheckLines.DroppedInCluster(_request.Mod, placed.Plan, placed.Place, dropped));
        }

        // Of the ground under the piece the line is written for.
        private double SlopeUnder(ClusterPlan plan, int index)
        {
            PlannedPiece piece = plan.Pieces[CheckLines.WrittenFor(plan, index)];
            return PieceStand.At(_world.Terrain, new MapFrame(_world.Terrain, plan.Site), piece.Structure, piece.Spot, piece.Heading, false).Slope;
        }

        private void Line(string line)
        {
            _text.Append(line).Append('\n');
        }

        private void Write()
        {
            using (TextWriter writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(ClustersFile, typeof(ContentClustersCheck)))
                writer.Write(_text.ToString());
        }

        private static void Log(string line)
        {
            MyLog.Default.WriteLineAndConsole(LogPrefix + line);
        }
    }
}
