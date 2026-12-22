using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Hud;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public class MeasureLayoutTests : SelectionTestBase
    {
        private static readonly Vector2 Full = new Vector2(1920, 1080);
        private const int ErrorTicks = 300, CopyTicks = 180;
        private static readonly Vector2 Cramped = new Vector2(960, 400);
        private static readonly ToolButtons Cycle = new ToolButtons { Right = true, NewRight = true, Shift = true };
        // Force the support message to wrap without also making the controls too wide.
        private readonly MeasureLayout _layout = new MeasureLayout((s, f) =>
            new Vector2(s.Length * (s.StartsWith("Support unclear") ? 15 : 13), 37) * f);

        private void Draw(bool equipped = true, Vector2? size = null, RectangleF alert = default)
        {
            _layout.Prepare(size ?? Full, alert, _client, _tool, equipped);
            _tool.Presented(_layout.ShowStrip);
        }

        private string Caption()
        {
            Assert.True(_layout.ShowFeedback);
            return string.Join(" ", _layout.Feedback.Rows.Where(r => r.Visible).Select(r => r.Fitted));
        }

        private PanelLayout.Row[] Details()
        {
            Assert.True(_layout.ShowDetails);
            return _layout.Details.Rows.Where(r => r.Visible).ToArray();
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void MissExpiresAfterFiveSecondsWithoutAParentOrChat(bool direct)
        {
            Equip(direct);
            _world.Target = null;
            Press(Left);
            if (!direct) _client.Receive(Answer(), true);
            Draw();
            Assert.True(_layout.ShowStrip);
            Assert.False(_layout.ShowDetails);
            Assert.False(_tool.Sent);
            Assert.Equal(_layout.Strip.Bounds.Bottom + 8, _layout.Feedback.Bounds.Y);
            Assert.Equal("No clear target. Aim at a grid.", Caption());
            Assert.Equal(new Color(255, 137, 130), _layout.Feedback.Rows[0].Colour);
            Assert.Empty(_lines);
            Assert.Empty(_copies);
            int revision = _layout.Feedback.Revision;
            Advance(ErrorTicks - 1);
            Draw();
            Assert.Equal(revision, _layout.Feedback.Revision);
            Assert.Equal(_tool.ErrorCaption, Caption());
            Advance(1);
            Draw();
            Assert.False(_layout.ShowFeedback);
            Assert.Null(_tool.ErrorCaption);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void SupportErrorAndCopyNeverMoveTheResult(bool direct)
        {
            Equip(direct);
            Parent();
            _world.Overhang = true;
            Click();
            Draw();
            Assert.Equal(MeasureFailure.Support, _tool.Failure);
            Assert.Equal("Support unclear. Use Shift + RMB to choose placement.", Caption());
            Assert.Equal(2, _layout.Feedback.Count);
            var lines = _layout.Feedback.Rows;
            Assert.Equal(MeterColours.Error, lines[0].Bar);
            Assert.Equal(lines[0].Height + lines[1].Height - 4, lines[0].BarHeight);
            Assert.Null(lines[1].Bar);
            Assert.All(_layout.Feedback.Rows, r => Assert.Equal(new Color(255, 137, 130), r.Colour));
            var parent = Details();
            var anchor = _layout.Details.Bounds;
            Assert.Equal(anchor.Bottom, _layout.Feedback.Bounds.Y);
            Assert.Empty(_copies);
            Assert.Null(_client.Last);
            _focus.Item = null;
            Draw(false);
            Assert.False(_layout.ShowFeedback);
            Assert.False(_layout.ShowStrip);
            Assert.Equal(anchor, _layout.Details.Bounds);
            Assert.Equal(parent, Details());
            _focus.Item = new object();
            Draw();
            Press(Cycle);
            Click();
            Draw();
            Assert.Equal("Sent to clipboard", Caption());
            Assert.Equal(MeterColours.Copy, _layout.Feedback.Rows[0].Bar);
            Assert.Equal(_layout.Feedback.Rows[0].Height - 4, _layout.Feedback.Rows[0].BarHeight);
            Assert.Equal(new Color(204, 230, 206), _layout.Feedback.Rows[0].Colour);
            Assert.Single(_copies);
            var pair = Details();
            var box = _layout.Details.Bounds;
            Assert.Equal(anchor.Position, box.Position);
            Assert.Equal(box.Bottom, _layout.Feedback.Bounds.Y);
            Assert.Contains(pair, row => row.Label == "Fixed");
            var fraction = _client.PreviewFraction;
            _focus.Item = null;
            Draw(false);
            Assert.False(_layout.ShowStrip);
            Assert.False(_layout.ShowFeedback);
            Assert.Equal(pair, Details());
            Assert.Equal(box, _layout.Details.Bounds);
            Assert.Equal(fraction, _client.PreviewFraction);
            _focus.Item = new object();
            Draw();
            Assert.Equal(pair, Details());
            Assert.Equal(box, _layout.Details.Bounds);
            Assert.False(_layout.ShowFeedback);
            Advance(1200);
            Draw();
            Assert.Equal(parent, Details());
            Assert.Equal(anchor, _layout.Details.Bounds);
            Assert.Empty(_lines);
        }

        [Fact]
        public void ExpiryOnlyRemovesTheFooter()
        {
            Equip();
            Parent();
            _world.Overhang = true;
            foreach (bool fail in new[] { true, false })
            {
                if (!fail) Press(Cycle);
                Press(Left);
                Draw();
                var initial = Details();
                var box = _layout.Details.Bounds;
                int revision = _layout.Details.Revision;
                Advance((fail ? ErrorTicks : CopyTicks) - 1);
                Draw();
                Assert.True(_layout.ShowFeedback);
                Assert.Equal(!fail, _tool.Sent);
                Advance(1);
                Draw();
                Assert.False(_layout.ShowFeedback);
                Assert.Equal(initial, Details());
                Assert.Equal(box, _layout.Details.Bounds);
                Assert.Equal(revision, _layout.Details.Revision);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void CrampedErrorReplacesControlsUntilRecoveryOrExpiry(bool recover)
        {
            Equip();
            Parent();
            _world.Overhang = true;
            Press(Left);
            Draw(size: Cramped);
            Assert.True(_layout.Compact);
            Assert.All(_layout.Feedback.Rows.Where(r => r.Visible), r => Assert.Equal(new Color(255, 137, 130), r.Colour));
            Assert.False(_layout.ShowStrip);
            Assert.True(_layout.ShowDetails);
            Assert.Equal(_tool.ErrorCaption, Caption());
            Assert.Equal(16, _layout.Feedback.Bounds.Y);
            Assert.True(_layout.Feedback.Bounds.Bottom <= _layout.Strip.Bounds.Bottom);
            int revision = _layout.Feedback.Revision;
            Advance(50);
            Draw(size: Cramped);
            Assert.Equal(revision, _layout.Feedback.Revision);
            Press(Left);
            Assert.Equal(2, _pictures);
            var size = recover ? Full : Cramped;
            Draw(size: size);
            Assert.Equal(recover, _layout.ShowStrip);
            Advance(ErrorTicks - 52); // 50 ticks and one ignored click have elapsed.
            Draw(size: size);
            Assert.Equal(_tool.ErrorCaption, Caption());
            Advance(1);
            Draw(size: size);
            Assert.True(_layout.ShowStrip);
            Assert.False(_layout.ShowFeedback);
            _tool.Sample(Left);
            Advance(1);
            Assert.Equal(2, _pictures);
            Click();
            Assert.Equal(3, _pictures);
        }

        [Theory]
        [InlineData("unequip")]
        [InlineData("body")]
        [InlineData("hidden")]
        [InlineData("demote")]
        [InlineData("recover")]
        public void FailedFrameRetainsErrorOnlyWhileEligible(string action)
        {
            Equip();
            _world.Target = null;
            Press(Left);
            Draw(size: Vector2.Zero);
            Assert.False(_layout.ShowStrip);
            Assert.False(_layout.ShowFeedback);
            Assert.NotNull(_tool.ErrorCaption);
            if (action == "unequip") _focus.Item = null;
            if (action == "body") _focus.Body = new object();
            if (action == "hidden") _focus.Visible = false;
            if (action == "demote") _world.Denied = true;
            Advance(1);
            _focus.Visible = true;
            _world.Denied = false;
            if (_focus.Item == null) _focus.Item = new object();
            Advance(ErrorTicks - 2);
            Draw();
            Assert.Equal(action == "recover", _layout.ShowFeedback);
            Advance(1);
            Draw();
            Assert.False(_layout.ShowFeedback);
        }

        [Fact]
        public void NewErrorReplacesOldOneAndClearCancelsIt()
        {
            Equip();
            Parent();
            _world.Overhang = true;
            Press(Left);
            Draw();
            Assert.StartsWith("Support unclear", Caption());
            Advance(ErrorTicks - 40);
            _world.Target = null;
            Press(Left);
            Advance(40);
            Draw();
            Assert.Equal("No clear target. Aim at a grid.", Caption());
            Assert.Single(_layout.Feedback.Rows, r => r.Visible);
            Type("measure clear");
            Draw();
            Assert.False(_layout.ShowFeedback);
            Assert.Null(_client.From);
            Assert.Empty(_copies);
        }

        [Fact]
        public void ErrorStillFitsInStripWhenDetailsCannotFit()
        {
            Equip();
            Parent();
            _world.Overhang = true;
            Press(Left);
            Draw(size: new Vector2(960, 320));
            Assert.True(_layout.Compact);
            Assert.False(_layout.ShowDetails);
            Assert.Equal(_tool.ErrorCaption, Caption());
            Draw();
            Assert.True(_layout.ShowStrip);
            Assert.True(_layout.ShowDetails);
            Assert.Equal(_layout.Details.Bounds.Bottom, _layout.Feedback.Bounds.Y);
        }

        [Fact]
        public void ReadOnlyPanelCannotDeliverPendingCopy()
        {
            Equip(false);
            Parent();
            Press(Left);
            var answer = Answer();
            _focus.Item = null;
            Draw(false);
            Assert.True(_layout.ShowDetails);
            Assert.False(_layout.ShowStrip);
            _focus.Item = new object();
            Draw();
            _client.Receive(answer, true);
            Draw();
            Assert.Empty(_copies);
            Assert.False(_layout.ShowFeedback);
            Assert.Null(_client.Last);
        }

        [Fact]
        public void ChatAndPanelErrorsHaveIndependentClocks()
        {
            Equip();
            _world.Target = null;
            Press(Left);
            var alert = new CommandAlert();
            alert.Observe(CommandWire.Error("unrelated"), 10);
            _focus.Typing = true;
            Draw(alert: new RectangleF(800, 720, 320, 40));
            Assert.Equal(MeasureFailure.Aim, _tool.Failure);
            Assert.True(_layout.ShowFeedback);
            Press(Left);
            Assert.Equal(1, _pictures);
            _focus.Typing = false;
            _world.Target = _world.Parent;
            Advance(30);
            Press(Left);
            Draw();
            Assert.False(_layout.ShowFeedback);
            Assert.Equal(ReplySeverity.Error, alert.Visible(189, 2));
            Assert.Equal(ReplySeverity.Normal, alert.Visible(190, 2));
        }

        [Theory]
        [InlineData(10, 11)]
        [InlineData(11, 10)]
        public void TypedSelectionBeforeFirstEquipKeepsWarnings(int parent, int child)
        {
            StartDelivery(false, Warehouse());
            _tool = new ToolControls(_client, () => _focus);
            _world.Target = _world.Parent = Member(parent);
            Deliver("measure parent");
            _world.Target = Member(child);
            Deliver("measure");
            Draw(false);
            var before = Details();
            Assert.Contains(before, r => r.Label == "Owner");
            Assert.Contains(before, r => r.Fitted.Contains("Avoid duplicate slots"));
            Assert.Contains(before, r => r.Fitted.Contains("Split the prefab"));
            Assert.False(_layout.ShowStrip);
            _focus = new ToolFocus { Item = new object(), Body = new object(), Visible = true };
            Press(Left);
            Assert.Equal(2, _pictures);
            Draw();
            Assert.True(_layout.ShowStrip);
            Assert.Equal(before, Details());
            _focus.Visible = false;
            Draw(false);
            Assert.Equal(before, Details());
            Assert.False(_layout.ShowStrip);
            Press(Left);
            Assert.Equal(2, _pictures);
        }

        private const string Hidden = "Outline hidden \u00b7 out of range or gone";

        // The line right below the name of a role, unless that is a row of another kind.
        private string Outline(MeasureView view, string role)
        {
            _layout.Prepare(Full, default, _client, _tool, true, default, view.Outlines());
            var rows = Details();
            int i = System.Array.FindIndex(rows, r => r.Label == role) + 1;
            Assert.True(i > 0);
            return i < rows.Length && rows[i].Label == null ? rows[i].Fitted : null;
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void OutlineLineComesAndGoesWithTheGridOfItsRole(bool parent, bool child)
        {
            Equip();
            Parent();
            Click();
            var view = new MeasureView(_client, Bind);
            view.Update(1);
            // The same layout is used from before the grids leave until after they returned.
            foreach (bool away in new[] { false, true, false })
            {
                _bound[1].Live = !(parent && away);
                _bound[2].Live = !(child && away);
                Assert.Equal(parent && away ? Hidden : null, Outline(view, "Parent"));
                Assert.Equal(child && away ? Hidden : null, Outline(view, "Measured"));
            }
        }

        [Fact]
        public void RetiredOutlineIsUnavailableAndANewParentStartsWithoutALine()
        {
            Equip();
            Parent();
            var view = new MeasureView(_client, Bind);
            Assert.Null(Outline(view, "Parent"));
            view.Update(1);
            Assert.Null(Outline(view, "Parent"));
            // Neither the role nor the result changes identity when only the outline is retired.
            _client.Retire(_client.From);
            Assert.Null(_client.Last);
            Assert.Equal("Outline unavailable", Outline(view, "Parent"));
            view.Update(2);
            Assert.Equal("Outline unavailable", Outline(view, "Parent"));

            Press(Right);
            _missingId = 2;
            Click();
            Assert.Equal(2, _client.From.Reference);
            Assert.Null(Outline(view, "Parent"));
            view.Update(3);
            Assert.Equal(Hidden, Outline(view, "Parent"));

            // The old view is still hidden when the next parent arrives.
            _tool.Sample(default);
            Press(Right);
            Assert.False(_tool.Child);
            _world.Target = SupportTests.Grid(3);
            Click();
            Assert.Equal(3, _client.From.Reference);
            Assert.Null(Outline(view, "Parent"));
            view.Update(4);
            Assert.Null(Outline(view, "Parent"));
        }
    }
}
