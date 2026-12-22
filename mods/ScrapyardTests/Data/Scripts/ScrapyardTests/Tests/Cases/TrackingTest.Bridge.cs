using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Reports;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Authoring;
using Scrapyard.Game.Directing;
using SpaceEngineers.Game.ModAPI;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    // Use the tracking case's isolated runner and cleanup. All grids and hits
    // are real. Only caller authentication is supplied by the test.
    public sealed partial class TrackingTest
    {
        private SelectionService _selection;
        private GameDirectorWorld _bridgeWorld;

        private void EndBridge()
        {
            _selection?.Unload();
            _selection = null;
            _bridgeWorld?.Unload();
            _bridgeWorld = null;
        }

        private static void CheckBridge(bool valid, string message)
        {
            if (!valid) throw new InvalidOperationException("Rail Bridge: " + message);
        }

        private static IMyCubeGrid BridgeGrid(ClusterRecord record, int index)
        {
            var row = record.Grids.Find(r => r.Grid == index);
            return row == null ? null : MyAPIGateway.Entities.GetEntityById(row.EntityId) as IMyCubeGrid;
        }

        private static SelectionRay BridgeRay(SelectionWorld world, SelectionOwner owner, IMyCubeGrid grid, Vector3D up)
        {
            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks);
            blocks.Sort((a, b) => Vector3D.Dot(grid.GridIntegerToWorld(b.Min) - grid.GridIntegerToWorld(a.Min), up).CompareTo(0.0));
            string error = null;
            for (int j = 0; j < Math.Min(24, blocks.Count); j++)
            {
                var cell = blocks[j].Min;
                var point = grid.GridIntegerToWorld(cell);
                if (blocks.Count == 1) point = (point + grid.GridIntegerToWorld(blocks[j].Max)) / 2;
                var ray = new SelectionRay(point + up * (blocks.Count == 1 ? 2 : grid.GridSize * 0.8), -up);
                LiveGroup snapshot;
                Vector3D end;
                if (!ray.End(out end)) continue;
                error = world.Pick(owner, ray.Origin, end, out snapshot)?.Detail;
                if (error == null && snapshot.Hit == grid.EntityId)
                {
                    MyLog.Default.WriteLineAndConsole("ScrapyardTests: bridge hit " + grid.DisplayName + " attempts=" + (j + 1));
                    return ray;
                }
            }
            throw new InvalidOperationException("Bridge aim failed on " + grid.DisplayName + ": " + error);
        }

        private IEnumerable<string> BridgePart()
        {
            var def = Structure("(NPC-SY) Rail Bridge 1A");
            var m = def.Piece;
            CheckBridge(LivePiece.SpawnReference(m) == 8 && LivePiece.MeasurementReference(m) == 0 &&
                m.Grids.Count == 18 && m.Components != null, "wrong references or missing membership");
            for (int j = 0; j < 18; j++)
                CheckBridge(m.Components[j] == (j == 0 ? 0 : j < 8 ? 1 : j < 13 ? 8 : 13), "component at " + j);

            var plan = new PlanJob(ClusterRoll.RollStructure(ScrapyardSession.Content, def, _terrain.Info, 1), _terrain, Site());
            while (plan.Step(int.MaxValue) == PlanState.Running) yield return null;
            CheckBridge(plan.State == PlanState.Planned, "plan failed " + plan.Rejection);
            var expected = plan.Plan.Pieces[0].World;
            bool done = false;
            var job = _runner.Spawn(plan.Plan, _founder, ended => done = true);
            _jobs.Add(job);
            int start = _tick;
            while (!done && _tick - start < MostTicksPerSpawn) yield return null;
            CheckBridge(done && job.State == SpawnState.Done, "spawn " + job.State);
            var record = _table.Cluster(job.Cluster);
            CheckBridge(record != null, "no record");
            for (int tick = 0; tick < 120; tick++) yield return null;
            var bridge = BridgeGrid(record, 0);
            var cart = BridgeGrid(record, 8);
            var wheel = BridgeGrid(record, 9);
            var other = BridgeGrid(record, 13);
            var locomotive = BridgeGrid(record, 1);
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: bridge settled rows=" + record.Grids.Count +
                " locomotive=" + (locomotive == null ? "gone" : "tracked") + " reference=0 spawn=8");
            CheckBridge(bridge != null && cart != null && wheel != null && other != null, "lost a required grid");
            var loose = BridgeGrid(record, -1);
            if (loose != null)
            {
                var cells = new List<IMySlimBlock>();
                bridge.GetBlocks(cells);
                int kept = cells.Count;
                cells.Clear();
                loose.GetBlocks(cells);
                CheckBridge(loose.IsStatic && kept + cells.Count == m.Grids[0].Blocks, "unexpected processing split");
                MyLog.Default.WriteLineAndConsole("ScrapyardTests: bridge static blocks " + kept + " + " + cells.Count);
            }
            var offset = expected;
            offset.Translation += expected.Right * 42;
            var plate = LiveSelectionTest.CreatePlate("Bridge target", offset, 55, 1, true);
            yield return null;
            var player = new object();
            var peer = new ReportPeer(Guid.NewGuid());
            var access = new SelectionAccess(() => 1, () => true, id => player, id => true, id => peer);
            var host = access.Local();
            var guest = access.Guest(2, peer.Key);
            _bridgeWorld = new GameDirectorWorld(null);
            var world = new SelectionWorld(access, _bridgeWorld, ScrapyardSession.Content);
            _selection = new SelectionService(world, ScrapyardSession.Content, _table);
            if (loose != null)
            {
                var detached = _selection.From(host, BridgeRay(world, host, loose, expected.Up));
                CheckBridge(detached.Failure != null && detached.Failure.Contains("Detached"), "accepted unindexed fragment");
            }
            var from = BridgeRay(world, host, bridge, expected.Up);
            var target = BridgeRay(world, host, plate, expected.Up);
            var selected = _selection.From(host, from);
            CheckBridge(selected.Failure == null && selected.Parent.Reference == bridge.EntityId &&
                selected.Parent.Notice == FrameNotice.OtherGroupsRespawn && selected.Parent.PrefabGroups == 4 &&
                selected.Parent.Count == 1 && selected.Parent.PrefabGrids == 18, "select " + selected.Failure);
            var initial = _selection.Measure(host, target);
            CheckBridge(initial.Pin != null && initial.Pin.Placement.OnGround, "target " + initial.Failure);

            CheckBridge(_selection.From(guest, target).Failure == null, "select target");
            var child = _selection.Measure(guest, from);
            CheckBridge(child.Pin != null && child.Pin.Placement.OnGround && child.Child.Reference == bridge.EntityId,
                "bridge as ground child " + child.Failure);

            var side = wheel.WorldMatrix.Up;
            if (Vector3D.Dot(side, wheel.WorldMatrix.Translation - cart.WorldMatrix.Translation) < 0) side = -side;
            var tire = BridgeRay(world, host, wheel, side);
            var part = _selection.Measure(host, tire, PinMode.Fixed);
            CheckBridge(part.Outcome == SelectionOutcome.MeasuredOnly && part.Child.IsPart && part.Child.Count == 5 &&
                part.Child.Reference == cart.EntityId && part.Child.Hit == wheel.EntityId && part.Values.Mode == PinMode.Fixed &&
                part.Child.Key == null && part.Pin == null, "wheel " + part.Failure);
            var picked = _selection.From(guest, BridgeRay(world, guest, cart, expected.Up));
            CheckBridge(picked.Failure == null && picked.Parent.Hit == cart.EntityId &&
                picked.Parent.Component == part.Child.Component && picked.Parent.Reference == part.Child.Reference, "cart " + picked.Failure);
            var reverse = _selection.Measure(guest, from);
            CheckBridge(reverse.Outcome == SelectionOutcome.MeasuredOnly && reverse.Values.Mode == PinMode.Ground &&
                reverse.Pin == null, "reverse " + reverse.Failure);

            using (var delivery = new MeasureDelivery(_table, _bridgeWorld, true))
            {
                if (loose != null)
                    delivery.Check(" parent", BridgeRay(world, host, loose, expected.Up), SelectionOutcome.Failed, "Detached");
                delivery.Check(" parent", from, SelectionOutcome.Selected);
                delivery.Check("", target, SelectionOutcome.Exportable, initial.Pin.Xml);
                delivery.Check(" fixed", tire, SelectionOutcome.MeasuredOnly);
                delivery.Check(" parent", tire, SelectionOutcome.Selected);
                delivery.Check("", from, SelectionOutcome.MeasuredOnly);
            }
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: bridge delivery kept the clipboard for both wagon roles and late replies, checked preview bounds and part labels");

            // Teleport moves every physically attached grid, including a deck
            // locked by a magnetic plate. Release the fixture's plates first.
            foreach (var row in record.Grids)
            {
                var grid = MyAPIGateway.Entities.GetEntityById(row.EntityId) as IMyCubeGrid;
                if (grid == null || grid.MarkedForClose) continue;
                var gears = new List<IMySlimBlock>();
                grid.GetBlocks(gears, b => b.FatBlock is IMyLandingGear);
                foreach (var slim in gears)
                {
                    var gear = (IMyLandingGear)slim.FatBlock;
                    gear.AutoLock = false;
                    if (gear.IsLocked) gear.Unlock();
                }
            }
            yield return null;
            var physical = cart.GetGridGroup(GridLinkTypeEnum.Physical).GetGrids(new List<IMyCubeGrid>());
            CheckBridge(physical.Count == 5, "unexpected physical group size " + physical.Count);
            for (int j = 8; j <= 12; j++) CheckBridge(physical.Contains(BridgeGrid(record, j)), "joined to another grid");
            var moved = cart.WorldMatrix;
            var original = moved.Translation;
            moved.Translation += expected.Up * 25;
            cart.Teleport(moved);
            yield return null;
            CheckBridge((cart.WorldMatrix.Translation - original).Length() > 20, "cart did not move");
            CheckBridgePin(host, target, initial, expected);

            var remove = new List<IMyCubeGrid>();
            for (int j = 8; j <= 12; j++) remove.Add(BridgeGrid(record, j));
            foreach (var grid in remove) grid.Close();
            for (int j = 0; j < 5; j++) yield return null;
            _selection.Sweep();
            var retained = record.Grids.Find(r => r.Grid == 13 && r.EntityId == other.EntityId);
            CheckBridge(_selection.Count == 1 && _table.Cluster(record.Id) == record && _table.Counts(record) &&
                retained != null && _table.Counts(record, retained) && BridgeGrid(record, 8) == null,
                "wrong owner or remaining cart no longer counts after cart removal");
            CheckBridgePin(host, target, initial, expected);

            CheckBridge(_selection.From(guest, target).Failure == null, "reselect target");
            var ground = _selection.Measure(guest, from);
            CheckBridge(ground.Pin != null && ground.Pin.Xml == child.Pin.Xml, "bridge ground pin changed " + ground.Failure);

            var intact = _selection.From(guest, BridgeRay(world, guest, other, expected.Up));
            CheckBridge(intact.Failure == null && intact.Parent.Component == 13 && intact.Parent.Count == 5, "remaining cart " + intact.Failure);
            BridgeGrid(record, 14).Close();
            for (int j = 0; j < 4; j++) yield return null;
            _selection.Sweep();
            CheckBridge(_selection.Count == 1, "damaged cart retained");
            var damaged = _selection.From(guest, BridgeRay(world, guest, other, expected.Up));
            CheckBridge(damaged.Failure != null && damaged.Failure.Contains("Missing prefab grid 14"), "lost wheel " + damaged.Failure);
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: bridge both roles measure only, cart moved and removed, missing wheel refused");
            EndBridge();
        }

        private void CheckBridgePin(SelectionOwner initialOwner, SelectionRay target, SelectionResult initial, MatrixD expected)
        {
            var again = _selection.Measure(initialOwner, target);
            CheckBridge(again.Pin != null && again.Generation == initial.Generation && again.Pin.Xml == initial.Pin.Xml &&
                (again.Parent.World.Translation - expected.Translation).Length() < 0.02 &&
                (again.Parent.World.Forward - expected.Forward).Length() < 0.0001 &&
                (again.Parent.World.Up - expected.Up).Length() < 0.0001, "bridge frame or pin changed " + again.Failure);
        }
    }
}
