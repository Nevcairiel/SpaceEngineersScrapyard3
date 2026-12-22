using System;
using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Prefabs;
using Scrapyard.Game.Spawning;
using Scrapyard.Game.Tracking;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Spawns the testing mod's prefab that falls apart once processing has removed its
    /// block named DeleteThisBlock, and looks at what the table makes of the parts: the
    /// part that came loose by the engine's own processing belongs to the piece, a later
    /// split ends the tracking of the grid that split, and a split of a grid no longer
    /// tracked changes nothing. With the long window it is also spawned whole and split inside
    /// the window: that ends its tracking. Every grid it made is removed again.
    /// </summary>
    public sealed class SplitTest : IGameTest, IAbandonableGameTest
    {
        private const string Prefab = "Scrapyard Test Split";
        private const int MostTicksToSpawn = 900;

        // A site of its own, away from the other cases' places; loot-interrupted spawns
        // there too, after this case has cleared it.
        private static readonly Vector3D Direction = TestSites.Split;

        // In the prefab's grid, which keeps its coordinates in the world: the block that
        // holds A2 to A1, and a cut through A1.
        private static readonly Vector3I Joint = new Vector3I(6, 0, 0);
        private static readonly Vector3I[] AcrossA1 = { new Vector3I(3, 0, 0), new Vector3I(3, 1, 0) };

        private readonly HashSet<long> _before = new HashSet<long>();
        private IEnumerator<string> _run;
        private MyPlanet _planet;
        private long _founder;
        private int _tick;

        private ClusterTable _table;
        private ClusterTracker _tracker;
        private SpawnRunner _runner;
        private SpawnJob _job;

        private readonly bool _longWindow;

        public SplitTest(bool longWindow = false)
        {
            _longWindow = longWindow;
        }

        public string Name
        {
            get { return _longWindow ? "split-custom-window" : "split-parts"; }
        }

        public int TimeoutTicks
        {
            get { return (_longWindow ? 2 : 1) * MostTicksToSpawn + 500; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            _tick = context.Tick;
            try
            {
                if (_tracker != null)
                    _tracker.Update();
                if (_run == null)
                    _run = Run().GetEnumerator();
                bool more = _run.MoveNext();
                if (_runner != null)
                    _runner.Update();

                if (!more)
                {
                    context.Message = CleanUp() > 0 ? "grids were left in the world at the end" : null;
                    return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
                }

                if (_run.Current == null)
                    return GameTestStatus.Running;
                context.Message = _run.Current;
            }
            catch (Exception e)
            {
                context.Message = e.ToString();
            }

            CleanUp();
            return GameTestStatus.Failed;
        }

        public void Abandon()
        {
            CleanUp();
        }

        // Each step gives null to be called again in the next tick, or what is wrong.
        private IEnumerable<string> Run()
        {
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities);
            foreach (IMyEntity entity in entities)
            {
                if (entity is MyPlanet)
                    _planet = (MyPlanet)entity;
                if (entity is IMyCubeGrid)
                    _before.Add(entity.EntityId);
            }

            if (_planet == null)
            {
                yield return "no planet in the test world";
                yield break;
            }

            long? founder = new GameFactions().FounderOf("SCRAP");
            if (founder == null || founder == 0)
            {
                yield return "the world has no faction SCRAP with a founder";
                yield break;
            }

            _founder = founder.Value;
            string wrong;
            StructureDef structure = Measured(out wrong);
            if (structure == null)
            {
                yield return wrong;
                yield break;
            }

            GridMeasure measure = structure.Piece.Grids[0];
            if (structure.Piece.Grids.Count != 1 || measure.Blocks != measure.BlocksInFile - 1 || !measure.Ownable)
            {
                yield return "the prefab '" + Prefab + "' is not one ownable grid that loses one block to processing";
                yield break;
            }

            var terrain = new PlanetTerrain(_planet);
            var frame = new MapFrame(terrain, _planet.WorldMatrix.Translation + Vector3D.Normalize(Direction) * _planet.AverageRadius);
            Standing standing = PieceStand.At(terrain, frame, structure, Vector2D.Zero, 0, false);
            if (!standing.World.IsValid())
            {
                yield return "the ground at the site could not be read";
                yield break;
            }

            _table = new ClusterTable();
            _tracker = new ClusterTracker(_table, id => MyAPIGateway.Players.TryGetSteamId(id) != 0,
                ownSplitFrames: _longWindow ? 60 : TrackingSettings.OwnSplitFrames);
            _runner = new SpawnRunner(new PieceFactory(ScrapyardSession.Prefabs, new PlaceholderPool(), _tracker), _tracker);

            var plan = new ClusterPlan { Site = frame.Origin, Centre = frame.Origin, Up = frame.Up, Radius = 10 };
            plan.Pieces.Add(new PlannedPiece { Structure = structure, Kind = PieceKind.Anchor, World = standing.World, Footprint = standing.Footprint, Bottom = standing.Bottom });
            bool done = false;
            _job = _runner.Spawn(plan, _founder, ended => done = true);

            // The update in which the record is first seen is the arrival's: the tracker
            // counts its tick before the case's step.
            int start = _tick;
            ClusterRecord record = null;
            int updates = -1;
            while (updates < TrackingSettings.OwnSplitFrames && !(record != null && record.Grids.Count == 2))
            {
                if (_tick - start > MostTicksToSpawn)
                {
                    yield return "the split structure did not arrive in " + MostTicksToSpawn + " ticks: " + _job.State + ", " + string.Join("; ", _job.Failures);
                    yield break;
                }

                yield return null;
                record = _table.Cluster(_job.Cluster);
                if (record != null)
                    updates++;
                else if (updates >= 0)
                {
                    yield return "the record of the split structure ended within " + updates + " updates of the arrival";
                    yield break;
                }
                else if (done)
                {
                    yield return "the split structure's job is " + _job.State + " (" + string.Join("; ", _job.Failures) + "), and the table never had a record of it";
                    yield break;
                }
            }

            if (record.Grids.Count != 2)
            {
                yield return OwnSplitFrames(record);
                yield break;
            }

            TrackedGrid original = record.Grids.Find(grid => grid.Grid == 0);
            TrackedGrid part = record.Grids.Find(grid => grid.Grid == -1);
            if (original == null || part == null || original.Piece != 0 || part.Piece != 0 || part.Structure != structure.Key)
            {
                yield return OwnSplitFrames(record);
                yield break;
            }

            if (original.Ownable || !part.Ownable)
                yield return "the original is " + (original.Ownable ? "" : "not ") + "ownable and the part " + (part.Ownable ? "" : "not ") + "; expected the box to be in the part alone";
            var originalGrid = MyAPIGateway.Entities.GetEntityById(original.EntityId) as IMyCubeGrid;
            var partGrid = MyAPIGateway.Entities.GetEntityById(part.EntityId) as IMyCubeGrid;
            if (originalGrid == null || partGrid == null || originalGrid.MarkedForClose || partGrid.MarkedForClose)
                yield return "the original or the part is not in the world";
            if (record.OnlyUnownable || !_table.Counts(record))
                yield return "the cluster of the split structure is " + (record.OnlyUnownable ? "of unownable grids only" : "not counted");

            while (!done)
            {
                if (_tick - start > MostTicksToSpawn)
                {
                    yield return "the split structure's job did not end in " + MostTicksToSpawn + " ticks";
                    yield break;
                }

                yield return null;
            }

            // The same cut falls outside the default window but inside a 60-frame one.
            for (int i = 0; i < 10; i++)
                yield return null;
            var before = new HashSet<long>();
            foreach (IMyCubeGrid grid in Mine())
                before.Add(grid.EntityId);

            originalGrid.RazeBlock(Joint);
            yield return null;
            yield return null;

            TrackedGrid found;
            List<IMyCubeGrid> now = Mine();
            IMyCubeGrid a2 = now.Find(grid => !before.Contains(grid.EntityId));
            if (a2 == null)
                yield return "razing the joint split off no grid";

            // A1, the larger part, keeps the entity, and so the cut through A1 below is one in the original.
            if (originalGrid.MarkedForClose || originalGrid.GetCubeBlock(AcrossA1[0]) == null || originalGrid.GetCubeBlock(new Vector3I(7, 0, 0)) != null)
                yield return "after the joint was razed, the original's entity is not A1 alone";
            if (_longWindow)
            {
                if (_table.Find(original.EntityId, out found) != record || _table.Find(a2.EntityId, out found) != record ||
                    _table.Find(part.EntityId, out found) != record || record.Grids.Count != 3)
                    yield return "the configured split window did not keep all three grids in the record";
                Sweep();
                yield return null;
                yield return null;
                foreach (string step in WholePart(terrain, frame))
                    yield return step;
                yield break;
            }
            if (_table.Find(original.EntityId, out found) != null)
                yield return "the original is still tracked after it split";
            if (a2 != null && _table.Find(a2.EntityId, out found) != null)
                yield return "the grid that split off the original is tracked";
            if (_table.Find(part.EntityId, out found) != record || _table.Cluster(record.Id) != record || record.Grids.Count != 1)
                yield return "after the original split, the part that came loose at the spawn is not the record's one grid, or the record is gone";

            // A grid that is no longer tracked splits again: nothing changes.
            int grids = now.Count;
            originalGrid.RazeBlock(AcrossA1[0]);
            originalGrid.RazeBlock(AcrossA1[1]);
            yield return null;
            yield return null;

            if (Mine().Count != grids + 1)
                yield return "cutting the original once more gave " + Mine().Count + " grids, expected " + (grids + 1);
            if (_table.Live.Count != 1 || _table.Cluster(record.Id) != record || record.Grids.Count != 1 || _table.Ended.Count != 0 || _table.Find(part.EntityId, out found) != record)
                yield return "a split of the untracked original changed the table";

            Sweep();
            yield return null;
        }

        // The same prefab with nothing removed, and the same cut well inside the window: a
        // grid that spawned whole has no parts of the engine's making, so the split ends its
        // tracking, and with it the cluster.
        private IEnumerable<string> WholePart(PlanetTerrain terrain, MapFrame frame)
        {
            string wrong;
            StructureDef structure = Measured(new RemoveBlocksRule[0], out wrong);
            if (structure == null)
            {
                yield return wrong;
                yield break;
            }

            if (structure.Piece.Grids.Count != 1 || structure.Piece.Grids[0].Blocks != structure.Piece.Grids[0].BlocksInFile)
            {
                yield return "without a rule the prefab '" + Prefab + "' is not one grid with all its blocks";
                yield break;
            }

            Standing standing = PieceStand.At(terrain, frame, structure, Vector2D.Zero, 0, false);
            var plan = new ClusterPlan { Site = frame.Origin, Centre = frame.Origin, Up = frame.Up, Radius = 10 };
            plan.Pieces.Add(new PlannedPiece { Structure = structure, Kind = PieceKind.Anchor, World = standing.World, Footprint = standing.Footprint, Bottom = standing.Bottom });
            int endedBefore = _table.Ended.Count;
            bool done = false;
            _job = _runner.Spawn(plan, _founder, ended => done = true);
            int start = _tick, arrived = -1;
            while (!done)
            {
                if (_tick - start > MostTicksToSpawn)
                {
                    yield return "the whole structure's job did not end in " + MostTicksToSpawn + " ticks: " + _job.State;
                    yield break;
                }

                yield return null;
                if (arrived < 0 && _table.Cluster(_job.Cluster) != null)
                    arrived = _tick;
            }

            ClusterRecord record = _table.Cluster(_job.Cluster);
            if (_job.State != SpawnState.Done || record == null || record.Grids.Count != 1)
            {
                yield return "the whole structure's job is " + _job.State + " (" + string.Join("; ", _job.Failures) + ") and its record " + (record == null ? "is not there" : "has " + record.Grids.Count + " grids");
                yield break;
            }

            var original = (IMyCubeGrid)MyAPIGateway.Entities.GetEntityById(record.Grids[0].EntityId);
            int before = Mine().Count;
            original.RazeBlock(Joint);
            int age = _tick - arrived;
            yield return null;
            yield return null;

            if (age >= 50)
                yield return "the whole grid was cut " + age + " ticks after it came, not well inside the window of 60";
            if (before != 1 || Mine().Count != 2)
                yield return "razing the joint of the whole grid gave " + Mine().Count + " grids from " + before + ", expected 2 from 1";
            TrackedGrid found;
            foreach (IMyCubeGrid grid in Mine())
            {
                if (_table.Find(grid.EntityId, out found) != null)
                    yield return "after a grid that lost no blocks was split inside the window, " + (grid == original ? "it" : "its part") + " is tracked";
            }

            if (_table.Cluster(record.Id) != null || _table.Ended.Count != endedBefore + 1)
                yield return "the cluster of the split whole grid is " + (_table.Cluster(record.Id) != null ? "still live" : "gone with " + (_table.Ended.Count - endedBefore) + " ended entries, expected 1");
            Sweep();
            yield return null;
        }

        private string OwnSplitFrames(ClusterRecord record)
        {
            var grids = new List<string>();
            foreach (TrackedGrid grid in record.Grids)
                grids.Add("piece " + grid.Piece + " grid " + grid.Grid + (grid.Ownable ? " ownable" : ""));
            return "within " + TrackingSettings.OwnSplitFrames + " updates of the arrival, the record has " + string.Join(", ", grids)
                + "; expected the original (grid 0) and the part B (grid -1) of piece 0";
        }

        // The structure built by hand: no content file names the prefab. loot-interrupted spawns it too.
        internal static StructureDef Measured(out string wrong)
        {
            return Measured(new[] { new RemoveBlocksRule { Name = "DeleteThisBlock" } }, out wrong);
        }

        private static StructureDef Measured(RemoveBlocksRule[] rules, out string wrong)
        {
            var structure = new StructureDef { Id = "SplitTest", Mod = "ScrapyardTests", Prefab = Prefab, MaxSlope = 90, MaxHeightVariation = 100 };
            var game = new GameData(ScrapyardSession.Prefabs);
            try
            {
                PrefabData prefab = game.ReadPrefab(Prefab);
                if (prefab == null)
                {
                    wrong = "the game has no prefab '" + Prefab + "'";
                    return null;
                }

                var problems = new List<PieceProblem>();
                structure.Piece = PieceMeasurer.Measure(prefab, structure, BlockRemoval.For(prefab, rules), null, problems);
                if (structure.Piece == null)
                {
                    wrong = "the prefab '" + Prefab + "' could not be measured: " + string.Join("; ", problems.ConvertAll(problem => problem.Text));
                    return null;
                }
            }
            finally
            {
                game.FreePrefab(Prefab);
            }

            wrong = null;
            return structure;
        }

        private List<IMyCubeGrid> Mine()
        {
            var mine = new List<IMyCubeGrid>();
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities, entity => entity is IMyCubeGrid);
            foreach (IMyEntity entity in entities)
            {
                if (!_before.Contains(entity.EntityId) && !entity.MarkedForClose)
                    mine.Add((IMyCubeGrid)entity);
            }

            return mine;
        }

        // Ends what may still run, so that nothing arrives after the sweep. Returns how many grids were left.
        private int CleanUp()
        {
            if (_job != null)
                _job.Cancel();
            if (_tracker != null)
                _tracker.Unload();
            if (_runner != null)
                _runner.Unload();
            return Sweep();
        }

        // Closes every grid that was not in the world when the case began. Returns how many there were.
        private int Sweep()
        {
            List<IMyCubeGrid> mine = Mine();
            foreach (IMyCubeGrid grid in mine)
                grid.Close();
            return mine.Count;
        }
    }
}
