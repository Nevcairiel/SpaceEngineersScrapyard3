using System;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public sealed partial class GroundCopyTests
    {
        [Theory]
        [InlineData("burial")]
        [InlineData("slope")]
        [InlineData("rectangle")]
        [InlineData("effective")]
        [InlineData("maxSlope")]
        [InlineData("maxVariation")]
        [InlineData("static")]
        public void SameVerdictAndNearlyEqualBottomCanStillRequireReview(string change)
        {
            if (change is "rectangle" or "effective" or "maxSlope" or "maxVariation") TrackedShed();
            // A level grid at zero offset and burial keeps the same limit when made dynamic.
            if (change == "static") _settings.StaticBurial = 0;
            // Keep the ramp away from the burial threshold so slope is
            // the only rule that changes for that case.
            float offset = change switch { "burial" => -0.505f, "slope" => -0.25f, "static" => 0, _ => -0.5f };
            var before = Inspect(offset: offset);
            Assert.Equal(StandingFailure.None, before.Standing.Code);
            switch (change)
            {
                case "burial": _terrain.Dip = 0.01; break;
                case "slope": _terrain.Ramp = 0.0035; break;
                case "rectangle":
                    _shed.Grids[1].Box = new BoundingBox(new Vector3(0.05f, 0.7f, 0), new Vector3(2.05f, 2, 2));
                    break;
                case "effective": _content.Structures["T/Shed"].GroundOffset -= 0.1f; break;
                case "maxSlope": _content.Structures["T/Shed"].MaxSlope += 1; break;
                case "maxVariation": _content.Structures["T/Shed"].MaxHeightVariation += 1; break;
                case "static": _world.Parent.Grids[0].Data.Static = false; break;
            }
            var after = Run(_draft.Check());
            Assert.Equal(StandingFailure.None, after.Standing.Code);
            Assert.Equal(before.Offset, after.Offset);
            Assert.Equal(before.Standing.Samples, after.Standing.Samples);
            Assert.InRange(Math.Abs(before.Standing.Bottom - after.Standing.Bottom), 0, 0.02);
            if (change == "burial") Assert.NotEqual(before.Standing.Limit, after.Standing.Limit);
            if (change == "slope")
            {
                Assert.Equal(before.Standing.Limit, after.Standing.Limit);
                Assert.InRange(Vector3D.Distance(before.Standing.World.Translation, after.Standing.World.Translation), 0, 0.02);
                Assert.True(Math.Abs(before.Standing.Slope - after.Standing.Slope) > 0.1);
            }
            if (change == "rectangle") Assert.Equal(1, after.Standing.CheckedGrids);
            if (change == "effective") Assert.NotEqual(before.Effective, after.Effective);
            if (change is "maxSlope" or "maxVariation" or "static")
            {
                Assert.Equal(before.Standing.Limit, after.Standing.Limit);
                Assert.Equal(before.Standing.World, after.Standing.World);
                Assert.Equal(before.Standing.CheckedGrids, after.Standing.CheckedGrids);
            }
            Assert.Equal(GroundDecision.Review, after.Decision);
            Assert.True(_draft.Receive(after, true));
            Assert.True(_draft.Review);
            Assert.Empty(_copies);
        }

        [Theory]
        [InlineData("together", true)]
        [InlineData("relative", false)]
        [InlineData("spin", false)]
        [InlineData("turn", false)]
        [InlineData("reference", false)]
        [InlineData("corner", false)]
        [InlineData("footprint", false)]
        public void RigidArmMustRemainStillInWorldAndRelativeToChassis(string change, bool valid)
        {
            var chassis = _world.Parent.Grids[0];
            chassis.Data.Static = false;
            var arm = SupportTests.Grid(2, 1).Grids[0];
            arm.World = MatrixD.CreateTranslation(1, 0.5, 1);
            // A small turn at the pivot displaces a distant corner beyond 2 cm.
            if (change is "corner" or "footprint") arm.Data.Blocks[0].Min = new Vector3I(40, 0, 0);
            _world.Parent.Grids.Add(arm);
            Inspect();
            switch (change)
            {
                case "together":
                case "relative":
                    chassis.World.Translation += Vector3D.Right * 0.015;
                    arm.World.Translation += Vector3D.Right * (change == "relative" ? -0.015 : 0.015);
                    break;
                case "turn":
                    // Each joint turns less than the limit but the tip grid exceeds it in world space.
                    chassis.World = MatrixD.CreateRotationY(0.001);
                    arm.World = MatrixD.CreateRotationY(0.002) * arm.World;
                    break;
                case "spin": arm.Angular = Vector3D.Up * 0.05; break;
                case "reference": chassis.Linear = Vector3D.Right; break;
                case "corner": arm.World = MatrixD.CreateRotationY(0.0015) * arm.World; break;
                case "footprint": chassis.World = MatrixD.CreateRotationY(0.0015); break;
            }
            // Check the two observers independently of the server's loss callback.
            SelectionLoss loss = SelectionLoss.None;
            _ground.Invalidated = (_, _, _, cause) => loss = cause;
            _draft.Observe();
            _ground.Update();
            Assert.Equal(valid, _draft.Visible);
            Assert.Equal(valid ? SelectionLoss.None : SelectionLoss.Moved, loss);
        }

        [Theory]
        [InlineData(SelectionLoss.Closed)]
        [InlineData(SelectionLoss.Moved)]
        public void LossOfOldTrialDoesNotCancelReplacementInspect(SelectionLoss cause)
        {
            var first = Inspect();
            for (int i = 0; i < 16; i++) _ground.Update();
            var next = _draft.Inspect(_ray);
            _draft.Lost(first.Trial, first.Revision, cause);
            Assert.True(_draft.Pending);
            Assert.False(_draft.Visible);
            if (cause == SelectionLoss.Closed) Assert.Null(_draft.View);
            Assert.True(_draft.Receive(Run(next), true));
            Assert.True(_draft.Visible);
            Assert.NotEqual(first.Trial, _draft.View.Trial);
        }

        [Fact]
        public void RefreshAtSettledPoseSurvivesMotionNoticeForPriorRevision()
        {
            var first = Inspect();
            var grid = _world.Parent.Grids[0];
            grid.World.Translation += Vector3D.Right;
            var request = _draft.Check();
            Assert.Equal(GroundAction.Refresh, request.Value.Action);
            var fresh = Run(request);
            _draft.Lost(first.Trial, first.Revision, SelectionLoss.Moved);
            Assert.True(_draft.Receive(fresh, true));
            Assert.True(_draft.Visible);
            Assert.True(_draft.Review);
            Assert.Empty(_copies);
        }

        [Fact]
        public void PresentingAHiddenStaleViewCannotClearReview()
        {
            Inspect();
            _draft.ObservationGap();
            var reply = Run(_draft.Check());
            _world.Parent.Grids[0].World = MatrixD.CreateTranslation(1, 0, 0);
            _draft.Observe();
            _world.Parent.Grids[0].World = MatrixD.Identity;
            Assert.False(_draft.Receive(reply, true));
            var stale = Run(_draft.Check());
            Assert.Equal(GroundStatus.Stale, stale.Status);
            Assert.True(_draft.Receive(stale, true));
            Assert.True(_draft.Review);
            Assert.False(_draft.Visible);
            _draft.Presented(_draft.View);
            Assert.True(_draft.Review);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RejectedPlacementBecomingValidNeedsReviewEvenIfServerApproves(bool wrongApproval)
        {
            TrackedShed();
            var box = _shed.Box;
            box.Min.Y = 0.01f;
            _shed.Box = box;
            var first = Inspect(offset: -0.75f);
            Assert.Equal(StandingFailure.SmallGrid, first.Standing.Code);
            Assert.Equal(GroundDecision.Rejected, _draft.Decision);

            box.Min.Y = 0;
            _shed.Box = box;
            var request = _draft.Check();
            Assert.Equal(GroundAction.Copy, request.Value.Action);
            var answer = Run(request);
            Assert.Equal(StandingFailure.None, answer.Standing.Code);
            if (wrongApproval)
                typeof(GroundReply).GetProperty(nameof(GroundReply.Decision)).SetValue(answer, GroundDecision.Verified);
            else
                Assert.Equal(GroundDecision.Review, answer.Decision);
            Assert.True(_draft.Receive(answer, true));
            Assert.Equal(GroundDecision.Review, _draft.Decision);
            Assert.True(_draft.Review);
            Assert.Null(_draft.Check());
            Assert.Empty(_copies);

            _draft.Presented(_draft.View);
            Assert.Empty(_copies);
            var next = _draft.Check();
            Assert.Equal(GroundAction.Copy, next.Value.Action);
            Assert.True(_draft.Receive(Run(next), true));
            Assert.Equal("GroundOffset=\"-0.75\"", Assert.Single(_copies));
        }

        [Fact]
        public void StaleCopyRequiresPresentationBeforeAnotherPress()
        {
            // The server published a revision, but the delivery guard threw.
            bool fail = false;
            _draft = new GroundDraft(_world, () => fail ? throw new InvalidOperationException() : true, _copies.Add);
            Inspect();
            var held = Run(_draft.Check());
            fail = true;
            Assert.Throws<InvalidOperationException>(() => _draft.Receive(held, true));
            fail = false;
            Assert.False(_draft.Receive(held, true));
            var stale = Run(_draft.Check());
            Assert.Equal(GroundStatus.Stale, stale.Status);
            Assert.True(_draft.Receive(stale, true));
            Assert.True(_draft.Review);
            Assert.Null(_draft.Check());
            Assert.Empty(_copies);
            _draft.Presented(_draft.View);
            Assert.True(_draft.Receive(Run(_draft.Check()), true));
            Assert.Single(_copies);
        }

        [Theory]
        [InlineData(nameof(GroundReply.Action), GroundAction.Adjust)]
        [InlineData(nameof(GroundReply.ExpectedRevision), 0L)]
        [InlineData(nameof(GroundReply.Offset), -1.25f)]
        public void WrongCopyCorrelationDiscardsTheEntireReply(string field, object value)
        {
            Inspect();
            var before = _draft.View;
            var reply = Run(_draft.Check());
            Assert.Equal(GroundDecision.Verified, reply.Decision);
            typeof(GroundReply).GetProperty(field).SetValue(reply, value);
            Assert.False(_draft.Receive(reply, true));
            Assert.Same(before, _draft.View);
            Assert.True(_draft.NeedsRefresh);
            Assert.Empty(_copies);
        }

        [Fact]
        public void OldBindingCanFailBetweenLastUpdateAndCopyDelivery()
        {
            Inspect();
            var reply = Run(_draft.Check());
            _world.Bindings[0].Current = false;
            Assert.False(_draft.Receive(reply, true));
            Assert.False(_draft.Visible);
            Assert.Empty(_copies);
        }

        [Theory]
        [InlineData(998)]
        [InlineData(999)]
        public void WideTyreGapRequiresBothDecks(long lost)
        {
            var wheel = Wheel();
            wheel.Data.Large = true;
            wheel.World = MatrixD.CreateRotationZ(Math.PI / 2) * wheel.World;
            _world.Gap = 0.02;
            _world.DeckEdge = wheel.World.Translation.X + 0.2;
            _world.Floors[998] = new GroundBody { World = MatrixD.Identity };
            var reply = Inspect();
            Assert.Equal(2, reply.Wheels.Samples);
            Assert.NotNull(_draft.Marker(0).Gap);
            _world.Floors.Remove(lost);
            _draft.Observe();
            Assert.Null(_draft.Marker(0));
            Assert.True(_draft.Visible);
        }

        [Fact]
        public void StaticWheelMustKeepItsOwnBoxEvenInsideTheChassis()
        {
            var wheel = Wheel();
            _world.Parent.Grids[0].Data.Static = true;
            Inspect();
            wheel.World = MatrixD.CreateRotationY(0.7) * wheel.World;
            _draft.Observe();
            Assert.False(_draft.Visible);
        }

        [Theory]
        [InlineData(0.002)]
        [InlineData(-0.001)]
        public void AxleTiltMustStayWithinBothAbsoluteAndRelativeLimits(double wheelTilt)
        {
            var wheel = Wheel();
            Inspect();
            _world.Parent.Grids[0].World = MatrixD.CreateRotationX(0.001);
            wheel.World = MatrixD.CreateRotationX(wheelTilt) * wheel.World;
            _draft.Observe();
            Assert.False(_draft.Visible);
        }

        [Fact]
        public void AbsoluteHubDriftCannotHideBehindChassisDrift()
        {
            var wheel = Wheel();
            Inspect();
            _world.Parent.Grids[0].World.Translation += Vector3D.Right * 0.012;
            wheel.World.Translation += Vector3D.Right * 0.024;
            _draft.Observe();
            Assert.False(_draft.Visible);
        }

        [Fact]
        public void HubNearOppositeEndsOfToleranceCanOutrunItsMarker()
        {
            var wheel = Wheel();
            Inspect();
            wheel.World.Translation += Vector3D.Right * 0.015;
            Assert.True(_draft.Receive(Run(_draft.Check()), true));
            Assert.Single(_copies);
            Assert.NotNull(_draft.Marker(0));
            wheel.World.Translation -= Vector3D.Right * 0.03;
            _draft.Observe();
            Assert.True(_draft.Visible);
            Assert.Null(_draft.Marker(0));
        }

        [Fact]
        public void MotionAtSurveyTimePreventsPublication()
        {
            Inspect();
            var grid = _world.Parent.Grids[0];
            _world.OnDown = () => grid.World.Translation += Vector3D.Right;
            var reply = Run(_draft.Check());
            Assert.Equal(GroundStatus.Failed, reply.Status);
            Assert.False(_draft.Receive(reply, true));
            Assert.Empty(_copies);
        }

        [Fact]
        public void DifferentHitOnTheSameGroupInvalidatesCopy()
        {
            Wheel();
            Inspect();
            var reply = Run(_draft.Check());
            var alternate = _world.Parent.Grids[0].Id;
            Assert.NotEqual(alternate, reply.Identity.Hit);
            // The local service shares its immutable identity with the client.
            // Recreate it independently as a guest would on receipt.
            _world.Parent.Hit = alternate;
            Assert.Null(LivePiece.Resolve(_world.Parent, null, _content, new Scrapyard.Engine.Tracking.ClusterTable(),
                out var other));
            typeof(GroundReply).GetProperty("Identity").SetValue(reply, other);
            Assert.False(_draft.Receive(reply, true));
            Assert.Empty(_copies);
        }

        [Fact]
        public void RestingTreadDoesNotDependOnDeckBelowHub()
        {
            var wheel = Wheel();
            wheel.Data.Large = true;
            wheel.World = MatrixD.CreateRotationZ(Math.PI / 2) * wheel.World;
            _world.Gap = 0.02;
            _world.DeckEdge = wheel.World.Translation.X + 0.2;
            _world.OuterGap = 0;
            _world.Floors[998] = new GroundBody { World = MatrixD.Identity };
            Inspect();
            Assert.Equal(998, _draft.Marker(0).Hit.Value.Id);
            _world.Floors.Remove(999);
            _draft.Observe();
            Assert.NotNull(_draft.Marker(0));
            _world.Floors.Clear();
            _draft.Observe();
            Assert.Null(_draft.Marker(0));
        }

        [Fact]
        public void InconsistentFitDisablesLocalStepsEvenWithVerifiedCopy()
        {
            var old = Inspect();
            _terrain.Height = 0.25;
            for (int i = 0; i < 16; i++) _ground.Update();
            Inspect();
            var reply = Run(_draft.Check());
            Assert.Equal(GroundDecision.Verified, reply.Decision);
            // Simulate an old fit arriving alongside the current server verdict.
            typeof(GroundReply).GetProperty("Fit").SetValue(reply, old.Fit);
            Assert.True(_draft.Receive(reply, true));
            Assert.False(_draft.Local);
            Assert.True(_draft.Review);
            Assert.Empty(_copies);
            Assert.True(_draft.Adjust(1, false, out var adjustment));
            Assert.Equal(GroundAction.Adjust, adjustment.Value.Action);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void MissingOrMovingSupportAtPublicationHidesOnlyTheMarker(bool missing)
        {
            Wheel();
            if (missing) _world.Floors.Clear();
            else _world.Floors[999] = new GroundBody { World = MatrixD.Identity, Linear = Vector3D.Right };
            var reply = Inspect();
            Assert.True(reply.Wheels.Incomplete);
            Assert.NotNull(Assert.Single(reply.Wheels.Readings).Hit);
            Assert.Null(_draft.Marker(0));
            Assert.True(_draft.Receive(Run(_draft.Check()), true));
            Assert.Single(_copies);
        }
    }
}
