using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine;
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
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Spawns the testing mod's prefabs that fall apart into three once processing has
    /// removed their two blocks named DeleteThisBlock: the original keeps the armour, and
    /// the only block that can have an owner is in one of the two parts. The game tells of
    /// the parts one by one, so a cluster must not end on the parts told of before the
    /// ownable one. Its two variants have the ownable block in the one and in the other
    /// part, so that one of them has an armour part told of first, whatever order the game
    /// keeps. A third spawn, with owner 0, has no ownable grid after the split and ends at
    /// the next update. A fourth, of P, has the first of its parts closed by a handler of
    /// the game's entity-added event, which the game raises before it tells the split
    /// handlers: the tracker takes no part that is closed already. Every grid it made is
    /// removed again.
    /// </summary>
    public sealed class SplitThreeTest : IGameTest, IAbandonableGameTest
    {
        private const string LogPrefix = "ScrapyardTests: split-three-parts: ";
        private const int MostTicksToSpawn = 900;

        // Updates after the arrival in which the record is looked at: the own split's
        // frames, and the update that releases the ends held over them.
        private const int UpdatesToWatch = TrackingSettings.OwnSplitFrames + 2;

        // A site of its own, away from the other cases' places.
        private static readonly Vector3D Direction = new Vector3D(0.611, 0.702, -0.365);

        private readonly HashSet<long> _before = new HashSet<long>();
        private readonly List<Variant> _variants = new List<Variant>();
        private IEnumerator<string> _run;
        private MyPlanet _planet;
        private long _founder;
        private int _tick;

        private ClusterTable _table;
        private ClusterTracker _tracker;
        private SpawnRunner _runner;
        private Action<IMyEntity> _added;
        private string _addedError;

        // One spawn of a prefab, and what the case saw of it.
        private sealed class Variant
        {
            public string Name;
            public string Prefab;
            public long Owner;
            public Vector3D Centre;
            public StructureDef Structure;
            public SpawnJob Job;
            public bool Done;

            // The record, from the update in which it was first seen; how many updates
            // came after that one; and whether it has gone from the live ones since.
            public ClusterRecord Record;
            public int Updates = -1;
            public bool Gone;

            // The original, and the parts in the order the game told of them, each with
            // whether it had an owner when it was told of.
            public IMyCubeGrid Original;
            public Action<IMyCubeGrid, IMyCubeGrid> Split;
            public readonly List<long> Parts = new List<long>();
            public readonly List<bool> PartOwned = new List<bool>();

            // The variant whose first part is closed as the game adds it: that part, whether
            // it had the box, and whether the table tracked it when the case's split handler,
            // which comes after the tracker's, was told of it.
            public bool ClosePart;
            public long Closed;
            public bool ClosedHadBox;
            public bool ClosedTrackedAtSplit;
            public double NearestAdded = double.MaxValue;

            public bool Settled
            {
                get { return Gone || Done && Updates >= UpdatesToWatch; }
            }
        }

        public string Name
        {
            get { return "split-three-parts"; }
        }

        public int TimeoutTicks
        {
            get { return MostTicksToSpawn + 500; }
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
                    _run = null;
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

            // Not disposed: the game's compiler counts a yield as leaving the method.
            _run = null;
            try
            {
                CleanUp();
            }
            catch (Exception e)
            {
                context.Message += "; cleaning up then threw: " + e;
            }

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
            _variants.Add(new Variant { Name = "P", Prefab = "Scrapyard Test Split Three P", Owner = _founder });
            _variants.Add(new Variant { Name = "Q", Prefab = "Scrapyard Test Split Three Q", Owner = _founder });
            _variants.Add(new Variant { Name = "Q with owner 0", Prefab = "Scrapyard Test Split Three Q", Owner = 0 });
            _variants.Add(new Variant { Name = "P with its first part closed", Prefab = "Scrapyard Test Split Three P", Owner = _founder, ClosePart = true });

            var terrain = new PlanetTerrain(_planet);
            var frame = new MapFrame(terrain, _planet.WorldMatrix.Translation + Vector3D.Normalize(Direction) * _planet.AverageRadius);
            _table = new ClusterTable();
            _tracker = new ClusterTracker(_table, id => MyAPIGateway.Players.TryGetSteamId(id) != 0);
            _runner = new SpawnRunner(new PieceFactory(ScrapyardSession.Prefabs, new PlaceholderPool(), _tracker), _tracker);
            _added = Added;
            MyAPIGateway.Entities.OnEntityAdd += _added;

            // Each its own cluster, 50 m apart across the row of blocks, all in one step.
            for (int i = 0; i < _variants.Count; i++)
            {
                Variant variant = _variants[i];
                string wrong;
                variant.Structure = Measured(variant.Prefab, out wrong);
                if (variant.Structure == null)
                {
                    yield return wrong;
                    yield break;
                }

                GridMeasure measure = variant.Structure.Piece.Grids[0];
                if (variant.Structure.Piece.Grids.Count != 1 || measure.Blocks != measure.BlocksInFile - 2 || !measure.Ownable)
                {
                    yield return "the prefab '" + variant.Prefab + "' is not one ownable grid that loses two blocks to processing";
                    yield break;
                }

                var spot = new Vector2D(0, 50 * (i - 1));
                Standing standing = PieceStand.At(terrain, frame, variant.Structure, spot, 0, false);
                if (standing.Failure != null || !standing.World.IsValid())
                {
                    yield return "the prefab '" + variant.Prefab + "' cannot stand at its spot: " + (standing.Failure ?? "the ground could not be read");
                    yield break;
                }

                variant.Centre = frame.ToWorld(spot);
                var plan = new ClusterPlan { Site = variant.Centre, Centre = variant.Centre, Up = frame.Up, Radius = 10 };
                plan.Pieces.Add(new PlannedPiece { Structure = variant.Structure, Kind = PieceKind.Anchor, World = standing.World, Spot = spot, Footprint = standing.Footprint, Bottom = standing.Bottom });
                Variant spawned = variant;
                variant.Job = _runner.Spawn(plan, variant.Owner, ended => spawned.Done = true);
            }

            // The update in which a record is first seen is the arrival's, and the game
            // splits the grid after the mods' step of that frame: the case listens to the
            // original's splits from then on.
            int start = _tick;
            while (!_variants.TrueForAll(variant => variant.Settled))
            {
                if (_tick - start > MostTicksToSpawn)
                {
                    Variant late = _variants.Find(variant => !variant.Settled);
                    yield return "variant " + late.Name + " did not settle in " + MostTicksToSpawn + " ticks: its job is " + late.Job.State + " ("
                        + string.Join("; ", late.Job.Failures) + "), its record " + (late.Record == null ? "was never seen" : "was seen " + late.Updates + " updates ago");
                    yield break;
                }

                yield return null;
                foreach (Variant variant in _variants)
                {
                    string wrong = Look(variant);
                    if (wrong != null)
                    {
                        yield return wrong;
                        yield break;
                    }
                }
            }

            foreach (Variant variant in _variants)
                MyLog.Default.WriteLineAndConsole(LogPrefix + "variant " + variant.Name + ": the game told of the parts in this order: " + Told(variant));
            if (_addedError != null)
                yield return "the entity-added handler threw: " + _addedError;

            foreach (Variant variant in _variants)
            {
                if (variant.Parts.Count != 2)
                    yield return "variant " + variant.Name + ": the game told of " + variant.Parts.Count + " parts, expected 2";
            }

            foreach (Variant variant in _variants)
            {
                string wrong = variant.ClosePart ? ClosedPart(variant) : variant.Owner == 0 ? Ended(variant) : Live(variant);
                if (wrong != null)
                    yield return "variant " + variant.Name + ": " + wrong;
            }

            // The order that ended the cluster before the hold: an armour part first.
            if (!_variants.Exists(variant => variant.Owner != 0 && !variant.ClosePart && variant.Parts.Count > 0 && !variant.PartOwned[0]))
                yield return "in neither variant with an owner did the game tell of an armour part first, so the case did not hit the order that matters";

            Sweep();
            yield return null;
        }

        // One update of a variant: notes its record, listens to its original's split, and
        // counts the updates since. Null, or what is wrong.
        private string Look(Variant variant)
        {
            if (variant.Settled)
                return null;

            if (variant.Record == null)
            {
                variant.Record = _table.Cluster(variant.Job.Cluster);
                if (variant.Record == null)
                {
                    return variant.Done
                        ? "variant " + variant.Name + ": the job is " + variant.Job.State + " (" + string.Join("; ", variant.Job.Failures) + "), and the table never had a record of it"
                        : null;
                }

                variant.Updates = 0;
                TrackedGrid original = variant.Record.Grids.Find(grid => grid.Grid == 0);
                variant.Original = original == null ? null : MyAPIGateway.Entities.GetEntityById(original.EntityId) as IMyCubeGrid;
                if (variant.Record.Grids.Count != 1 || variant.Original == null)
                    return "variant " + variant.Name + ": in the update of its arrival, the record is not of the original alone, in the world";

                variant.Split = (from, part) =>
                {
                    variant.Parts.Add(part.EntityId);
                    variant.PartOwned.Add(HasOwner(part));
                    TrackedGrid tracked;
                    if (part.EntityId == variant.Closed && _table.Find(part.EntityId, out tracked) != null)
                        variant.ClosedTrackedAtSplit = true;
                };
                variant.Original.OnGridSplit += variant.Split;
                return null;
            }

            variant.Updates++;
            if (_table.Cluster(variant.Record.Id) == null)
                variant.Gone = true;
            return null;
        }

        // A variant with an owner: the cluster lives on the part that holds the box.
        private string Live(Variant variant)
        {
            ClusterRecord record = variant.Record;
            if (variant.Gone)
                return "the cluster ended within " + variant.Updates + " updates of the arrival, the parts told of in this order: " + Told(variant);
            if (record.Grids.Count != 3)
                return "the record has " + Grids(record) + ", expected the original and two parts";

            TrackedGrid original = record.Grids.Find(grid => grid.Grid == 0);
            List<TrackedGrid> parts = record.Grids.FindAll(grid => grid.Grid == -1);
            List<TrackedGrid> ownable = parts.FindAll(grid => grid.Ownable);
            if (original == null || original.Ownable || parts.Count != 2 || ownable.Count != 1)
                return "the record has " + Grids(record) + ", expected the original and an armour part not ownable, and the part with the box ownable";

            var boxGrid = MyAPIGateway.Entities.GetEntityById(ownable[0].EntityId) as IMyCubeGrid;
            var blocks = new List<IMySlimBlock>();
            if (boxGrid != null)
                boxGrid.GetBlocks(blocks, block => block.FatBlock != null);
            if (blocks.Count != 1)
                return "the ownable part is not the one with the box";
            if (record.OnlyUnownable || !_table.Counts(record))
                return "the cluster is " + (record.OnlyUnownable ? "of unownable grids only" : "not counted");
            return null;
        }

        // A grid the game adds where a variant whose first part is to be closed has its
        // original, once its record was seen: a part of its split, which the game makes with
        // the original's world matrix (read, MyCubeGrid.CreateGridForSplit). Closed here,
        // before the split handlers. Called inside the game's split: nothing may leave it.
        private void Added(IMyEntity entity)
        {
            try
            {
                var grid = entity as IMyCubeGrid;
                if (grid == null || _before.Contains(grid.EntityId))
                    return;

                foreach (Variant variant in _variants)
                {
                    if (!variant.ClosePart || variant.Original == null || variant.Closed != 0 || grid == variant.Original)
                        continue;

                    double apart = Vector3D.Distance(grid.WorldMatrix.Translation, variant.Original.WorldMatrix.Translation);
                    variant.NearestAdded = Math.Min(variant.NearestAdded, apart);
                    if (apart > 1)
                        continue;

                    var blocks = new List<IMySlimBlock>();
                    grid.GetBlocks(blocks, block => block.FatBlock != null);
                    variant.Closed = grid.EntityId;
                    variant.ClosedHadBox = blocks.Count > 0;
                    grid.Close();
                    return;
                }
            }
            catch (Exception e)
            {
                if (_addedError == null)
                    _addedError = e.ToString();
            }
        }

        // The variant whose first part was closed as it was added: the table never had it.
        // With the box in it, nothing that counts is left and the cluster has ended; with
        // armour only, the cluster lives on the part with the box.
        private string ClosedPart(Variant variant)
        {
            if (variant.Closed == 0)
                return "no grid was added at its original's place after its record was seen, so none was closed (the nearest added "
                    + (variant.NearestAdded == double.MaxValue ? "none" : variant.NearestAdded.ToString("0.###", CultureInfo.InvariantCulture) + " m away") + ")";

            TrackedGrid found;
            bool trackedNow = _table.Find(variant.Closed, out found) != null;
            if (variant.ClosedTrackedAtSplit || trackedNow)
                return "the part closed as the game added it was " + (variant.ClosedTrackedAtSplit ? "" : "not ") + "tracked when the split was told of, and is "
                    + (trackedNow ? "" : "not ") + "tracked now";

            if (variant.ClosedHadBox)
            {
                if (!variant.Gone)
                    return "the part with the box was closed, yet the cluster is live " + variant.Updates + " updates after the arrival with " + Grids(variant.Record);
                if (!TableSavedFirstTest.EndedAt(_table, variant.Centre))
                    return "the cluster has gone from the live ones without an ended entry at its centre";
                return null;
            }

            ClusterRecord record = variant.Record;
            if (variant.Gone)
                return "an armour part was closed, and the cluster ended within " + variant.Updates + " updates of the arrival";
            List<TrackedGrid> ownable = record.Grids.FindAll(grid => grid.Ownable);
            if (record.Grids.Count != 2 || record.Grids.Find(grid => grid.Grid == 0) == null || ownable.Count != 1 || ownable[0].Grid != -1 || !_table.Counts(record))
                return "an armour part was closed, and the record has " + Grids(record) + ", expected the original and the part with the box, ownable, counted";
            foreach (TrackedGrid grid in record.Grids)
            {
                var entity = MyAPIGateway.Entities.GetEntityById(grid.EntityId);
                if (entity == null || entity.MarkedForClose)
                    return "the record keeps the grid " + grid.EntityId + ", which is not in the world";
            }

            return null;
        }

        // The variant with owner 0: no grid can have an owner, and the cluster has ended.
        private string Ended(Variant variant)
        {
            if (!variant.Gone)
                return "the cluster is still live " + variant.Updates + " updates after the arrival, its record has " + Grids(variant.Record);
            if (!TableSavedFirstTest.EndedAt(_table, variant.Centre))
                return "the cluster has gone from the live ones without an ended entry at its centre";
            return null;
        }

        private static string Told(Variant variant)
        {
            var parts = new List<string>();
            for (int i = 0; i < variant.Parts.Count; i++)
                parts.Add(variant.Parts[i] + (variant.PartOwned[i] ? " with an owner" : " armour only"));
            string closed = !variant.ClosePart ? "" : variant.Closed == 0 ? "; none closed as it was added"
                : "; closed as it was added: " + variant.Closed + (variant.ClosedHadBox ? " with the box" : " armour only");
            return (parts.Count == 0 ? "none" : string.Join(", ", parts)) + closed;
        }

        private static string Grids(ClusterRecord record)
        {
            var grids = new List<string>();
            foreach (TrackedGrid grid in record.Grids)
                grids.Add("grid " + grid.Grid + (grid.Ownable ? " ownable" : ""));
            return string.Join(", ", grids);
        }

        // The tracker's own rule for a part: the spawn gave each block that can have an owner one.
        private static bool HasOwner(IMyCubeGrid grid)
        {
            List<long> owners = grid.SmallOwners;
            return owners != null && owners.Count > 0;
        }

        // The structure built by hand: no content file names the prefab.
        private static StructureDef Measured(string prefabName, out string wrong)
        {
            var structure = new StructureDef { Id = "SplitThreeTest", Mod = "ScrapyardTests", Prefab = prefabName, MaxSlope = 90, MaxHeightVariation = 100 };
            var game = new GameData(ScrapyardSession.Prefabs);
            try
            {
                PrefabData prefab = game.ReadPrefab(prefabName);
                if (prefab == null)
                {
                    wrong = "the game has no prefab '" + prefabName + "'";
                    return null;
                }

                var problems = new List<PieceProblem>();
                structure.Piece = PieceMeasurer.Measure(prefab, structure, BlockRemoval.For(prefab, new[] { new RemoveBlocksRule { Name = "DeleteThisBlock" } }), null, problems);
                if (structure.Piece == null)
                {
                    wrong = "the prefab '" + prefabName + "' could not be measured: " + string.Join("; ", problems.ConvertAll(problem => problem.Text));
                    return null;
                }
            }
            finally
            {
                game.FreePrefab(prefabName);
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

        // Ends what may still run, so that nothing arrives after the sweep. Returns how many
        // grids were left. Each step is tried whatever one before it threw; the first
        // exception leaves afterwards.
        private int CleanUp()
        {
            int left = 0;
            var steps = new List<Action>();
            foreach (Variant variant in _variants)
            {
                Variant each = variant;
                steps.Add(() =>
                {
                    if (each.Job != null)
                        each.Job.Cancel();
                });
                steps.Add(() =>
                {
                    Action<IMyCubeGrid, IMyCubeGrid> split = each.Split;
                    each.Split = null;
                    if (split != null)
                        each.Original.OnGridSplit -= split;
                });
            }

            steps.Add(() =>
            {
                Action<IMyEntity> added = _added;
                _added = null;
                if (added != null)
                    MyAPIGateway.Entities.OnEntityAdd -= added;
            });
            steps.Add(() =>
            {
                if (_tracker != null)
                    _tracker.Unload();
            });
            steps.Add(() =>
            {
                if (_runner != null)
                    _runner.Unload();
            });
            steps.Add(() => left = Sweep());
            Calls.Each(steps.Count, i => steps[i]());
            return left;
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
