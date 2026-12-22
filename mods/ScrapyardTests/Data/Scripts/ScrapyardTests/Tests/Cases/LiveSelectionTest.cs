using System;
using System.Collections.Generic;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Sandbox.ModAPI.Interfaces;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Tracking;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Planning;
using Scrapyard.Game;
using Scrapyard.Game.Authoring;
using Scrapyard.Game.Directing;
using SpaceEngineers.Game.ModAPI;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.ObjectBuilders;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    // Test-owned grids on the EarthLike sites that Site lays out. Only caller authentication
    // is supplied. Ray casts, block reads, gravity, links and watches are real.
    public sealed partial class LiveSelectionTest : IGameTest, IAbandonableGameTest
    {
        public string Name => "live-selection";
        public int TimeoutTicks => 710;
        private readonly List<IMyCubeGrid> _owned = new List<IMyCubeGrid>();
        private readonly Dictionary<string, IMyCubeGrid> _grids = new Dictionary<string, IMyCubeGrid>();
        private GameDirectorWorld _planets;
        private SelectionService _service;
        private GroundService _ground;
        private GroundDraft _draft;
        private string _groundCopy;
        private GroundClient _delivery;
        private GroundServer _transport;
        private MeasureServer _measureTransport;
        private int _packetSize;
        private GroundReply _reply;
        private SelectionLoss _lost;
        private int _calls, _peak, _reductions;
        private readonly System.Diagnostics.Stopwatch _cost = new System.Diagnostics.Stopwatch();
        private SelectionOwner _owner;
        private MyPlanet _planet;
        private IMyLandingGear _gear;
        private IMyCubeGrid _part;
        private long _generation;
        private SelectionOwner _second;
        private SelectionResult _moving;
        private Vector3D _spoke;

        public GameTestStatus Update(GameTestContext context)
        {
            try
            {
                if (context.Tick == 0) Start();
                if (context.Tick >= 150 && context.Tick <= 302) CheckGround(context.Tick);
                if (context.Tick > 10 && context.Tick < 120 && !_gear.IsLocked && _gear.LockMode == SpaceEngineers.Game.ModAPI.Ingame.LandingGearMode.ReadyToLock)
                    _gear.Lock();
                if (context.Tick == 120 || context.Tick == 300) Check();
                if (context.Tick == 300)
                {
                    CheckDelivery();
                    OriginalFrames.Check();
                    CheckSupportShapes();
                    CheckTerminalReads();
                    CheckFaces();
                    CheckLeaf();
                }
                if (context.Tick == 298) CheckWheels("dirt", SurfaceKind.Terrain);
                if (context.Tick == 299) CheckWheels("cart", SurfaceKind.Grid);
                if (context.Tick == 301) Split();
                if (context.Tick == 306) Merge();
                if (context.Tick == 310)
                {
                    _service.Sweep();
                    Require(_service.Count == 0, "Merge survivor retained");
                    var grid = _grids["parent"];
                    Select(Aim(grid, Vector3I.Zero));
                    Require(_service.From(_second, Aim(grid, Vector3I.Zero)).Failure == null && _service.Count == 2,
                        "Shared parent lacked independent watches");
                    grid.Close();
                    _service.Sweep();
                    Require(_service.Count == 0, "Closed parent retained");
                }
                if (context.Tick >= 315 && context.Tick <= 455) ParkedCopy("dirt", context.Tick - 315);
                if (context.Tick >= 480 && context.Tick <= 600) LoadedWheel(context.Tick - 480);
                if (context.Tick == 456) SelectedWheelSpin();
                if (context.Tick >= 457 && context.Tick <= 464) ObserveDirt(context.Tick);
                if (context.Tick >= 465 && context.Tick <= 605) ParkedCopy("cart", context.Tick - 465);
                if (context.Tick > 605 && context.Tick <= 635) MovedCart(context.Tick - 605);
                if (context.Tick >= 636 && context.Tick <= 656) DeliverGround(false, context.Tick - 636);
                if (context.Tick >= 657 && context.Tick <= 677) DeliverGround(true, context.Tick - 657);
                if (context.Tick == 677) Cleanup();
                if (context.Tick < 682) return GameTestStatus.Running;
                foreach (var grid in _owned) Require(grid.Closed || grid.MarkedForClose, "Fixture grid survived");
                return GameTestStatus.Passed;
            }
            catch (Exception ex)
            {
                context.Message = ex.Message;
                MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection failed " + ex);
                Cleanup();
                return GameTestStatus.Failed;
            }
        }

        public void Abandon()
        {
            Cleanup();
        }

        private void Cleanup()
        {
            _delivery?.Unload();
            _transport?.Unload();
            _measureTransport?.Unload();
            _draft?.Lose();
            _ground?.Unload();
            _service?.Unload();
            _planets?.Unload();
            foreach (var grid in _owned)
                if (!grid.Closed && !grid.MarkedForClose) grid.Close();
        }

        private static void Require(bool ok, string error)
        {
            if (!ok) throw new InvalidOperationException(error);
        }

        private static SelectionRay Aim(IMyCubeGrid grid, Vector3I cell)
        {
            var up = grid.WorldMatrix.Up;
            return new SelectionRay(grid.GridIntegerToWorld(cell) + up * 2, -up);
        }

        private SelectionRay Wheel(string name)
        {
            var wheel = _grids[name + "-wheel0"];
            var main = _grids[name];
            var p = Vector3D.Transform(((Vector3D)wheel.Min + wheel.Max) * (wheel.GridSize * 0.5), wheel.WorldMatrix);
            var side = main.WorldMatrix.Right;
            if (Vector3D.Dot(side, p - main.WorldMatrix.Translation) < 0) side = -side;
            return new SelectionRay(p + side * 2, -side);
        }

        private void CheckGround(int tick)
        {
            _cost.Start();
            _ground.Update();
            _draft.Observe();
            _cost.Stop();
            _calls += _ground.Calls;
            _peak = Math.Max(_peak, _ground.Calls);
            _reductions = Math.Max(_reductions, _ground.Reductions);
            var grid = _grids[tick < 240 ? "ground-base" : "parent"];
            if (tick == 150 || tick == 175 || tick == 240)
            {
                var pick = _draft.Inspect(Aim(grid, Vector3I.Zero), -0.3f).Value;
                _cost.Start();
                var admission = _ground.Submit(_owner, pick);
                _cost.Stop();
                Require(admission.Status == GroundStatus.Queued, "Ground admission " + admission.Error);
            }
            if (tick == 152)
            {
                _cost.Start();
                var cancel = _ground.Submit(_owner, _draft.Cancel().Value);
                _cost.Stop();
                Require(cancel.Status == GroundStatus.Cancelled && _calls == 6 && _ground.Waiting == 0 &&
                    _reply == null, "Ground cancellation");
                MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection Ground cancelled calls=" +
                    _calls + " ms=" + _cost.Elapsed.TotalMilliseconds);
                _cost.Reset();
                _calls = 0;
            }
            if (tick == 200 || tick == 205 || tick == 230)
            {
                Require(_reply != null && _reply.Status == GroundStatus.Ready && _reply.Identity.Hit == grid.EntityId &&
                    _reply.Fit != null && _ground.Waiting == 0, "Ground verification " + _reply?.Error);
                Require(_peak <= 3 && _reductions <= 500 && _reply.Reused == (tick == 205) &&
                    (_reply.Reused ? _calls == 0 : _calls == _reply.Standing.Samples + 1), "Ground budget");
                var blocks = new List<IMySlimBlock>();
                grid.GetBlocks(blocks);
                Require(_service.Count == 2 && blocks.Count == 25, "Ground disturbed Measure or the fixture");
                MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection Ground ticket=" + _reply.Number +
                    " calls=" + _calls + " peak=" + _peak + " peak reductions=" + _reductions +
                    " reused=" + _reply.Reused + " ms=" + _cost.Elapsed.TotalMilliseconds);
                _cost.Reset();
                _calls = _peak = _reductions = 0;
                Require(_draft.Receive(_reply, tick != 200), "Ground draft rejected current reply");
                GroundRequest? request;
                if (tick == 230)
                {
                    Require(_groundCopy == "GroundOffset=\"-0.05\"" && _draft.Local &&
                        _reply.Decision == GroundDecision.Verified && !_draft.Receive(_reply, true),
                        "Fresh Ground value not verified " + _reply.Decision + " " + _reply.Standing.Failure);
                    MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection Ground draft -0.3 + 0.25 = " +
                        GroundOffset.Number(_reply.Offset) + " at revision " + _draft.View.Revision);
                    return;
                }
                if (tick == 200)
                {
                    Require(_draft.Adjust(1, false, out request) && request.HasValue, "Expected server adjustment");
                }
                else
                {
                    Require(_draft.Adjust(1, true, out request) && !request.HasValue &&
                        _draft.Adjust(-1, true, out request) && !request.HasValue &&
                        _draft.View.Offset == -0.05f && _draft.View.Revision == _reply.Revision, "Local fine adjustment");
                    request = _draft.Check();
                }
                var next = request.Value;
                _reply = null;
                Require(_ground.Submit(_owner, next).Status == GroundStatus.Queued, "Lost Ground watch");
            }
            if (tick == 260)
            {
                Require(_draft.Receive(_reply, true) && _reply.Identity.Hit == grid.EntityId &&
                    _reply.Standing.Code == StandingFailure.SmallGrid, "Expected buried small grid");
                _groundCopy = null;
                Require(_ground.Submit(_owner, _draft.Check().Value).Status == GroundStatus.Queued, "Recheck rejected grid");
            }
            if (tick == 295)
            {
                Require(_draft.Receive(_reply, true) && _reply.Decision == GroundDecision.Rejected &&
                    _groundCopy == null, "Rejected placement wrote XML");
                MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection Ground verified once, buried grid refused");
            }
            if (tick == 302) Require(_draft.View == null && (_lost == SelectionLoss.Split || _lost == SelectionLoss.Membership),
                "Ground retained split parent");
        }

        // Keep the rover selected through 120 real physics updates on each surface.
        private void ParkedCopy(string name, int tick)
        {
            _ground.Update();
            _draft.Observe();
            if (tick == 0)
            {
                _reply = null;
                _groundCopy = null;
                var pick = _draft.Inspect(Wheel(name), 0.25f);
                Require(pick.HasValue && _ground.Submit(_owner, pick.Value).Status == GroundStatus.Queued,
                    name + " inspection refused");
            }
            if (tick < 10) return;
            if (tick == 10 || tick == 140)
            {
                Require(_draft.Receive(_reply, true) && _reply.Identity.Reference == _grids[name].EntityId &&
                    _reply.Standing.Code == StandingFailure.None && !_reply.Wheels.Incomplete,
                    name + " Ground result " + _reply?.Status + " " + _reply?.Error + " " + _reply?.Standing.Failure);
                var seen = new HashSet<long>();
                for (int i = 0; i < 6; i++)
                {
                    var mark = _draft.Marker(i);
                    Require(mark != null && seen.Add(mark.Grid) && mark.Hit.HasValue &&
                        mark.Hit.Value.Id == (name == "cart" ? _grids["station"].EntityId : _planet.EntityId),
                        name + " wrong wheel support " + i);
                }
            }
            Require(_draft.Visible && !_draft.NeedsRefresh, name + " lost binding at " + tick + " " + _lost);
            for (int i = 0; i < 6; i++)
                Require(_draft.Marker(i) != null, name + " lost marker " + i + " at " + tick);
            if (tick == 130)
            {
                _reply = null;
                var copy = _draft.Check();
                Require(copy?.Action == GroundAction.Copy && _ground.Submit(_owner, copy.Value).Status == GroundStatus.Queued,
                    name + " first press did not request Copy");
            }
            if (tick < 140) Require(_groundCopy == null, name + " wrote before verification");
            else
            {
                Require(_reply.Decision == GroundDecision.Verified && _draft.Decision == GroundDecision.Verified &&
                    _groundCopy == "GroundOffset=\"0.25\"", name + " Copy " + _reply.Decision + "/" + _draft.Decision);
                MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection Ground " + name +
                    " bound 120 ticks, six markers, first Copy verified " + _groundCopy);
            }
        }

        private void SelectedWheelSpin()
        {
            // Rotate the selected wheel a quarter turn about its hub. This
            // preserves its square cell bounds. Sample both observers before
            // tyre friction can move the parked rover in the next physics step.
            var wheel = _grids["dirt-wheel0"];
            var before = wheel.WorldMatrix;
            var centre = ((Vector3D)wheel.Min + wheel.Max) * (wheel.GridSize * 0.5);
            var hub = Vector3D.Transform(centre, before);
            var turned = MatrixD.CreateRotationY(Math.PI / 2) * before;
            turned.Translation += hub - Vector3D.Transform(centre, turned);
            _lost = SelectionLoss.None;
            var angular = wheel.Physics.AngularVelocity;
            wheel.WorldMatrix = turned;
            wheel.Physics.AngularVelocity = (Vector3)turned.Up * 0.25f;
            Require((before.Forward - wheel.WorldMatrix.Forward).Length() > 1 &&
                Vector3D.Distance(hub, Vector3D.Transform(centre, wheel.WorldMatrix)) < 0.001 &&
                wheel.Physics.AngularVelocity.Length() > 0.2f, "Expected a spinning wheel at a fixed hub");
            _draft.Observe();
            _ground.Update();
            wheel.Physics.AngularVelocity = angular;
            Require(_draft.Visible && !_draft.NeedsRefresh && _lost == SelectionLoss.None,
                "Lost selected wheel during axle spin " + _lost);
            for (int i = 0; i < 6; i++)
                Require(_draft.Marker(i) != null, "Lost wheel marker during spin " + i);
            Require(_groundCopy == "GroundOffset=\"0.25\"", "Wheel spin wrote again");
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection Ground selected dirt wheel turned," +
                " fixed hub, six markers retained");
        }

        private void ObserveDirt(int tick)
        {
            // Check the client before a server notification can hide the trial.
            var client = new MotionTrace { Member = _reply.Identity.Reference };
            var server = new MotionTrace();
            _ground.Observation = server;
            try
            {
                try { _draft.Observe(client); }
                finally { _ground.Update(); }
            }
            finally
            {
                _ground.Observation = null;
                LogObservation(tick, "client", client, _draft.Visible);
                LogObservation(tick, "server", server, _lost == SelectionLoss.None);
            }
            Require(_groundCopy == "GroundOffset=\"0.25\"", "Dirt observation wrote again");
            if (tick == 464)
                MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection dirt 457-464 client visible=" +
                    _draft.Visible + " server loss=" + _lost);
        }

        private void LogObservation(int tick, string observer, MotionTrace trace, bool retained)
        {
            if (trace.Reason == MotionFailure.None && !retained) return;
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection dirt tick=" + tick +
                " observer=" + observer + " source=" + _reply.Identity.Source + " member=" + trace.Member +
                " reference=" + _reply.Identity.Reference + " reason=" + trace.Reason + " value=" + trace.Value + " limit=" + trace.Limit);
        }

        private void MovedCart(int tick)
        {
            var cart = _grids["cart"];
            if (tick == 1)
            {
                _lost = SelectionLoss.None;
                var pose = cart.WorldMatrix;
                var wheel = _grids["cart-wheel0"];
                var before = wheel.WorldMatrix.Translation;
                var delta = pose.Forward * 0.05;
                pose.Translation += delta;
                cart.Teleport(pose);
                Require(Vector3D.Distance(cart.WorldMatrix.Translation, pose.Translation) < 0.001 &&
                    Vector3D.Distance(wheel.WorldMatrix.Translation, before + delta) < 0.001, "Cart group did not move");
            }
            // The server callback also hides the draft. Check the client first.
            if (tick == 1) Require(_lost == SelectionLoss.None, "Movement notice arrived before client observation");
            _draft.Observe();
            Require(!_draft.Visible && _draft.NeedsRefresh, "Client retained moved cart at " + tick);
            for (int i = 0; i < 6; i++) Require(_draft.Marker(i) == null, "Moved cart retained marker " + i);
            _ground.Update();
            Require(_lost == SelectionLoss.Moved, "Server missed cart movement " + _lost);
            if (tick == 20)
            {
                _reply = null;
                var refresh = _draft.Check();
                Require(refresh?.Action == GroundAction.Refresh &&
                    _ground.Submit(_owner, refresh.Value).Status == GroundStatus.Queued, "Moved cart did not refresh");
            }
            if (tick == 30)
            {
                Require(_reply != null && _reply.Status == GroundStatus.Ready && !_reply.Reused &&
                    _draft.Receive(_reply, true) && _draft.Visible && _draft.Review, "Cart refresh " + _reply?.Error);
                MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection Ground cart moved 5 cm," +
                    " client hid preview, server Moved, refreshed for review");
            }
            Require(_groundCopy == "GroundOffset=\"0.25\"", "Moved cart wrote again");
        }

        // A loopback guest exercises the real encoder, decoder and a separate
        // live binding. The fixture supplies the connection and clipboard.
        private void DeliverGround(bool guest, int tick)
        {
            if (tick == 0)
            {
                _delivery?.Unload();
                _transport?.Unload();
                _measureTransport?.Unload();
                _groundCopy = null;
                _packetSize = 0;
                var player = new object();
                var peer = new Scrapyard.Engine.Reports.ReportPeer(Guid.NewGuid());
                var access = new SelectionAccess(() => 1, () => true, id => player,
                    id => id == 1 || id == 2, id => peer);
                var world = new SelectionWorld(access, _planets, ScrapyardSession.Content);
                var selection = new SelectionService(world, ScrapyardSession.Content, new ClusterTable());
                var service = new GroundService(selection, world.GroundAt,
                    new Scrapyard.Engine.Settings.WorldSettings { SamplesPerTick = 3 });
                _measureTransport = new MeasureServer(selection, id => peer, id => true, id => false,
                    access.Guest, (id, bytes) => false, ex => { throw ex; });
                _transport = new GroundServer(service, _measureTransport, access, id => peer, id => true,
                    id => false, (id, bytes) =>
                    {
                        Require(guest && id == 2 && bytes.Length <= 4096, "Wrong Ground recipient or size");
                        _packetSize = bytes.Length;
                        _delivery.Receive(bytes, true);
                        return true;
                    }, ex => { throw ex; });
                _delivery = new GroundClient(new SelectionWorld(null, null, null),
                    guest ? null : (Func<GroundTicket, bool>)_transport.Local, () => peer.Key,
                    () => player, () => true, () => Wheel("cart"),
                    bytes => { _transport.Receive(2, false, 1, bytes); return true; },
                    text => { }, xml => _groundCopy += xml, () => { }, () => { },
                    () => new ToolFocus { Visible = true, Body = player, Item = player });
                _transport.Direct = bytes => { _packetSize = bytes.Length; _delivery.Direct(bytes); };
                _delivery.Request(new Scrapyard.Engine.Commands.AdminCommand { Offset = 0.25f }, null);
            }
            _delivery.Update();
            _transport.Update();
            _measureTransport.Update();
            var draft = _delivery.Draft;
            if (tick == 10)
            {
                Require(draft.Local && draft.Visible && draft.View.Offset == 0.25f && _groundCopy == null,
                    "Ground delivery inspection " + guest + " " + _packetSize + " " + _delivery.Feedback);
                for (int i = 0; i < 6; i++) Require(draft.Marker(i)?.Hit != null, "Missing delivered wheel " + i);
                var input = _delivery.Input;
                var buttons = new ToolButtons { Shift = true };
                input.Presented(input.Capture(buttons));
                input.Sample(buttons);
                buttons.Left = buttons.NewLeft = true;
                input.Sample(buttons);
            }
            if (tick == 11)
            {
                Require(draft.View.Offset == 0.5f && !draft.Pending, "Ground local step");
                _delivery.Request(new Scrapyard.Engine.Commands.AdminCommand { Ground = GroundAction.Copy }, null);
            }
            if (tick != 20) return;
            Require(draft.Visible && !draft.Pending && draft.Decision == GroundDecision.Verified &&
                _groundCopy == "GroundOffset=\"0.5\"", "Ground delivery Copy " + guest + " " + _delivery.Feedback);
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection Ground " +
                (guest ? "loopback guest" : "direct host") + " six hits, adjusted locally, verified " +
                _groundCopy + " bytes=" + _packetSize);
        }

        private void CheckWheels(string name, SurfaceKind kind)
        {
            var world = new SelectionWorld(null, _planets, null);
            var ray = Wheel(name);
            LiveGroup group;
            Require(world.Pick(_owner, ray.Origin, ray.Origin + ray.Direction * 4, out group) == null, "Missing " + name);
            LivePiece piece;
            string error = LivePiece.Resolve(group, null, ScrapyardSession.Content, new ClusterTable(), out piece);
            Require(error == null, error);
            LootSnapshot loot;
            error = LootSnapshot.Capture(_service, _owner,
                new LootRead((SelectionWorld)_service.World, LootCase.IsPlayer), ray, false, "BasicLoot", out loot);
            Require(error == null, "Wheel Loot preview failed " + error);
            try
            {
                Require(loot.GridCount == 7 && loot.Hit.Grid == _grids[name + "-wheel0"].EntityId &&
                    loot.Publish(null) == null, "Loot did not watch the complete rover from its wheel");
            }
            finally { loot.Stop(); }
            GroundTrial trial;
            error = GroundTrial.Create(piece, ScrapyardSession.Content, 0.5f, null, out trial);
            Require(error == null, error);
            StandingPreview preview;
            error = trial.StartFit(world.GroundAt(trial.Site), false, out preview);
            Require(error == null, error);
            int calls = 500, reductions = 500;
            Require(preview.Advance(ref calls, ref reductions) && preview.Trace != null && preview.Fit != null,
                "Missing live fit");
            var down = world.Down(trial.Site);
            var survey = Support.ReadWheels(group, down, world);
            var motion = new GroundMotion(piece, group);
            Require(motion.Matches(world), "Could not bind parked " + name);
            double minDepth = double.MaxValue, maxDepth = 0, maxSide = 0;
            var wheels = new HashSet<long>();
            foreach (var reading in survey.Readings)
            {
                if (!reading.Hit.HasValue) continue;
                var hit = reading.Hit.Value;
                GroundBody floor;
                Require(world.Support(hit, out floor), "Missing live wheel support");
                var grid = group.Grids.Find(g => g.Id == reading.Grid);
                Require(grid != null && grid.Wheels.Contains(reading.Cell) && wheels.Add(reading.Grid), "Wrong wheel");
                Require(hit.Kind == kind && hit.Id == (kind == SurfaceKind.Grid ? _grids["station"].EntityId : _planet.EntityId),
                    "Wrong wheel surface");
                // Both fixtures use 3x3 small-grid tyres on nearly level surfaces.
                var offset = hit.Point - reading.Hub;
                double depth = Vector3D.Dot(offset, down);
                double side = (offset - down * depth).Length();
                minDepth = Math.Min(minDepth, depth);
                maxDepth = Math.Max(maxDepth, depth);
                maxSide = Math.Max(maxSide, side);
                double expected = kind == SurfaceKind.Terrain ? 0.80 : 0.75;
                Require(hit.Point.IsValid() && Math.Abs(depth - expected) < 0.12 && side < 0.1,
                    "Wrong wheel endpoint, depth=" + depth + " lateral=" + side);
            }
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection Ground " + name + " wheels=" + wheels.Count +
                "/" + survey.Total + " samples=" + survey.Samples + " casts=" + survey.Casts + " fit=" + preview.Result.Value.Samples +
                " depth=" + minDepth + ".." + maxDepth + " max lateral=" + maxSide);
            Require(!survey.Incomplete && survey.Total == 6 && wheels.Count == survey.Total && survey.Samples <= 24 && survey.Casts <= 72,
                "Incomplete " + name + " wheel support or over budget");
        }

        private void CheckSupportShapes()
        {
            var world = new SelectionWorld(null, _planets, null);
            LiveGroup group;
            var ray = Aim(_grids["bed"], new Vector3I(2, 0, 2));
            Require(world.Pick(_owner, ray.Origin, ray.Origin + ray.Direction * 4, out group) == null &&
                group.Hit == _grids["bed"].EntityId, "Missing test floor");
            var cells = group.Grids.Find(g => g.Id == group.Hit).SolidCells;
            var half = new Vector3I(-4, 0, -4);
            var slab = _grids["bed"].GetCubeBlock(half);
            Require(slab != null && slab.BlockDefinition.Id.SubtypeName == "HalfArmorBlock", "Missing half cube");
            Require(cells.Contains(new Vector3I(2, 0, 2)) && !cells.Contains(half),
                "The floor proof must distinguish full and half cubes");
            CheckDeckFallback(_grids["bed"]);
            ray = Wheel("cart");
            Require(world.Pick(_owner, ray.Origin, ray.Origin + ray.Direction * 4, out group) == null, "Missing cart");
            int tyres = 0;
            foreach (var member in group.Grids) tyres += member.RoundWheels.Count;
            Require(tyres == 6, "Expected six round wheel models");
        }

        private static ContentRegistry Removing(string name, string type = null, string subtype = null)
        {
            var content = new ContentRegistry(new ContentLog());
            content.ProcessingRuleSets.Add("Test/Names", new ProcessingRuleSet {
                RemoveBlocks = { new RemoveBlocksRule { Name = name, Type = type, Subtype = subtype } } });
            return content;
        }

        // The blocks of one grid as a pick reads them, with the builders it asked the game for.
        private List<BlockData> ReadTerminals(string grid, ContentRegistry content, int builders, List<double> times = null)
        {
            var world = new SelectionWorld(null, _planets, content);
            var ray = Aim(_grids[grid], Vector3I.Zero);
            LiveGroup group;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            string error = world.Pick(_owner, ray.Origin, ray.Origin + ray.Direction * 4, out group)?.Detail;
            clock.Stop();
            Require(error == null && group.Grids.Count == 1 && group.Hit == _grids[grid].EntityId, "Missing " + grid + ": " + error);
            Require(world.Builders == builders, grid + " read " + world.Builders + " builders, expected " + builders);
            times?.Add(clock.Elapsed.TotalMilliseconds);
            return group.Grids[0].Data.Blocks;
        }

        private void CheckTerminalReads()
        {
            const string name = "Read me";
            foreach (var content in new[] { null, Removing(null, "LandingGear"), Removing("read me"),
                Removing(name, "CargoContainer"), Removing(name, "LandingGear", "Other") })
                Require(ReadTerminals("terminals", content, 0).TrueForAll(b => b.Name == null), "Named a block no rule asks for");
            foreach (var content in new[] { Removing(name), Removing(name, "MyObjectBuilder_LandingGear", "SmallBlockSmallMagneticPlate") })
                Require(ReadTerminals("terminals", content, 144).FindAll(b => b.Name == name).Count == 144, "Lost saved terminal names");
            foreach (int builders in new[] { 0, 144 })
            {
                var content = Removing(builders == 0 ? "Other" : name);
                var times = new List<double>();
                for (int i = 0; i < 10; i++) ReadTerminals("terminals", content, builders, times);
                times.Sort();
                MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection 144 terminals, " + builders + " builders, 10 picks ms median=" +
                    ((times[4] + times[5]) * 0.5) + " max=" + times[9]);
            }
            CheckSavedNames();
        }

        // Two containers show the same name, but only the second one has it saved.
        // Remote Controls are always read, for the main flag.
        private void CheckSavedNames()
        {
            var grid = _grids["names"];
            var first = (IMyTerminalBlock)grid.GetCubeBlock(new Vector3I(1, 1, 0)).FatBlock;
            var second = (IMyTerminalBlock)grid.GetCubeBlock(new Vector3I(2, 1, 0)).FatBlock;
            string shown = first.CustomName;
            // Setting the name a block already shows would leave it unset.
            Require(!string.IsNullOrEmpty(shown) && second.CustomName != shown, "Expected two generated names, not " + shown);
            second.CustomName = shown;
            Require(first.CustomName == shown && second.CustomName == shown, "Container kept its name");
            var blocks = ReadTerminals("names", Removing(shown), 4);
            Require(At(blocks, 1).Name == null && At(blocks, 2).Name == shown,
                "Saved names " + At(blocks, 1).Name + "/" + At(blocks, 2).Name + ", expected only the second");
            blocks = ReadTerminals("names", Removing("Other"), 2);
            Require(At(blocks, 1).Name == null && At(blocks, 2).Name == null, "Named a container no rule asks for");
            Require(At(blocks, 3).Role == BlockRole.RemoteControl && At(blocks, 3).Main && !At(blocks, 4).Main, "Expected the first control as main");
            // The game does not clear the old flag.
            ((IMyTerminalBlock)grid.GetCubeBlock(new Vector3I(3, 1, 0)).FatBlock).SetValueBool("MainRemoteControl", false);
            ((IMyTerminalBlock)grid.GetCubeBlock(new Vector3I(4, 1, 0)).FatBlock).SetValueBool("MainRemoteControl", true);
            blocks = ReadTerminals("names", null, 2);
            Require(!At(blocks, 3).Main && At(blocks, 4).Main, "Main flag did not follow");
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection saved name told from the shown \"" + shown + "\", main flag followed");
        }

        private static BlockData At(List<BlockData> blocks, int x) => blocks.Find(b => b.Min == new Vector3I(x, 1, 0));

        private static void CheckDeckFallback(IMyCubeGrid deck)
        {
            // A rolled L section with a small gap on a sloping deck. Only the
            // empty corner of its broad box projects below the contact point.
            var child = new LiveGroup();
            var grid = new LiveGrid();
            child.Grids.Add(grid);
            foreach (var cell in new[] { Vector3I.Up, Vector3I.Right, Vector3I.Up + Vector3I.Right })
                grid.Data.Blocks.Add(new BlockData { Min = cell });
            var frame = deck.WorldMatrix;
            var up = Vector3D.Normalize(frame.Up + frame.Forward * 0.1);
            var damaged = deck.GetCubeBlock(new Vector3I(4, 0, 4));
            Require(damaged != null && !damaged.IsFullIntegrity, "Missing damaged cube");
            foreach (var cell in new[] { Vector3I.Zero, new Vector3I(-2, 0, -3),
                new Vector3I(2, 0, 3), new Vector3I(-3, 0, 2) })
            {
                var point = deck.GridIntegerToWorld(cell) + frame.Up * 0.25;
                var hit = new SurfaceHit { Point = point, Normal = frame.Up, Id = deck.EntityId, Kind = SurfaceKind.Grid };
                grid.World = MatrixD.CreateRotationZ(Math.PI / 4) * frame;
                grid.World.Translation = point + frame.Up * 0.03;
                double low = SupportEnvelope.Lowest(child, point, up);
                Require(low > 0 && low < 0.008, "Expected a small positive gap");
                Vector3D plane, normal;
                bool covered = SelectionWorld.Layer(child, deck, hit, -up, low, out plane, out normal);
                Require(covered == (cell == Vector3I.Zero), "Unexpected deck coverage at " + cell);
            }
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: tilted deck fallback checked full, half, damaged and missing cells");
        }

        private void Select(SelectionRay ray)
        {
            var result = _service.From(_owner, ray);
            Require(result.Failure == null, "Parent: " + result.Failure);
            _generation = result.Generation;
        }

        private void Check()
        {
            if (_generation == 0) Select(Aim(_grids["parent"], Vector3I.Zero));
            // The airborne plate falls between observations. Do not select again.
            if (_moving == null)
            {
                _moving = _service.From(_second, Aim(_grids["air"], Vector3I.Zero));
                Require(_moving.Failure == null, "Airborne parent: " + _moving.Failure);
                var miss = _service.From(_second, new SelectionRay(_grids["air"].WorldMatrix.Translation + Vector3D.Right * 3, Vector3D.Right));
                Require(miss.Failure != null, "Expected a miss");
            }
            else
            {
                var again = _service.Measure(_second, Wheel("cart"), PinMode.Fixed);
                Require(again.Failure == null && again.Generation == _moving.Generation && again.Parent.Moving &&
                    (again.Parent.World.Translation - _moving.Parent.World.Translation).Length() > 5, "Moving parent: " + again.Failure);
                _service.Clear(_second);
            }
            CheckPin("station", Wheel("station"), true, 7);
            CheckPin("station", Aim(_grids["station"], new Vector3I(6, 4, 20)), true, 7);
            CheckNeighbour();
            var wheel = _grids["station-wheel0"];
            if (_spoke == Vector3D.Zero)
            {
                _spoke = wheel.WorldMatrix.Forward;
                wheel.Physics.AngularVelocity = (Vector3)wheel.WorldMatrix.Up * 1.5f;
            }
            else Require((_spoke - wheel.WorldMatrix.Forward).Length() > 0.01, "Station wheel never turned");
            var refused = _service.Measure(_owner, Wheel("station"), PinMode.Fixed);
            Require(refused.Failure != null && refused.Survey == null && refused.Pin == null, "Static wheel allowed fixed");
            CheckPin("cart", Wheel("cart"), false, 7);
            CheckPin("cart", Aim(_grids["cart"], new Vector3I(0, 7, 4)), false, 7);
            CheckPin("slope", Aim(_grids["slope"], Vector3I.Zero), true, 1);
            CheckPin("dirt", Wheel("dirt"), true, 7);
            foreach (var name in new[] { "air", "mixed" })
            {
                var unclear = _service.Measure(_owner, Aim(_grids[name], Vector3I.Zero));
                Require(unclear.Survey != null && unclear.Survey.Kind == SupportKind.Uncertain &&
                    !unclear.Survey.SupportingGrid.HasValue && unclear.Pin == null,
                    name + " should be uncertain: " + unclear.Failure);
                MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection " + name + " " + Evidence(unclear.Survey) + " " + unclear.Failure);
                if (name == "mixed") Require(unclear.Survey.Floor > 0 && unclear.Survey.Terrain > 0, "Mixed contacts missing");
            }
            Require(_gear.IsLocked && _gear.GetAttachedEntity() == _grids["bed"], "Gear did not lock onto its bed");
            var inside = _service.Measure(_owner, new SelectionRay(_grids["bed"].WorldMatrix.Translation, -_grids["bed"].WorldMatrix.Up));
            Require(inside.Pin == null, "Ray inside the bed passed through the terrain");
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection inside bed " + inside.Failure);
            var parked = _service.Measure(_owner, Aim(_grids["gear"], Vector3I.Up), PinMode.Fixed);
            Require(parked.Pin != null && parked.Child.Count == 1, "Locked gear joined its bed: " + parked.Failure);
            var trimmed = _service.Measure(_owner, Aim(_grids["gear"], Vector3I.Up), PinMode.Fixed, "(NPC-SY) Wheelbarrow");
            Require(trimmed.Pin != null && trimmed.Child.Check.Excluded == 1 && trimmed.Child.Pose.Measure.Blocks == 1
                && _gear.IsLocked && parked.Child.Pose.Measure.Blocks == 2, "Named helper removal was not virtual: " + trimmed.Failure);
            var mismatch = _service.Measure(_owner, Wheel("cart"), PinMode.Fixed, "(NPC-SY) Wheelbarrow");
            Require(mismatch.Pin != null && mismatch.Child.Check.Unknown && mismatch.Child.Check.Warn,
                "A fixed pin must still warn when the cart and saved chassis differ: " + mismatch.Failure);
            var named = _service.Measure(_owner, Wheel("cart"), PinMode.Ground, "(NPC-SY) Hangar #01");
            Require(named.Pin != null && named.Child.Source == FrameSource.LiveOverride && named.Child.Pose.RequiresGround,
                "Live named override: " + named.Failure);
            var meant = _service.Measure(_owner, Wheel("cart"), PinMode.Ground, "(NPC-SY) Hangar #01", named.Child.Reference);
            Require(meant.Pin != null && meant.Pin.Xml == named.Pin.Xml, "Definition for the aimed cart: " + meant.Failure);
            var other = _service.Measure(_owner, Wheel("cart"), PinMode.Ground, "(NPC-SY) Hangar #01", _grids["gear"].EntityId);
            Require(other.Code == MeasureFailure.WrongGrid && other.Generation == named.Generation,
                "Definition for another grid: " + other.Failure);
        }

        private void CheckDelivery()
        {
            var parent = Aim(_grids["parent"], Vector3I.Zero);
            var fixedRay = Wheel("cart");
            var groundRay = Wheel("dirt");
            var fixedPin = _service.Measure(_owner, fixedRay).Pin.Xml;
            var groundPin = _service.Measure(_owner, groundRay).Pin.Xml;
            foreach (bool guest in new[] { false, true })
            using (var probe = new MeasureDelivery(new ClusterTable(), _planets, guest))
            {
                probe.Check("", fixedRay, SelectionOutcome.Failed, "parent");
                probe.Check(" parent", parent, SelectionOutcome.Selected);
                probe.Check("", fixedRay, SelectionOutcome.Exportable, fixedPin);
                probe.Check("", groundRay, SelectionOutcome.Exportable, groundPin);
                probe.Check("", Aim(_grids["mixed"], Vector3I.Zero), SelectionOutcome.Failed, "support");
                var wheel = _grids["station-wheel5"];
                var side = wheel.WorldMatrix.Up;
                var point = wheel.GridIntegerToWorld(new Vector3I(1, 0, 1));
                var besideWheel = new SelectionRay(point + side * 2, -side);
                probe.Check(" parent", besideWheel, SelectionOutcome.Selected);
                probe.Check(" fixed", fixedRay, SelectionOutcome.Exportable);
                probe.Check(" clear", default(SelectionRay), SelectionOutcome.Cleared);
                probe.Handheld(parent, fixedRay, groundRay, fixedPin, groundPin);
                if (guest) probe.CheckHostFocusFailure(parent);
            }
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection guest parent completed during host focus failure");
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection handheld host and guest require a parent, Auto, Fixed and Ground match explicit pins, no chat or notifications");
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection measurement delivery host and guest fixed, ground, mixed, clear passed with captured previews");
        }

        private void CheckNeighbour()
        {
            var wheel = _grids["station-wheel5"];
            var side = wheel.WorldMatrix.Up;
            var centre = wheel.GridIntegerToWorld(new Vector3I(1, 0, 1));
            // The outer face of the armour, then the tyre above an empty cell nearest to the wheel.
            foreach (double x in new[] { 0.0, 0.55 })
            {
                var ray = new SelectionRay(centre + side * 2 + wheel.WorldMatrix.Right * x, -side);
                IHitInfo hit;
                Require(MyAPIGateway.Physics.CastRay(ray.Origin, centre + wheel.WorldMatrix.Right * x - side, out hit), "No side hit");
                var pin = _service.Measure(_owner, ray);
                var cell = wheel.WorldToGridInteger(hit.Position);
                bool occupied = wheel.GetCubeBlock(cell) != null;
                Require(hit.HitEntity == wheel && cell.Y == 1 && occupied == (x == 0), "Wheel fixture missed its neighbour");
                var expected = x == 0 ? cell : Vector3I.Zero;
                Require(pin.Pin != null && pin.Child.Hit == wheel.EntityId && pin.Child.Cell == expected &&
                    pin.Child.Block == wheel.GetCubeBlock(expected).BlockDefinition.Id.ToString() &&
                    pin.Child.Reference == _grids["station"].EntityId,
                    "Expected the block at " + expected + " beside the wheel, not " + pin.Child?.Cell + " " + pin.Child?.Block + " " + pin.Failure);
                string preview = PickLoot(ray, false, expected), inspect = PickLoot(ray, true, expected);
                Require(preview == null && inspect == "Aim at an inventory block.", "Loot beside the wheel: " + preview + " / " + inspect);
                MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection wheel neighbour " + cell +
                    " occupied=" + occupied + " gave " + pin.Child.Block);
            }
        }

        private static string Evidence(Support s)
        {
            return "samples=" + s.Samples + " casts=" + s.Casts + " misses=" + s.Misses +
                " grid=" + s.Floor + " terrain=" + s.Terrain + " identity=" + s.GridEvidence + " " + s.SupportingGrid +
                " gap(m)=" + s.MinGap + ".." + s.MaxGap;
        }

        private void CheckPin(string name, SelectionRay ray, bool ground, int count)
        {
            var r = _service.Measure(_owner, ray);
            var s = r.Survey;
            string detail = name + " " + (r.Failure ?? r.Reason) + (s == null ? " no survey" : " " + Evidence(s));
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection " + detail +
                (r.Child == null ? "" : " hit=" + r.Child.Hit + " block=" + r.Child.Block + " grids=" + r.Child.Count));
            Require(r.Failure == null && r.Pin.Placement.OnGround == ground && r.Generation == _generation &&
                r.Child.Count == count && r.Child.Reference == _grids[name].EntityId && (s == null) == (name == "station"), detail);
            if (s == null) return;
            Require(s.Samples <= 24 && s.Casts <= 72, detail);
            if (ground) Require(s.GridEvidence == GridSupport.Absent && !s.SupportingGrid.HasValue, detail);
            else Require(s.GridEvidence == GridSupport.Unique && s.SupportingGrid == _grids["station"].EntityId &&
                r.Parent.Reference == _grids["parent"].EntityId, detail);
            var manual = _service.Measure(_owner, ray, ground ? PinMode.Ground : PinMode.Fixed);
            Require(manual.Survey == null && manual.Pin != null && manual.Pin.Xml == r.Pin.Xml, detail);
        }

        // Use the tracking case's real spawned Farm before it starts removing grids.
        // Aim at the centres of occupied cells just outside the face of the nearest layer.
        internal static string Farm(ClusterTable table, ClusterRecord record, ClusterPlan plan)
        {
            var player = new object();
            var access = new SelectionAccess(() => 1, () => false, id => player, id => true, id => null);
            var world = new SelectionWorld(access, null, ScrapyardSession.Content);
            var service = new SelectionService(world, ScrapyardSession.Content, table);
            var owner = access.Local();
            try
            {
                long generation = 0;
                foreach (int piece in new[] { 0, 1, 3 })
                {
                    var structure = plan.Pieces[piece].Structure;
                    var row = record.Grids.Find(x => x.Piece == piece && x.Grid == LivePiece.SpawnReference(structure.Piece));
                    if (row == null) return "Missing tracked reference " + structure.Id;
                    var grid = (IMyCubeGrid)MyAPIGateway.Entities.GetEntityById(row.EntityId);
                    var blocks = new List<IMySlimBlock>();
                    grid.GetBlocks(blocks);
                    SelectionResult result = null;
                    var ray = default(SelectionRay);
                    var up = plan.Pieces[piece].World.Up;
                    blocks.Sort((a, b) => Vector3D.Dot(grid.GridIntegerToWorld(b.Min) - grid.GridIntegerToWorld(a.Min), up).CompareTo(0.0));
                    for (int j = 0; j < Math.Min(16, blocks.Count); j++)
                    {
                        Vector3D point = grid.GridIntegerToWorld(blocks[j].Min);
                        ray = new SelectionRay(point + up * (grid.GridSize * 0.8), -up);
                        result = piece == 0 ? service.From(owner, ray) : service.Measure(owner, ray, PinMode.Fixed);
                        if (result.Failure == null && (piece == 0 ? result.Parent : result.Child).Reference == row.EntityId) break;
                    }
                    if (result == null || result.Failure != null) return "Tracked " + structure.Id + ": " + result?.Failure;
                    var selected = piece == 0 ? result.Parent : result.Child;
                    if (selected.Source != FrameSource.Tracked || selected.Reference != row.EntityId || selected.Key != structure.Key
                        || selected.Pose.Measure != structure.Piece || result.Parent.Key != plan.Pieces[0].Structure.Key)
                        return "Wrong tracked frame for " + structure.Id;
                    if (piece == 0)
                    {
                        // A stale row for a lost member must invalidate even an otherwise valid real pick.
                        var stale = new ClusterRecord { Id = record.Id, Grids = new List<TrackedGrid>(record.Grids) };
                        stale.Grids.Add(new TrackedGrid { Piece = piece, Grid = structure.Piece.Grids.Count, Structure = row.Structure, EntityId = -1 });
                        var partial = new ClusterTable(0, record.Id + 1, new[] { stale }, new EndedCluster[0]);
                        LiveGroup snapshot;
                        LivePiece invalid;
                        Vector3D end;
                        if (!ray.End(out end) || world.Pick(owner, ray.Origin, end, out snapshot) != null ||
                            LivePiece.Resolve(snapshot, null, ScrapyardSession.Content, partial, out invalid) == null)
                            return "Lost tracked member was accepted";
                        generation = result.Generation;
                        if ((selected.World.Translation - plan.Pieces[0].World.Translation).Length() > 0.02)
                            return "Shifted hangar pivot lost";
                    }
                    else if (result.Generation != generation || result.Pin == null) return "Lost tracked parent.";
                }
                MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection tracked Farm pivot and two children passed");
                return null;
            }
            finally { service.Unload(); }
        }

        private void Split()
        {
            var grid = _grids["parent"];
            var remove = new List<IMySlimBlock>();
            for (int z = -2; z <= 2; z++) remove.Add(grid.GetCubeBlock(new Vector3I(2, 0, z)));
            _part = grid.Split(remove);
            Require(_part != null, "Split failed");
            _owned.Add(_part);
            _service.Sweep();
            Require(_service.Count == 0, "Split retained the original");
        }

        private void Merge()
        {
            var grid = _grids["parent"];
            Select(Aim(grid, Vector3I.Zero));
            Vector3I offset = grid.WorldToGridInteger(_part.WorldMatrix.Translation);
            Require(grid.CanMergeCubes(_part, offset) && grid.MergeGrid_MergeBlock(_part, offset) == grid, "Merge failed");
        }

        private void Start()
        {
            _planet = ClusterPlansTest.FindPlanet();
            _planets = new GameDirectorWorld(null);
            var player = new object();
            var guest = new Scrapyard.Engine.Reports.ReportPeer(Guid.NewGuid());
            var access = new SelectionAccess(() => 1, () => true, id => player, id => id == 1 || id == 2, id => guest);
            _second = access.Guest(2, guest.Key);
            _owner = access.Local();
            var world = new SelectionWorld(access, _planets, ScrapyardSession.Content);
            _service = new SelectionService(world, ScrapyardSession.Content, new ClusterTable());
            _draft = new GroundDraft(world, () => world.Allowed(_owner), xml => _groundCopy += xml);
            _ground = new GroundService(_service, world.GroundAt,
                new Scrapyard.Engine.Settings.WorldSettings { SamplesPerTick = 3 })
            {
                Completed = (id, reply) => _reply = reply,
                Invalidated = (id, trial, revision, cause) => { _lost = cause; _draft.Lost(trial, revision, cause); }
            };
            MatrixD site = Site(0);
            Plate("parent", site, 35, 2, true);
            Plate("ground-base", Site(1), 35, 2, true);
            Plate("air", site, 225, 1, false);
            Plate("terminals", Site(4), 35, 6, true);
            Names(Site(5));
            Faces(Site(6));
            Doorway(Site(7));
            Plate("bed", site, 10, 4, true);
            Plate("gear", site, 10.55, 0, false);
            _gear = (IMyLandingGear)_grids["gear"].GetCubeBlock(Vector3I.Zero).FatBlock;
            _gear.AutoLock = true;
            MatrixD station = Site(2);
            Vehicle(station, "station");
            station.Translation -= station.Forward * 8;
            Vehicle(station, "cart");
            Plate("slope", Site(3), 1.05, 2, false);
            Vehicle(Site(27), "dirt");
            var deck = Site(29);
            Plate("test-deck", deck, 12, 12, true);
            deck.Translation += deck.Up * 12.25;
            Vehicle(deck, "loaded");
            Plate("half", Site(28), -0.20, 6, true);
            Plate("mixed", Site(28), 1.05, 2, false);
        }

        private MatrixD Site(int i)
        {
            var centre = _planet.WorldMatrix.Translation;
            var p = centre + Vector3D.Normalize(new Vector3D(1, Math.Sin(0.06 * i) * 0.07, 0.003 * i)) * _planet.AverageRadius;
            p = _planet.GetClosestSurfacePointGlobal(ref p);
            var up = Vector3D.Normalize(p - centre);
            return MatrixD.CreateWorld(p, Vector3D.Normalize(Vector3D.Cross(up, Vector3D.Up)), up);
        }

        private void Keep(string name, IMyCubeGrid grid)
        {
            _owned.Add(grid);
            _grids.Add(name, grid);
        }

        private void Plate(string name, MatrixD pose, double height, int n, bool stationary)
        {
            Keep(name, CreatePlate(name, pose, height, n, stationary));
        }

        internal static IMyCubeGrid CreatePlate(string name, MatrixD pose, double height, int n, bool stationary)
        {
            var grid = new MyObjectBuilder_CubeGrid {
                GridSizeEnum = MyCubeSize.Small,
                DisplayName = name,
                IsStatic = stationary,
                CreatePhysics = true,
                PersistentFlags = MyPersistentEntityFlags2.InScene | MyPersistentEntityFlags2.CastShadows,
                PositionAndOrientation = new MyPositionAndOrientation(pose.Translation + pose.Up * height, pose.Forward, pose.Up)
            };
            for (int x = name == "half" ? 0 : -n; x <= n; x++)
                for (int z = -n; z <= n; z++)
                    grid.CubeBlocks.Add(Armour(x, 0, z));
            if (name == "ground-base")
            {
                grid.GridSizeEnum = MyCubeSize.Large;
                foreach (var block in grid.CubeBlocks) block.SubtypeName = "LargeBlockArmorBlock";
            }
            if (name == "bed")
            {
                grid.CubeBlocks[0].SubtypeName = "HalfArmorBlock";
                grid.CubeBlocks[grid.CubeBlocks.Count - 1].IntegrityPercent = 0.8f;
            }
            if (name == "terminals")
            {
                for (int x = -6; x < 6; x++)
                    for (int z = -6; z < 6; z++)
                        grid.CubeBlocks.Add(new MyObjectBuilder_LandingGear {
                            SubtypeName = "SmallBlockSmallMagneticPlate", CustomName = "Read me",
                            Min = new Vector3I(x, -1, z),
                            BlockOrientation = new SerializableBlockOrientation(Base6Directions.Direction.Forward, Base6Directions.Direction.Up) });
            }
            if (name == "gear")
            {
                grid.CubeBlocks.Clear();
                grid.CubeBlocks.Add(new MyObjectBuilder_LandingGear { SubtypeName = "SmallBlockSmallMagneticPlate", CustomName = "DeleteThisBlock",
                    BlockOrientation = new SerializableBlockOrientation(Base6Directions.Direction.Forward, Base6Directions.Direction.Up) });
                grid.CubeBlocks.Add(Armour(0, 1, 0));
            }
            MyAPIGateway.Entities.RemapObjectBuilder(grid);
            return (IMyCubeGrid)MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(grid);
        }

        // Unnamed blocks on an armour strip whose first cell stays free for the ray.
        private void Names(MatrixD pose)
        {
            var grid = new MyObjectBuilder_CubeGrid {
                GridSizeEnum = MyCubeSize.Large,
                DisplayName = "names",
                IsStatic = true,
                CreatePhysics = true,
                PersistentFlags = MyPersistentEntityFlags2.InScene | MyPersistentEntityFlags2.CastShadows,
                PositionAndOrientation = new MyPositionAndOrientation(pose.Translation + pose.Up * 35, pose.Forward, pose.Up)
            };
            for (int x = 0; x < 5; x++)
            {
                var floor = Armour(x, 0, 0);
                floor.SubtypeName = "LargeBlockArmorBlock";
                grid.CubeBlocks.Add(floor);
                if (x == 0) continue;
                var block = x < 3 ? (MyObjectBuilder_TerminalBlock)new MyObjectBuilder_CargoContainer { SubtypeName = "LargeBlockSmallContainer" }
                    : new MyObjectBuilder_RemoteControl { SubtypeName = "LargeBlockRemoteControl", IsMainRemoteControl = x == 3 };
                block.Min = new Vector3I(x, 1, 0);
                block.BlockOrientation = new SerializableBlockOrientation(Base6Directions.Direction.Forward, Base6Directions.Direction.Up);
                grid.CubeBlocks.Add(block);
            }
            MyAPIGateway.Entities.RemapObjectBuilder(grid);
            Keep("names", (IMyCubeGrid)MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(grid));
        }

        private static MyObjectBuilder_CubeBlock Armour(int x, int y, int z)
        {
            var b = new MyObjectBuilder_CubeBlock { SubtypeName = "SmallBlockArmorBlock", Min = new Vector3I(x,y,z) };
            b.BlockOrientation = new SerializableBlockOrientation(Base6Directions.Direction.Forward, Base6Directions.Direction.Up);
            return b;
        }

        private void Vehicle(MatrixD pose, string name)
        {
            var source = MyDefinitionManager.Static.GetPrefabDefinition("(NPC-SY) Rail Bridge 1A").CubeGrids;
            var builders = new List<MyObjectBuilder_EntityBase>();
            var baseGrid = (MyObjectBuilder_CubeGrid)source[1].Clone();
            baseGrid.CubeBlocks.RemoveAll(b => b.SubtypeName == null || !b.SubtypeName.StartsWith("OffroadSmallShortSuspension"));
            baseGrid.ConveyorLines = null;
            baseGrid.DisplayName = name;
            baseGrid.Name = null;
            baseGrid.IsStatic = name == "station";
            if (baseGrid.IsStatic)
            {
                // A thin driving deck attached to the same chassis as the live wheel subgrids.
                for (int y = 2; y <= 6; y++) baseGrid.CubeBlocks.Add(Armour(0, y, 4));
                for (int z = 5; z < 12; z++) baseGrid.CubeBlocks.Add(Armour(0, 4, z));
                for (int x = -8; x <= 8; x++)
                    for (int z = 12; z <= 28; z++) baseGrid.CubeBlocks.Add(Armour(x, 4, z));
                pose.Translation -= pose.Up * 0.35;
            }
            baseGrid.LinearVelocity = Vector3.Zero;
            baseGrid.AngularVelocity = Vector3.Zero;
            for (int z=0;z<=8;z++) baseGrid.CubeBlocks.Add(Armour(0,7,z));
            var origin = pose.Translation + pose.Up * (1.9 - 3.5) + pose.Forward * 2;
            baseGrid.PositionAndOrientation = new MyPositionAndOrientation(origin, pose.Forward, pose.Up);
            builders.Add(baseGrid);
            for (int i=0;i<6;i++)
            {
                var wheel = (MyObjectBuilder_CubeGrid)source[i+2].Clone();
                var sign = i%2 == 0 ? -1 : 1;
                double z = i < 2 ? 0 : (i == 2 || i == 4) ? 2 : 4;
                var point = origin + pose.Right * (sign * 1.165) + pose.Up * 3.18 - pose.Forward * z;
                wheel.PositionAndOrientation = new MyPositionAndOrientation(point, -pose.Up, pose.Right * sign);
                if (name == "station" && i == 5) wheel.CubeBlocks.Add(Armour(1, 1, 1));
                wheel.Name = null;
                wheel.DisplayName = "wheel" + i;
                wheel.LinearVelocity = Vector3.Zero;
                wheel.AngularVelocity = Vector3.Zero;
                builders.Add(wheel);
            }
            MyAPIGateway.Entities.RemapObjectBuilderCollection(builders);
            foreach (var builder in builders)
            {
                var grid = (IMyCubeGrid)MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(builder);
                Keep(builder == baseGrid ? name : name + "-" + grid.DisplayName, grid);
            }
        }
    }
}
