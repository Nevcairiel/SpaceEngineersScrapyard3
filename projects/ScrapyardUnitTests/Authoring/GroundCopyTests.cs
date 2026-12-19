using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Settings;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public sealed partial class GroundCopyTests : SelectionTestBase
    {
        private sealed class Terrain : FakeTerrain
        {
            public double Height, Ramp, Dip;
            public override Vector3D UpAt(Vector3D p) => Vector3D.Up;
            protected override Vector3D Surface(Vector3D p) =>
                new(p.X, Height + p.X * Ramp - (p.X > 1 && p.Z > 1 ? Dip : 0), p.Z);
        }

        private readonly Terrain _terrain = new();
        private readonly WorldSettings _settings = new();
        private readonly PlanetGround _planet;
        private GroundService _ground;
        private GroundDraft _draft;
        private GroundReply _reply;
        private bool _allow = true;
        private Action<string> _sink;

        public GroundCopyTests()
        {
            _planet = new PlanetGround { Id = 91, Centre = new Vector3D(0, -60000, 0), Terrain = _terrain };
            _world.Parent = _world.Target;
            _world.Parent.Grids[0].Data.Large = _world.Parent.Grids[0].Data.Static = true;
            _sink = _copies.Add;
            Start(_service);
        }

        private void Start(SelectionService service)
        {
            _draft = new GroundDraft(_world, () => _allow, value => _sink(value));
            _ground = new GroundService(service, _ => _planet, _settings)
            {
                Completed = (_, r) => _reply = r,
                Invalidated = (_, trial, rev, cause) => _draft.Lost(trial, rev, cause),
                Fault = ex => throw ex
            };
        }

        private GroundReply Run(GroundRequest? request)
        {
            _reply = null;
            var admitted = _ground.Submit(_local, request.Value);
            if (admitted.Status != GroundStatus.Queued) return admitted;
            for (int i = 0; i < 600 && _ground.Waiting > 0; i++) _ground.Update();
            Assert.NotNull(_reply);
            return _reply;
        }

        private GroundReply Inspect(bool local = true, float offset = -1.5f)
        {
            var reply = Run(_draft.Inspect(_ray, offset));
            Assert.True(_draft.Receive(reply, local), reply.Error);
            Assert.True(_draft.Visible);
            return reply;
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void FreshCheckAllowsExactlyOneWriteAtTheDisplayedOffset(bool local)
        {
            Inspect(local);
            Assert.True(_draft.Adjust(1, false, out var adjustment));
            if (adjustment.HasValue) Assert.True(_draft.Receive(Run(adjustment), false));
            var answer = Run(_draft.Check());
            Assert.Equal(GroundDecision.Verified, answer.Decision);
            _sink = text =>
            {
                _copies.Add(text);
                Assert.False(_draft.Receive(answer, local));
            };
            Assert.True(_draft.Receive(answer, local));
            Assert.False(_draft.Receive(answer, local));
            Assert.Equal("GroundOffset=\"-1.25\"", Assert.Single(_copies));
            Assert.True(_draft.Current(_draft.View));
            Assert.Equal(22, _terrain.Calls);
            Assert.True(_draft.Adjust(1, true, out _));
        }

        [Fact]
        public void ThrowingClipboardCannotReuseAPermission()
        {
            Inspect();
            var answer = Run(_draft.Check());
            _sink = text => { _copies.Add(text); throw new InvalidOperationException(); };
            Assert.Throws<InvalidOperationException>(() => _draft.Receive(answer, true));
            Assert.False(_draft.Receive(answer, true));
            Assert.Single(_copies);
            Assert.False(_draft.Pending);
        }

        [Theory]
        [InlineData("surface")]
        [InlineData("burial")]
        [InlineData("planet")]
        [InlineData("limit")]
        [InlineData("client")]
        [InlineData("samples")]
        [InlineData("grids")]
        public void ChangeRequiresPresentationAndAnotherPress(string change)
        {
            var original = Inspect();
            var before = _draft.View;
            switch (change)
            {
                case "surface": _terrain.Height = 0.1; break;
                case "burial": _settings.StaticBurial += 0.001f; break;
                case "planet": _planet.Terrain = new FlatTerrain(); break;
                case "limit": _settings.StaticBurial = 2; break;
                case "client":
                case "samples":
                case "grids":
                    // Simulate a locally displayed prediction that disagrees
                    // with a valid server result, even after server approval.
                    var wrong = before.Standing;
                    if (change == "samples") wrong.Samples++;
                    else if (change == "grids") wrong.CheckedGrids++;
                    else wrong.Bottom -= 0.03;
                    typeof(GroundPrediction).GetField("Standing").SetValue(before, wrong);
                    break;
            }
            var answer = Run(_draft.Check());
            bool clientOnly = change is "client" or "samples" or "grids";
            Assert.Equal(clientOnly ? GroundDecision.Verified : GroundDecision.Review, answer.Decision);
            Assert.True(_draft.Receive(answer, true));
            Assert.True(_draft.Review);
            Assert.Equal(GroundDecision.Review, _draft.Decision);
            Assert.Empty(_copies);
            Assert.True(_draft.View.Revision > original.Revision);
            _draft.Presented(before);
            Assert.Null(_draft.Check());
            _draft.Presented(_draft.View);
            Assert.True(_draft.Receive(Run(_draft.Check()), true));
            Assert.Equal("GroundOffset=\"-1.5\"", Assert.Single(_copies));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AdjustmentCannotBypassAnUnseenReplacement(bool local)
        {
            Inspect(local);
            _terrain.Height = 0.1;
            Assert.True(_draft.Receive(Run(_draft.Check()), local));
            Assert.True(_draft.Review);
            var prior = _draft.View;
            Assert.True(_draft.Adjust(1, false, out var adjustment));
            if (adjustment.HasValue) Assert.True(_draft.Receive(Run(adjustment), local));
            _draft.Presented(prior);
            Assert.Null(_draft.Check());
            Assert.Empty(_copies);
            _draft.Presented(_draft.View);
            Assert.True(_draft.Receive(Run(_draft.Check()), local));
            Assert.Equal("GroundOffset=\"-1.25\"", Assert.Single(_copies));
        }

        [Fact]
        public void AcceptedJitterNeverMovesTheMotionAnchor()
        {
            Inspect();
            _terrain.Height = 0.004;
            var grid = _world.Parent.Grids[0];
            grid.World = MatrixD.CreateTranslation(0.012, 0, 0);
            Assert.True(_draft.Receive(Run(_draft.Check()), true));
            Assert.Single(_copies);
            grid.World = MatrixD.CreateTranslation(0.024, 0, 0);
            _draft.Observe();
            Assert.False(_draft.Visible);
            Assert.True(_draft.NeedsRefresh);
            grid.World = MatrixD.Identity;
            _draft.Observe();
            var refresh = _draft.Check();
            Assert.Equal(GroundAction.Refresh, refresh.Value.Action);
            Assert.True(_draft.Receive(Run(refresh), true));
            Assert.True(_draft.Review);
            Assert.Single(_copies);
        }

        [Theory]
        [InlineData("move")]
        [InlineData("missing")]
        [InlineData("binding")]
        [InlineData("access")]
        [InlineData("clear")]
        [InlineData("cancel")]
        public void NeverDeliverAnUnsafeSuccess(string cause)
        {
            Inspect();
            var old = _draft.View;
            var answer = Run(_draft.Check());
            Assert.Equal(GroundDecision.Verified, answer.Decision);
            var grid = _world.Parent.Grids[0];
            switch (cause)
            {
                case "move": grid.World = MatrixD.CreateTranslation(0, 0.021, 0); break;
                case "missing": _world.MissingBody = true; break;
                case "binding": _world.Bindings.Single().Current = false; break;
                case "access": _allow = false; break;
                case "clear": _draft.Clear(); break;
                case "cancel": _draft.Cancel(); break;
            }
            _draft.Update(false, false, out _);
            _world.MissingBody = false;
            grid.World = MatrixD.Identity;
            Assert.False(_draft.Receive(answer, true));
            Assert.Empty(_copies);
            if (cause == "access") Assert.False(_draft.Visible);
            if (cause == "clear") Assert.Null(_draft.View);
            else Assert.Same(old, _draft.View);
            Assert.False(_draft.Pending);
            _draft.Lose();
            Assert.All(_world.Bindings, b => Assert.Equal(1, b.Stops));
        }

        [Theory]
        [InlineData(0.02, true)]
        [InlineData(0.020001, false)]
        public void PositionLimitIsInclusive(double distance, bool visible)
        {
            Inspect();
            _world.Parent.Grids[0].World = MatrixD.CreateTranslation(distance, 0, 0);
            _draft.Observe();
            Assert.Equal(visible, _draft.Visible);
        }

        [Theory]
        [InlineData(false, 0.00174, true)]
        [InlineData(false, 0.00176, false)]
        [InlineData(true, 0.00174, true)]
        [InlineData(true, 0.00176, false)]
        public void ReferenceTurnHasItsOwnLimit(bool roll, double radians, bool visible)
        {
            _world.Parent = _world.Target = SupportTests.Grid(1, 1);
            Inspect();
            // Roll leaves Forward unchanged, yaw leaves Up unchanged.
            _world.Parent.Grids[0].World = roll ? MatrixD.CreateRotationZ(radians) : MatrixD.CreateRotationY(radians);
            _draft.Observe();
            Assert.Equal(visible, _draft.Visible);
        }

        [Fact]
        public void ServerAlsoRefusesDirectRefreshWhileMoving()
        {
            var first = Inspect();
            var grid = _world.Parent.Grids[0];
            grid.World.Translation += Vector3D.Right;
            grid.Linear = Vector3D.Right;
            _ground.Update();
            Assert.True(_draft.NeedsRefresh);
            Assert.Null(_draft.Check());

            var reply = _ground.Submit(_local, new GroundRequest
            {
                Action = GroundAction.Refresh, Number = first.Number + 1,
                Trial = first.Trial, Revision = first.Revision, Offset = first.Offset
            });
            Assert.Equal(GroundStatus.Failed, reply.Status);
            Assert.Equal(0, _ground.Waiting);
            Assert.Empty(_copies);
        }

        [Fact]
        public void AGapRequiresRefreshAndMotionDuringRefreshCancelsIt()
        {
            var first = Inspect();
            _draft.ObservationGap();
            Assert.False(_draft.Visible);
            Assert.Equal(1, _world.Bindings.Single().Stops);
            var refresh = _draft.Check();
            Assert.Equal(GroundAction.Refresh, refresh.Value.Action);
            var reply = Run(refresh);
            Assert.False(_draft.Visible);
            _world.Parent.Grids[0].World = MatrixD.CreateTranslation(1, 0, 0);
            _draft.Observe();
            _world.Parent.Grids[0].World = MatrixD.Identity;
            Assert.False(_draft.Receive(reply, true));
            Assert.False(_draft.Visible);
            Assert.All(_world.Bindings, b => Assert.Equal(1, b.Stops));
            var stale = Run(_draft.Check());
            Assert.Equal(GroundStatus.Stale, stale.Status);
            Assert.True(_draft.Receive(stale, true));
            Assert.True(_draft.NeedsRefresh);
            Assert.False(_draft.Visible);
            Assert.Equal(first.Trial, _draft.View.Trial);
            Assert.Empty(_copies);
        }

        [Fact]
        public void ServerObservesRoundTripEvenWithoutClientNotification()
        {
            Inspect();
            _ground.Invalidated = null;
            var grid = _world.Parent.Grids[0];
            grid.World = MatrixD.CreateTranslation(1, 0, 0);
            _ground.Update();
            grid.World = MatrixD.Identity;
            _ground.Update();
            var answer = Run(_draft.Check());
            Assert.Equal(GroundDecision.Review, answer.Decision);
            Assert.True(_draft.Receive(answer, true));
            Assert.Empty(_copies);
            Assert.True(_draft.Review);
        }

        [Fact]
        public void RejectMovementDuringSamplingWithoutPublishing()
        {
            _settings.SamplesPerTick = 1;
            Inspect();
            _reply = null;
            Assert.Equal(GroundStatus.Queued, _ground.Submit(_local, _draft.Check().Value).Status);
            _ground.Update();
            _world.Parent.Grids[0].World = MatrixD.CreateTranslation(0, 0, 0.021);
            _ground.Update();
            _world.Parent.Grids[0].World = MatrixD.Identity;
            Assert.Equal(0, _ground.Waiting);
            Assert.False(_draft.Visible);
            Assert.Equal(GroundStatus.Failed, _reply.Status);
            Assert.False(_draft.Receive(_reply, true));
            Assert.Empty(_copies);
        }

        [Theory]
        [InlineData(GroundAction.Inspect)]
        [InlineData(GroundAction.Copy)]
        [InlineData(GroundAction.Refresh)]
        public void MotionNoticeCanOvertakeItsOwnReply(GroundAction action)
        {
            if (action != GroundAction.Inspect) Inspect();
            if (action == GroundAction.Refresh) _draft.ObservationGap();
            var reply = Run(action == GroundAction.Inspect ? _draft.Inspect(_ray) : _draft.Check());
            Assert.Equal(action, reply.Action);
            var grid = _world.Parent.Grids[0];
            grid.World = MatrixD.CreateTranslation(1, 0, 0);
            _ground.Update();
            grid.World = MatrixD.Identity;
            _ground.Update();
            Assert.False(_draft.Receive(reply, true));
            Assert.False(_draft.Visible);
            Assert.False(_draft.Pending);
            Assert.Empty(_copies);
            if (action != GroundAction.Copy) return;

            var stale = Run(_draft.Check());
            Assert.Equal(GroundStatus.Stale, stale.Status);
            Assert.False(stale.Reusable);
            Assert.Null(stale.Fit);
            Assert.True(_draft.Receive(stale, true));
            Assert.False(_draft.Visible);
            Assert.True(_draft.Receive(Run(_draft.Check()), true));
            Assert.True(_draft.Visible);
            Assert.Null(_draft.Check());
            Assert.Empty(_copies);
            _draft.Presented(_draft.View);
            Assert.True(_draft.Receive(Run(_draft.Check()), true));
            Assert.Single(_copies);
        }

        [Fact]
        public void RevocationOvertakingCopyRetiresTheTrial()
        {
            Inspect();
            var answer = Run(_draft.Check());
            _ground.Revoke(_local.Id);
            Assert.False(_draft.Receive(answer, true));
            Assert.Null(_draft.View);
            Assert.Empty(_copies);
        }

        [Fact]
        public void CancellationStillObservesTheCurrentFrame()
        {
            Inspect();
            var grid = _world.Parent.Grids[0];
            grid.World = MatrixD.CreateTranslation(1, 0, 0);
            _draft.Update(true, true, out _);
            grid.World = MatrixD.Identity;
            _draft.Observe();
            Assert.False(_draft.Visible);
            Assert.True(_draft.NeedsRefresh);
        }

        [Fact]
        public void PendingRefreshWatchesLiveWheelGeometryAtItsNewPose()
        {
            var wheel = Wheel();
            wheel.World.Translation = new Vector3D(15, 0, 0);
            Inspect();
            wheel.World.Translation += Vector3D.Right;
            _draft.Observe();
            var reply = Run(_draft.Check());
            Assert.Equal(GroundAction.Refresh, reply.Action);
            var start = wheel.World;
            wheel.World = MatrixD.CreateRotationY(0.7) * start;
            _draft.Observe();
            wheel.World = start;
            Assert.False(_draft.Receive(reply, true));
            Assert.False(_draft.Visible);
        }

        [Fact]
        public void GapDependsOnTheDeckThatWasMeasured()
        {
            var wheel = Wheel();
            wheel.World = MatrixD.CreateRotationZ(Math.PI / 2) * wheel.World;
            _world.Gap = 0.02;
            var reply = Inspect();
            Assert.NotNull(reply.Wheels.Readings.Single().Gap);
            Assert.NotNull(_draft.Marker(0));
            _world.Floors.Clear();
            _draft.Observe();
            Assert.Null(_draft.Marker(0));
            Assert.True(_draft.Visible);
        }

        [Fact]
        public void ReplacedAndDelayedLossCannotRetireAnotherSelection()
        {
            var first = Inspect();
            for (int i = 0; i < 16; i++) _ground.Update();
            var next = Inspect();
            _draft.Lost(first.Trial, first.Revision, SelectionLoss.Closed);
            _draft.Lost(next.Trial, first.Revision, SelectionLoss.Split);
            Assert.True(_draft.Visible);
            Assert.Equal(next.Trial, _draft.View.Trial);
            _draft.Lost(next.Trial, next.Revision, SelectionLoss.TrackingEnded);
            Assert.Null(_draft.View);
            Assert.All(_world.Bindings, b => Assert.Equal(1, b.Stops));
        }

        private LiveGrid Wheel()
        {
            _world.Parent.Grids[0].Data.Static = false;
            var wheel = SupportTests.Grid(2, 1).Grids[0];
            var block = wheel.Data.Blocks.Single();
            block.Type = "Wheel";
            wheel.Wheels.Add(block.Min);
            wheel.World = MatrixD.CreateTranslation(2, 0, 2);
            _world.Parent.Grids.Add(wheel);
            _world.Parent.Hit = wheel.Id;
            _world.Floors[999] = new GroundBody { World = MatrixD.Identity };
            return wheel;
        }

        [Theory]
        [InlineData("hub")]
        [InlineData("tilt")]
        [InlineData("sideways")]
        [InlineData("missing")]
        [InlineData("relative")]
        public void AllowOnlyVerifiedAxleSpinWithAStationaryHub(string change)
        {
            var wheel = Wheel();
            wheel.Angular = Vector3D.Up * 2;
            Inspect();
            wheel.World = MatrixD.CreateRotationY(1.2) * wheel.World;
            _draft.Observe();
            Assert.True(_draft.Visible);
            Assert.True(_draft.Receive(Run(_draft.Check()), true));
            Assert.Single(_copies);
            switch (change)
            {
                case "hub": wheel.World.Translation += Vector3D.Right * 0.021; break;
                case "tilt": wheel.World = MatrixD.CreateRotationX(0.002) * wheel.World; break;
                case "sideways": wheel.Angular += Vector3D.Right * 0.02; break;
                case "missing": wheel.Wheels.Clear(); break;
                case "relative":
                    _world.Parent.Grids[0].World.Translation += Vector3D.Right * 0.011;
                    wheel.World.Translation -= Vector3D.Right * 0.011;
                    break;
            }
            _draft.Observe();
            Assert.False(_draft.Visible);
            Assert.True(_draft.NeedsRefresh);
        }

        [Fact]
        public void RotationThatChangesTheLiveFootprintInvalidatesEvenWithAFixedHub()
        {
            var wheel = Wheel();
            wheel.World.Translation = new Vector3D(15, 0, 0);
            Inspect();
            wheel.World = MatrixD.CreateRotationY(0.7) * wheel.World;
            _draft.Observe();
            Assert.False(_draft.Visible);
        }

        [Theory]
        [InlineData("gone")]
        [InlineData("shift")]
        [InlineData("speed")]
        [InlineData("turn")]
        public void LosingSupportHidesOnlyItsMarkersUntilNextSurvey(string change)
        {
            Wheel();
            // The deck can rotate within angular tolerance while a distant
            // contact point on it moves by more than two centimetres.
            var floor = new GroundBody { World = MatrixD.CreateTranslation(50, 0, 0) };
            _world.Floors[999] = floor;
            var reply = Inspect();
            Assert.NotNull(reply.Wheels.Readings.Single().Hit);
            Assert.NotNull(_draft.Marker(0));
            var changed = floor;
            if (change == "shift") changed.World.Translation += Vector3D.Up * 0.021;
            if (change == "speed") changed.Linear = Vector3D.Right;
            if (change == "turn") changed.World = MatrixD.CreateRotationY(0.001) * floor.World;
            if (change == "gone") _world.Floors.Clear();
            else _world.Floors[999] = changed;
            _draft.Observe();
            _world.Floors[999] = floor;
            _draft.Observe();
            Assert.Null(_draft.Marker(0));
            Assert.True(_draft.Visible);
            Assert.False(_draft.NeedsRefresh);
            Assert.True(_draft.Receive(Run(_draft.Check()), true));
            Assert.NotNull(_draft.Marker(0));
            Assert.Single(_copies);
        }

        private void TrackedShed()
        {
            Start(Warehouse());
            _world.Parent = _world.Target = Member(10);
            // The other component still participates in the original placement.
            var box = _shed.Box;
            box.Min.Y = 0;
            _shed.Box = box;
            var small = _shed.Grids[1];
            small.Large = false;
            small.Box = new BoundingBox(new Vector3(0, 0.7f, 0), new Vector3(2));
        }

        [Fact]
        public void ChangedGridMinimumCanChangeTheVerdictInsidePoseTolerance()
        {
            TrackedShed();
            var first = Inspect(true, -0.75f);
            var box = _shed.Box;
            Assert.Equal(StandingFailure.None, first.Standing.Code);
            box.Min.Y = 0.01f;
            _shed.Box = box;
            var reject = Run(_draft.Check());
            Assert.Equal(GroundDecision.Rejected, reject.Decision);
            Assert.Equal(StandingFailure.SmallGrid, reject.Standing.Code);
            Assert.True(_draft.Receive(reject, true));
            Assert.Empty(_copies);
            Assert.Equal(StandingFailure.None, first.Fit.Evaluate(-0.75f, out _).Code);
            Assert.True(_draft.Adjust(1, false, out var adjustment));
            if (adjustment.HasValue) Assert.True(_draft.Receive(Run(adjustment), true));
            Assert.Equal(StandingFailure.None, _draft.View.Standing.Code);
            Assert.Null(_draft.Check());
            _draft.Presented(_draft.View);
            Assert.True(_draft.Receive(Run(_draft.Check()), true));
            Assert.Equal("GroundOffset=\"-0.5\"", Assert.Single(_copies));
        }

        [Fact]
        public void LocalEvaluationFaultRequiresAFullRefresh()
        {
            var initial = Inspect();
            typeof(StandingFit).GetField("_grids", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(initial.Fit, null);
            Assert.True(_draft.Adjust(1, false, out var request));
            Assert.Equal(GroundAction.Refresh, request.Value.Action);
            Assert.False(_draft.Local);
            Assert.True(_draft.Receive(Run(request), true));
            Assert.True(_draft.Local);
            Assert.Empty(_copies);
        }
    }
}
