using System.Linq;
using Scrapyard.Engine.Authoring;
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
    }
}
