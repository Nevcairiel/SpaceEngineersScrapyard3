using System;
using System.Linq;
using Scrapyard.Engine.Authoring;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public sealed partial class GroundDeliveryTests
    {
        [Fact]
        public void ConflictBlocksTheRestOfTheBatch()
        {
            Inspect();
            Show();
            Input.Sample(new ToolButtons { Conflict = true });
            Input.Sample(Wheel());
            Input.Sample(Left);
            _ground.Update();
            Assert.False(Draft.Pending);
            Assert.Single(_sent);
        }

        [Fact]
        public void ClickNeedsNeutralAfterTheViewChanged()
        {
            Inspect();
            Show();
            Input.Sample(Wheel(120));
            _ground.Update();
            Assert.Equal(-1.25f, Draft.View.Offset);
            Input.Presented(Input.Capture(Wheel()));
            Input.Sample(Left);
            _ground.Update();
            Assert.False(Draft.Pending);
            GroundClick(Left);
            Assert.True(Draft.Pending);
        }

        [Fact]
        public void CancelNeedsNeutralAfterTheCancelHint()
        {
            Inspect();
            GroundClick(Left);
            Input.Presented(Input.Capture(Wheel()));
            Input.Sample(Right);
            _ground.Update();
            Assert.True(Draft.Pending);
        }

        [Fact]
        public void BothButtonsInOneSampleDoNothing()
        {
            Inspect();
            Show();
            Input.Sample(new ToolButtons { Left = true, NewLeft = true, Right = true, NewRight = true });
            _ground.Update();
            Assert.False(Draft.Pending);
            Assert.NotNull(Draft.View);
        }

        [Fact]
        public void BothButtonsCannotCancel()
        {
            Inspect();
            GroundClick(Left);
            Show();
            Input.Sample(new ToolButtons { Left = true, NewLeft = true, Right = true, NewRight = true });
            _ground.Update();
            Assert.True(Draft.Pending);
        }

        [Fact]
        public void FaultDropsSampledInspect()
        {
            Start();
            Show();
            Input.Sample(Left);
            _onAccess = () => throw new InvalidOperationException();
            Assert.Throws<InvalidOperationException>(() => _ground.Update());
            _onAccess = null;
            _ground.Update();
            Assert.Equal(0, _pictures);
        }

        [Fact]
        public void PlayerChangeDropsSampledInspect()
        {
            Start();
            Show();
            Input.Sample(Left);
            _world.Visitor = new object();
            _ground.Update();
            Assert.Equal(0, _pictures);
        }

        [Fact]
        public void ValidMeasureClearDropsSampledRaise()
        {
            Inspect();
            Show(true);
            Input.Sample(new ToolButtons { Left = true, NewLeft = true, Shift = true });
            MeasureCommand("clear");
            _ground.Update();
            Assert.Equal(-1.5f, Draft.View.Offset);
        }

        [Fact]
        public void SuccessfulTypedCopyDoesNotClaimThePanel()
        {
            Link();
            Enter();
            DeliverGround();
            Switch();
            Assert.Equal(AuthorTool.Measure, _tool.Active);
            Enter(" copy");
            DeliverGround();
            Assert.Single(_copies);
            Assert.Equal(AuthorTool.Measure, _tool.Active);
        }

        [Fact]
        public void BlockedSampleDropsEarlierStepsOfTheBatch()
        {
            Inspect();
            Show();
            Input.Sample(Wheel(120));
            var blocked = Wheel();
            blocked.WheelBlocked = true;
            Input.Sample(blocked);
            _ground.Update();
            Assert.Equal(-1.5f, Draft.View.Offset);
        }

        [Fact]
        public void WheelResetExplainsItself()
        {
            Inspect();
            Show();
            Input.Sample(new ToolButtons { WheelReset = true });
            Assert.Contains("Wheel reset", _ground.ErrorCaption);
        }

        [Fact]
        public void RejectedShiftClickExplainsItselfUntilTheNextAction()
        {
            Start();
            Enter(" 8388608");
            DeliverGround();
            Assert.NotNull(Draft.View);
            GroundClick(new ToolButtons { Left = true, NewLeft = true, Shift = true });
            Assert.Contains("Cannot adjust", _ground.ErrorCaption);
            GroundClick(Left);
            Assert.True(Draft.Pending);
            Assert.Null(_ground.ErrorCaption);
        }

        [Fact]
        public void CopySuccessReplacesAnEarlierError()
        {
            Inspect();
            GroundClick(Left);
            Show();
            Input.Sample(new ToolButtons { WheelReset = true });
            Assert.NotNull(_ground.ErrorCaption);
            DeliverGround();
            Assert.Single(_copies);
            Assert.True(_ground.Sent);
            Assert.Null(_ground.ErrorCaption);
        }

        [Fact]
        public void PlayerChangeClearsFeedback()
        {
            Inspect();
            Show();
            Input.Sample(new ToolButtons { WheelReset = true });
            Assert.NotNull(_ground.ErrorCaption);
            _world.Visitor = new object();
            _ground.Update();
            Assert.Null(_ground.ErrorCaption);
        }

        [Fact]
        public void NewWheelUnitsDiscardTheFraction()
        {
            Inspect();
            Show();
            Input.Sample(Wheel(60));
            _ground.Update();
            Input.Sample(new ToolButtons { WheelDelta = 50, UnitsPerNotch = 100 });
            _ground.Update();
            Assert.Equal(-1.5f, Draft.View.Offset);
        }

        [Fact]
        public void ReplyAfterFaultStaysSilent()
        {
            Inspect();
            GroundClick(Left);
            var late = AnswerWithoutClientTick();
            _onAccess = () => throw new InvalidOperationException();
            Assert.Throws<InvalidOperationException>(() => _ground.Update());
            _onAccess = null;
            _ground.Receive(late, true);
            Assert.Empty(_copies);
            Assert.Null(_ground.ErrorCaption);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void FocusFaultWithdrawsPendingCopy(bool direct)
        {
            Inspect(direct);
            GroundClick(Left);
            Assert.True(Draft.Pending);
            byte[] late = direct ? null : AnswerWithoutClientTick();
            _duringFocus = () => throw new InvalidOperationException();
            Assert.Throws<InvalidOperationException>(() => _ground.Update());
            if (!direct) _ground.Receive(late, true);
            Tick(20);
            Assert.Empty(_copies);
            Assert.False(Draft.Pending);
            Assert.True(Draft.NeedsRefresh);
            Assert.False(Draft.Visible);
        }

        private byte[] AnswerWithoutClientTick()
        {
            int before = _answers.Count;
            _host.Receive(9, false, 7, _sent.Last());
            for (int i = 0; i < 16; i++) { _host.Update(); _server.Update(); }
            return Assert.Single(_answers.Skip(before));
        }

        [Fact]
        public void TypedCopyReviewBeforeFirstEquip()
        {
            Link();
            _focus.Visible = false;
            Enter();
            DeliverGround();
            Assert.Equal(AuthorTool.Ground, _tool.Active);
            Deliver("measure parent");
            Assert.Equal(AuthorTool.Measure, _tool.Active);
            Enter(" copy");
            AnswerGround();
            _ground.Cancel();
            Enter(" copy");
            DeliverGround();
            Assert.Contains("Review before copying", _lines.Last());
            Assert.Equal(AuthorTool.Ground, _tool.Active);
            Assert.Empty(_copies);
        }

        [Fact]
        public void TypedClearCancelsOwnTypedInspect()
        {
            Link();
            Enter();
            var late = AnswerGround();
            Enter(" clear");
            Assert.False(Draft.Pending);
            _ground.Receive(late, true);
            Assert.Null(Draft.View);
            Assert.Equal(AuthorTool.Measure, _tool.Active);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TwoButtonEdgesInOneBatchWithdrawBothPresses(bool leftFirst)
        {
            Inspect();
            Show();
            Input.Sample(leftFirst ? Left : Right);
            Input.Sample(leftFirst ? Right : Left);
            _ground.Update();
            Assert.False(Draft.Pending);
            Assert.NotNull(Draft.View);
            Assert.Single(_sent);
        }

        [Fact]
        public void HeldButtonIsNotASecondPress()
        {
            Inspect();
            Show();
            Input.Sample(Left);
            Input.Sample(new ToolButtons { Left = true });
            _ground.Update();
            Assert.True(Draft.Pending);
            DeliverGround();
            Assert.Single(_copies);
        }

        [Theory]
        [InlineData(1, true)]
        [InlineData(2, true)]
        [InlineData(1, false)]
        [InlineData(2, false)]
        public void MeasureRetainsNeutralButIgnoresPressDuringTypedWait(int tools, bool neutral)
        {
            Link(tools: tools);
            _tool.Presented(true);
            _tool.Sample(default);
            var answer = ReplyTo("measure parent");
            _tool.Sample(neutral ? default : Left);
            _client.Update();
            Assert.Single(_sent);
            _client.Receive(answer, true);
            Assert.NotNull(_client.From);
            _world.Target = SupportTests.Grid(2);
            _tool.Presented(true);
            _tool.Sample(Left);
            _client.Update();
            Assert.Equal(neutral ? 2 : 1, _pictures);
            if (!neutral)
            {
                Press(Left);
                Assert.Equal(2, _pictures);
            }
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void NetZeroBatchKeepsTheSamePredictionWithoutSending(bool server, bool stale)
        {
            if (server) _world.Target = GroundWireTests.PacketGroup(64, 128);
            Start();
            Enter(" -1.5");
            DeliverGround();
            Assert.Equal(!server, Draft.Local);
            if (stale) Draft.RequireRefresh();
            var shown = Draft.View;
            Show();
            Input.Sample(Wheel(120));
            Input.Sample(Wheel(-120));
            _ground.Update();
            Assert.False(Draft.Pending);
            Assert.Same(shown, Draft.View);
            Assert.Equal(stale, Draft.NeedsRefresh);
            Assert.Single(_sent);
            Assert.Null(_ground.ErrorCaption);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AccessLossInSelectRetiresThePressBeforeAccessReturns(bool linked)
        {
            if (linked)
            {
                Link();
                Enter();
                DeliverGround();
                Enter(" clear");
                _tool.Presented(true);
            }
            else Start();
            Assert.Null(Draft.View);
            int pictures = _pictures;
            Show();
            if (linked) _tool.Sample(Left);
            else Input.Sample(Left);
            _world.Denied = true;
            _ground.Update();
            if (linked) _client.Update();
            _world.Denied = false;
            _ground.Update();
            if (linked) _client.Update();
            Assert.Equal(pictures, _pictures);
            Assert.False(Draft.Pending);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void SuccessfulAdjustmentClearsThePreviousError(bool wheel)
        {
            Start();
            Enter(" 100000");
            DeliverGround();
            Show(true);
            Input.Sample(Wheel(120, true));
            _ground.Update();
            Assert.Contains("Cannot adjust", _ground.ErrorCaption);
            if (wheel) WheelInput(1);
            else GroundClick(new ToolButtons { Shift = true, Left = true, NewLeft = true });
            Assert.Equal(100000.25f, Draft.View.Offset);
            Assert.Null(_ground.ErrorCaption);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void MovingGridExplainsWhyAdjustmentCannotRefresh(bool wheel)
        {
            Inspect();
            _world.Parent.Grids[0].Linear = Vector3D.Right;
            _ground.Update();
            Assert.True(Draft.NeedsRefresh);
            if (wheel) WheelInput(1);
            else GroundClick(new ToolButtons { Shift = true, Left = true, NewLeft = true });
            Assert.Contains("Wait for the grid to stop", _ground.ErrorCaption);
            Assert.Equal(-1.5f, Draft.View.Offset);
            Assert.False(Draft.Pending);
            Assert.Single(_sent);
            _world.Parent.Grids[0].Linear = Vector3D.Zero;
            WheelInput(1);
            DeliverGround();
            Assert.Equal(-1.25f, Draft.View.Offset);
            Assert.Null(_ground.ErrorCaption);
        }
    }
}
