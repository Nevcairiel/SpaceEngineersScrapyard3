using System;
using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Spawning;
using Scrapyard.Game.Tracking;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// A player takes a block of a spawned truck: the truck no longer counts, and a cluster
    /// with nothing else that counts has ended. The test world's one player identity takes
    /// the block, as a player who is not connected; the case's tracker asks whether an
    /// identity is a player as the session's does. A claim that moves from one truck of a
    /// cluster to the other in one step leaves it live. Last the same through the session's own
    /// runner and tracker, so that the session's question is the one asked. Every grid it
    /// made is removed again.
    /// </summary>
    public sealed class ClaimTest : IGameTest
    {
        private const string LogPrefix = "ScrapyardTests: cluster-claimed: ";
        private const string Truck = "(NPC-SY) KCLang Truck #03";
        private const int MostTicksPerSpawn = 900;

        // A site of its own, away from the other cases' places.
        private static readonly Vector3D Direction = new Vector3D(0.251, -0.073, 0.857);

        private readonly HashSet<long> _before = new HashSet<long>();
        private IEnumerator<string> _run;
        private MyPlanet _planet;
        private PlanetTerrain _terrain;
        private MapFrame _frame;
        private StructureDef _truck;
        private long _founder;
        private long _player;
        private int _tick;
        private int _spots;

        private ClusterTable _table;
        private ClusterTracker _tracker;
        private SpawnRunner _runner;
        private readonly List<SpawnJob> _jobs = new List<SpawnJob>();
        private readonly List<Action> _unsubscribe = new List<Action>();

        public string Name
        {
            get { return "cluster-claimed"; }
        }

        public int TimeoutTicks
        {
            get { return 4 * MostTicksPerSpawn + 500; }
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

        // Each step gives null to be called again in the next tick, or what is wrong.
        private IEnumerable<string> Run()
        {
            string wrong = Setup();
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            foreach (string step in AlonePart())
                yield return step;
            Sweep();
            yield return null;

            foreach (string step in TwoTrucksPart())
                yield return step;
            Sweep();
            yield return null;

            foreach (string step in SwapPart())
                yield return step;
            Sweep();
            yield return null;

            foreach (string step in SessionPart())
                yield return step;
            Sweep();
            yield return null;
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

            var identities = new List<IMyIdentity>();
            MyAPIGateway.Players.GetAllIdentites(identities);
            IMyIdentity player = identities.Find(identity => MyAPIGateway.Players.TryGetSteamId(identity.IdentityId) != 0);
            if (player == null)
                return "the test world has no identity with a Steam id";
            _player = player.IdentityId;

            foreach (StructureDef structure in ScrapyardSession.Content.Structures.Values)
            {
                if (structure.Prefab == Truck)
                    _truck = structure;
            }

            if (_truck == null)
                return "no structure uses the prefab '" + Truck + "'";

            _terrain = new PlanetTerrain(_planet);
            _frame = new MapFrame(_terrain, _planet.WorldMatrix.Translation + Vector3D.Normalize(Direction) * _planet.AverageRadius);
            _table = new ClusterTable();
            _tracker = new ClusterTracker(_table, id => MyAPIGateway.Players.TryGetSteamId(id) != 0);
            _runner = new SpawnRunner(new PieceFactory(ScrapyardSession.Prefabs, new PlaceholderPool(), _tracker), _tracker);
            return null;
        }

        // --- the parts ----------------------------------------------------------------------

        // The truck alone: claimed, it has ended.
        private IEnumerable<string> AlonePart()
        {
            var plan = new ClusterPlan { Site = _frame.Origin, Centre = _frame.Origin, Up = _frame.Up, Radius = 10 };
            plan.Pieces.Add(Piece(-1));
            ClusterRecord record = null;
            foreach (string step in Spawned(plan, "the truck alone", spawned => record = spawned))
                yield return step;
            if (record == null)
                yield break;

            TrackedGrid truck = record.Grids[0];
            if (!_table.Counts(record))
            {
                yield return "the truck alone does not count before it was claimed";
                yield break;
            }

            MyCubeBlock block = OwnedBlock(truck.EntityId, _founder);
            if (block == null)
            {
                yield return "the truck has no block that the founder of SCRAP owns";
                yield break;
            }

            int ended = _table.Ended.Count;
            block.ChangeOwner(_player, MyOwnershipShareModeEnum.None);
            yield return null;

            if (!truck.Claimed)
                yield return "after the next update, the truck a player took a block of is not claimed";
            if (_table.Cluster(record.Id) != null || _table.Ended.Count != ended + 1)
                yield return "after the next update, the cluster of the claimed truck has not ended";
        }

        // Two trucks in one cluster: one claimed, the other still counts; both claimed, it
        // has ended for good.
        private IEnumerable<string> TwoTrucksPart()
        {
            var plan = new ClusterPlan { Site = _frame.Origin, Centre = _frame.Origin, Up = _frame.Up, Radius = 10 };
            plan.Pieces.Add(Piece(-1));
            plan.Pieces.Add(Piece(0));
            ClusterRecord record = null;
            foreach (string step in Spawned(plan, "two trucks", spawned => record = spawned))
                yield return step;
            if (record == null)
                yield break;

            if (record.Grids.Count != 2)
            {
                yield return "the record of two trucks has " + record.Grids.Count + " grids";
                yield break;
            }

            TrackedGrid first = record.Grids.Find(grid => grid.Piece == 0);
            TrackedGrid second = record.Grids.Find(grid => grid.Piece == 1);
            MyCubeBlock firstBlock = first == null ? null : OwnedBlock(first.EntityId, _founder);
            MyCubeBlock secondBlock = second == null ? null : OwnedBlock(second.EntityId, _founder);
            if (firstBlock == null || secondBlock == null)
            {
                yield return "the two trucks are not pieces 0 and 1 with a block that the founder of SCRAP owns";
                yield break;
            }

            int ended = _table.Ended.Count;
            firstBlock.ChangeOwner(_player, MyOwnershipShareModeEnum.None);
            yield return null;
            if (!first.Claimed || second.Claimed)
                yield return "with one block of the first truck taken, the first is " + (first.Claimed ? "" : "not ") + "claimed and the second " + (second.Claimed ? "" : "not ");
            if (_table.Cluster(record.Id) != record || !_table.Counts(record))
                yield return "with one of two trucks claimed, the cluster " + (_table.Cluster(record.Id) == null ? "has ended" : "does not count");

            firstBlock.ChangeOwner(_founder, MyOwnershipShareModeEnum.Faction);
            yield return null;
            if (first.Claimed)
                yield return "with the block given back to the founder, the first truck is still claimed";

            firstBlock.ChangeOwner(_player, MyOwnershipShareModeEnum.None);
            secondBlock.ChangeOwner(_player, MyOwnershipShareModeEnum.None);
            yield return null;
            if (_table.Cluster(record.Id) != null || _table.Ended.Count != ended + 1)
                yield return "with both trucks claimed, the cluster has not ended";

            secondBlock.ChangeOwner(_founder, MyOwnershipShareModeEnum.Faction);
            yield return null;
            yield return null;
            TrackedGrid found;
            if (_table.Cluster(record.Id) != null || _table.Live.Count != 0 || _table.Ended.Count != ended + 1 || _table.Find(second.EntityId, out found) != null)
                yield return "a block given back after the cluster had ended changed the table: " + _table.Live.Count + " live, " + _table.Ended.Count + " ended";
        }

        // Two trucks, one the player's: in one step it is given back and the other taken. The
        // tracker asks both in the next update; asked one at a time in the order taken, given
        // back, the cluster would end on the old claim. Twice, the second time the other way
        // round, so that the events come in that order in one of the two, whatever order the
        // game raises them in.
        private IEnumerable<string> SwapPart()
        {
            var plan = new ClusterPlan { Site = _frame.Origin, Centre = _frame.Origin, Up = _frame.Up, Radius = 10 };
            plan.Pieces.Add(Piece(-1));
            plan.Pieces.Add(Piece(0));
            ClusterRecord record = null;
            foreach (string step in Spawned(plan, "two trucks to swap", spawned => record = spawned))
                yield return step;
            if (record == null)
                yield break;

            TrackedGrid first = record.Grids.Find(grid => grid.Piece == 0);
            TrackedGrid second = record.Grids.Find(grid => grid.Piece == 1);
            MyCubeBlock firstBlock = first == null ? null : OwnedBlock(first.EntityId, _founder);
            MyCubeBlock secondBlock = second == null ? null : OwnedBlock(second.EntityId, _founder);
            if (record.Grids.Count != 2 || firstBlock == null || secondBlock == null)
            {
                yield return "the two trucks to swap are not pieces 0 and 1 with a block that the founder of SCRAP owns";
                yield break;
            }

            // The order the game raises the events in, which is the order the tracker notes
            // the grids in: its handlers were added first. Raised on a worker at times.
            var told = new List<long>();
            Action<IMyCubeGrid> note = grid =>
            {
                lock (told)
                    told.Add(grid.EntityId);
            };
            foreach (MyCubeBlock block in new[] { firstBlock, secondBlock })
            {
                IMyCubeGrid grid = block.CubeGrid;
                grid.OnBlockOwnershipChanged += note;
                _unsubscribe.Add(() => grid.OnBlockOwnershipChanged -= note);
            }

            secondBlock.ChangeOwner(_player, MyOwnershipShareModeEnum.None);
            yield return null;
            if (first.Claimed || !second.Claimed || _table.Cluster(record.Id) != record || !_table.Counts(record))
            {
                yield return "with the second truck taken, the first is " + (first.Claimed ? "" : "not ") + "claimed, the second " + (second.Claimed ? "" : "not ")
                    + "and the cluster " + (_table.Cluster(record.Id) == null ? "has ended" : _table.Counts(record) ? "counts" : "does not count");
                yield break;
            }

            bool takenFirst = false;
            MyCubeBlock[] taken = { firstBlock, secondBlock };
            TrackedGrid[] takenGrid = { first, second };
            for (int round = 0; round < 2; round++)
            {
                lock (told)
                    told.Clear();

                // The first round tells of the truck given back first, the second of the truck
                // taken first. Left to itself the game tells in its after-simulation dispatch,
                // which walks a set of entities: in the set's order, not in the order of the
                // changes (read, MyCubeGridOwnershipManager schedules its recalculation
                // OnceAfterSimulation). Asked for its owners on the update thread, a grid whose
                // owners are to be recalculated recalculates them on the spot and tells of it
                // then (read, MyCubeGrid.SmallOwners, RecalculateOwnersThreadSafe,
                // RecalculateOwnersInternal): so the case asks in the order it means.
                MyCubeBlock take = taken[round];
                MyCubeBlock giveBack = taken[1 - round];
                take.ChangeOwner(_player, MyOwnershipShareModeEnum.None);
                giveBack.ChangeOwner(_founder, MyOwnershipShareModeEnum.Faction);
                MyCubeGrid toldFirst = round == 0 ? giveBack.CubeGrid : take.CubeGrid;
                MyCubeGrid toldSecond = round == 0 ? take.CubeGrid : giveBack.CubeGrid;
                // Read for what reading does; the owners themselves are not needed.
                if (toldFirst.SmallOwners == null || toldSecond.SmallOwners == null)
                    yield return "round " + (round + 1) + " of the swap: a truck has no owners to ask for";
                List<long> atOnce;
                lock (told)
                    atOnce = new List<long>(told);

                yield return null;
                List<long> order;
                lock (told)
                    order = new List<long>(told);
                MyLog.Default.WriteLineAndConsole(LogPrefix + "swap round " + (round + 1) + ": asked for the owners of the truck " + (round == 0 ? "given back" : "taken")
                    + " first, the game told of the grids " + Grids(order, take.CubeGrid.EntityId, giveBack.CubeGrid.EntityId) + ", " + atOnce.Count + " of them at once");
                if (atOnce.Count < 2 || atOnce[0] != toldFirst.EntityId || atOnce[1] != toldSecond.EntityId)
                    yield return "round " + (round + 1) + " of the swap: asked for the owners in turn, the game did not tell of the two grids at once in that order: "
                        + Grids(atOnce, take.CubeGrid.EntityId, giveBack.CubeGrid.EntityId);

                int takenAt = order.IndexOf(take.CubeGrid.EntityId);
                int givenBackAt = order.IndexOf(giveBack.CubeGrid.EntityId);
                if (takenAt >= 0 && givenBackAt >= 0 && takenAt < givenBackAt)
                    takenFirst = true;

                TrackedGrid nowTaken = takenGrid[round];
                TrackedGrid nowGivenBack = takenGrid[1 - round];
                if (_table.Cluster(record.Id) != record || !_table.Counts(record))
                    yield return "round " + (round + 1) + " of the swap: with one truck given back and the other taken in one step, the cluster " + (_table.Cluster(record.Id) == null ? "has ended" : "does not count");
                else if (!nowTaken.Claimed || nowGivenBack.Claimed)
                    yield return "round " + (round + 1) + " of the swap: the truck taken is " + (nowTaken.Claimed ? "" : "not ") + "claimed and the truck given back " + (nowGivenBack.Claimed ? "still" : "not");
            }

            if (!takenFirst)
                yield return "in neither round of the swap did the game tell of the truck taken before the truck given back, so the part did not hit the order that matters";
        }

        // "taken, given back, taken" of the grids told of, in order.
        private static string Grids(List<long> order, long taken, long givenBack)
        {
            var names = new List<string>();
            foreach (long id in order)
                names.Add(id == taken ? "taken" : id == givenBack ? "given back" : id.ToString());
            return names.Count == 0 ? "none" : string.Join(", ", names);
        }

        // The truck alone through the session's runner, claimed: the session's tracker asks
        // its own question of the new owner, and its table ends the cluster. Its ended entry
        // stays in the session's table, so the part looks by the cluster's id.
        private IEnumerable<string> SessionPart()
        {
            if (ScrapyardSession.Spawns == null || ScrapyardSession.Tracking == null)
            {
                yield return "the session has no runner or tracker";
                yield break;
            }

            ClusterTable table = ScrapyardSession.Tracking.Table;
            var plan = new ClusterPlan { Site = _frame.Origin, Centre = _frame.Origin, Up = _frame.Up, Radius = 10 };
            plan.Pieces.Add(Piece(-1));
            bool done = false;
            SpawnJob job = ScrapyardSession.Spawns.Spawn(plan, _founder, ended => done = true);
            int start = _tick;
            while (!done)
            {
                if (_tick - start > MostTicksPerSpawn)
                {
                    job.Cancel();
                    yield return "the session's job of the truck has not ended after " + MostTicksPerSpawn + " ticks";
                    yield break;
                }

                yield return null;
            }

            // The update after the job's end, in which the session's tracker has asked the grid.
            yield return null;
            ClusterRecord record = table.Cluster(job.Cluster);
            if (job.State != SpawnState.Done || record == null || record.Grids.Count != 1 || !table.Counts(record))
            {
                yield return "the session's job of the truck is " + job.State + " (" + string.Join("; ", job.Failures) + "), its record "
                    + (record == null ? "is not there" : "has " + record.Grids.Count + " grids and " + (table.Counts(record) ? "counts" : "does not count"));
                yield break;
            }

            TrackedGrid truck = record.Grids[0];
            MyCubeBlock block = OwnedBlock(truck.EntityId, _founder);
            if (block == null)
            {
                yield return "the session's truck has no block that the founder of SCRAP owns";
                yield break;
            }

            block.ChangeOwner(_player, MyOwnershipShareModeEnum.None);
            yield return null;
            yield return null;
            if (!truck.Claimed || table.Cluster(job.Cluster) != null || !TableSavedFirstTest.EndedAt(table, record.Centre))
            {
                yield return "two updates after a player took a block of the session's truck, it is " + (truck.Claimed ? "" : "not ") + "claimed and its cluster "
                    + (table.Cluster(job.Cluster) != null ? "is live" : "has no ended entry at its centre") + ": the session's tracker did not take the owner for a player";
            }
        }

        // --- helpers ------------------------------------------------------------------------

        // Spawns the plan and gives its record once its job is done, or says what is wrong.
        private IEnumerable<string> Spawned(ClusterPlan plan, string what, Action<ClusterRecord> record)
        {
            bool done = false;
            SpawnJob job = _runner.Spawn(plan, _founder, ended => done = true);
            _jobs.Add(job);
            int start = _tick;
            while (!done)
            {
                if (_tick - start > MostTicksPerSpawn)
                {
                    yield return "the job of " + what + " has not ended after " + MostTicksPerSpawn + " ticks";
                    yield break;
                }

                yield return null;
            }

            // The update after the job's end, in which the tracker has asked the grids.
            yield return null;
            ClusterRecord spawned = _table.Cluster(job.Cluster);
            if (job.State != SpawnState.Done || spawned == null)
            {
                yield return "the job of " + what + " is " + job.State + " (" + string.Join("; ", job.Failures) + "), its record " + (spawned == null ? "is not there" : "is");
                yield break;
            }

            record(spawned);
        }

        // A truck at the next spot it can stand on; it hangs on the anchor, or is the anchor.
        private PlannedPiece Piece(int parent)
        {
            for (int tries = 0; tries < 200; tries++)
            {
                var spot = new Vector2D(40 * (_spots % 5) - 80, 40 * (_spots / 5) - 80);
                _spots++;
                Standing standing = PieceStand.At(_terrain, _frame, _truck, spot, 0, false);
                if (standing.Failure == null)
                {
                    return new PlannedPiece
                    {
                        Structure = _truck,
                        Kind = parent < 0 ? PieceKind.Anchor : PieceKind.Scatter,
                        Parent = parent,
                        World = standing.World,
                        Spot = spot,
                        Footprint = standing.Footprint,
                        Bottom = standing.Bottom,
                    };
                }
            }

            throw new InvalidOperationException("no spot near the site takes the truck");
        }

        // A block of the grid that this identity owns.
        private static MyCubeBlock OwnedBlock(long entityId, long owner)
        {
            var grid = MyAPIGateway.Entities.GetEntityById(entityId) as IMyCubeGrid;
            if (grid == null)
                return null;

            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks);
            foreach (IMySlimBlock block in blocks)
            {
                if (block.FatBlock != null && block.FatBlock.OwnerId == owner)
                    return (MyCubeBlock)block.FatBlock;
            }

            return null;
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
            foreach (SpawnJob job in _jobs)
                job.Cancel();
            foreach (Action unsubscribe in _unsubscribe)
                unsubscribe();
            _unsubscribe.Clear();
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
