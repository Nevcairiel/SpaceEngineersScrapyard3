using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Hud;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public sealed partial class GroundDeliveryTests
    {
        private static Vector2 Extent(string s, float scale) => new Vector2(s.Length * 13, 37) * scale;

        private static string TextOf(PanelLayout panel)
            => string.Join(" ", panel.Rows.Where(r => r.Visible).Select(r => r.Label + " " + r.Fitted));

        private static void TitleBarOnly(PanelLayout strip, string title)
        {
            Assert.Equal(title, strip.Rows[0].Label);
            Assert.Equal(OverlayColours.Cyan, strip.Rows[0].Bar);
            Assert.All(strip.Rows.Skip(1), r => Assert.Null(r.Bar));
        }

        private const string LiveFrame = "Frame Live \u00b7 default limits 25\u00b0 / 3 m";
        private const string LiveChat = "Default limits 25\u00b0 / 3 m, this grid's static state and helper blocks. Check a spawned copy. ";
        private const string GroupsChat = "Other groups respawn. Avoid duplicate slots. ";

        private void FrameIs(string text, Color colour)
        {
            // No more letters than the live text, which the fullest panel is tested with. In the
            // game's font the longest tracked text is a little wider, and still has room.
            Assert.True(text.Length <= LiveFrame.Length);
            foreach (var size in new[] { new Vector2(1920, 1080), new Vector2(3440, 1440) })
            {
                _layout4d.Prepare(size, default, _ground, _tool, Wheel(), true);
                Assert.True(_layout4d.ShowDetails);
                var row = _layout4d.Details.Rows.Single(r => r.Visible && r.Label == "Frame");
                Assert.Equal(text, row.Label + " " + row.Fitted);
                Assert.Equal(colour, row.Colour);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void FrameSaysWhichLimitsAndGroupsATrialCovers(bool direct)
        {
            Link(direct, service: Warehouse());
            void Show(LiveGroup target)
            {
                // The host drops the old trial before its grids are gone.
                Enter(" clear");
                if (!direct) _host.Receive(9, false, 7, _sent.Last());
                Tick(16);
                _world.Target = _world.Parent = target;
                Enter();
                DeliverGround();
            }

            // One panel object goes from a paste to tracked pieces and back.
            Enter();
            DeliverGround();
            FrameIs(LiveFrame, MeterColours.Warning);
            Assert.InRange(_lines.Last().IndexOf(LiveChat), 0, _lines.Last().IndexOf("Offset "));

            Show(Member(20));
            FrameIs("Frame Tracked", MeterColours.Text);
            Assert.DoesNotContain("Default limits", _lines.Last());
            Assert.DoesNotContain("Other groups", _lines.Last());

            Show(Member(10));
            FrameIs("Frame Tracked \u00b7 other groups respawn", MeterColours.Warning);
            Assert.InRange(_lines.Last().IndexOf(GroupsChat), 0, _lines.Last().IndexOf("Offset "));
            Assert.DoesNotContain("Default limits", _lines.Last());

            Show(SupportTests.Grid(1));
            FrameIs(LiveFrame, MeterColours.Warning);
        }

        private const string PosesRow = " Several poses. Use one as built.";
        private const string PosesChat = " can lie in several poses, and which one this is isn't recorded. " +
            "The measure is for the piece as built: check that this one is.";

        [Theory]
        [InlineData(true, true)]
        [InlineData(false, true)]
        [InlineData(false, false)]
        public void ItsGroundOffsetIsFoundWithAWarning(bool direct, bool turned)
        {
            // A shed has another group as well, so its panel has both warnings.
            _world.Target = Member(10);
            Link(direct, service: Warehouse());
            Enter(" -1");
            DeliverGround();
            Assert.Equal("Tracked", Draft.Snapshot.Identity.Source.ToString());
            double bottom = Draft.View.Standing.Bottom;
            Assert.DoesNotContain("poses", _lines.Last());

            Tips("Shed", turned);
            Enter(" -1");
            DeliverGround();
            Assert.Equal(bottom, Draft.View.Standing.Bottom);
            Assert.Equal(turned, Draft.Snapshot.Identity.HasPoses);
            Assert.Equal(turned, _lines.Last().Contains(GroupsChat + "T/Shed" + PosesChat + " Offset"));
            Assert.Equal(turned, _lines.Last().Contains("poses"));
            var severity = turned ? ReplySeverity.Warning : ReplySeverity.Normal;
            Assert.Equal(severity, CommandWire.Severity(_lines.Last()));
            foreach (var size in new[] { new Vector2(1280, 720), new Vector2(1920, 1080), new Vector2(3440, 1440) })
            {
                _layout4d.Prepare(size, default, _ground, _tool, Wheel(), true);
                Assert.True(_layout4d.ShowStrip && _layout4d.ShowDetails);
                string text = TextOf(_layout4d.Details);
                Assert.Contains("Frame Tracked \u00b7 other groups respawn", text);
                Assert.Equal(turned, text.Contains(PosesRow));
            }

            Enter(" copy");
            DeliverGround();
            Assert.Equal("GroundOffset=\"-1\"", Assert.Single(_copies));
            Assert.Equal(CommandWire.FirstRow("GroundOffset=\"-1\". Sent to clipboard. Paste to verify." +
                (turned ? " T/Shed" + PosesChat : ""), severity), _lines.Last());
            _layout4d.Prepare(new Vector2(1920, 1080), default, _ground, _tool, Wheel(), true);
            Assert.Equal(turned, TextOf(_layout4d.Details).Contains(PosesRow));
        }

        [Fact]
        public void AFailedPredictionStillNamesItsLimits()
        {
            _terrain = new SlopeTerrain(40, Vector3D.Right);
            Link();
            Enter();
            DeliverGround();
            Assert.False(string.IsNullOrEmpty(Draft.View.Standing.Failure));
            FrameIs(LiveFrame, MeterColours.Warning);
            Assert.Contains(LiveChat, _lines.Last());
        }

        [Fact]
        public void OnlyTheToolTitleGetsAStripBarDuringSelectionAndPaste()
        {
            Link();
            var size = new Vector2(1920, 1080);
            var ground = new GroundLayout(Extent);
            var measure = new MeasureLayout(Extent);
            var b = new ToolButtons { ReloadHint = "R" };
            foreach (bool paste in new[] { false, true })
            {
                if (paste) _tool.PasteEntry();
                ground.Prepare(size, default, _ground, _tool, b, true);
                measure.Prepare(size, default, _client, _tool, true, b);
                Assert.True(ground.ShowStrip && measure.ShowStrip);
                TitleBarOnly(ground.Strip, "Ground");
                TitleBarOnly(measure.Strip, "Measure");
            }
        }

        [Theory]
        [InlineData(1920,1080)]
        [InlineData(3440,1440)]
        public void GroundAndMeasureShareAnchors(int width,int height)
        {
            Link();
            Enter(" -1.5");
            DeliverGround();
            var size = new Vector2(width,height);
            var alert = new RectangleF(width-550, height*.69f, 530, 80);
            var panel = new GroundLayout(Extent);
            var measure = new MeasureLayout(Extent);
            var b = Wheel();
            b.ReloadHint = "Left Ctrl+NumPad7 / Right Shift+F10 / Mouse4";
            Show();
            Input.Sample(new ToolButtons { WheelReset = true });
            panel.Prepare(size,alert,_ground,_tool,b,true);
            Assert.True(panel.ShowStrip && panel.ShowDetails);
            TitleBarOnly(panel.Strip, "Ground");
            var rows = panel.Details.Rows.Where(r => r.Visible).ToArray();
            Assert.Equal(OverlayColours.Cyan, rows[0].Bar);
            Assert.All(rows.Skip(1).Where(r => r.Label != null), r => Assert.Null(r.Bar));
            Assert.Equal(MeterColours.Warning, rows.Single(r => r.Fitted.Contains("ignores decks")).Bar);
            Assert.Equal(MeterColours.Error, rows.Single(r => r.Fitted.Contains("Wheel reset")).Bar);
            Assert.Contains("Copy",TextOf(panel.Strip));
            Assert.Contains("Clear",TextOf(panel.Strip));
            Assert.Contains("ignores decks",TextOf(panel.Details));
            Assert.Contains("Wheel reset",TextOf(panel.Details));
            Assert.True(panel.Details.Bounds.Bottom <= alert.Y);
            measure.Prepare(size,alert,_client,_tool,true,b);
            Assert.True(measure.ShowStrip);
            TitleBarOnly(measure.Strip, "Measure");
            Assert.Equal(measure.Strip.Bounds,panel.Strip.Bounds);
            var top = panel.Details.Bounds.Y;
            panel.Prepare(size,alert,_ground,_tool,b,false);
            Assert.False(panel.ShowStrip);
            Assert.Equal(top,panel.Details.Bounds.Y);
            b.Shift = true;
            panel.Prepare(size,alert,_ground,_tool,b,true);
            Assert.Contains("Raise",TextOf(panel.Strip));
            TitleBarOnly(panel.Strip, "Ground");
            Assert.Contains("Lower",TextOf(panel.Strip));
        }

        [Fact]
        public void GroundWarningAndErrorEachHaveOneBarAcrossWrappedLines()
        {
            Link();
            Enter(" -1.5");
            DeliverGround();
            Show();
            Input.Sample(new ToolButtons { WheelReset = true });
            var panel = new GroundLayout((s, f) =>
                Extent(s, f) * (s.StartsWith("Hypothetical") || s.StartsWith("Wheel reset") ? 2 : 1));
            panel.Prepare(new Vector2(1920, 1080), default, _ground, _tool, Wheel(), true);
            Assert.True(panel.ShowStrip && panel.ShowDetails);
            var rows = panel.Details.Rows.Where(r => r.Visible).ToArray();
            foreach (string prefix in new[] { "Hypothetical", "Wheel reset" })
            {
                int first = System.Array.FindIndex(rows, r => r.Fitted.StartsWith(prefix));
                Assert.InRange(first, 0, rows.Length - 2);
                var colour = prefix == "Hypothetical" ? MeterColours.Warning : MeterColours.Error;
                Assert.Equal(colour, rows[first].Bar);
                Assert.Equal(colour, rows[first + 1].Colour);
                Assert.Null(rows[first + 1].Bar);
                Assert.Equal(rows[first].Height + rows[first + 1].Height - 4, rows[first].BarHeight);
            }
        }

        [Fact]
        public void GroundCopyConfirmationHasAGreenBar()
        {
            Inspect();
            GroundClick(Left);
            DeliverGround();
            var panel = new GroundLayout(Extent);
            panel.Prepare(new Vector2(1920, 1080), default, _ground, null, Wheel(), true);
            Assert.True(panel.ShowDetails);
            var sent = Assert.Single(panel.Details.Rows, r => r.Visible && r.Fitted == "Sent to clipboard");
            Assert.Equal(MeterColours.Copy, sent.Bar);
        }

        [Theory]
        [InlineData(true, 1920, 1080)]
        [InlineData(false, 3440, 1440)]
        public void GroundCopyKeepsReadingsAndControlsInPlace(bool direct, int width, int height)
        {
            Link(direct);
            Enter(" 0.26");
            DeliverGround();
            var panel = new GroundLayout(Extent);
            var b = Wheel();
            b.ReloadHint = "R";
            void Draw()
            {
                panel.Prepare(new Vector2(width, height), default, _ground, _tool, b, true);
                Assert.True(panel.ShowStrip && panel.ShowDetails);
            }
            Draw();
            var idle = panel.Strip.Rows.ToArray();
            var readings = panel.Details.Rows.Where(r => r.Visible).ToArray();
            var bounds = panel.Strip.Bounds;
            GroundClick(Left);
            Assert.True(Draft.Pending);
            Draw();
            Assert.DoesNotContain("Requested", TextOf(panel.Details));
            Assert.Equal(readings, panel.Details.Rows.Take(readings.Length).ToArray());
            Assert.Equal(bounds, panel.Strip.Bounds);
            var pending = panel.Strip.Rows;
            for (int i = 0; i < idle.Length; i++)
            {
                Assert.Equal(idle[i].Label, pending[i].Label);
                Assert.Equal(idle[i].X, pending[i].X);
                Assert.Equal(idle[i].Y, pending[i].Y);
            }
            Assert.Equal("[R] Measure", pending[0].Fitted);
            Assert.Equal("Adjust", pending[1].Label);
            Assert.Equal(idle[1].Fitted, pending[1].Fitted);
            Assert.Equal("[LMB] Copy", pending[2].Label);
            Assert.Equal("[RMB] Cancel", pending[2].Fitted);
            Assert.Equal(idle[2].Colour, pending[2].Colour);
            Assert.True(pending[0].Colour.R < idle[0].Colour.R);
            Assert.True(pending[1].Colour.R < idle[1].Colour.R);
            Assert.True(pending[2].Accent.R < idle[2].Accent.R);
            var progress = panel.Details.Rows[readings.Length];
            Assert.Equal("Copying…", progress.Fitted);
            Assert.NotEqual(MeterColours.Copy, progress.Colour);
            var pendingBounds = panel.Details.Bounds;
            b.Shift = true;
            Draw();
            Assert.Contains("Release Shift for [RMB] Cancel", TextOf(panel.Strip));
            b.Shift = false;
            DeliverGround();
            Draw();
            Assert.Equal(idle, panel.Strip.Rows);
            Assert.Equal(readings, panel.Details.Rows.Take(readings.Length).ToArray());
            Assert.Equal(pendingBounds, panel.Details.Bounds);
            var sent = panel.Details.Rows[readings.Length];
            Assert.Equal("Sent to clipboard", sent.Fitted);
            Assert.Equal(progress.Y, sent.Y);
            Assert.Equal(MeterColours.Copy, sent.Bar);
            Assert.Equal("GroundOffset=\"0.26\"", Assert.Single(_copies));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void GroundCopyProgressEndsOnCancelOrClipboardFailure(bool cancel)
        {
            Link();
            Enter(" -1.5");
            DeliverGround();
            var panel = new GroundLayout(Extent);
            void Draw() => panel.Prepare(new Vector2(1920, 1080), default, _ground, _tool, Wheel(), true);
            GroundClick(Left);
            Draw();
            Assert.Contains("Copying…", TextOf(panel.Details));
            if (cancel) GroundClick(Right);
            else
            {
                _clipboardError = true;
                DeliverGround();
            }
            Draw();
            Assert.DoesNotContain("Copying…", TextOf(panel.Details));
            Assert.DoesNotContain("Sent to clipboard", TextOf(panel.Details));
            Assert.DoesNotContain("Cancel", TextOf(panel.Strip));
            Assert.Contains("[RMB] Clear", TextOf(panel.Strip));
            if (cancel) Assert.Contains("[LMB] Refresh", TextOf(panel.Strip));
            else Assert.Contains("Clipboard failed", TextOf(panel.Details));
            Assert.Empty(_copies);
        }

        [Fact]
        public void TypedCopyAndPasteDoNotAdvertiseHandheldProgressOrCancel()
        {
            Link();
            Enter(" 0.26");
            DeliverGround();
            var panel = new GroundLayout(Extent);
            void Draw() => panel.Prepare(new Vector2(1920, 1080), default, _ground, _tool, Wheel(), true);
            Enter(" copy");
            Assert.True(Draft.Pending);
            Draw();
            Assert.Contains("Waiting for command", TextOf(panel.Strip));
            Assert.DoesNotContain("Cancel", TextOf(panel.Strip));
            Assert.DoesNotContain("Copying…", TextOf(panel.Details));
            DeliverGround();
            GroundClick(Left);
            Draw();
            Assert.Contains("Copying…", TextOf(panel.Details));
            _tool.PasteEntry();
            Draw();
            Assert.Contains("Tool input paused", TextOf(panel.Strip));
            Assert.DoesNotContain("Cancel", TextOf(panel.Strip));
            Assert.DoesNotContain("Copying…", TextOf(panel.Details));
        }

        [Fact]
        public void PendingServerOffsetNeverAdvertisesCopy()
        {
            PendingWheel();
            var panel=new GroundLayout(Extent);
            panel.Prepare(new Vector2(1920,1080),default,_ground,null,Wheel(),true);
            Assert.True(panel.ShowStrip && panel.ShowDetails);
            Assert.Contains("Requested",TextOf(panel.Details));
            Assert.Contains("Cancel",TextOf(panel.Strip));
            Assert.DoesNotContain("Copy",TextOf(panel.Strip));
        }

        [Fact]
        public void TypedWaitAndPasteOverrideBothStrips()
        {
            Link();
            Enter();
            var measure=new MeasureLayout(Extent);
            var size=new Vector2(1920,1080);
            measure.Prepare(size,default,_client,_tool,true);
            Assert.Contains("Waiting",TextOf(measure.Strip));
            DeliverGround();
            _tool.PasteEntry();
            measure.Prepare(size,default,_client,_tool,true);
            Assert.Contains("paste",TextOf(measure.Strip));
            var panel=new GroundLayout(Extent);
            panel.Prepare(size,default,_ground,_tool,Wheel(),true);
            Assert.DoesNotContain("Copy",TextOf(panel.Strip));
            Assert.Contains("paste",TextOf(panel.Strip));
        }

        [Theory]
        [InlineData(120,0,-120,true)]
        [InlineData(-120,0,120,true)]
        [InlineData(120,240,120,false)]
        [InlineData(120,120,0,false)]
        [InlineData(0,120,120,true)]
        [InlineData(120,180,120,true)]
        public void RawWheelResetPrecedesBatching(int previous,int current,int delta,bool reset)
        {
            var history=new WheelInput();
            var b=default(ToolButtons);
            history.Read(ref b,0,120,120);
            history.Read(ref b,previous,current,delta);
            Assert.Equal(reset,b.WheelReset);
            Assert.Equal(reset?0:delta,b.WheelDelta);
            Assert.Equal(120,b.UnitsPerNotch);
        }
        [Theory]
        [InlineData(1920,1080)]
        [InlineData(3440,1440)]
        public void PendingWheelSurveyFitsBesideAlert(int width, int height)
        {
            _world.Target = GroundWireTests.PacketGroup(64, 128, 1);
            Link();
            Enter(" 0.25");
            DeliverGround();
            Assert.NotNull(Draft.View);
            Assert.False(Draft.Local);
            WheelInput(1);
            Assert.True(Draft.Pending);
            var view = new GroundLayout(Extent);
            var b = Wheel();
            b.ReloadHint = "Right Shift+NumPad9 / Left Ctrl+F10 / Mouse5";
            Show();
            Input.Sample(new ToolButtons { WheelReset = true });
            var alert = new RectangleF(width-500, height*.70f, 450, 96);
            view.Prepare(new Vector2(width,height),alert,_ground,_tool,b,true);
            Assert.True(view.ShowStrip && view.ShowDetails);
            string details = TextOf(view.Details);
            Assert.Contains("Wheel hits",details);
            Assert.Contains("Wheel reset",details);
            Assert.Contains("Requested",details);
            Assert.Contains("positive offset ignored",details);
            Assert.Null(view.Details.Rows.Single(r => r.Fitted == "Server adjustments").Bar);
            TitleBarOnly(view.Strip, "Ground");
            Assert.Contains("Cancel",TextOf(view.Strip));
            Assert.True(view.Details.Bounds.Bottom <= alert.Y);
        }

        [Fact]
        public void MissingReloadAndBlockedWheelKeepActionsVisible()
        {
            Link();
            Enter();
            DeliverGround();
            var view = new GroundLayout(Extent);
            var b = new ToolButtons { WheelBlocked = true };
            view.Prepare(new Vector2(1920,1080),default,_ground,_tool,b,true);
            Assert.True(view.ShowStrip);
            Assert.Contains("Bind Reload",TextOf(view.Strip));
            Assert.Contains("Shift-click",TextOf(view.Strip));
            b.Rebind = true;
            view.Prepare(new Vector2(1920,1080),default,_ground,_tool,b,true);
            Assert.Contains("rebind Reload",TextOf(view.Strip));
            Assert.Contains("Clear",TextOf(view.Strip));
        }

        [Fact]
        public void FailedPresentationCannotDeliverCopy()
        {
            Link();
            Enter();
            DeliverGround();
            _tool.Presented(true,Input.Capture(Wheel()),0);
            GroundClick(Left);
            var reply = AnswerGround();
            _tool.Presented(false,Input.Capture(Wheel()),0);
            _ground.Receive(reply,true);
            Assert.Empty(_copies);
            Assert.False(_ground.Sent);
        }
        [Fact]
        public void StaleIdleDraftReplacesCopyWithRefreshWithoutAButtonChange()
        {
            Link();
            Enter();
            DeliverGround();
            var view = new GroundLayout(Extent);
            var size = new Vector2(1920, 1080);
            view.Prepare(size, default, _ground, _tool, Wheel(), true);
            Assert.Contains("[LMB] Copy", TextOf(view.Strip));
            Draft.RequireRefresh();
            view.Prepare(size, default, _ground, _tool, Wheel(), true);
            Assert.Contains("[LMB] Refresh", TextOf(view.Strip));
            Assert.DoesNotContain("[LMB] Copy", TextOf(view.Strip));
            Assert.Contains("[RMB] Clear", TextOf(view.Strip));
        }

        private const string Away = "Out of range \u00b7 return to refresh";
        private const string Moved = "Moved or stale \u00b7 refresh";
        private const string AwayError = "Grid out of range. Return to it or clear the trial.";
        private const string MovedError = "Wait for the grid to stop or select it again.";

        private void TwoGrids(bool direct = false)
        {
            _world.Target = GroundWireTests.PacketGroup(2, 1);
            Link(direct);
            Enter(" -1.5");
            DeliverGround();
            Assert.True(Draft.Visible, string.Join(" / ", _lines));
        }

        // Shift rebuilds the strip, so the Shift row is read from a layout of its own.
        private readonly GroundLayout _shifted = new(Extent);

        // The warning in the panel, the colour of Refresh and the wheel hint, and the Shift row.
        private void GroundShows(string warning, bool grey)
        {
            var size = new Vector2(1920, 1080);
            _layout4d.Prepare(size, default, _ground, _tool, Wheel(), true);
            Assert.True(_layout4d.ShowStrip && _layout4d.ShowDetails);
            string text = TextOf(_layout4d.Details);
            Assert.Equal(warning == Away, text.Contains(Away));
            Assert.Equal(warning == Moved, text.Contains(Moved));
            var expected = grey ? MeterColours.Disabled : MeterColours.Control;
            var rows = _layout4d.Strip.Rows;
            var step = rows.Single(r => r.Label == "Adjust");
            Assert.Equal(expected, step.Colour);
            var click = rows.Single(r => r.Label == (warning == null ? "[LMB] Copy" : "[LMB] Refresh"));
            Assert.Equal(expected, click.Accent);
            Assert.Equal("[RMB] Clear", click.Fitted);
            Assert.Equal(MeterColours.Control, click.Colour);
            _shifted.Prepare(size, default, _ground, _tool, Wheel(0, true), true);
            rows = _shifted.Strip.Rows;
            Assert.Equal(expected, rows.Single(r => r.Fitted?.Contains("Raise") == true).Colour);
            Assert.Equal(expected, rows.Single(r => r.Label == "Adjust").Colour);
        }

        private string Refused(string action)
        {
            switch (action)
            {
                case "wheel": WheelInput(1); break;
                case "shift": GroundClick(new ToolButtons { Shift = true, Left = true, NewLeft = true }); break;
                case "click": GroundClick(Left); break;
                default: Enter(" copy"); return _lines.Last();
            }
            return _ground.ErrorCaption;
        }

        [Theory]
        [InlineData("wheel", 1)]
        [InlineData("shift", 1)]
        [InlineData("click", 2)]
        [InlineData("chat", 2)]
        public void GuestIsToldThatASelectedGridIsOutOfRange(string action, long first)
        {
            TwoGrids();
            GroundShows(null, false);
            int sent = _sent.Count;
            _guest.Away.Add(first);
            Tick();
            Assert.True(Draft.NeedsRefresh);
            GroundShows(Away, true);
            Assert.Contains(AwayError, Refused(action));

            // Some of the grids are back, but not all.
            _guest.Away.Add(3 - first);
            _guest.Away.Remove(first);
            Tick();
            GroundShows(Away, true);
            Assert.Contains(AwayError, Refused(action));
            Assert.Equal(sent, _sent.Count);
            Assert.Empty(_copies);
            Assert.False(Draft.Pending);
            Assert.Equal(-1.5f, Draft.View.Offset);

            _guest.Away.Clear();
            Tick();
            GroundShows(Moved, false);
            GroundClick(Left);
            Assert.Equal(sent + 1, _sent.Count);
            Assert.Equal(GroundAction.Refresh, GroundWire.Read(_sent.Last(), Connection).Request.Action);
            DeliverGround();
            Assert.False(Draft.NeedsRefresh);
            GroundShows(null, false);
            Assert.Equal(-1.5f, Draft.View.Offset);
            Assert.Empty(_copies);
        }

        [Theory]
        [InlineData("moved")]
        [InlineData("physics")]
        [InlineData("host")]
        public void OtherInterruptionsKeepTheOldWording(string cause)
        {
            TwoGrids(cause == "host");
            if (cause == "moved") _world.Parent.Grids[0].Linear = Vector3D.Right;
            else if (cause == "physics") _world.MissingBody = true;
            else _guest.Away.Add(2);
            _ground.Update();
            Assert.True(Draft.NeedsRefresh);
            GroundShows(Moved, false);
            Assert.Equal(MovedError, Refused("wheel"));
            Assert.Contains(MovedError, Refused("chat"));
            Assert.Empty(_copies);
        }

        [Fact]
        public void ARemovedWheelIsNotOutOfRange()
        {
            _world.Target = GroundWireTests.PacketGroup(2, 1, tyres: 1);
            Link();
            Enter();
            DeliverGround();
            Assert.True(Draft.Visible, string.Join(" / ", _lines));
            _world.Parent.Grids[1].Wheels.Clear();
            _ground.Update();
            Assert.True(Draft.NeedsRefresh);
            GroundShows(Moved, false);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TypedCopySaysWhyItWasInterrupted(bool away)
        {
            TwoGrids();
            Enter(" copy");
            Assert.True(Draft.Pending);
            if (away) _guest.Away.Add(2);
            else _world.Parent.Grids[0].Linear = Vector3D.Right;
            _ground.Update();
            Assert.False(Draft.Pending);
            Assert.Contains(away ? "Grid out of range or gone. If it is still there, return and use /sy ground copy." :
                "Grid moved. Wait for it to stop, then use /sy ground copy to refresh.", _lines.Last());
            int lines = _lines.Count;

            // If the grid was deleted, the server's notice ends the trial without a second message.
            var view = Draft.View;
            _ground.Receive(GroundWire.Lost(Connection, view.Trial, view.Revision, SelectionLoss.Closed), true);
            Assert.Null(Draft.View);
            Assert.Equal(lines, _lines.Count);
            Assert.Empty(_copies);
        }
    }
}
