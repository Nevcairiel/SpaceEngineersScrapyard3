using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Content;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Prefabs;
using Scrapyard.Game.Spawning;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Loads the content of the example mod with a pose for the harvester, which lays it on
    /// its right side, and spawns it on the test planet through the session's spawn runner.
    /// Each of its grids must be where the plan has it in the tick the job ends, and its right
    /// side down. The table must have it under the structure's own key.
    /// </summary>
    public sealed class PosesStandTest : IGameTest, IAbandonableGameTest
    {
        private const string LogPrefix = "ScrapyardTests: poses-stand: ";
        private const string Harvester = "(NPC-SY) Combine Harvester 01";

        private const int MostTicksToSpawn = 900;
        private const double PositionTolerance = 0.01;
        private const double AxisTolerance = 0.001;

        // In metres: around the piece's pivot, where what is found is the piece's, and from one site that is tried to the next.
        private const double Near = 60;
        private const double Apart = 200;

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        // The files of the loaded mods, with the pose in the harvester's entry.
        private sealed class WithPose : IContentFiles
        {
            private const string Entry = "<Entry Prefab=\"" + Harvester + "\" />";
            private const string Tipped = "<Entry Prefab=\"" + Harvester + "\"><Pose Roll=\"90\" /></Entry>";

            private readonly GameContentFiles _files = new GameContentFiles();

            public bool Applied { get; private set; }

            public IList<ContentMod> Mods
            {
                get { return _files.Mods; }
            }

            public bool Exists(ContentMod mod, string path)
            {
                return _files.Exists(mod, path);
            }

            public T FromXml<T>(string xml)
            {
                return _files.FromXml<T>(xml);
            }

            public string Read(ContentMod mod, string path)
            {
                string text = _files.Read(mod, path);
                if (mod.Name != "ScrapyardExample" || !text.Contains(Entry))
                    return text;

                Applied = true;
                return text.Replace(Entry, Tipped);
            }
        }

        // The grids that were in the world when the case began. Null: it has not looked yet, and made none.
        private HashSet<long> _before;
        private IEnumerator<string> _run;
        private SpawnJob _job;
        private bool _done;
        private string _wrong;
        private int _tick;

        public string Name
        {
            get { return "poses-stand"; }
        }

        public int TimeoutTicks
        {
            get { return 2 * MostTicksToSpawn; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            _tick = context.Tick;
            try
            {
                if (_run == null)
                    _run = Run().GetEnumerator();
                if (_run.MoveNext() && _run.Current == null)
                    return GameTestStatus.Running;
                context.Message = _run.Current;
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
            if (_job != null)
                _job.Cancel();
            if (_before == null)
                return;
            foreach (IMyCubeGrid grid in Grids())
                grid.Close();
        }

        // Gives null to be called again in the next tick, or what is wrong.
        private IEnumerable<string> Run()
        {
            MyPlanet planet = ClusterPlansTest.FindPlanet();
            if (planet == null)
            {
                yield return "no planet in the test world";
                yield break;
            }

            if (ScrapyardSession.Spawns == null || ScrapyardSession.Tracking == null)
            {
                yield return "the session has no spawn runner or no table";
                yield break;
            }

            long? founder = new GameFactions().FounderOf("SCRAP");
            if (founder == null || founder == 0)
            {
                yield return "the world has no faction SCRAP with a founder";
                yield break;
            }

            var before = new HashSet<long>();
            foreach (IMyCubeGrid grid in Grids())
                before.Add(grid.EntityId);
            _before = before;

            var files = new WithPose();
            ContentRegistry registry = ContentLoader.Load(files, new GameData(ScrapyardSession.Prefabs));
            if (!files.Applied)
            {
                yield return "the example has no entry for the harvester to give a pose";
                yield break;
            }

            foreach (ContentMessage message in registry.Log.Messages)
            {
                yield return "the content with the pose: " + message;
                yield break;
            }

            StructureDef harvester = null;
            foreach (StructureDef structure in registry.Structures.Values)
            {
                if (structure.Prefab == Harvester)
                    harvester = structure;
            }

            if (harvester == null || harvester.Pose != null || harvester.Poses.Count != 1 || !harvester.Poses[0].Turned || harvester.Poses[0].Structure == harvester)
            {
                yield return "the harvester has no pose that turns it after the load";
                yield break;
            }

            // As a player gets it by a command: rolled, planned and spawned. The first site that takes it, from that of the recorded plans on.
            var terrain = new PlanetTerrain(planet);
            var frame = new MapFrame(terrain, planet.WorldMatrix.Translation + Vector3D.Normalize(TestSites.Farm) * planet.AverageRadius);
            ClusterPlan plan = null;
            string rejection = null;
            for (int i = 0; i < 100 && plan == null; i++)
            {
                var planning = new PlanJob(ClusterRoll.RollStructure(registry, harvester, terrain.Info, i), terrain, frame.ToWorld(new Vector2D(Apart * (i % 10), Apart * (i / 10))));
                plan = planning.Step(int.MaxValue) == PlanState.Planned ? planning.Plan : null;
                rejection = planning.Rejection;
            }

            if (plan == null)
            {
                yield return "no site takes the harvester on its side, the last for: " + rejection;
                yield break;
            }

            if (plan.Pieces[0].Structure != harvester.Poses[0].Structure)
            {
                yield return "the planned harvester is not in its pose";
                yield break;
            }

            int start = _tick;
            _job = ScrapyardSession.Spawns.Spawn(plan, founder.Value, job =>
            {
                _done = true;
                // Stays if the look throws: the runner catches that.
                _wrong = "looking at the harvester's grids failed, see the log";
                _wrong = Look(harvester, plan, job);
            });
            while (!_done)
            {
                if (_tick - start > MostTicksToSpawn)
                {
                    yield return "the harvester's job has not ended after " + MostTicksToSpawn + " ticks";
                    yield break;
                }

                yield return null;
            }

            yield return _wrong;
        }

        // In the tick the job ends: what is wrong with the grids, or null.
        private string Look(StructureDef harvester, ClusterPlan plan, SpawnJob job)
        {
            if (job.State != SpawnState.Done)
                return "the harvester's job is " + job.State + ": " + string.Join("; ", job.Failures);

            MatrixD world = plan.Pieces[0].World;
            PieceMeasure asBuilt = harvester.Piece, tipped = plan.Pieces[0].Structure.Piece;
            var free = new List<IMyCubeGrid>();
            foreach (IMyCubeGrid grid in Grids())
            {
                if (Vector3D.Distance(grid.WorldMatrix.Translation, world.Translation) < Near)
                    free.Add(grid);
            }

            if (free.Count != tipped.Grids.Count || asBuilt.Grids.Count != tipped.Grids.Count)
                return free.Count + " grids came, the harvester has " + tipped.Grids.Count + " in its pose and " + asBuilt.Grids.Count + " as built";

            double farthest = 0, least = 1;
            for (int g = 0; g < tipped.Grids.Count; g++)
            {
                MatrixD expected = tipped.Grids[g].ToPiece * world;
                free.Sort((a, b) => Vector3D.DistanceSquared(a.WorldMatrix.Translation, expected.Translation).CompareTo(Vector3D.DistanceSquared(b.WorldMatrix.Translation, expected.Translation)));
                IMyCubeGrid grid = free[0];
                free.RemoveAt(0);

                string name = "grid " + (g + 1) + " of the harvester";
                MatrixD at = grid.WorldMatrix;
                double off = Vector3D.Distance(at.Translation, expected.Translation), axes = Math.Max(Vector3D.Distance(at.Forward, expected.Forward), Vector3D.Distance(at.Up, expected.Up));
                farthest = Math.Max(farthest, off);
                if (off > PositionTolerance || axes > AxisTolerance)
                    return name + " is " + off.ToString("0.0000", Invariant) + " m from its place, its axes off by " + axes.ToString("0.00000", Invariant);

                // The right side by the measures of the harvester as built, so the pose's own are not held against themselves.
                Vector3D right = Vector3D.TransformNormal(Vector3D.TransformNormal(Vector3D.Right, MatrixD.Invert(asBuilt.Grids[g].ToPiece)), at);
                double down = Vector3D.Dot(right, -world.Up);
                least = Math.Min(least, down);
                if (Math.Abs(down - 1) > AxisTolerance)
                    return "the right side of " + name + " does not point down: " + down.ToString("0.0000", Invariant) + ", expected 1";

                TrackedGrid tracked;
                ClusterRecord record = ScrapyardSession.Tracking.Table.Find(grid.EntityId, out tracked);
                if (record == null)
                    return name + " is not in the table";
                if (record.Structure != harvester.Key || tracked.Structure != harvester.Key)
                    return name + " is in the table as '" + tracked.Structure + "' of a cluster of '" + record.Structure + "', expected " + harvester.Key;
            }

            MyLog.Default.WriteLineAndConsole(LogPrefix + "the harvester lies on its right side: " + tipped.Grids.Count + " grids, at most " + farthest.ToString("0.0000", Invariant)
                + " m from their places, their right sides down by at least " + least.ToString("0.000000", Invariant) + ", box " + asBuilt.Box.Size + " as built and " + tipped.Box.Size + " on its side");
            return null;
        }

        // Those that were not in the world when the case began, or all before it has looked.
        private List<IMyCubeGrid> Grids()
        {
            var grids = new List<IMyCubeGrid>();
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities, entity => entity is IMyCubeGrid);
            foreach (IMyEntity entity in entities)
            {
                if ((_before == null || !_before.Contains(entity.EntityId)) && !entity.MarkedForClose)
                    grids.Add((IMyCubeGrid)entity);
            }

            return grids;
        }
    }
}
