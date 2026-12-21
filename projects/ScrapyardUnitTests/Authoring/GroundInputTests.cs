using System;
using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Reports;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public sealed partial class GroundDeliveryTests
    {
        private GroundInput Input => _ground.Input;
        private static ToolButtons Wheel(int delta = 0, bool shift = false)
            => new() { WheelDelta = delta, UnitsPerNotch = 120, Shift = shift };

        private void Show(bool shift = false)
        {
            var buttons = Wheel(0, shift);
            Input.Presented(Input.Capture(buttons));
            Input.Sample(buttons);
        }

        private void GroundClick(ToolButtons buttons)
        {
            Show(buttons.Shift);
            Input.Sample(buttons);
            _ground.Update();
        }

        private void WheelInput(int notches)
        {
            Show();
            Input.Sample(Wheel(notches * 120));
            _ground.Update();
        }

        private void MeasureCommand(string tail)
        {
            bool broadcast = true;
            _input.Entered("/sy measure " + tail, ref broadcast);
            Assert.False(broadcast);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void MalformedGroundDoesNotCancelInspect(bool direct)
        {
            Start(direct);
            Enter();
            Enter(" 1,5");
            Assert.True(Draft.Pending);
            DeliverGround();
            Assert.True(Draft.Visible);
        }

        [Theory]
        [InlineData("parent")]
        [InlineData("clear")]
        [InlineData("fixed")]
        public void ValidMeasureCancelsHandheldInspect(string command)
        {
            Start();
            GroundClick(Left);
            Assert.True(Draft.Pending);
            var late = AnswerGround();
            MeasureCommand(command);
            Assert.False(Draft.Pending);
            _ground.Receive(late, true);
            Assert.Null(Draft.View);
            Assert.Empty(_copies);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HandheldCannotInterruptTypedInspect(bool left)
        {
            Start();
            Enter();
            GroundClick(left ? Left : Right);
            Input.Sample(Wheel(120));
            _ground.Update();
            Assert.True(Draft.Pending);
            Assert.Single(_sent);
        }

        [Fact]
        public void NeutralSampleCannotEraseEarlierNotches()
        {
            Inspect();
            Draft.SampleWheel(2, false);
            Draft.SampleWheel(-1, false);
            Draft.SampleWheel(0, false);
            Draft.Update(true, false, out var next);
            Assert.Null(next);
            Assert.Equal(-1.25f, Draft.View.Offset);
        }

        private void Link(bool direct = false, int tools = 2, SelectionService service = null)
        {
            Start(direct, service);
            _tool = new ToolControls(_client, () => _focus, tools > 1);
            _input.BindAuthoring(_ground, _client, _reports);
            _client.Update();
        }

        private void Switch()
        {
            _tool.Presented(true);
            _tool.Sample(default);
            _tool.Sample(new ToolButtons { Reload = true, NewReload = true });
            _client.Update();
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void SingleToolSessionDoesNotOfferGround(bool direct)
        {
            Link(direct, 1);
            Enter();
            DeliverGround();
            Assert.False(_tool.Switching);
            Switch();
            Assert.Equal(AuthorTool.Measure, _tool.Active);
            GroundClick(Left);
            WheelInput(2);
            Assert.False(Draft.Pending);
            Assert.Equal(Draft.View.Effective, Draft.View.Offset);
            Assert.Empty(_copies);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TypedGroundBlocksMeasureAndSwitchingUntilSettled(bool direct)
        {
            Link(direct);
            Enter();
            Switch();
            Assert.Equal(AuthorTool.Measure, _tool.Active);
            Assert.True(_tool.Waiting);
            Press(Left);
            Assert.Equal(1, _pictures);
            DeliverGround();
            Assert.False(_tool.Waiting);
            Assert.Equal(AuthorTool.Ground, _tool.Active);
            Switch();
            Assert.Equal(AuthorTool.Measure, _tool.Active);
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void LatestSuccessfulAimedCommandWinsBeforeEquip(bool measureFirst, bool lateFirst)
        {
            Link();
            _focus.Visible = false;
            byte[] ground, measure;
            if (measureFirst)
            {
                measure = ReplyTo("measure parent");
                Enter();
                ground = AnswerGround();
            }
            else
            {
                Enter();
                ground = AnswerGround();
                measure = ReplyTo("measure parent");
            }
            if (measureFirst == lateFirst) _ground.Receive(ground, true);
            _client.Receive(measure, true);
            if (measureFirst != lateFirst) _ground.Receive(ground, true);
            Assert.True(Draft.Visible);
            Assert.NotNull(_client.From);
            var winner = measureFirst ? AuthorTool.Ground : AuthorTool.Measure;
            var other = measureFirst ? AuthorTool.Measure : AuthorTool.Ground;
            Assert.Equal(winner, _tool.Active);
            _focus.Visible = true;
            Switch();
            Assert.Equal(other, _tool.Active);
            _ground.Receive(ground, true);
            _client.Receive(measure, true);
            Assert.Equal(other, _tool.Active);
        }

        [Fact]
        public void NewerFailedMeasureLeavesEarlierGroundChoiceEligible()
        {
            Link();
            Enter();
            var ground = AnswerGround();
            _missing = true;
            MeasureCommand("parent");
            _ground.Receive(ground, true);
            Assert.Equal(AuthorTool.Ground, _tool.Active);
        }

        [Fact]
        public void TypedCopyReviewBringsGroundForwardWithoutPickingAgain()
        {
            Link();
            Enter();
            DeliverGround();
            Switch();
            Assert.Equal(AuthorTool.Measure, _tool.Active);
            Enter(" copy");
            AnswerGround();
            _ground.Cancel();
            Enter(" copy");
            DeliverGround();
            Assert.Equal(AuthorTool.Ground, _tool.Active);
            Assert.Equal(1, _pictures);
            Assert.Empty(_copies);
        }

        [Fact]
        public void GroundInspectWithdrawsHandheldChildEvenIfItRepliesBeforeGround()
        {
            Link();
            Deliver("measure parent");
            var parent = _client.From;
            _world.Target = SupportTests.Grid(2);
            _tool.Presented(true);
            Press(Left);
            Assert.Equal(ToolPending.Child, _client.Pending);
            var child = Answer();
            Enter();
            Assert.Equal(ToolPending.None, _client.Pending);
            _client.Receive(child, true);
            Assert.Same(parent, _client.From);
            Assert.Empty(_copies);
            Assert.Null(_client.Last);
        }

        [Fact]
        public void MeasurePickStillRunsOnItsEligibleTickAfterGroundInput()
        {
            Link(true);
            _tool.Presented(true);
            Press(Left);
            Assert.Equal(1, _pictures);
            Assert.NotNull(_client.From);
            _world.Target = SupportTests.Grid(2);
            for (int i = 1; i <= ToolControls.PickSpacing; i++)
            {
                _tool.Sample(default);
                _tool.Sample(Left);
                _ground.Update();
                _host.Update();
                Assert.Equal(1, _pictures);
                _client.Update();
                _server.Update();
                Assert.Equal(i == ToolControls.PickSpacing ? 2 : 1, _pictures);
            }
            Assert.Single(_copies);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PlainCancelThenShiftBeatsDeliveryAndNeverClears(bool direct)
        {
            Inspect(direct);
            GroundClick(Left);
            Assert.True(Draft.Pending);
            byte[] answer = null;
            if (direct) Tick();
            else answer = AnswerGround();
            int sent = _sent.Count;
            Show();
            Input.Sample(Right);
            Input.Sample(Wheel(0, true));
            Assert.Equal(sent, _sent.Count);
            if (!direct) _ground.Receive(answer, true);
            Tick(16);
            Assert.Empty(_copies);
            Assert.False(Draft.Pending);
            Assert.True(Draft.NeedsRefresh);
            Assert.Equal(-1.5f, Draft.View.Offset);
            if (!direct) Assert.Equal(GroundAction.Cancel, GroundWire.Read(_sent.Last(), Connection).Request.Action);
        }

        [Theory]
        [InlineData("body")]
        [InlineData("item")]
        [InlineData("shift")]
        [InlineData("binding")]
        [InlineData("draw")]
        [InlineData("roundtrip")]
        [InlineData("change")]
        [InlineData("wheel")]
        [InlineData("stop")]
        public void ChangedContextDropsSampledCopy(string change)
        {
            Inspect();
            Show();
            Input.Sample(Left);
            switch (change)
            {
                case "body": _focus.Body = new object(); break;
                case "item": _focus.Item = new object(); break;
                case "shift": Input.Sample(Wheel(0, true)); break;
                case "binding": Input.Sample(new ToolButtons { BindingRevision = 1 }); break;
                case "draw": Input.Presented(null); break;
                case "roundtrip":
                    Draft.Adjust(-1, false, out _);
                    goto case "change";
                case "change": Draft.Adjust(1, false, out _); break;
                case "wheel": Input.Sample(Wheel(120)); break;
                case "stop": Input.Hide(); break;
            }
            _ground.Update();
            Assert.False(Draft.Pending);
            Assert.Single(_sent);
            Assert.Equal(change == "change" ? -1.25f : -1.5f, Draft.View.Offset);
        }

        [Fact]
        public void HeldShiftRightNeverTurnsIntoClearOnRelease()
        {
            Inspect();
            Show(true);
            Input.Sample(new ToolButtons { Shift = true, Right = true, NewRight = true });
            Input.Sample(Right);
            _ground.Update();
            Assert.Equal(-1.5f, Draft.View.Offset);
            Input.Presented(Input.Capture(default));
            Input.Sample(Right);
            _ground.Update();
            Assert.NotNull(Draft.View);
            GroundClick(Right);
            Assert.Null(Draft.View);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void FeedbackExpiresOnSimulationTicks(bool failed)
        {
            Inspect();
            _clipboardError = failed;
            GroundClick(Left);
            DeliverGround();
            Tick((failed ? 300 : 180) - 1);
            Assert.Equal(failed, _ground.ErrorCaption != null);
            Assert.Equal(!failed, _ground.Sent);
            Tick();
            Assert.Null(_ground.ErrorCaption);
            Assert.False(_ground.Sent);
        }

        [Fact]
        public void ObservationFaultLatchesEvenAfterAccessReturns()
        {
            Inspect();
            _onAccess = () => throw new InvalidOperationException();
            Assert.Throws<InvalidOperationException>(() => _ground.Update());
            _onAccess = null;
            Tick();
            Assert.True(Draft.NeedsRefresh);
            Assert.False(Draft.Visible);
            Enter(" copy");
            Assert.Equal(GroundAction.Refresh, GroundWire.Read(_sent.Last(), Connection).Request.Action);
        }
        private byte[] PendingWheel()
        {
            _world.Target = GroundWireTests.PacketGroup(64, 128);
            Start();
            Enter(" -1.5");
            DeliverGround();
            Assert.False(Draft.Local);
            WheelInput(1);
            Assert.True(Draft.Pending);
            var ticket = _sent.Last();
            _host.Receive(9, false, 7, ticket);
            for (int i = 0; i < 16; i++) _host.Update();
            Assert.Equal(2, _answers.Count);
            return _answers.Last();
        }

        [Theory]
        [InlineData("before")]
        [InlineData("both")]
        [InlineData("miss")]
        [InlineData("cancel")]
        [InlineData("measure")]
        [InlineData("syntax")]
        [InlineData("stop")]
        [InlineData("reset")]
        public void HandoffNeedsFreshSampleAndRemainsCancellable(string change)
        {
            var reply = PendingWheel();
            Show();
            Input.Sample(Wheel(120));
            _ground.Receive(reply, true);
            Assert.Equal(-1.25f, Draft.View.Offset);
            Assert.True(Draft.Pending);
            if (change == "both") Input.Sample(Wheel(120));
            _ground.Update();
            if (change == "both")
            {
                Assert.Equal(-0.75f, GroundWire.Read(_sent[2], Connection).Request.Offset);
                return;
            }
            Assert.Equal(2, _sent.Count);
            Assert.True(Draft.Pending);
            Assert.Equal(-1, Draft.Requested);
            if (change == "cancel") Input.Sample(Right);
            else if (change == "stop") Input.Hide();
            else if (change == "measure") MeasureCommand("clear");
            else if (change == "reset") Input.Sample(new ToolButtons { WheelReset = true });
            else if (change != "miss")
            {
                if (change == "syntax") Enter(" typo");
                Input.Sample(Wheel());
            }
            _ground.Update();
            if (change is "before" or "syntax")
            {
                Assert.Equal(3, _sent.Count);
                Assert.Equal(-1, GroundWire.Read(_sent[2], Connection).Request.Offset);
            }
            else
            {
                Assert.False(Draft.Pending);
                Assert.Equal(2, _sent.Count(GroundWire.Family));
                Assert.Equal(-1.25f, Draft.View.Offset);
            }
        }

        [Theory]
        [InlineData("ground")]
        [InlineData("measure")]
        [InlineData("valid")]
        [InlineData("chat")]
        public void OnlyTakeoverOrChatCancelsPendingHandheldAdjustment(string action)
        {
            var reply = PendingWheel();
            if (action == "ground") Enter(" invalid");
            if (action == "measure") MeasureCommand("invalid");
            if (action == "valid") MeasureCommand("parent");
            if (action == "chat") { _focus.Typing = true; _ground.Update(); }
            bool valid = action is "ground" or "measure";
            Assert.Equal(valid, Draft.Pending);
            _ground.Receive(reply, true);
            Assert.Equal(valid ? -1.25f : -1.5f, Draft.View.Offset);
            Assert.Equal(!valid, Draft.NeedsRefresh);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void BadCommandPreservesHandheldRefresh(bool same)
        {
            Inspect();
            Draft.RequireRefresh();
            GroundClick(Left);
            Assert.Equal(GroundAction.Refresh, GroundWire.Read(_sent.Last(), Connection).Request.Action);
            if (same) Enter(" bad");
            else MeasureCommand("bad");
            Assert.True(Draft.Pending);
            DeliverGround();
            Assert.True(Draft.Review);
            Assert.True(Draft.Visible);
            Input.Presented(null);
            Assert.True(Draft.Review);
            Show();
            Assert.False(Draft.Review);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ShiftRightAndWheelCannotChangePendingCopy(bool direct)
        {
            Inspect(direct);
            GroundClick(Left);
            Show(true);
            Input.Sample(new ToolButtons { Shift = true, Right = true, NewRight = true });
            Input.Sample(Wheel(-120, true));
            _ground.Update();
            Assert.True(Draft.Pending);
            DeliverGround();
            Assert.Equal("GroundOffset=\"-1.5\"", Assert.Single(_copies));
        }

        [Fact]
        public void PartialNotchesCarryOnceAndBurstDropsExcess()
        {
            Inspect();
            Show();
            Input.Sample(Wheel(60));
            _ground.Update();
            Assert.Equal(-1.5f, Draft.View.Offset);
            Input.Sample(Wheel(60));
            _ground.Update();
            Assert.Equal(-1.25f, Draft.View.Offset);
            Show();
            Input.Sample(Wheel(-1200));
            Input.Sample(Wheel(120));
            _ground.Update();
            Assert.Equal(-3.25f, Draft.View.Offset);
            Assert.Contains("eight", _ground.ErrorCaption);
            Tick(3);
            Assert.Equal(-3.25f, Draft.View.Offset);
            Assert.Single(_sent);
        }

        [Theory]
        [InlineData("shift")]
        [InlineData("lost")]
        [InlineData("conflict")]
        [InlineData("reset")]
        public void InvalidatedFractionCannotResume(string cause)
        {
            Inspect();
            Show();
            Input.Sample(Wheel(90));
            _ground.Update();
            if (cause == "shift") Show(true);
            else if (cause == "lost") _ground.Update();
            else if (cause == "conflict") Input.Sample(new ToolButtons { Conflict = true });
            else Input.Sample(new ToolButtons { WheelReset = true });
            _ground.Update();
            Show();
            Input.Sample(Wheel(30));
            _ground.Update();
            Assert.Equal(-1.5f, Draft.View.Offset);
        }

        [Fact]
        public void PauseDiscardsBothSampledWheelAndFraction()
        {
            Link();
            Enter(" -1.5");
            DeliverGround();
            _tool.Presented(true);
            Show();
            _tool.Sample(Wheel(210));
            _tool.Stop();
            _ground.Update();
            _client.Update();
            Assert.Equal(-1.5f, Draft.View.Offset);
            _tool.Presented(true);
            Show();
            _tool.Sample(Wheel(30));
            _ground.Update();
            Assert.Equal(-1.5f, Draft.View.Offset);
        }

        [Fact]
        public void ConsecutiveServerWheelSamplesDoNotRequireNeutralBetweenSteps()
        {
            PendingWheel();
            Input.Presented(Input.Capture(Wheel()));
            Input.Sample(Wheel(120));
            _ground.Update();
            Assert.Equal(-1, Draft.Requested);
        }

        [Fact]
        public void WheelAndClickInOneBatchCannotActInEitherOrder()
        {
            Inspect();
            Show();
            Input.Sample(Wheel(-120));
            Input.Sample(Left);
            _ground.Update();
            Assert.False(Draft.Pending);
            Assert.Equal(-1.5f, Draft.View.Offset);
            Assert.Single(_sent);
        }

        [Fact]
        public void PendingTypedMeasureBlocksGroundButtonsAndWheel()
        {
            Link();
            Enter(" -1.5");
            DeliverGround();
            var answer = ReplyTo("measure parent");
            Assert.True(_tool.Waiting);
            GroundClick(Right);
            WheelInput(1);
            Assert.Equal(-1.5f, Draft.View.Offset);
            _client.Receive(answer, true);
            Assert.Equal(AuthorTool.Measure, _tool.Active);
        }

        [Fact]
        public void HostCancelOnCompletionTickWithdrawsBeforeDirectCallback()
        {
            Inspect(true);
            GroundClick(Left);
            Show();
            int completed = 0;
            var publish = _serviceGround.Completed;
            _serviceGround.Completed = (id, reply) =>
            {
                completed++;
                Input.Sample(Right);
                publish(id, reply);
            };
            // Keep sampling while waiting. A missed update deliberately
            // disarms the button until another neutral sample.
            for (int i = 0; i < 16; i++)
            {
                Input.Sample(Wheel());
                Tick();
            }
            Assert.Equal(1, completed);
            Assert.Empty(_copies);
            Assert.True(Draft.NeedsRefresh);
            Assert.False(Draft.Pending);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void CompletedDrawCannotRestoreCopyAfterAnInterruption(bool typing)
        {
            Link();
            Enter();
            DeliverGround();
            _tool.Presented(true);
            Show();
            _tool.Sample(Left);
            _ground.Update();
            var reply = AnswerGround();
            if (typing)
            {
                _focus.Typing = true;
                _tool.Sample(default);
                _focus.Typing = false;
            }
            else _tool.Presented(false);
            _tool.Presented(true);
            Show();
            _ground.Receive(reply, true);
            _ground.Update();
            Assert.Empty(_copies);
            Assert.True(Draft.NeedsRefresh);
        }

        [Fact]
        public void HandheldParentMayFinishQuietlyDuringGroundInspect()
        {
            Link();
            _tool.Presented(true);
            Press(Left);
            Assert.Equal(ToolPending.From, _client.Pending);
            var parent = Answer();
            Tick(MeasureServer.PickWindow);
            Enter();
            DeliverGround();
            Assert.Equal(AuthorTool.Ground, _tool.Active);
            _client.Receive(parent, true);
            Assert.NotNull(_client.From);
            Assert.Equal(AuthorTool.Ground, _tool.Active);
            Assert.Empty(_copies);
        }

        [Fact]
        public void ShiftChangesStepSizeWithoutReplayingFractionOrLosingWholeSteps()
        {
            Inspect();
            Show();
            Input.Sample(Wheel(210));
            Input.Presented(Input.Capture(Wheel(0, true)));
            Input.Sample(Wheel(-120, true));
            _ground.Update();
            Assert.Equal(-1.26f, Draft.View.Offset);
            Assert.Single(_sent);
        }

        [Fact]
        public void SwitchAwayAndBackInvalidatesEarlierPanel()
        {
            Link();
            Enter();
            DeliverGround();
            var old = Input.Capture(default);
            Switch();
            Assert.Equal(AuthorTool.Measure, _tool.Active);
            Switch();
            Assert.Equal(AuthorTool.Ground, _tool.Active);
            Input.Presented(old);
            Input.Sample(default);
            Input.Sample(Left);
            _ground.Update();
            Assert.False(Draft.Pending);
            Assert.Single(_sent);
        }

        [Fact]
        public void ReloadCannotTakeOverDuringServerAdjustmentHandoff()
        {
            _world.Target = GroundWireTests.PacketGroup(64, 128);
            Link();
            Enter(" -1.5");
            DeliverGround();
            _tool.Presented(true);
            WheelInput(1);
            _host.Receive(9, false, 7, _sent.Last());
            for (int i = 0; i < 16; i++) _host.Update();
            Show();
            _tool.Sample(Wheel(120));
            _ground.Receive(_answers.Last(), true);
            _ground.Update();
            Assert.True(Draft.Pending);
            Switch();
            Assert.Equal(AuthorTool.Ground, _tool.Active);
            Assert.Equal(2, _sent.Count);
        }

        [Fact]
        public void SessionChangeWhileGuestCopyPendingRetiresBothTools()
        {
            Link();
            Enter();
            DeliverGround();
            GroundClick(Left);
            var bytes = AnswerGround();
            _world.Visitor = new object();
            _client.Update();
            _ground.Update();
            _ground.Receive(bytes, true);
            Assert.Equal(AuthorTool.Measure, _tool.Active);
            Assert.Null(Draft.View);
            Assert.Empty(_copies);
        }

        [Fact]
        public void HiddenCaptureCannotClearReviewAfterFocusReturns()
        {
            Inspect();
            Draft.RequireRefresh();
            GroundClick(Left);
            DeliverGround();
            Assert.True(Draft.Review);
            _focus.Visible = false;
            var hidden = Input.Capture(default);
            _focus.Visible = true;
            Input.Presented(hidden);
            Assert.True(Draft.Review);
            Show();
            Assert.False(Draft.Review);
        }

        [Fact]
        public void GroundChoiceSurvivesFirstMeasureUpdate()
        {
            Start();
            _tool = new ToolControls(_client, () => _focus);
            _input.BindAuthoring(_ground, _client, _reports);
            Enter();
            _client.Update();
            DeliverGround();
            Assert.Equal(AuthorTool.Ground, _tool.Active);
        }

        [Fact]
        public void CancelRemainsAvailableAcrossPendingRedraw()
        {
            var reply = PendingWheel();
            Show();
            Input.Sample(Wheel(120));
            _ground.Update();
            _ground.Receive(reply, true);
            Input.Presented(Input.Capture(Wheel()));
            Input.Sample(Right);
            _ground.Update();
            Assert.False(Draft.Pending);
            Assert.Equal(2, _sent.Count);
        }

        [Fact]
        public void ReversalStillValidatesRejectedIntermediateOffset()
        {
            Start();
            Enter(" 100000");
            DeliverGround();
            var before = Draft.View;
            Assert.NotNull(before);
            Show(true);
            Input.Sample(Wheel(120, true));
            Input.Sample(Wheel(-120, true));
            _ground.Update();
            Assert.Same(before, Draft.View);
            Assert.NotNull(_ground.ErrorCaption);
        }

        [Fact]
        public void ChangedFocusRejectsQueuedWheel()
        {
            Inspect();
            Show();
            Input.Sample(Wheel(120));
            _focus.Body = new object();
            _ground.Update();
            Assert.Equal(-1.5f, Draft.View.Offset);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void FailedMeasureClipboardCannotClaimThePanel(bool fail)
        {
            Link();
            Deliver("measure parent");
            Enter();
            DeliverGround();
            Assert.Equal(AuthorTool.Ground, _tool.Active);
            _world.Target = SupportTests.Grid(2);
            _clipboardError = fail;
            Deliver("measure fixed");
            Assert.Equal(fail ? AuthorTool.Ground : AuthorTool.Measure, _tool.Active);
            Assert.Equal(fail ? 0 : 1, _copies.Count);
        }

        [Theory]
        [InlineData("/sy content")]
        [InlineData("/sy ground typo")]
        [InlineData("/sy debug maybe")]
        public void NewerCommandWithdrawsSampledCopyBeforeItCanDispatch(string text)
        {
            Link();
            Enter(" -1.5");
            DeliverGround();
            _tool.Presented(true);
            Show();
            _tool.Sample(Left);
            bool broadcast = true;
            _input.Entered(text, ref broadcast);
            Assert.False(broadcast);
            if (text == "/sy content")
            {
                var report = ReportWire.Read(_reportData.Last(), Connection);
                _reports.Receive(ReportWire.Part(report, new byte[] { 65 }, 0), true);
                Assert.Equal("A", Assert.Single(_copies));
            }
            _ground.Update();
            Assert.False(Draft.Pending);
            Assert.Single(_sent);
            Assert.Equal(-1.5f, Draft.View.Offset);
            Assert.False(Draft.NeedsRefresh);
            Assert.DoesNotContain(_copies, s => s.StartsWith("GroundOffset"));
            GroundClick(Left);
            DeliverGround();
            Assert.Equal("GroundOffset=\"-1.5\"", _copies.Last());
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void WithdrawalWhileConsumingAppliesOnlyToCopy(bool adjust)
        {
            Inspect();
            Show(adjust);
            var click = Left;
            click.Shift = adjust;
            Input.Sample(click);
            _duringFocus = _ground.CancelCopy;
            _ground.Update();
            Assert.Null(_duringFocus);
            Assert.False(Draft.Pending);
            Assert.Equal(adjust ? -1.25f : -1.5f, Draft.View.Offset);
        }

        [Fact]
        public void MissingSampleDisarmsClicksUntilNeutral()
        {
            Inspect();
            Show();
            _ground.Update();
            _ground.Update();
            Input.Sample(Left);
            _ground.Update();
            Assert.False(Draft.Pending);
            GroundClick(Left);
            Assert.True(Draft.Pending);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void BlockedDeltaConflictsWithClickInEitherOrder(bool wheelFirst)
        {
            Inspect();
            Show();
            var blocked = Wheel(120);
            blocked.WheelBlocked = true;
            Input.Sample(wheelFirst ? blocked : Left);
            Input.Sample(wheelFirst ? Left : blocked);
            _ground.Update();
            Assert.False(Draft.Pending);
            Assert.Equal(-1.5f, Draft.View.Offset);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ScrollCompetesWithInspectEvenWithoutATrial(bool wheelFirst)
        {
            Start();
            Show();
            Input.Sample(wheelFirst ? Wheel(120) : Left);
            Input.Sample(wheelFirst ? Left : Wheel(120));
            _ground.Update();
            Assert.Empty(_sent);
            Assert.Equal(0, _pictures);
        }

        [Fact]
        public void BlockedNeutralCannotArmNextSpin()
        {
            Inspect();
            Show();
            var blocked = Wheel();
            blocked.WheelBlocked = true;
            Input.Sample(blocked);
            _ground.Update();
            Input.Sample(Wheel(120));
            _ground.Update();
            Assert.Equal(-1.5f, Draft.View.Offset);
            WheelInput(1);
            Assert.Equal(-1.25f, Draft.View.Offset);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void CopyConfirmationBelongsToTheCopiedPrediction(bool wheel)
        {
            Inspect();
            GroundClick(Left);
            DeliverGround();
            Assert.True(_ground.Sent);
            if (wheel) WheelInput(1);
            else GroundClick(new ToolButtons { Left = true, NewLeft = true, Shift = true });
            Assert.False(_ground.Sent);
        }

        private byte[] PendingReport(bool multipart = false)
        {
            bool broadcast = true;
            _input.Entered("/sy content", ref broadcast);
            Assert.False(broadcast);
            var report = ReportWire.Read(_reportData.Last(), Connection);
            var text = Enumerable.Repeat((byte)'A', multipart ? ReportWire.Payload + 1 : 1).ToArray();
            if (multipart) _reports.Receive(ReportWire.Part(report, text, 0), true);
            return ReportWire.Part(report, text, multipart ? 1 : 0);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public void GroundCopyRetiresReportBeforeUpdate(bool direct, bool multipart)
        {
            Inspect(direct);
            Show();
            var last = PendingReport(multipart);
            Input.Sample(Left);
            _reports.Receive(last, true);
            Assert.Empty(_copies);
            Assert.Empty(_notifications);
            _ground.Update();
            DeliverGround();
            Assert.Equal("GroundOffset=\"-1.5\"", Assert.Single(_copies));
        }

        [Fact]
        public void ReportStartedDuringGroundFocusOutlivesStaleCopy()
        {
            Inspect();
            Show();
            byte[] last = null;
            _duringFocus = () => last = PendingReport();
            Input.Sample(Left);
            _ground.Update();
            Assert.False(Draft.Pending);
            _reports.Receive(last, true);
            Assert.Equal("A", Assert.Single(_copies));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ReportStartedDuringToolFocusWinsOverCopy(bool ground)
        {
            Start();
            bool request = false;
            byte[] last = null;
            _tool = new ToolControls(_client, () =>
            {
                if (request) { request = false; last = PendingReport(); }
                return _focus;
            });
            _input.BindAuthoring(_ground, _client, _reports);
            _client.Update();
            _tool.Presented(true);
            if (ground)
            {
                Enter(" -1.5");
                DeliverGround();
                _tool.Presented(true);
                Show();
            }
            else Parent();
            _tool.Sample(default);
            int sent = _sent.Count;
            request = true;
            _tool.Sample(Left);
            _client.Update();
            _ground.Update();
            Assert.Equal(sent, _sent.Count);
            _reports.Receive(last, true);
            Assert.Equal("A", Assert.Single(_copies));
        }

        [Theory]
        [InlineData(true, true)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(false, false)]
        public void SampledRefreshCannotRetireAnotherClipboardProducer(bool refresh, bool newerReport)
        {
            Link();
            Enter(" -1.5");
            DeliverGround();
            if (refresh) Draft.RequireRefresh();
            _tool.Presented(true);
            Show();
            if (newerReport) _tool.Sample(Left);
            var last = PendingReport();
            if (!newerReport) _tool.Sample(Left);

            _ground.Update();
            Assert.Equal(refresh || !newerReport, Draft.Pending);
            if (Draft.Pending)
                Assert.Equal(refresh ? GroundAction.Refresh : GroundAction.Copy,
                    GroundWire.Read(_sent.Last(), Connection).Request.Action);
            _reports.Receive(last, true);
            if (Draft.Pending) DeliverGround();
            Assert.Equal(refresh || newerReport ? "A" : "GroundOffset=\"-1.5\"", Assert.Single(_copies));
        }
    }
}
