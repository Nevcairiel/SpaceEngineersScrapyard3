using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Hud;
using Scrapyard.Engine.Reports;
using Scrapyard.Engine.Tracking;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public partial class SelectionTests
    {
        private ToolControls _tool;
        private ToolFocus _focus;
        private bool _direct;
        private readonly CommandAlert _toolAlert = new CommandAlert();
        private readonly List<MeasureFailure> _alerts = new List<MeasureFailure>();
        private static readonly ToolButtons Left = new ToolButtons { Left = true, NewLeft = true };
        private static readonly ToolButtons Right = new ToolButtons { Right = true, NewRight = true };
        private static readonly ToolButtons ShiftRight = new ToolButtons { Right = true, NewRight = true, Shift = true };

        private void Equip(bool direct = true, int tools = 1, SelectionService service = null)
        {
            _direct = direct;
            StartDelivery(direct, service);
            _focus = new ToolFocus { Visible = true, Body = new object(), Item = new object() };
            _tool = new ToolControls(_client, () => _focus, (code, action) =>
            {
                _toolAlert.Tool(code, action, 0);
                if (code != MeasureFailure.None) _alerts.Add(code);
            }, tools);
            _client.Update();
            _tool.Presented(true);
            _tool.Sample(default);
        }

        private void Advance(int ticks)
        {
            while (ticks-- > 0) { _client.Update(); _server.Update(); }
        }

        private void Press(ToolButtons buttons)
        {
            _tool.Sample(default);
            _tool.Sample(buttons);
            _client.Update();
        }

        private byte[] Answer()
        {
            int before = _answers.Count;
            _server.Receive(9, false, 7, _sent.Last());
            _server.Update();
            Assert.True(_answers.Count > before);
            return _answers[before];
        }

        private void Click()
        {
            Press(Left);
            if (!_direct) _client.Receive(Answer(), true);
            Advance(ToolControls.PickSpacing - 1);
        }

        private void Parent()
        {
            Click();
            Assert.True(_tool.Child);
            Assert.NotNull(_client.From);
            _world.Target = SupportTests.Grid(2);
        }

        [Theory]
        [InlineData(true, 0, "measure")]
        [InlineData(false, 0, "measure")]
        [InlineData(true, 1, "measure fixed")]
        [InlineData(false, 1, "measure fixed")]
        [InlineData(true, 2, "measure ground")]
        [InlineData(false, 2, "measure ground")]
        public void HandheldPinsMatchChatAndKeepIndependentPlacement(bool direct, int cycles, string command)
        {
            Equip(direct);
            Parent();
            _world.Target.Grids[0].World = MatrixD.CreateRotationY(.35) * MatrixD.CreateTranslation(1.25, 2, -3);
            for (int i = 0; i < cycles; i++) Press(ShiftRight);
            var choice = _tool.Placement;
            Click();
            string pin = Assert.Single(_copies);
            Assert.Equal(cycles == 0, _world.Casts > 0);
            Assert.True(_tool.Sent);
            Assert.Empty(_alerts);
            Assert.Empty(_lines);
            Assert.Empty(_notifications);
            if (direct) Type(command); else Deliver(command);
            Assert.Equal(pin, _copies.Last());
            Assert.Single(_notifications);
            Assert.NotEmpty(_lines);
            Assert.False(_tool.Sent);
            if (direct) Type("measure ground"); else Deliver("measure ground");
            Assert.Equal(choice, _tool.Placement);
            Assert.Equal(direct ? 0 : 4, _sent.Count);
            Press(Right);
            Assert.False(_tool.Child);
            Press(ShiftRight);
            Assert.Equal(choice, _tool.Placement);
            _world.Target = null;
            Click();
            Assert.False(_tool.Child);
            Assert.Equal(choice, _tool.Placement);
            Assert.Equal(1, _client.From.Hit);
            Assert.Equal(MeasureFailure.Aim, Assert.Single(_alerts));
            _world.Target = _world.Parent;
            if (direct) Type("measure from"); else Deliver("measure from");
            Assert.True(_tool.Child);
            Assert.Equal(MeasureAction.Auto, _tool.Placement);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HandheldDoubleClicksAndHoldsNeverQueue(bool direct)
        {
            Equip(direct);
            Press(Left);
            if (!direct) _client.Receive(Answer(), true);
            _world.Target = SupportTests.Grid(2);
            Advance(7);
            Press(Left);
            _server.Update(); // The ignored second press still consumed a simulation tick.
            Assert.Equal(1, _pictures);
            Advance(ToolControls.PickSpacing - 9); // This press comes PickSpacing ticks after the first.
            Press(Left);
            if (!direct) _client.Receive(Answer(), true);
            Assert.Single(_copies);
            Advance(7);
            Press(Left);
            Advance(32);
            _tool.Sample(Left);
            _client.Update();
            Assert.Single(_copies);
            Assert.Equal(2, _pictures);
            Assert.Empty(_alerts);
        }

        [Fact]
        public void HandheldPauseChatAndEquipmentDisarmUntilReleased()
        {
            Equip();
            _tool.Sample(Left);
            _tool.Stop();
            _tool.Sample(default);
            _tool.Sample(Left);
            _client.Update();
            _tool.Sample(Left);
            _client.Update();
            foreach (var gate in new[] { "typing", "body", "item", "hidden", "layout", "access", "player" })
            {
                _tool.Sample(default);
                _tool.Sample(Left);
                if (gate == "typing") _focus.Typing = true;
                if (gate == "body") _focus.Body = new object();
                if (gate == "item") _focus.Item = new object();
                if (gate == "hidden") _focus.Visible = false;
                if (gate == "layout") _tool.Presented(false);
                if (gate == "access") _world.Denied = true;
                if (gate == "player") _world.Player = new object();
                _client.Update();
                _world.Denied = _focus.Typing = false;
                _focus.Visible = true;
                _client.Update();
                _tool.Presented(true);
                _tool.Sample(Left);
                _client.Update();
                Assert.Equal(0, _pictures);
            }
            Parent();
            Assert.Empty(_lines);
        }

        [Fact]
        public void HandheldSamplesCannotCrossTypedRequestsOrPendingState()
        {
            Equip(false);
            _tool.Sample(Left);
            Type("measure from");
            _client.Update();
            Assert.False(_tool.Child);
            Assert.Single(_sent);
            Press(Right);
            Press(Left);
            Assert.False(_tool.Child);
            Assert.Single(_sent);
            _client.Receive(Answer(), true);
            Advance(15);
            _tool.Sample(default);
            _tool.Sample(Left);
            Deliver("measure clear");
            _client.Update();
            Assert.Equal(1, _pictures);
            Assert.True(_tool.Child);
            Press(Left);
            Assert.Equal(1, _pictures);
            Assert.Null(_client.From);
        }

        [Theory]
        [InlineData("item")]
        [InlineData("hidden")]
        [InlineData("cancel")]
        [InlineData("report")]
        [InlineData("body")]
        [InlineData("denied")]
        [InlineData("player")]
        [InlineData("unload")]
        public void HandheldPendingChildCannotCopyAfterCancellation(string gate)
        {
            Equip(false);
            Parent();
            Press(ShiftRight);
            Press(Left);
            var late = Answer();
            Advance(18);
            Press(ShiftRight);
            Press(Left);
            Assert.Equal(2, _pictures);
            Assert.Equal(MeasureAction.Fixed, _tool.Placement);
            if (gate == "item") _focus.Item = null;
            if (gate == "body") _focus.Body = new object();
            if (gate == "hidden") _focus.Visible = false;
            if (gate == "cancel") Press(Right);
            if (gate == "report") Type("content");
            if (gate == "denied") _world.Denied = true;
            if (gate == "player") _world.Visitor = new object();
            if (gate == "unload") _client.Unload();
            _client.Receive(late, true);
            _world.Denied = false;
            _focus.Visible = true;
            _tool.Presented(true);
            _client.Receive(late, true);
            Assert.Empty(_copies);
            Assert.Empty(_notifications);
            Assert.Empty(_alerts);
            Assert.Null(_client.Last);
            if (gate == "cancel") Assert.False(_tool.Child);
            if (gate == "denied" || gate == "player" || gate == "unload")
            {
                Assert.Null(_client.From);
                Assert.Equal(MeasureAction.Auto, _tool.Placement);
            }
        }

        [Theory]
        [InlineData("success")]
        [InlineData("body")]
        [InlineData("clear")]
        [InlineData("timeout")]
        [InlineData("lost")]
        [InlineData("malformed")]
        public void HandheldSentFromMayOnlyFinishSilentlyForSameBody(string end)
        {
            Equip(false);
            Press(Left);
            var late = Answer();
            Press(Right);
            Press(ShiftRight);
            Assert.False(_tool.Child);
            _focus.Item = null;
            _client.Update();
            if (end == "body") _focus.Body = new object();
            if (end == "clear") Deliver("measure clear");
            if (end == "timeout") Advance(600);
            if (end == "malformed") _client.Receive(late.Take(50).ToArray(), true);
            if (end == "lost")
            {
                _world.Watches.Last().Current = false;
                _service.Sweep();
                _client.Receive(_answers.Last(), true);
            }
            _client.Receive(late, true);
            _focus.Item = new object();
            _tool.Presented(true);
            Assert.Equal(end == "success", _client.From != null);
            Assert.Equal(end != "success" && end != "clear", _client.Uncertain);
            Assert.Empty(_copies);
            Assert.Empty(_alerts);
            Assert.Equal(end == "clear" ? 1 : 0, _lines.Count);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HandheldReequipBeforeReplyCannotRestoreCopyPermission(bool sameItem)
        {
            Equip(false);
            Parent();
            Press(Left);
            var late = Answer();
            object held = _focus.Item;
            _focus.Item = null;
            _client.Update();
            _focus.Item = sameItem ? held : new object();
            _tool.Presented(true);
            _tool.Sample(default);
            _client.Receive(late, true);
            Assert.Empty(_copies);
            Assert.Empty(_alerts);
            Assert.Empty(_lines);
            Assert.Null(_client.Last);
            Assert.Equal(ToolPending.None, _client.Pending);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HandheldUnclearSupportRequiresExplicitRetry(bool direct)
        {
            Equip(direct);
            Parent();
            _world.Overhang = true;
            Click();
            Assert.Equal(MeasureFailure.Support, Assert.Single(_alerts));
            int casts = _world.Casts;
            Assert.True(casts > 0);
            Assert.Empty(_copies);
            Assert.Equal(MeasureAction.Auto, _tool.Placement);
            Press(ShiftRight);
            Click();
            Assert.Equal(casts, _world.Casts);
            Assert.Single(_copies);
            Assert.Empty(_lines);
        }

        [Fact]
        public void HandheldReplyCannotOvertakeReportOrCancelTypedChild()
        {
            Equip(false);
            Parent();
            Type("content");
            var report = Scrapyard.Engine.Reports.ReportWire.Read(_reportData.Last(), Connection);
            Press(Left);
            _reports.Receive(Scrapyard.Engine.Reports.ReportWire.Part(report, new byte[] { 65 }, 0), true);
            var late = Answer();
            Type("errors");
            _client.Receive(late, true);
            Assert.Empty(_copies);
            Advance(15);
            var typed = ReplyTo("measure fixed");
            Press(Right);
            _focus.Item = null;
            _client.Update();
            _client.Receive(typed, true);
            Assert.Single(_copies);
            Assert.Single(_notifications);
            Assert.NotEmpty(_lines);
        }

        [Fact]
        public void HandheldChatBlocksNewPressesButAcceptsAnAuthorizedReply()
        {
            Equip(false);
            Parent();
            Press(Left);
            var reply = Answer();
            _focus.Typing = true;
            Advance(16);
            _client.Receive(reply, true);
            Press(Right);
            Press(Left);
            Assert.True(_tool.Child);
            Assert.Single(_copies);
            Assert.Equal(2, _pictures);
            Assert.True(_tool.Sent);
            Assert.NotNull(_client.Last);
            Assert.Empty(_notifications);
            Assert.Empty(_lines);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HandheldOversizedFromIsStillRevokedOnDemotion(bool direct)
        {
            string name = new string('a', 1024);
            Register(name, "Cart");
            Equip(direct);
            string command = "measure from as " + name;
            if (direct) Type(command); else Deliver(command);
            Assert.True(_client.Uncertain);
            Assert.Null(_client.From);
            Assert.Equal(1, _service.Count);
            _world.Denied = true;
            _server.Update();
            _world.Denied = false;
            Assert.Equal(0, _service.Count);
            Assert.Equal(1, _world.Watches.Single().Stops);
        }

        [Fact]
        public void HandheldFromSuggestionPreservesDeltaRemedyAndOtherGroups()
        {
            Register("House", "Depot").Pivot = Vector3.Right;
            _world.Target = _world.Parent;
            _world.Parent.Grids[0].Name = "House";
            Equip(false);
            Parent();
            Assert.True(_client.From.Check.Suggestion);
            _client.From.Check.Groups = 2;
            var rows = FitMeasurement(1920, 1080).Rows.Where(r => r.Visible).ToList();
            Assert.Contains(rows, r => r.Fitted.Contains("Pivot 1 m") && r.Fitted.Contains("/sy measure from as"));
            Assert.Contains(rows, r => r.Fitted.Contains("Avoid duplicate slots"));
            Assert.Empty(_lines);
        }

        [Fact]
        public void HandheldLongOwnerCannotClipFrameRemedyAfterUnequip()
        {
            Pair().Unload();
            var role = _client.Last.Measured;
            role.Problem = Scrapyard.Engine.Prefabs.FrameProblem.Controls;
            role.Source = FrameSource.PrefabGroup;
            role.Notice = FrameNotice.ProcessedGroup;
            role.Owner = "ScrapyardExample/(NPC-SY) Rail Bridge 1A";
            var view = new MeasureView(_client, Bind);
            view.Update(2);
            var canvas = new Canvas();
            canvas.Paint(view, width: 1920);
            Assert.Contains(canvas.Labels, line => line.Text.Contains("Rail Bridge 1A"));
            Assert.Contains(canvas.Labels, line => line.Text.Contains("Set Up and Forward."));
        }

        [Fact]
        public void HandheldMissCannotUndoEarlierUncertaintyOrInstallStaleParent()
        {
            Equip(false);
            _world.Target = null;
            Click();
            Assert.False(_client.Uncertain);
            Press(Left);
            Advance(600);
            Assert.True(_client.Uncertain);
            Click();
            Assert.True(_client.Uncertain);
            Deliver("measure clear");
            Assert.False(_client.Uncertain);
            Assert.Equal(new[] { MeasureFailure.Aim, MeasureFailure.Timeout, MeasureFailure.Aim }, _alerts);
            Assert.Single(_lines);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HandheldLossWinsOverChildReplyExactlyOnce(bool lossFirst)
        {
            Equip(false);
            Deliver("measure from");
            _lines.Clear();
            _world.Target = SupportTests.Grid(2);
            Press(Left);
            _world.Watches.Last().Current = false;
            var reply = Answer();
            var loss = _answers.Last();
            _client.Receive(lossFirst ? loss : reply, true);
            _client.Receive(lossFirst ? reply : loss, true);
            Assert.True(_client.Uncertain);
            Assert.Empty(_lines);
            Assert.Empty(_copies);
            Assert.Equal(MeasureFailure.ParentLost, Assert.Single(_alerts));
        }

        [Fact]
        public void HandheldIdleSelectionLossDoesNotSpeakOrRearm()
        {
            Equip(false);
            Parent();
            Press(ShiftRight);
            _world.Watches.Last().Current = false;
            _service.Sweep();
            _client.Receive(_answers.Last(), true);
            Assert.Empty(_alerts);
            Assert.Empty(_lines);
            Assert.True(_client.Uncertain);
            Assert.Equal(MeasureAction.Auto, _tool.Placement);
            Press(Left);
            Assert.Single(_sent);
        }

        [Fact]
        public void HandheldClipboardFailureAndReentrantChatHaveNoStaleSuccess()
        {
            Equip();
            Parent();
            _clipboardError = true;
            Click();
            Assert.Equal(MeasureFailure.Clipboard, Assert.Single(_alerts));
            Assert.False(_tool.Sent);
            Assert.Empty(_lines);
            _clipboardError = false;
            _beforeCopy = () => { _beforeCopy = null; Type("measure clear"); };
            Click();
            Assert.False(_tool.Sent);
            Assert.Null(_client.Last);
            Assert.Single(_lines);
            Assert.Empty(_notifications);
        }

        [Fact]
        public void HandheldPlacementAndClipboardNoteHaveSeparateLifetimes()
        {
            Equip();
            Parent();
            Click();
            Assert.True(_tool.Sent);
            Press(ShiftRight);
            Assert.Equal(PinMode.Fixed, _client.Last.Values.Mode);
            _tool.Sample(new ToolButtons { Right = true });
            _tool.Sample(Right);
            _client.Update();
            Assert.True(_tool.Child);
            Advance(164);
            Assert.False(_tool.Sent);
            _focus.Item = null;
            Advance(420);
            Assert.InRange(_client.PreviewFraction, .49f, .51f);
            _focus.Item = new object();
            _tool.Presented(true);
            Advance(600);
            Assert.Null(_client.Last);
            Assert.Equal(MeasureAction.Fixed, _tool.Placement);
            Assert.Equal(2, _pictures);
            Assert.Single(_copies);
        }

        [Fact]
        public void HandheldReloadRequiresAssignmentNoCollisionAndFreshEdge()
        {
            Equip(true, 4);
            var key = new ToolButtons();
            key.Binding(true, true, 1, 0);
            Press(key);
            Assert.Equal(0, _tool.Active);
            key.Binding(true, true, 1, 9);
            Press(key);
            Assert.Equal(1, _tool.Active);
            Press(Right);
            var mouse = new ToolButtons();
            mouse.Binding(true, true, 0, 0);
            Press(mouse);
            Assert.Equal(2, _tool.Active);
            Assert.False(_tool.Child);
            var collision = Left;
            collision.Binding(true, true, 0, 0);
            Press(collision);
            Assert.Equal(2, _tool.Active);
            for (int i = 0; i < 3; i++) Press(mouse);
            Assert.Equal(1, _tool.Active);
            Assert.True(_tool.Child);
            Assert.Equal(0, _pictures);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HandheldFailureCodesSurviveWithoutChat(bool direct)
        {
            Equip(direct);
            Parent();
            _world.DownAxis = Vector3D.Zero;
            Click();
            Assert.Equal(MeasureFailure.NoGravity, _alerts.Last());
            Press(ShiftRight);
            _world.Target.Grids[0].Data.Static = true;
            Click();
            Assert.Equal(MeasureFailure.StaticChild, _alerts.Last());
            Press(ShiftRight);
            _world.NoMap = true;
            Click();
            Assert.Equal(MeasureFailure.StaticGround, _alerts.Last());
            _world.Target.Grids[0].Data.Static = false;
            Click();
            Assert.Equal(MeasureFailure.Ground, _alerts.Last());
            _world.Target = _world.Parent;
            Click();
            Assert.Equal(MeasureFailure.SameGroup, _alerts.Last());
            _missing = true;
            Press(Left);
            Assert.Equal(MeasureFailure.Aim, _alerts.Last());
            Assert.Equal(6, _alerts.Count);
            Assert.Empty(_lines);
            Assert.Empty(_copies);
            Assert.Empty(_notifications);
            Assert.NotNull(_client.From);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HandheldNonAdminHasNoActionsEvenWithAnEquippedItem(bool direct)
        {
            Equip(direct);
            Parent();
            Press(ShiftRight);
            _world.Denied = true;
            Advance(1);
            Assert.Equal(0, _service.Count);
            _tool.Presented(true);
            Press(Right);
            Press(Left);
            _world.Denied = false;
            Advance(1);
            _tool.Presented(true);
            Assert.Null(_client.From);
            Assert.False(_tool.Child);
            Assert.Equal(MeasureAction.Auto, _tool.Placement);
            Assert.Equal(1, _pictures);
            Assert.Empty(_copies);
            Assert.Empty(_lines);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HandheldTrackedAndRestrictedRolesRetainTypedAdvice(bool direct)
        {
            Equip(direct, service: Warehouse());
            _world.Parent = _world.Target = Member(10);
            _world.Target.Grids[0].Data.Static = false;
            Click();
            Assert.Equal(MeasureFailure.ConvertedBase, _alerts.Last());
            _world.Parent = _world.Target = Member(10);
            Click();
            _world.Target = Member(11);
            Click();
            Assert.Equal(SelectionOutcome.MeasuredOnly, _client.Last.Outcome);
            Assert.False(_tool.Sent);
            Assert.Empty(_copies);
            Assert.Empty(_lines);
            _world.Target.Grids.Add(Member(22).Grids[0]);
            Click();
            Assert.Equal(MeasureFailure.PartialTracking, _alerts.Last());
            _world.Target = Member(20);
            _record.Grids[2].Grid = -1;
            Click();
            Assert.Equal(MeasureFailure.Detached, _alerts.Last());
            _world.Target = SupportTests.Grid(22);
            for (int i = 0; i < 64; i++) _world.Target.Grids.Add(Member(100 + i).Grids[0]);
            Click();
            Assert.Equal(MeasureFailure.SizeLimit, _alerts.Last());
        }

        [Fact]
        public void HandheldPendingReplacementKeepsChoiceAfterUnequipAndMiss()
        {
            Equip(false);
            Parent();
            Press(ShiftRight);
            Press(Right);
            _world.Target = null;
            Press(Left);
            var reply = Answer();
            _focus.Item = null;
            _client.Update();
            _focus.Item = new object();
            _tool.Presented(true);
            _client.Receive(reply, true);
            Assert.Equal(1, _client.From.Hit);
            Assert.Equal(MeasureAction.Fixed, _tool.Placement);
            Assert.False(_tool.Child);
            Assert.Empty(_alerts);
            Assert.Empty(_lines);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, false)]
        [InlineData(true, true)]
        [InlineData(false, true)]
        public void HandheldNeedsAnExplicitParentBeforeMeasuring(bool direct, bool cleared)
        {
            Equip(direct);
            if (cleared)
            {
                Parent();
                if (direct) Type("measure clear"); else Deliver("measure clear");
                _lines.Clear();
            }
            else Press(Right);
            Assert.True(_tool.Child);
            Assert.Null(_client.From);
            int pictures = _pictures, requests = _sent.Count;
            Press(ShiftRight);
            Press(Left);
            Advance(15);
            Press(Left);
            Assert.Equal(MeasureAction.Auto, _tool.Placement);
            Assert.Equal(0, _client.Generation);
            Assert.Equal(pictures, _pictures);
            Assert.Equal(requests, _sent.Count);
            Assert.Equal(0, _world.Casts);
            Assert.Equal(ToolPending.None, _client.Pending);
            Assert.Null(_client.From);
            Assert.Null(_client.Last);
            Assert.Empty(_copies);
            Assert.Empty(_alerts);
            Assert.Empty(_lines);
            var strip = new PanelLayout(2, 36, (s, f) => new Vector2(s.Length * 13, 37) * f);
            MeasurePanel.Strip(strip, _tool.Child, false, _tool.Placement, _client.Pending);
            Assert.Equal("No parent", strip.Rows[1].Label);
            Assert.Equal("[RMB] From", strip.Rows[1].Text);
            MeasurePanel.Populate(strip, null, null, needsParent: true);
            Assert.Equal("Select From first.", strip.Rows[0].Text);
            Press(Right);
            Assert.False(_tool.Child);
        }

        [Fact]
        public void HandheldIdleDoesNotPickOrSurveyAndInputIsIndependentPerClient()
        {
            Equip();
            var other = new SelectionTests();
            other.Equip();
            Parent();
            Press(ShiftRight);
            Advance(1200);
            other.Advance(1200);
            Assert.False(other._tool.Child);
            Assert.Equal(MeasureAction.Auto, other._tool.Placement);
            Assert.Equal(0, other._pictures);
            Assert.Empty(other._sent);
            Assert.Equal(1, _pictures);
            Assert.Equal(0, _world.Casts);
            Assert.Empty(_copies);
            Assert.Empty(_sent);
        }

        [Fact]
        public void HandheldStripShowsOnlyAvailableActionsAndActualResult()
        {
            Equip();
            var strip = new PanelLayout(2, 36, (s, f) => new Vector2(s.Length * 13, 37) * f);
            var details = new PanelLayout(8, 0, (s, f) => new Vector2(s.Length * 13, 37) * f);
            Parent();
            Click();
            Press(ShiftRight);
            Press(ShiftRight);
            MeasurePanel.Strip(strip, _tool.Child, true, _tool.Placement, _client.Pending);
            MeasurePanel.Populate(details, _client.From, _client.Last, _tool.Sent);
            var screen = new Vector2(1920, 1080);
            Assert.True(strip.Prepare(screen, 16, 520, default));
            Assert.True(details.Prepare(screen, strip.Bounds.Bottom + 8, 520, default));
            Assert.Equal("GROUND", strip.Rows[0].Fitted);
            Assert.Contains("Shift + RMB", strip.Rows[1].Fitted);
            Assert.Equal("Measure Child Grid", strip.Rows[0].Label);
            var position = new Vector2(strip.Rows[1].X, strip.Rows[1].Y);
            MeasurePanel.Strip(strip, false, true, _tool.Placement, ToolPending.None);
            Assert.True(strip.Prepare(screen, 16, 520, default));
            Assert.Contains("Select Parent Grid", strip.Rows[0].Fitted);
            Assert.Equal("[LMB] Set From", strip.Rows[1].Label);
            Assert.Equal("[RMB] Measure", strip.Rows[1].Fitted);
            Assert.Equal(position, new Vector2(strip.Rows[1].X, strip.Rows[1].Y));
            Assert.Contains(details.Rows, r => r.Visible && r.Label == "Fixed");
            Assert.Contains(details.Rows, r => r.Visible && r.Fitted == "Sent to clipboard");
            MeasurePanel.Strip(strip, true, true, _tool.Placement, ToolPending.Child);
            Assert.Contains("Cancel", strip.Rows[1].Text);
            MeasurePanel.Strip(strip, true, true, _tool.Placement, ToolPending.Chat);
            Assert.DoesNotContain("RMB", strip.Rows[1].Text);
            MeasurePanel.Populate(details, null, null, uncertain: true);
            Assert.Contains("/sy measure clear", details.Rows[0].Text);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HandheldLostParentTakesPrecedenceOverChildAdvice(bool malformed)
        {
            Equip(false);
            Parent();
            Press(Left);
            var request = MeasureWire.Read(_sent.Last(), Connection);
            var reply = malformed ? Answer().Take(60).ToArray() : MeasureWire.Reply(request,
                new MeasureResult { Error = "Pick failed.", Failure = MeasureFailure.Support });
            _client.Receive(reply, true);
            Assert.Null(_client.From);
            Assert.True(_client.Uncertain);
            Assert.Equal(MeasureFailure.ParentLost, Assert.Single(_alerts));
            Assert.Equal("From lost. Select the parent again.", _toolAlert.ToolCaption);
            Assert.Empty(_copies);
            Assert.Empty(_lines);
        }

        [Theory]
        [InlineData(MeasureFailure.Access, "Admin access required.")]
        [InlineData(MeasureFailure.Unavailable, "Measurement unavailable. Check the session.")]
        public void HandheldLostParentPreservesAccessAndAvailabilityErrors(MeasureFailure failure, string caption)
        {
            Equip(false);
            Parent();
            Press(Left);
            var request = MeasureWire.Read(_sent.Last(), Connection);
            var rejected = new MeasureResult { Error = "Private server detail", Failure = failure };
            _client.Receive(MeasureWire.Reply(request, rejected), true);
            Assert.True(_client.Uncertain);
            Assert.Null(_client.From);
            Assert.Equal(failure, Assert.Single(_alerts));
            Assert.Equal(caption, _toolAlert.ToolCaption);
            Assert.Empty(_copies);
            Assert.Empty(_lines);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HandheldShiftCanStayDownThroughPlacementAndPick(bool direct)
        {
            Equip(direct);
            var pick = new ToolButtons { Shift = true, Left = true, NewLeft = true };
            Press(pick);
            if (!direct) _client.Receive(Answer(), true);
            Assert.True(_tool.Child);
            _world.Target = SupportTests.Grid(2);
            Advance(ToolControls.PickSpacing - 1);
            Press(ShiftRight);
            _tool.Sample(new ToolButtons { Shift = true });
            _tool.Sample(pick);
            _client.Update();
            if (!direct) _client.Receive(Answer(), true);
            Assert.Equal(MeasureReason.Explicit, _client.Last.Reason);
            Assert.Equal(PinMode.Fixed, _client.Last.Values.Mode);
            Assert.Equal(0, _world.Casts);
            Assert.Single(_copies);
            Assert.Empty(_alerts);
        }

        [Fact]
        public void HandheldConflictingModifiersAndSimultaneousButtonsDoNothing()
        {
            Equip();
            Press(new ToolButtons { Left = true, NewLeft = true, Conflict = true });
            Press(new ToolButtons { Right = true, NewRight = true, Conflict = true });
            Press(new ToolButtons { Left = true, NewLeft = true, Right = true, NewRight = true });
            Assert.Equal(0, _pictures);
            Assert.False(_tool.Child);
            Parent();
            Press(new ToolButtons { Shift = true, Right = true, NewRight = true, Conflict = true });
            Press(new ToolButtons { Shift = true, Left = true, NewLeft = true, Conflict = true });
            Assert.Equal(MeasureAction.Auto, _tool.Placement);
            Assert.Equal(1, _pictures);
            Assert.Empty(_copies);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HandheldErrorClearsOnHideOrNewAttempt(bool hide)
        {
            Equip(false);
            _world.Target = null;
            Click();
            Assert.Equal(MeasureFailure.Aim, Assert.Single(_alerts));
            Assert.True(_toolAlert.Active(1));
            if (hide)
            {
                _focus.Visible = false;
                _client.Update();
            }
            else
            {
                Press(Left);
                Assert.Equal(ToolPending.From, _client.Pending);
            }
            Assert.False(_toolAlert.Active(1));
            Assert.Null(_toolAlert.ToolCaption);
        }

        [Fact]
        public void HandheldBusyReplyKeepsTheChatParent()
        {
            Equip(false);
            Type("measure from");
            _client.Receive(Answer(), true); // Server pick cooldown is still active.
            _lines.Clear();
            _world.Target = SupportTests.Grid(2);
            Press(Left);
            _client.Receive(Answer(), true);
            Assert.Equal(MeasureFailure.Busy, Assert.Single(_alerts));
            Assert.NotNull(_client.From);
            Assert.Equal(ToolPending.None, _client.Pending);
            Assert.Empty(_copies);
            Assert.Empty(_lines);
        }

        [Fact]
        public void HandheldPickSpacingIsWiderThanTheServerWindow()
        {
            Assert.True(ToolControls.PickSpacing > MeasureServer.PickWindow);
        }

        [Fact]
        public void HandheldPickThatArrivesOneTickEarlyIsStillAccepted()
        {
            Equip(false);
            Parent();
            Press(Left);
            _server.Receive(9, false, 7, _sent.Last());
            _server.Update();
            _client.Receive(_answers.Last(), true);
            Assert.NotNull(_client.Last);
            int sent = _sent.Count;
            for (int i = 0; i < ToolControls.PickSpacing - 2; i++) _client.Update();
            Press(Left);
            Assert.Equal(sent, _sent.Count);
            Press(Left);
            Assert.Equal(sent + 1, _sent.Count);
            // The second packet reaches the server one tick sooner after the first than
            // the client spaced them.
            for (int i = 0; i < ToolControls.PickSpacing - 2; i++) _server.Update();
            _server.Receive(9, false, 7, _sent.Last());
            _server.Update();
            _client.Receive(_answers.Last(), true);
            Assert.Empty(_alerts);
            Assert.Equal(2, _copies.Count);
        }

        [Fact]
        public void HandheldDeniedGuestGetsOneCorrelatedAccessReply()
        {
            Equip(false);
            Press(Left);
            _world.Denied = true;
            var reply = Answer();
            _server.Receive(9, false, 7, _sent.Last());
            Assert.Single(_answers);
            Assert.Equal(0, _world.Reads);
            _world.Denied = false;
            _client.Receive(reply, true);
            Assert.Equal(MeasureFailure.Access, Assert.Single(_alerts));
            Assert.Equal(ToolPending.None, _client.Pending);
            Assert.Empty(_lines);
        }

        [Fact]
        public void HandheldFailedSendIsUnavailableWithoutLosingParent()
        {
            Equip(false);
            Parent();
            _sendFails = true;
            Press(Left);
            Assert.Equal(MeasureFailure.Unavailable, Assert.Single(_alerts));
            Assert.NotNull(_client.From);
            Assert.Equal(ToolPending.None, _client.Pending);
            Assert.Empty(_copies);
            Assert.Empty(_lines);
        }

        [Fact]
        public void HandheldDemotionCancelsPendingReportBeforePromotion()
        {
            Equip(false);
            Type("content");
            var report = ReportWire.Read(_reportData.Last(), Connection);
            _world.Denied = true;
            _client.Update();
            _world.Denied = false;
            _client.Update();
            _reports.Receive(ReportWire.Part(report, new byte[] { 65 }, 0), true);
            Assert.Empty(_copies);
            Assert.Empty(_notifications);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HandheldReportDuringClipboardCallbackSuppressesStaleFeedback(bool error)
        {
            Equip();
            Parent();
            _beforeCopy = () => Type("content");
            _clipboardError = error;
            Click();
            Assert.NotNull(_client.Last);
            Assert.False(_tool.Sent);
            Assert.Empty(_alerts);
            Assert.Empty(_lines);
            Assert.NotNull(ReportWire.Read(_reportData.Last(), Connection));
        }

        [Fact]
        public void HandheldDemotionRevokesGuestBehindAnotherQueuedGuest()
        {
            var peers = new Dictionary<ulong, ReportPeer>
            {
                [8] = new ReportPeer(Guid.NewGuid()), [9] = new ReportPeer(Guid.NewGuid())
            };
            bool denied = false;
            bool Admin(ulong id) => id != 9 || !denied;
            var access = new SelectionAccess(() => 0, () => true, id => peers[id], Admin, id => peers[id]);
            var world = new World(access);
            var service = new SelectionService(world, _content, new ClusterTable());
            var replies = new List<ulong>();
            var server = new MeasureServer(service, id => peers[id], Admin, id => false, access.Guest,
                (id, bytes) => { replies.Add(id); return true; }, ex => throw ex);
            foreach (ulong id in new ulong[] { 8, 9 })
            {
                var request = Ticket(MeasureAction.From);
                request.Connection = peers[id].Key;
                server.Receive(id, false, 0, MeasureWire.Request(request));
            }
            Assert.Equal(2, server.Waiting);
            denied = true;
            server.Update();
            denied = false;
            Assert.Equal(0, server.Waiting);
            server.Update();
            Assert.Equal(8UL, Assert.Single(replies));
            Assert.Equal(1, world.Reads);
            Assert.Equal(1, service.Count);
        }

        [Fact]
        public void HandheldAlertUsesBoundedCodesAndLeavesNewerChatAlone()
        {
            var alert = new CommandAlert();
            var q = Ticket(MeasureAction.From);
            foreach (MeasureFailure code in Enum.GetValues(typeof(MeasureFailure)))
            {
                if (code == MeasureFailure.None) continue;
                var packet = MeasureWire.Reply(q, new MeasureResult { Error = "secret", Failure = code });
                Assert.Equal(code, MeasureWire.ReadReply(packet, q).Failure);
                packet[56] = 127;
                Assert.Null(MeasureWire.ReadReply(packet, q));
                alert.Tool(code, q.Action, 10);
                Assert.DoesNotContain("chat", alert.ToolCaption);
                Assert.DoesNotContain("secret", alert.ToolCaption);
                Assert.Equal(ReplySeverity.Error, alert.Visible(189, 2));
                Assert.Equal(ReplySeverity.Normal, alert.Visible(190, 2));
            }
            alert.Observe(CommandWire.Error("newer"), 191);
            alert.Tool(MeasureFailure.None, 0, 192);
            Assert.Null(alert.ToolCaption);
            Assert.True(alert.Active(192));
        }
    }
}
