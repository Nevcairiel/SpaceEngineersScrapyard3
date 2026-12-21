using Scrapyard.Engine.Authoring;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public sealed partial class GroundDeliveryTests
    {
        private void ResumeMeasure()
        {
            _tool.Sample(default);
            _client.Update();
            _tool.Presented(true, null, 0);
        }

        [Theory]
        [InlineData(true, 1)]
        [InlineData(false, 1)]
        [InlineData(true, 2)]
        [InlineData(false, 2)]
        public void NativePreviewSuppressesMeasureUntilRelease(bool direct, int tools)
        {
            Equip(direct, tools);
            _tool.Sample(Left);
            _tool.PasteEntry();
            _client.Update();
            Assert.Equal(0, _pictures);
            Press(Right); // Preview creation can be delayed.
            _tool.PreviewChanged(true);
            Press(Right);
            Press(Left);
            Press(new ToolButtons { Reload = true, NewReload = true });
            Assert.False(_tool.Child);
            Assert.Equal(AuthorTool.Measure, _tool.Active);
            Assert.Equal(0, _pictures);
            _tool.PreviewChanged(false);
            _tool.Sample(Left); // Closing click.
            _client.Update();
            _tool.Sample(new ToolButtons { Left = true });
            _client.Update();
            Assert.Equal(0, _pictures);
            ResumeMeasure();
            Press(Left);
            Assert.Equal(1, _pictures);
        }

        [Fact]
        public void PasteKeepsAnEarlierFromButWithdrawsLateChild()
        {
            Equip(false);
            Press(Left);
            var from = Answer();
            _tool.PreviewChanged(true);
            _client.Receive(from, true);
            Assert.NotNull(_client.From);
            Assert.True(_tool.Child);
            Assert.Equal(MeasureAction.Auto, _tool.Placement);
            var parent = _client.From;
            _tool.PreviewChanged(false);
            Advance(ToolControls.PickSpacing);
            ResumeMeasure();
            Press(new ToolButtons { Shift = true, Right = true, NewRight = true });
            Assert.Equal(MeasureAction.Fixed, _tool.Placement);
            _world.Target = SupportTests.Grid(2);
            Press(Left);
            var child = Answer();
            _tool.PasteEntry();
            _client.Receive(child, true);
            Assert.Empty(_copies);
            Assert.Same(parent, _client.From);
            Assert.Equal(MeasureAction.Fixed, _tool.Placement);
            Assert.True(_tool.Child);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PasteWithdrawsGroundDeliveryBeforeNextSample(bool direct)
        {
            Link(direct);
            Enter(" -1.5");
            DeliverGround();
            GroundClick(Left);
            Assert.True(Draft.Pending);
            var reply = direct ? null : AnswerGround();
            _tool.PreviewChanged(true);
            if (direct) Tick(16);
            else _ground.Receive(reply, true);
            Assert.Empty(_copies);
            Assert.False(_ground.Sent);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void NativeLifetimeBetweenInputsWithdrawsGroundPress(bool adjust)
        {
            Link();
            if (adjust) { Enter(); DeliverGround(); }
            else Switch();
            _tool.Presented(true);
            Show();
            int before = _sent.Count;
            _tool.Sample(Left);
            _tool.PreviewChanged(true);
            _tool.PreviewChanged(false);
            _ground.Update();
            _client.Update();
            Assert.Equal(before, _sent.Count);
            Assert.True(_tool.PasteBlocked);
            _tool.Sample(Left);
            _ground.Update();
            Assert.Equal(before, _sent.Count);
            Assert.Empty(_copies);
        }

        [Fact]
        public void OverlapAndPauseCannotRearmThroughAnotherGrid()
        {
            Equip();
            _tool.PreviewChanged(true);
            _tool.PreviewChanged(true);
            _tool.Stop();
            _tool.PreviewChanged(true); // One remains after removal.
            _client.Update();
            _tool.Presented(true);
            ResumeMeasure();
            Press(Right);
            Assert.False(_tool.Child);
            _tool.PreviewChanged(false);
            _focus.Typing = true;
            _tool.Sample(default);
            _focus.Typing = false;
            _tool.Sample(Right);
            _client.Update();
            Assert.False(_tool.Child);
            ResumeMeasure();
            Press(Right);
            Assert.True(_tool.Child);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void FailedEntryRequiresExplicitDismissal(bool fault)
        {
            Equip();
            _tool.PasteEntry();
            if (fault) _tool.TrackingFault();
            Advance(90);
            ResumeMeasure();
            Press(Right);
            Assert.False(_tool.Child);
            _tool.PasteDismissed();
            _tool.Sample(new ToolButtons { Dismissing = true });
            _tool.Sample(Right);
            _client.Update();
            Assert.False(_tool.Child);
            ResumeMeasure();
            Press(Right);
            Assert.Equal(!fault, _tool.Child);
        }

        [Fact]
        public void ProjectorCannotResolveAnUnrelatedEntry()
        {
            Equip();
            _tool.PreviewStarting();
            _tool.PreviewChanged(false, false);
            ResumeMeasure();
            Press(Right);
            Assert.True(_tool.Child);
            _tool.PasteEntry();
            _tool.PreviewStarting();
            _tool.PreviewChanged(false, false);
            ResumeMeasure();
            Press(Right);
            Assert.True(_tool.Child);
            _tool.PreviewChanged(true);
            _tool.PasteDismissed();
            ResumeMeasure();
            Press(Right);
            Assert.True(_tool.Child);
            _tool.PreviewChanged(false);
            ResumeMeasure();
            Press(Right);
            Assert.False(_tool.Child);
        }

        [Fact]
        public void PasteDoesNotCancelTypedWorkOrLetReloadThrough()
        {
            Link();
            Enter(" -1.5");
            _tool.PasteEntry();
            DeliverGround();
            Assert.True(Draft.Visible);
            Assert.Equal(AuthorTool.Ground, _tool.Active);
            _tool.Presented(true);
            _tool.Sample(default);
            _tool.Sample(new ToolButtons { Reload = true, NewReload = true });
            _client.Update();
            Assert.Equal(AuthorTool.Ground, _tool.Active);
            Enter(" copy");
            DeliverGround();
            Assert.Single(_copies);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void SharedDrawPathOnlyActsAfterNeutralAndFreshPresentation(bool direct)
        {
            Link(direct);
            Switch();
            var b = Wheel();
            _tool.Presented(true, Input.Capture(b), 0);
            _tool.Sample(b);
            _tool.Sample(Left);
            Tick();
            Assert.True(Draft.Pending);
            DeliverGround();
            _tool.Presented(true, Input.Capture(b), 0);
            _tool.Sample(b);
            _tool.Sample(Left);
            _tool.PasteEntry();
            _tool.PreviewChanged(true);
            _tool.PreviewChanged(false);
            Tick();
            Assert.False(Draft.Pending);
            _tool.Sample(b);
            _tool.Presented(true, Input.Capture(b), 0);
            _tool.Sample(b);
            _tool.Sample(Left);
            Tick();
            Assert.True(Draft.Pending);
            DeliverGround();
            Assert.Single(_copies);
        }

        [Fact]
        public void RebindingCannotSwitchOnAnOldHint()
        {
            Link();
            _tool.Presented(true, null, 1);
            _tool.Sample(new ToolButtons { BindingRevision = 1 });
            var edge = new ToolButtons { Reload = true, NewReload = true, BindingRevision = 2 };
            _tool.Sample(edge);
            _client.Update();
            Assert.Equal(AuthorTool.Measure, _tool.Active);
            _tool.Presented(true, null, 2);
            _tool.Sample(new ToolButtons { BindingRevision = 2 });
            _tool.Sample(edge);
            _client.Update();
            Assert.Equal(AuthorTool.Ground, _tool.Active);
        }

        private void GroundFrame(ToolButtons buttons)
        {
            _tool.Sample(buttons);
            _ground.Update();
            _client.Update();
            _tool.Presented(true, Input.Capture(buttons), buttons.BindingRevision);
        }

        private void ResumeGround(bool wheelBlocked)
        {
            GroundFrame(Wheel());
            GroundFrame(Wheel());
            _tool.PasteEntry();
            _tool.PreviewChanged(true);
            GroundFrame(Wheel());
            _tool.PreviewChanged(false);
            GroundFrame(Left);
            var neutral = Wheel();
            neutral.WheelBlocked = wheelBlocked;
            GroundFrame(neutral);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void FirstFreshGroundPressAfterPasteAndOneNeutralFrameWorks(bool wheelBlocked)
        {
            Link();
            Switch();
            ResumeGround(wheelBlocked);
            GroundFrame(Left);
            Assert.True(Draft.Pending);
        }

        [Theory]
        [InlineData(false, -1.25f)]
        [InlineData(true, -1.5f)]
        public void WheelAfterPasteRequiresAnUnblockedNeutral(bool wheelBlocked, float expected)
        {
            Link();
            Enter(" -1.5");
            DeliverGround();
            ResumeGround(wheelBlocked);
            GroundFrame(Wheel(120));
            Assert.Equal(expected, Draft.View.Offset);
            GroundFrame(Wheel());
            GroundFrame(Wheel(120));
            Assert.Equal(expected + .25f, Draft.View.Offset);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PasteCaptionIsNotAnActionableMeasurePresentation(bool pressBeforeDraw)
        {
            Equip();
            _tool.PasteEntry();
            _tool.PreviewChanged(true);
            _tool.Presented(true, null, 0);
            _tool.PreviewChanged(false);
            _tool.Sample(default);
            if (pressBeforeDraw) _tool.Sample(Left);
            _client.Update();
            Assert.Equal(0, _pictures);
            _tool.Presented(true, null, 0);
            _tool.Sample(Left);
            _client.Update();
            Assert.Equal(pressBeforeDraw ? 0 : 1, _pictures);
        }

        [Theory]
        [InlineData(1, 9, true)]
        [InlineData(1, 43, false)]
        [InlineData(8, 9, true)]
        [InlineData(8, 17, false)]
        [InlineData(2, 34, true)]
        [InlineData(4, 260, true)]
        [InlineData(3, 43, true)]
        [InlineData(0, 9, false)]
        public void ReloadRequiresExactModifierFamilies(int required, int held, bool matches)
        {
            var buttons = new ToolButtons();
            buttons.Binding(true, true, required, held);
            Assert.True(buttons.Reload);
            Assert.Equal(matches, buttons.NewReload);
        }
    }
}
