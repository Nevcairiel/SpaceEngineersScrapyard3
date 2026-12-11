using System;
using System.Collections.Generic;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Spawning;
using Scrapyard.Game.Tracking;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Spawns the example Farm through a runner, a tracker and a table of the case's own
    /// and looks at the record the table keeps of it: what it names, which grids it has,
    /// and how it ends when they are closed. Then the events at the wrong time: jobs
    /// cancelled before and as their anchor arrives, an ownership change on a grid that
    /// closes in the same tick, and grids closed after the tracker was unloaded. Every grid
    /// it made is removed again.
    /// </summary>
    public sealed class TrackingTest : IGameTest
    {
        private const string Truck = "(NPC-SY) KCLang Truck #03";
        private const string FarmTheme = "ScrapyardExample/Farm";
        private const int FarmSeed = 110;

        private const int MostTicksForFarm = 3000;
        private const int MostTicksPerSpawn = 900;

        // An identity that nothing has: a new owner that is no player.
        private const long Nobody = 123456789;

        // The first site of the recorded plans, as example-clusters-stand plans the Farm.
        private static readonly Vector3D Direction = new Vector3D(-0.752, 0.245, -0.036);

        private readonly HashSet<long> _before = new HashSet<long>();
        private IEnumerator<string> _run;
        private MyPlanet _planet;
        private PlanetTerrain _terrain;
        private MapFrame _frame;
        private long _founder;
        private int _tick;
        private int _spots;

        private ClusterTable _table;
        private ClusterTracker _tracker;
        private SpawnRunner _runner;
        private readonly List<SpawnJob> _jobs = new List<SpawnJob>();

        // Called in each update after the runner's, for what is to be seen between its steps.
        private Action _afterRunner;

        public string Name
        {
            get { return "clusters-tracked"; }
        }

        public int TimeoutTicks
        {
            get { return MostTicksForFarm + 3 * MostTicksPerSpawn + 1000; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            _tick = context.Tick;
            try
            {
                // The tracker before the runner, as the session has it; the case's step in between.
                if (_tracker != null)
                    _tracker.Update();
                if (_run == null)
                    _run = Run().GetEnumerator();
                bool more = _run.MoveNext();
                if (_runner != null)
                    _runner.Update();
                if (_afterRunner != null)
                    _afterRunner();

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

        // Each step gives null to be called again in the next tick, or what is wrong.
        private IEnumerable<string> Run()
        {
            string wrong = Setup();
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            var parts = new Func<IEnumerable<string>>[] { FarmPart, CancelledWhileSpawningPart, CancelledOnArrivalPart, UnloadedPart };
            foreach (Func<IEnumerable<string>> part in parts)
            {
                foreach (string step in part())
                    yield return step;

                Sweep();
                yield return null;
                yield return null;
            }
        }

        private string Setup()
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
                return "no planet in the test world";
            if (ScrapyardSession.Prefabs == null || ScrapyardSession.Content == null)
                return "the session has no content";

            long? founder = new GameFactions().FounderOf("SCRAP");
            if (founder == null || founder == 0)
                return "the world has no faction SCRAP with a founder";
            _founder = founder.Value;

            _terrain = new PlanetTerrain(_planet);
            _frame = new MapFrame(_terrain, Site());

            // Of the case's own, so that what it counts is its own.
            _table = new ClusterTable();
            _tracker = new ClusterTracker(_table, id => MyAPIGateway.Players.TryGetSteamId(id) != 0);
            _runner = new SpawnRunner(new PieceFactory(ScrapyardSession.Prefabs, new PlaceholderPool(), _tracker), _tracker);
            return null;
        }

        private Vector3D Site()
        {
            return _planet.WorldMatrix.Translation + Vector3D.Normalize(Direction) * _planet.AverageRadius;
        }

        // --- the parts ----------------------------------------------------------------------

        // The Farm's record from its anchor to its end.
        private IEnumerable<string> FarmPart()
        {
            ThemeDef theme;
            if (!ScrapyardSession.Content.Themes.TryGetValue(FarmTheme, out theme))
            {
                yield return "the example content has no theme " + FarmTheme;
                yield break;
            }

            Vector3D site = Site();
            var planning = new PlanJob(ClusterRoll.Roll(ScrapyardSession.Content, theme, _terrain.Info, FarmSeed), _terrain, site);
            while (planning.Step(int.MaxValue) == PlanState.Running)
            {
            }

            if (planning.State != PlanState.Planned)
            {
                yield return "the Farm was not planned: " + planning.Rejection;
                yield break;
            }

            ClusterPlan plan = planning.Plan;
            bool done = false;
            SpawnJob job = _runner.Spawn(plan, _founder, ended => done = true);
            _jobs.Add(job);

            // In the update in which a step of the job sees the anchor in the world.
            string atAnchor = null;
            bool anchorSeen = false;
            _afterRunner = () =>
            {
                if (anchorSeen || job.Outcomes[0] != PieceOutcome.Added)
                    return;
                anchorSeen = true;
                ClusterRecord opened = _table.Cluster(job.Cluster);
                if (opened == null)
                    atAnchor = "in the update in which the anchor's outcome turned Added, the table had no record of cluster " + job.Cluster;
                else if (!opened.Placing)
                    atAnchor = "in the update in which the anchor's outcome turned Added, the record was not being placed";
            };

            int start = _tick;
            while (!done)
            {
                if (_tick - start > MostTicksForFarm)
                {
                    yield return "the Farm's job has not ended after " + MostTicksForFarm + " ticks";
                    yield break;
                }

                yield return null;
            }

            _afterRunner = null;
            if (atAnchor != null || !anchorSeen)
            {
                yield return atAnchor ?? "the Farm's job ended without its anchor's outcome turning Added";
                yield break;
            }

            if (job.State != SpawnState.Done)
            {
                yield return "the Farm's job is " + job.State + ": " + string.Join("; ", job.Failures);
                yield break;
            }

            if (_table.Live.Count != 1)
            {
                yield return "the table has " + _table.Live.Count + " live records after the Farm, expected 1";
                yield break;
            }

            ClusterRecord record = _table.Live[0];
            yield return Named(record, job, plan, site) ?? HasItsGrids(record, job, plan);

            // Review Focus 4: an ownership change on a grid that closes in the same tick. The
            // game raises the event in its after-simulation update, which a grid marked for
            // close never gets; reading the owners raises it at once, so the tracker notes the
            // grid before it is closed, and its next update meets a grid it no longer watches.
            TrackedGrid changed = null;
            MyCubeBlock block = null;
            foreach (TrackedGrid grid in record.Grids)
            {
                block = grid.Ownable && OtherOwnable(record, grid) ? OwnedBlock(grid.EntityId) : null;
                if (block != null)
                {
                    changed = grid;
                    break;
                }
            }

            if (changed == null)
            {
                yield return "the Farm has no two grids with a block that has an owner";
                yield break;
            }

            int grids = record.Grids.Count;
            IMyCubeGrid owners = block.CubeGrid;
            int raised = 0;
            Action<IMyCubeGrid> heard = grid => raised++;
            owners.OnBlockOwnershipChanged += heard;
            block.ChangeOwner(Nobody, MyOwnershipShareModeEnum.Faction);
            bool hasNobody = owners.SmallOwners.Contains(Nobody);
            owners.OnBlockOwnershipChanged -= heard;
            owners.Close();
            if (raised == 0 || !hasNobody)
            {
                yield return "reading the owners after the change " + (hasNobody ? "" : "did not give the new owner and ") + "raised the ownership event " + raised + " times, so the tracker was not told before the close";
                yield break;
            }

            yield return null;
            yield return null;

            TrackedGrid found;
            if (_table.Find(changed.EntityId, out found) != null)
                yield return "a grid whose owner changed and that was closed in the same tick is still tracked";
            if (_table.Cluster(record.Id) != record || record.Grids.Count != grids - 1)
                yield return "after one grid of the Farm was closed, its record is " + (_table.Cluster(record.Id) == null ? "gone" : "left with " + record.Grids.Count + " of " + grids + " grids");

            // Every grid but one ownable closed: the cluster still counts.
            TrackedGrid kept = record.Grids.Find(grid => grid.Ownable);
            foreach (TrackedGrid grid in record.Grids.ToArray())
            {
                if (grid != kept)
                    MyAPIGateway.Entities.GetEntityById(grid.EntityId).Close();
            }

            if (_table.Cluster(record.Id) != record || !_table.Counts(record) || record.Grids.Count != 1)
                yield return "with only one ownable grid of the Farm left, its record is " + (_table.Cluster(record.Id) == null ? "gone" : record.Grids.Count + " grids and " + (_table.Counts(record) ? "counts" : "does not count"));

            MyAPIGateway.Entities.GetEntityById(kept.EntityId).Close();
            yield return null;

            if (_table.Cluster(record.Id) != null || _table.Live.Count != 0)
                yield return "the Farm's record is still live after its last grid was closed";
            if (_table.Ended.Count != 1 || _table.Ended[0].Centre != record.Centre || _table.Ended[0].Radius != record.Radius)
                yield return "the table has " + _table.Ended.Count + " ended entries after the Farm, expected one at its centre";
            if (_table.CountNear(record.Centre, 1) != 1)
                yield return "CountNear at the Farm's centre is " + _table.CountNear(record.Centre, 1) + ", expected 1";
        }

        // Review Focus 4: a job cancelled while the game spawns its anchor. The grids still
        // arrive, are closed by the handle, and leave nothing in the table.
        private IEnumerable<string> CancelledWhileSpawningPart()
        {
            int ended = _table.Ended.Count;
            bool done = false;
            SpawnJob job = SpawnTruck(() => done = true);

            // After the runner's update in which the game was given the piece.
            bool cancelled = false;
            _afterRunner = () =>
            {
                if (!cancelled && job.Outcomes[0] == PieceOutcome.Started && PlaceholdersTaken() > 0)
                {
                    job.Cancel();
                    cancelled = true;
                }
            };

            int start = _tick;
            while (!done || PlaceholdersTaken() > 0)
            {
                if (_tick - start > MostTicksPerSpawn)
                {
                    yield return "a job cancelled while the game spawned its anchor did not end, or its placeholder was not given back, in " + MostTicksPerSpawn + " ticks";
                    yield break;
                }

                yield return null;
            }

            _afterRunner = null;
            if (!cancelled)
            {
                yield return "the job ended before the game was seen spawning its anchor: " + job.State;
                yield break;
            }

            for (int i = 0; i < 30; i++)
                yield return null;

            yield return NothingOf(job, ended, "a job cancelled while the game spawned its anchor");
        }

        // Review Focus 4: a job cancelled in the update in which its anchor arrived, before
        // a step of it has seen the anchor: the record was opened, and is thrown away.
        private IEnumerable<string> CancelledOnArrivalPart()
        {
            int ended = _table.Ended.Count;
            bool done = false;
            bool cancelled = false;
            SpawnJob job = SpawnTruck(() => done = true);

            int start = _tick;
            while (!done)
            {
                if (_tick - start > MostTicksPerSpawn)
                {
                    yield return "a job cancelled as its anchor arrived did not end in " + MostTicksPerSpawn + " ticks";
                    yield break;
                }

                // Here the tracker has had its update and the runner not yet.
                if (!cancelled && _table.Cluster(job.Cluster) != null)
                {
                    if (job.Outcomes[0] != PieceOutcome.Started)
                    {
                        yield return "when the anchor's record was opened, its outcome was already " + job.Outcomes[0];
                        yield break;
                    }

                    job.Cancel();
                    cancelled = true;
                }

                yield return null;
            }

            if (!cancelled)
            {
                yield return "the anchor's record was never seen open: " + job.State + ", " + string.Join("; ", job.Failures);
                yield break;
            }

            for (int i = 0; i < 30; i++)
                yield return null;

            yield return NothingOf(job, ended, "a job cancelled in the update its anchor arrived");
        }

        // Review Focus 4: the session ends with a live record. The tracker is unloaded first,
        // and the grids closed afterwards change nothing in the table.
        private IEnumerable<string> UnloadedPart()
        {
            bool done = false;
            SpawnJob job = SpawnTruck(() => done = true);
            int start = _tick;
            while (!done)
            {
                if (_tick - start > MostTicksPerSpawn)
                {
                    yield return "the truck's job has not ended after " + MostTicksPerSpawn + " ticks";
                    yield break;
                }

                yield return null;
            }

            ClusterRecord record = _table.Cluster(job.Cluster);
            if (job.State != SpawnState.Done || record == null || record.Grids.Count != 1)
            {
                yield return "the truck's job is " + job.State + " and its record " + (record == null ? "is not there" : "has " + record.Grids.Count + " grids");
                yield break;
            }

            long entityId = record.Grids[0].EntityId;
            long now = _table.Now;
            int live = _table.Live.Count, ended = _table.Ended.Count;
            _tracker.Unload();
            MyAPIGateway.Entities.GetEntityById(entityId).Close();
            for (int i = 0; i < 10; i++)
                yield return null;

            TrackedGrid found;
            if (_table.Cluster(job.Cluster) != record || record.Grids.Count != 1 || _table.Find(entityId, out found) != record)
                yield return "a grid closed after the tracker was unloaded was taken out of its record";
            if (_table.Live.Count != live || _table.Ended.Count != ended || _table.Now != now)
                yield return "after the tracker was unloaded, the table went from " + live + " live, " + ended + " ended at tick " + now
                    + " to " + _table.Live.Count + ", " + _table.Ended.Count + " at " + _table.Now;
        }

        // --- helpers ------------------------------------------------------------------------

        private static string Named(ClusterRecord record, SpawnJob job, ClusterPlan plan, Vector3D site)
        {
            if (record.Id != job.Cluster)
                return "the live record has the id " + record.Id + ", the job " + job.Cluster;
            if (record.Theme != FarmTheme || record.Seed != FarmSeed || record.Site != site)
                return "the record names " + record.Theme + " with seed " + record.Seed + " at " + record.Site + ", expected " + FarmTheme + " with seed " + FarmSeed + " at " + site;
            if (record.Structure != plan.Pieces[0].Structure.Key || record.Centre != plan.Centre || record.Radius != plan.Radius)
                return "the record's anchor, centre or radius is not the plan's";
            if (record.Placing)
                return "the record is still being placed after its job ended";
            return null;
        }

        // One grid for each grid of each added piece, as the plan and the pieces' measures have them.
        private string HasItsGrids(ClusterRecord record, SpawnJob job, ClusterPlan plan)
        {
            var expected = new HashSet<string>();
            for (int p = 0; p < plan.Pieces.Count; p++)
            {
                if (job.Outcomes[p] != PieceOutcome.Added)
                    continue;
                List<GridMeasure> measures = plan.Pieces[p].Structure.Piece.Grids;
                for (int g = 0; g < measures.Count; g++)
                {
                    if (measures[g].Blocks > 0)
                        expected.Add(p + "/" + g);
                }
            }

            var seen = new HashSet<string>();
            foreach (TrackedGrid grid in record.Grids)
            {
                string name = "the record's grid " + grid.EntityId + " (piece " + grid.Piece + ", grid " + grid.Grid + ")";
                if (!expected.Contains(grid.Piece + "/" + grid.Grid) || !seen.Add(grid.Piece + "/" + grid.Grid))
                    return name + " is not one of the grids the plan's added pieces have, or comes twice";

                PlannedPiece piece = plan.Pieces[grid.Piece];
                GridMeasure measure = piece.Structure.Piece.Grids[grid.Grid];
                if (grid.Structure != piece.Structure.Key || grid.Ownable != measure.Ownable)
                    return name + " has the structure " + grid.Structure + " and ownable " + grid.Ownable + ", its piece " + piece.Structure.Key + " and " + measure.Ownable;

                var entity = MyAPIGateway.Entities.GetEntityById(grid.EntityId) as IMyCubeGrid;
                if (entity == null || entity.MarkedForClose)
                    return name + " is not in the world";

                TrackedGrid found;
                if (_table.Find(grid.EntityId, out found) != record || found != grid)
                    return "Find of " + name + " does not give its record";

                // It is nearer its own place than any other grid's of its piece.
                double own = Vector3D.Distance(entity.WorldMatrix.Translation, (measure.ToPiece * piece.World).Translation);
                List<GridMeasure> measures = piece.Structure.Piece.Grids;
                for (int g = 0; g < measures.Count; g++)
                {
                    if (g != grid.Grid && measures[g].Blocks > 0 && Vector3D.Distance(entity.WorldMatrix.Translation, (measures[g].ToPiece * piece.World).Translation) < own)
                        return name + " stands nearer to grid " + g + " of its piece than to its own place";
                }
            }

            return seen.Count == expected.Count ? null : "the record has " + record.Grids.Count + " grids, the plan's added pieces " + expected.Count;
        }

        private static bool OtherOwnable(ClusterRecord record, TrackedGrid but)
        {
            return record.Grids.Exists(grid => grid != but && grid.Ownable);
        }

        // A block of the grid that the spawn gave an owner.
        private MyCubeBlock OwnedBlock(long entityId)
        {
            var grid = MyAPIGateway.Entities.GetEntityById(entityId) as IMyCubeGrid;
            if (grid == null)
                return null;

            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks);
            foreach (IMySlimBlock block in blocks)
            {
                if (block.FatBlock != null && block.FatBlock.OwnerId == _founder)
                    return (MyCubeBlock)block.FatBlock;
            }

            return null;
        }

        // The table has no record of the job's cluster and no more ended entries, and none of its grids is in the world.
        private string NothingOf(SpawnJob job, int ended, string what)
        {
            if (job.State != SpawnState.Failed)
                return what + " is " + job.State;
            if (_table.Cluster(job.Cluster) != null)
                return what + " left a record in the table";
            if (_table.Ended.Count != ended)
                return what + " left an ended entry: " + _table.Ended.Count + ", " + ended + " before";
            if (_table.Live.Count != 0)
                return what + ": the table has " + _table.Live.Count + " live records";
            int left = Mine().Count;
            return left == 0 ? null : what + " left " + left + " grids in the world";
        }

        // The truck alone as a cluster of its own, at the next spot it can stand on.
        private SpawnJob SpawnTruck(Action done)
        {
            StructureDef truck = Structure(Truck);
            Vector2D spot = Vector2D.Zero;
            Standing standing = default(Standing);
            for (int tries = 0; ; tries++)
            {
                if (tries > 200)
                    throw new InvalidOperationException("no spot near the site takes the truck");
                spot = new Vector2D(200 * (_spots % 10) - 900, 200 * (_spots / 10) - 900);
                _spots++;
                standing = PieceStand.At(_terrain, _frame, truck, spot, 0, false);
                if (standing.Failure == null)
                    break;
            }

            var plan = new ClusterPlan { Site = _frame.Origin, Centre = standing.World.Translation, Up = _frame.Up, Radius = 10 };
            plan.Pieces.Add(new PlannedPiece { Structure = truck, Kind = PieceKind.Anchor, World = standing.World, Spot = spot, Footprint = standing.Footprint, Bottom = standing.Bottom });
            SpawnJob job = _runner.Spawn(plan, _founder, ended => done());
            _jobs.Add(job);
            return job;
        }

        private static StructureDef Structure(string prefab)
        {
            foreach (StructureDef structure in ScrapyardSession.Content.Structures.Values)
            {
                if (structure.Prefab == prefab)
                    return structure;
            }

            throw new InvalidOperationException("no structure uses the prefab '" + prefab + "'");
        }

        private static int PlaceholdersTaken()
        {
            int taken = 0;
            for (int i = 0; i < PlaceholderPool.Count; i++)
            {
                if (MyDefinitionManager.Static.GetPrefabDefinition(PlaceholderPool.NameOf(i)).Initialized)
                    taken++;
            }

            return taken;
        }

        // The grids that were not in the world when the case began.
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
            _afterRunner = null;
            foreach (SpawnJob job in _jobs)
                job.Cancel();
            if (_tracker != null)
                _tracker.Unload();
            if (_runner != null)
                _runner.Unload();
            return Sweep();
        }

        private int Sweep()
        {
            List<IMyCubeGrid> mine = Mine();
            foreach (IMyCubeGrid grid in mine)
                grid.Close();
            return mine.Count;
        }
    }
}
