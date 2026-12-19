using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Settings;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public sealed class GroundDraftTests : SelectionTestBase
    {
        private readonly GroundDraft _draft;
        private readonly FlatTerrain _terrain = new(10);
        private readonly GroundService _serverGround;
        private readonly List<GroundReply> _results = new();
        private readonly PlanetGround _planet;

        public GroundDraftTests()
        {
            _draft = new GroundDraft(_world, () => !_world.Denied, _copies.Add);
            _planet = new PlanetGround { Id = 12, Terrain = _terrain, Centre = new Vector3D(0, -60000, 0) };
            _world.Parent = _world.Target;
            _world.Target.Grids[0].Data.Static = _world.Target.Grids[0].Data.Large = true;
            _serverGround = new GroundService(_service, _ => _planet, new WorldSettings())
            {
                Completed = (_, r) => _results.Add(r),
                Fault = ex => throw ex
            };
        }

        private GroundReply Answer(GroundRequest? request)
        {
            var admission = _serverGround.Submit(_local, request.Value);
            if (admission.Status != GroundStatus.Queued) return admission;
            for (int i = 0; i < 600 && _serverGround.Waiting != 0; i++) _serverGround.Update();
            Assert.Equal(0, _serverGround.Waiting);
            return _results.Last();
        }

        private GroundPrediction Pick(bool local, float? offset = -1.5f)
        {
            var result = Answer(_draft.Inspect(_ray, offset));
            Assert.True(_draft.Receive(result, local), result.Error);
            Assert.Equal(local, _draft.Local);
            return _draft.View;
        }

        private GroundRequest? Wheel(int steps, bool fine = false)
        {
            _draft.SampleWheel(steps, fine);
            Assert.True(_draft.Update(true, false, out var request));
            return request;
        }

        [Fact]
        public void LocalWheelAndClickUseNoServerOrWorldAndCopyChecksDisplayedOffset()
        {
            var first = Pick(true);
            var counts = (_world.Reads, _world.Gravity, _world.Casts, _terrain.Calls);
            Assert.Null(Wheel(2));
            Assert.Equal(-1, _draft.View.Offset);
            Assert.Equal(-1, _draft.View.Standing.Bottom);
            Assert.Equal(first.Trial, _draft.View.Trial);
            Assert.Equal(first.Revision, _draft.View.Revision);
            Assert.False(_draft.Pending);
            Assert.False(_draft.Current(first));
            Assert.True(_draft.Adjust(-2, false, out var local));
            Assert.Null(local);
            Assert.Equal(first.Offset, _draft.View.Offset);
            Assert.Equal(first.Generation + 2, _draft.View.Generation);
            Assert.False(_draft.Current(first));
            Assert.Null(Wheel(2));
            Assert.Equal(counts, (_world.Reads, _world.Gravity, _world.Casts, _terrain.Calls));
            var copy = _draft.Check().Value;
            Assert.Equal(GroundAction.Copy, copy.Action);
            Assert.Equal(-1, copy.Offset);
            Assert.Equal(first.Revision, copy.Revision);
            Assert.Equal(first.Trial, copy.Trial);
            Assert.True(_draft.Receive(Answer(copy), true));
            Assert.Equal(first.Trial, _draft.View.Trial);
            Assert.True(_draft.View.Revision > first.Revision);
            Assert.Equal(22, _terrain.Calls);
            Assert.Equal("GroundOffset=\"-1\"", GroundOffset.Attribute(_draft.View.Offset));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void DistinguishMaskedNegativeStaticAndBothIgnoredSigns(bool isStatic)
        {
            _world.Target.Grids[0].Data.Static = isStatic;
            Pick(true, 0);
            Assert.Equal(GroundWarning.None, _draft.View.Warning);
            Wheel(-1);
            Assert.Equal(isStatic ? GroundWarning.Burial : GroundWarning.DynamicSink, _draft.View.Warning);
            Assert.Equal(-0.25f, _draft.View.Offset);
            if (isStatic)
            {
                Wheel(2);
                Assert.Equal(GroundWarning.StaticLift, _draft.View.Warning);
            }
            var expected = isStatic ? 0.25f : -0.25f;
            var reply = Answer(_draft.Check());
            Assert.Equal(expected, reply.Offset);
            Assert.True(_draft.Receive(reply, true));
            Assert.Equal(expected, _draft.View.Offset);
            Assert.Equal(isStatic ? -0.5 : 0, _draft.View.Standing.Bottom);
        }

        [Fact]
        public void ADelayedWheelReplyCanOnlyHandOffOneLatestAbsoluteTarget()
        {
            var first = Pick(false);
            var step = Wheel(1);
            Assert.Equal(-1.25f, step.Value.Offset);
            for (int i = 0; i < 21; i++) Assert.Null(Wheel(1, true));
            Assert.Null(Wheel(-2));
            Assert.Equal(-1.54f, _draft.Requested);
            Assert.Same(first, _draft.View);
            Assert.Null(_draft.Check());
            Assert.False(_draft.Adjust(1, false, out _));
            var reply = Answer(step);
            Assert.True(reply.Reused);
            Assert.True(_draft.Receive(reply, false));
            Assert.True(_draft.Pending);
            Assert.Equal(-1.25f, _draft.View.Offset);
            Assert.Null(_draft.Check());
            Assert.Equal(0, _serverGround.Waiting);
            var next = Wheel(0);
            Assert.Equal(-1.54f, next.Value.Offset);
            Assert.Equal(reply.Revision, next.Value.Revision);
            Assert.Equal(step.Value.Number + 1, next.Value.Number);
            Assert.Null(Wheel(0));
            Assert.False(_draft.Receive(reply, false));
            Assert.True(_draft.Receive(Answer(next), false));
            Assert.False(_draft.Pending);
            Assert.Equal(-1.54f, _draft.View.Offset);
            Assert.Equal(11, _terrain.Calls);
        }

        [Theory]
        [InlineData("cancel")]
        [InlineData("miss")]
        [InlineData("hidden")]
        [InlineData("reset")]
        [InlineData("reverse")]
        [InlineData("refresh")]
        [InlineData("mode")]
        public void DiscardTrailingIntent(string cause)
        {
            Pick(false);
            var step = Wheel(1);
            Assert.Null(Wheel(2));
            if (cause == "reverse") Assert.Null(Wheel(-2));
            if (cause == "refresh") _planet.Terrain = new FlatTerrain(10);
            var answer = Answer(step);
            Assert.True(_draft.Receive(answer, cause == "mode"));
            if (cause == "reset") _draft.ResetWheel();
            if (cause == "cancel" || cause == "hidden") _draft.SampleWheel(1, false);
            // A missed sample would discard the target even without the reply guard.
            if (cause == "refresh" || cause == "mode") _draft.SampleWheel(0, false);
            _draft.Update(cause != "hidden", cause == "cancel", out var request);
            Assert.Null(request);
            Assert.False(_draft.Pending);
            Assert.Null(_draft.Requested);
            Assert.Equal(-1.25f, _draft.View.Offset);
            Assert.Equal(cause == "mode", _draft.Local);
            Assert.Equal(cause != "refresh", answer.Reused);
            Assert.Equal(11, _terrain.Calls);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void WheelInputDuringCopyCannotChangeOrQueueADraft(bool local)
        {
            var before = Pick(local);
            var copy = _draft.Check().Value;
            Assert.Equal(GroundAction.Copy, copy.Action);
            _draft.SampleWheel(3, false);
            Assert.False(_draft.Update(true, false, out var request));
            Assert.Null(request);
            Assert.Same(before, _draft.View);
            Assert.Equal(before.Offset, _draft.Requested);
            _draft.SampleWheel(-1, true);
            Assert.True(_draft.Receive(Answer(copy), local));
            _draft.Update(true, false, out var late);
            Assert.Null(late);
            Assert.False(_draft.Pending);
            Assert.Equal(before.Offset, _draft.View.Offset);
        }

        [Fact]
        public void SampleTakenBeforeReplyCannotDispatchAndMayStillBeCancelled()
        {
            Pick(false);
            var step = Wheel(1);
            Assert.Null(Wheel(1));
            _draft.SampleWheel(0, false);
            Assert.True(_draft.Receive(Answer(step), false));
            Assert.True(_draft.Update(true, false, out var early));
            Assert.Null(early);
            Assert.True(_draft.Pending);
            Assert.Null(_draft.Cancel());
            Assert.False(_draft.Pending);
            Assert.Equal(-1.25f, _draft.View.Offset);
        }

        [Fact]
        public void ANotchSampledBeforeDeliveryNeedsAnotherEligibleSampleToSend()
        {
            Pick(false);
            var step = Wheel(1);
            _draft.SampleWheel(2, false);
            Assert.True(_draft.Receive(Answer(step), false));
            Assert.True(_draft.Update(true, false, out var early));
            Assert.Null(early);
            Assert.Equal(-0.75f, _draft.Requested);
            Assert.Equal(-0.75f, Wheel(0).Value.Offset);
        }

        [Fact]
        public void RejectedAdjustmentAdvancesRevisionButDropsTrailingIntent()
        {
            // Zero clears both small grids. The draft stops at the first,
            // so the fresh check has no terrain evidence for the second.
            for (int i = 1; i <= 2; i++)
            {
                var member = SupportTests.Grid(i + 1, 1).Grids.Single();
                member.World = MatrixD.CreateTranslation(0, i, 0);
                _world.Target.Grids.Add(member);
            }
            var first = Pick(false, -1.5f);
            Assert.Equal(StandingFailure.None, first.Standing.Code);
            var step = Wheel(-8);
            Assert.Null(Wheel(1));
            var rejection = Answer(step);
            Assert.Equal(StandingFailure.SmallGrid, rejection.Standing.Code);
            Assert.True(rejection.Reused);
            Assert.True(_draft.Receive(rejection, false));
            Assert.True(_draft.View.Revision > first.Revision);
            Assert.Equal(-3.5f, _draft.View.Offset);
            Assert.False(_draft.Pending);
            var check = _draft.Check();
            var fresh = Answer(check);
            Assert.True(_draft.Receive(fresh, true));
            Assert.False(fresh.Reusable);
            Assert.True(_draft.NeedsRefresh);
            Assert.Equal(GroundAction.Refresh, _draft.Check().Value.Action);
        }

        [Fact]
        public void ServerKeepsOriginalAnchorThroughSmallAdjustments()
        {
            Pick(false);
            _world.Target.Grids[0].World = MatrixD.CreateTranslation(0.015, 0, 0);
            var first = Answer(Wheel(1));
            Assert.True(first.Reused);
            Assert.True(_draft.Receive(first, false));
            _world.Target.Grids[0].World = MatrixD.CreateTranslation(0.03, 0, 0);
            _draft.Observe();
            Assert.False(_draft.Visible);
            var next = Answer(Wheel(1));
            Assert.False(next.Reused);
            Assert.True(_draft.Receive(next, true));
            Assert.True(_draft.Local);
            Assert.Equal(22, _terrain.Calls);
        }

        [Fact]
        public void LostReplyRecoversCurrentRevisionWithoutRepeatingStep()
        {
            var first = Pick(false);
            var step = Wheel(1);
            var lost = Answer(step);
            for (int i = 0; i < GroundService.Deadline; i++)
            {
                _draft.SampleWheel(1, false);
                _draft.Update(true, false, out var retry);
                Assert.Null(retry);
            }
            Assert.False(_draft.Pending);
            Assert.True(_draft.NeedsRefresh);
            Assert.Same(first, _draft.View);
            Assert.False(_draft.Receive(lost, false));
            var check = _draft.Check();
            Assert.Equal(GroundAction.Refresh, check.Value.Action);
            var current = Answer(check);
            Assert.Equal(GroundStatus.Stale, current.Status);
            Assert.True(_draft.Receive(current, true));
            Assert.True(_draft.Local);
            Assert.Equal(lost.Revision, _draft.View.Revision);
            Assert.Equal(-1.25f, _draft.View.Offset);
            Assert.Equal(11, _terrain.Calls);
            Wheel(-1);
            Assert.False(_draft.Receive(current, true));
            Assert.Equal(-1.5f, _draft.View.Offset);
        }

        [Fact]
        public void FailedReplacementRequiresARecheckEvenWithTheOldRevision()
        {
            var first = Pick(true);
            for (int i = 0; i < 16; i++) _serverGround.Update();
            _world.Target = null;
            var failure = Answer(_draft.Inspect(_ray));
            Assert.Equal(GroundStatus.Failed, failure.Status);
            Assert.False(_draft.Receive(failure, true));
            Assert.Same(first, _draft.View);
            Assert.True(_draft.NeedsRefresh);
            var refresh = _draft.Check().Value;
            Assert.Equal(GroundAction.Refresh, refresh.Action);
            var fresh = Answer(refresh);
            Assert.True(_draft.Receive(fresh, true));
            Assert.True(_draft.Current(_draft.View));
            Assert.Equal(first.Trial, fresh.Trial);
            Assert.Equal(22, _terrain.Calls);
        }

        [Fact]
        public void CancellationAndLossRetireOlderReplies()
        {
            Pick(false);
            var step = Wheel(1);
            Assert.Null(Wheel(1));
            var late = Answer(step);
            var cancel = _draft.Cancel();
            Assert.Equal(GroundAction.Cancel, cancel.Value.Action);
            Assert.Equal(step.Value.Number, cancel.Value.CancelNumber);
            Assert.False(_draft.Receive(late, false));
            Assert.True(_draft.NeedsRefresh);
            var resync = Answer(_draft.Check());
            _draft.Lose();
            Assert.False(_draft.Receive(resync, true));
            Assert.Null(_draft.View);
            Assert.Null(_draft.Check());
        }

        [Fact]
        public void BusyAndFailedAdjustmentsLeaveTheVerifiedValueAlone()
        {
            var first = Pick(false);
            var q = Wheel(1);
            Assert.Equal(GroundStatus.Queued, _serverGround.Submit(_local, q.Value).Status);
            // The first request is still queued when cancellation is lost.
            _draft.Cancel();
            var busy = Answer(_draft.Check());
            Assert.Equal(GroundStatus.Busy, busy.Status);
            Assert.False(_draft.Receive(busy, false));
            Assert.True(_draft.NeedsRefresh);
            Assert.Same(first, _draft.View);
            Assert.False(_draft.Pending);
            _serverGround.Update();
            _serverGround.Update();
            Assert.True(_draft.Receive(Answer(_draft.Check()), false));
            var current = _draft.View;
            var step = Wheel(1);
            Assert.Null(Wheel(1));
            _world.Parent.Grids[0].Linear = Vector3D.Right;
            var failed = Answer(step);
            Assert.Equal(GroundStatus.Failed, failed.Status);
            Assert.False(_draft.Receive(failed, false));
            Assert.Same(current, _draft.View);
            Assert.False(_draft.Pending);
            Assert.Null(_draft.Requested);
        }
    }
}
