using System;
using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine;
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
    /// cluster to the other in one step leaves it live, and so does a claim given up in the
    /// step in which the cluster's other truck is closed, whether the game has told of the
    /// change by the tracker's next update or not. Last the same through the session's own
    /// runner and tracker, so that the session's question is the one asked. The second
    /// form, cluster-stripped, takes the owned blocks off a truck instead. Every grid it
    /// made is removed again.
    /// </summary>
    public sealed class ClaimTest : IGameTest, IAbandonableGameTest
    {
        private const string LogPrefix = "ScrapyardTests: cluster-claimed: ";
        private const string Truck = "(NPC-SY) KCLang Truck #03";
        private const int MostTicksPerSpawn = 900;

        // A truck's site, shared: example-clusters-stand spawns the Works there before this
        // case, table-saved-first and second-session-spawns spawn trucks there after it (see
        // TestSites.Truck).
        private static readonly Vector3D Direction = TestSites.Truck;

        private readonly bool _stripped;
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

        public ClaimTest(bool stripped = false)
        {
            _stripped = stripped;
        }

        public string Name
        {
            get { return _stripped ? "cluster-stripped" : "cluster-claimed"; }
        }

        public int TimeoutTicks
        {
            get { return 6 * MostTicksPerSpawn + 500; }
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
                    // Cleared, never disposed: the enumerator waits at no yield now.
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

            // Cleared, never disposed: the game's rewriter miscounts an iterator disposed
            // while it waits at a yield.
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
            string wrong = Setup();
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            if (_stripped)
            {
                foreach (string step in StrippedPart())
                    yield return step;
                Sweep();
                yield return null;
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

            foreach (string step in GivenBackAndClosedPart())
                yield return step;
            Sweep();
            yield return null;

            foreach (string step in GivenBackClosedAndAskedAtOncePart())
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
                yield return "the job of the truck alone gave no result";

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

        // The truck alone, taken apart by hand without a claim: it counts while one block has
        // an owner, and has ended once the last such block is gone, though the rest stands.
        private IEnumerable<string> StrippedPart()
        {
            var plan = new ClusterPlan { Site = _frame.Origin, Centre = _frame.Origin, Up = _frame.Up, Radius = 10 };
            plan.Pieces.Add(Piece(-1));
            ClusterRecord record = null;
            foreach (string step in Spawned(plan, "the truck to strip", spawned => record = spawned))
                yield return step;
            if (record == null)
            {
                yield return "the job of the truck to strip gave no result";
                yield break;
            }

            TrackedGrid truck = record.Grids[0];
            var grid = (IMyCubeGrid)MyAPIGateway.Entities.GetEntityById(truck.EntityId);
            var owned = new List<IMySlimBlock>();
            grid.GetBlocks(owned, block => block.FatBlock != null && block.FatBlock.OwnerId != 0);
            IMySlimBlock last = owned.Find(block => !grid.WillRemoveBlockSplitGrid(block));
            if (owned.Count < 2 || last == null)
            {
                yield return "the truck has " + owned.Count + " owned blocks" + (last == null ? ", none of which comes off without splitting it" : "");
                yield break;
            }

            int splits = 0;
            Action<IMyCubeGrid, IMyCubeGrid> split = (original, part) => splits++;
            grid.OnGridSplit += split;
            _unsubscribe.Add(() => grid.OnGridSplit -= split);

            // A block ground below its hacking line loses its owner like this.
            foreach (IMySlimBlock block in owned)
            {
                if (block != last)
                    ((MyCubeBlock)block.FatBlock).ChangeOwner(0, MyOwnershipShareModeEnum.None);
            }

            yield return null;
            yield return null;
            if (_table.Cluster(record.Id) != record || !_table.Counts(record))
            {
                yield return "with one owned block left on the truck, its cluster " + (_table.Cluster(record.Id) == null ? "has ended" : "does not count");
                yield break;
            }

            int ended = _table.Ended.Count;
            grid.RemoveBlock(last, true);
            yield return null;
            yield return null;
            if (splits != 0 || grid.MarkedForClose)
                yield return "taking the last owned block off " + (splits != 0 ? "split" : "closed") + " the truck, so the part did not hit the case it is for";
            if (_table.Cluster(record.Id) != null || _table.Ended.Count != ended + 1 || !TableSavedFirstTest.EndedAt(_table, record.Centre))
                yield return "with no owned block left on the truck, its cluster " + (_table.Cluster(record.Id) != null ? "is still live" : "has no ended entry at its centre");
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
                yield return "the job of two trucks gave no result";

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
                yield return "the job of two trucks to swap gave no result";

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

        // Two trucks, the second the player's. In one step its block is given back, which the
        // game tells of after the simulation, so the tracker asks it in its next update, and
        // the first truck is closed, which the tracker hears inside the close. The table
        // still takes the second as claimed at the close: had the close ended the cluster at
        // once, it would have ended on the old claim. After the next update it is live, on
        // the second truck.
        private IEnumerable<string> GivenBackAndClosedPart()
        {
            var plan = new ClusterPlan { Site = _frame.Origin, Centre = _frame.Origin, Up = _frame.Up, Radius = 10 };
            plan.Pieces.Add(Piece(-1));
            plan.Pieces.Add(Piece(0));
            ClusterRecord record = null;
            foreach (string step in Spawned(plan, "two trucks, one to close", spawned => record = spawned))
                yield return step;
            if (record == null)
                yield return "the job of two trucks, one to close gave no result";

            TrackedGrid first = record.Grids.Find(grid => grid.Piece == 0);
            TrackedGrid second = record.Grids.Find(grid => grid.Piece == 1);
            MyCubeBlock secondBlock = second == null ? null : OwnedBlock(second.EntityId, _founder);
            var firstGrid = first == null ? null : MyAPIGateway.Entities.GetEntityById(first.EntityId) as IMyCubeGrid;
            if (record.Grids.Count != 2 || firstGrid == null || secondBlock == null || !first.Ownable || !second.Ownable)
            {
                yield return "the two trucks, one to close, are not pieces 0 and 1, both ownable, the second with a block that the founder of SCRAP owns";
                yield break;
            }

            secondBlock.ChangeOwner(_player, MyOwnershipShareModeEnum.None);
            yield return null;
            if (first.Claimed || !second.Claimed || _table.Cluster(record.Id) != record || !_table.Counts(record))
            {
                yield return "with the second truck taken, the first is " + (first.Claimed ? "" : "not ") + "claimed, the second " + (second.Claimed ? "" : "not ")
                    + "and the cluster " + (_table.Cluster(record.Id) == null ? "has ended" : _table.Counts(record) ? "counts" : "does not count");
                yield break;
            }

            // Given back and closed in one step, the owners not read: the game tells of the
            // change after the simulation, the tracker asks in its next update.
            int ended = _table.Ended.Count;
            secondBlock.ChangeOwner(_founder, MyOwnershipShareModeEnum.Faction);
            firstGrid.Close();
            TrackedGrid found;
            if (!second.Claimed || _table.Find(first.EntityId, out found) != null)
            {
                yield return "right after the close, the table takes the second truck as " + (second.Claimed ? "" : "not ") + "claimed and the closed truck as "
                    + (_table.Find(first.EntityId, out found) != null ? "tracked" : "gone") + "; expected the old claim and the closed truck gone";
                yield break;
            }

            yield return null;
            if (_table.Cluster(record.Id) != record || _table.Ended.Count != ended)
            {
                yield return "after the update that followed a claim given up and the other truck closed in one step, the cluster has ended: it ended on the old claim";
                yield break;
            }

            if (record.Grids.Count != 1 || record.Grids[0] != second || second.Claimed || !_table.Counts(record, second))
                yield return "after the update that followed a claim given up and the other truck closed in one step, the record has " + record.Grids.Count
                    + " grids and the second truck is " + (second.Claimed ? "claimed" : _table.Counts(record, second) ? "counted" : "not counted");
        }

        // As the part before, but the tracker's update comes in the same step, before the
        // game's after-simulation pass has told of the change: the game has not told of it
        // by then (the case watches the event), and nothing but the close notes the second
        // truck. The tracker must ask it anyway, and reading its owners on the update thread
        // recalculates them (read, MyCubeGrid.SmallOwners): the cluster stays live. Another
        // mod can give a block back and close a grid after the game's pass in the same way.
        private IEnumerable<string> GivenBackClosedAndAskedAtOncePart()
        {
            var plan = new ClusterPlan { Site = _frame.Origin, Centre = _frame.Origin, Up = _frame.Up, Radius = 10 };
            plan.Pieces.Add(Piece(-1));
            plan.Pieces.Add(Piece(0));
            ClusterRecord record = null;
            foreach (string step in Spawned(plan, "two trucks, one to close before the game tells", spawned => record = spawned))
                yield return step;
            if (record == null)
                yield return "the job of two trucks, one to close before the game tells gave no result";

            TrackedGrid first = record.Grids.Find(grid => grid.Piece == 0);
            TrackedGrid second = record.Grids.Find(grid => grid.Piece == 1);
            MyCubeBlock secondBlock = second == null ? null : OwnedBlock(second.EntityId, _founder);
            var firstGrid = first == null ? null : MyAPIGateway.Entities.GetEntityById(first.EntityId) as IMyCubeGrid;
            if (record.Grids.Count != 2 || firstGrid == null || secondBlock == null || !first.Ownable || !second.Ownable)
            {
                yield return "the two trucks, one to close before the game tells, are not pieces 0 and 1, both ownable, the second with a block that the founder of SCRAP owns";
                yield break;
            }

            secondBlock.ChangeOwner(_player, MyOwnershipShareModeEnum.None);
            yield return null;
            if (first.Claimed || !second.Claimed || _table.Cluster(record.Id) != record || !_table.Counts(record))
            {
                yield return "before the game tells: with the second truck taken, the first is " + (first.Claimed ? "" : "not ") + "claimed, the second " + (second.Claimed ? "" : "not ")
                    + "and the cluster " + (_table.Cluster(record.Id) == null ? "has ended" : _table.Counts(record) ? "counts" : "does not count");
                yield break;
            }

            // Each time the game told of the second truck's owners; raised on a worker at times.
            var told = new List<long>();
            IMyCubeGrid secondGrid = secondBlock.CubeGrid;
            Action<IMyCubeGrid> note = grid =>
            {
                lock (told)
                    told.Add(grid.EntityId);
            };
            secondGrid.OnBlockOwnershipChanged += note;
            _unsubscribe.Add(() => secondGrid.OnBlockOwnershipChanged -= note);

            int ended = _table.Ended.Count;
            secondBlock.ChangeOwner(_founder, MyOwnershipShareModeEnum.Faction);
            firstGrid.Close();
            int toldBefore;
            lock (told)
                toldBefore = told.Count;
            _tracker.Update();
            int toldInUpdate;
            lock (told)
                toldInUpdate = told.Count - toldBefore;
            MyLog.Default.WriteLineAndConsole(LogPrefix + "given back and closed, the tracker's update in the same step: the game told of the second truck "
                + toldBefore + " times before the update and " + toldInUpdate + " times in it");
            if (toldBefore != 0)
            {
                yield return "before the game tells: the game told of the block given back " + toldBefore + " times before the tracker's update, so the part did not hit the order it is for";
                yield break;
            }

            // The tracker read the second truck's owners, and the game recalculated them for
            // that read and told of it on the spot (read, MyCubeGrid.SmallOwners): on the
            // update thread, inside the call, so this is no matter of timing.
            if (toldInUpdate < 1)
            {
                yield return "before the game tells: the game did not tell of the second truck inside the tracker's update, so the tracker did not read its owners there";
                yield break;
            }

            if (_table.Cluster(record.Id) != record || _table.Ended.Count != ended)
            {
                yield return "the tracker's update in the step in which a claim was given up and the other truck closed, before the game told of the change, ended the cluster: it ended on the old claim";
                yield break;
            }

            if (record.Grids.Count != 1 || record.Grids[0] != second || second.Claimed || !_table.Counts(record, second))
            {
                yield return "the tracker's update in the step in which a claim was given up and the other truck closed, before the game told of the change: the record has " + record.Grids.Count
                    + " grids and the second truck is " + (second.Claimed ? "claimed" : _table.Counts(record, second) ? "counted" : "not counted");
                yield break;
            }

            yield return null;
            if (_table.Cluster(record.Id) != record || second.Claimed || !_table.Counts(record, second))
                yield return "in the update after the one in the step of the close, the cluster " + (_table.Cluster(record.Id) == null ? "has ended" : "is live with the second truck " + (second.Claimed ? "claimed" : "not counted"));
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
                    string state = JobState(job);
                    job.Cancel();
                    yield return "the session's job of the truck has not ended after " + MostTicksPerSpawn + " ticks: " + state;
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
                    yield return "the job of " + what + " has not ended after " + MostTicksPerSpawn + " ticks: " + JobState(job);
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

        // "Running, pieces Added Started (failures)".
        private static string JobState(SpawnJob job)
        {
            return job.State + ", pieces " + string.Join(" ", job.Outcomes) + (job.Failures.Count > 0 ? " (" + string.Join("; ", job.Failures) + ")" : "");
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

        // Ends what may still run, so that nothing arrives after the sweep. Returns how many
        // grids were left. Each step is tried whatever one before it threw; the first
        // exception leaves afterwards.
        private int CleanUp()
        {
            int left = 0;
            var steps = new List<Action>();
            foreach (SpawnJob job in _jobs)
            {
                SpawnJob each = job;
                steps.Add(() => each.Cancel());
            }

            steps.AddRange(_unsubscribe);
            _unsubscribe.Clear();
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

        private int Sweep()
        {
            List<IMyCubeGrid> mine = Mine();
            foreach (IMyCubeGrid grid in mine)
                grid.Close();
            return mine.Count;
        }
    }
}
