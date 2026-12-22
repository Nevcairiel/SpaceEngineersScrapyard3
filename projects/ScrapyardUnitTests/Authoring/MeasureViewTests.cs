using System;
using System.IO;
using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public class MeasureViewTests : SelectionTestBase
    {
        // The width the tool panels have on the screen.
        private static float PanelWidth(int width, int height) =>
            (float)Math.Min(width - 32, Math.Max(520, Math.Ceiling(height * 520 / 1080.0)));

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PreviewFollowsReferenceAndActualBottomAcrossWire(bool upsideDown)
        {
            var def = PlanBuilder.Box(3, 5, 6).Static().Build();
            def.Mod = "A";
            def.Id = "Frame";
            def.Pivot = new Vector3(20, 4, 3);
            def.Up = Vector3.Up;
            def.Forward = Vector3.Right;
            def.Footprint = new BoxOverride { Min = new Vector3(-2, 0, -3), Max = new Vector3(4, 3, 5) };
            _content.Structures.Add(def.Key, def);
            var group = SupportTests.Grid(1);
            group.Grids.Add(SupportTests.Grid(9, 1).Grids[0]);
            group.Hit = 9;
            group.Grids[1].Name = "Wheel";
            var pose = MatrixD.CreateRotationY(0.76) * MatrixD.CreateRotationX(upsideDown ? Math.PI : 0.4);
            pose.Translation = new Vector3D(8e7, -6e7, 3e7);
            group.Grids[0].World = pose;
            group.Grids[1].World = MatrixD.CreateTranslation(1, -2, 0) * pose;
            _world.Target = _world.Parent = group;
            var expected = _service.From(_local, _ray, def.Key).Parent;
            StartDelivery();
            Deliver("measure parent as A/Frame");
            var role = _client.From;
            Assert.Equal(1, role.Reference);
            Assert.Equal(9, role.Hit);
            Assert.Equal(FrameSource.LiveOverride, role.Source);
            var d = role.Drawing;
            Assert.Equal(expected.Pose.Measure.Box, d.Box);
            Assert.Equal(expected.Pose.Measure.MeasuredBox, d.MeasuredBox);
            Assert.NotEqual(0, d.Box.Min.Y);
            var view = new MeasureView(_client, Bind);
            view.Update(1);
            var canvas = new Canvas();
            var delta = new Vector3D(3, 2, -15);
            foreach (var shift in new[] { Vector3D.Zero, delta })
            {
                _bound[1].World = pose * MatrixD.CreateTranslation(shift);
                canvas.Paint(view);
                Assert.Equal(26, canvas.Lines.Count);
                Assert.Equal(6, canvas.Lines.Count(x => x.Style == PreviewLine.Bottom));
                Assert.Contains(canvas.Labels, x => x.Text.Contains("Footprint override"));
                Assert.Contains(canvas.Labels, x => x.Text.Contains("Wheel > grid1"));
                foreach (var box in new[] { d.Box, d.MeasuredBox })
                {
                    var vertices = canvas.Lines.Where(x => (x.Style == PreviewLine.Blocks) == (box == d.MeasuredBox))
                        .SelectMany(x => new[] { x.A, x.B }).Distinct().ToList();
                    Assert.Equal(8, vertices.Count);
                    foreach (var corner in box.GetCorners())
                    {
                        var world = Vector3D.Transform(corner, expected.World) + shift;
                        Assert.Contains(vertices, p => (world - p).Length() < 1e-6);
                    }
                }
                Assert.True((canvas.Lines[0].A - Vector3D.Transform(d.Box.Min, expected.World) - shift).Length() < 1e-6);
            }
        }

        [Theory]
        [InlineData(10, 11)]
        [InlineData(11, 10)]
        [InlineData(11, 12)]
        public void PartWarningsAndIndependentFrames(int parent, int measured)
        {
            StartDelivery(false, Warehouse(true));
            _world.Target = _world.Parent = Member(parent);
            Deliver("measure parent");
            _world.Target = Member(measured);
            Deliver("measure");
            var view = new MeasureView(_client, Bind);
            view.Update(1);
            var canvas = new Canvas();
            canvas.Paint(view);
            Assert.Equal(28, canvas.Lines.Count);
            Assert.Contains(canvas.Labels, x => x.Text.Contains("Measure only") && x.Text.Contains("T/Shed"));
            if (measured == 12)
            {
                Assert.Contains(_lines, line => line.Contains("prefab position"));
                Assert.Contains(canvas.Labels, x => x.Text.Contains("Truck (1)"));
                Assert.Contains(canvas.Labels, x => x.Text.Contains("Truck (2)"));
            }
            else Assert.Contains(canvas.Labels, x => x.Text.Contains("respawn"));
            var old = canvas.Lines.ToArray();
            _bound[11].World = MatrixD.CreateTranslation(30, 0, 0);
            canvas.Paint(view);
            for (int i = 0; i < old.Length; i++)
                Assert.Equal(old[i].Child == (measured == 11) ? 30 : 0, canvas.Lines[i].A.X - old[i].A.X, 6);
            Assert.Empty(_copies);
        }

        [Theory]
        [InlineData(900, 410, 30)]   // Strip extends left of the ordinary preview stack.
        [InlineData(900, 410, 130)]  // Details do too.
        [InlineData(1920, 1600, 200)]
        public void ProjectedTagsRespectToolPanels(int width, int x, int y)
        {
            var view = Pair();
            var canvas = new Canvas { Point = new Vector3D(2.0 * x / width - 1, 1 - 2.0 * (y + 25) / 720, 0) };
            var size = new Vector2(width, 720);
            var offset = new Vector2(33, 75);
            var camera = new Vector3D(0, 0, 100);
            var strip = new RectangleF(width - 516, 16, 500, 60);
            var details = new RectangleF(width - 516, 84, 500, 160);
            view.Draw(canvas, 1, size, offset, camera, Vector3D.Forward, default, strip, details);
            Assert.Equal(2, canvas.Projected.Count);
            Assert.Empty(canvas.Labels);
            Assert.Equal(28, canvas.Lines.Count);

            canvas.Point = new Vector3D(-.6, .35, 0);
            view.Draw(canvas, 1, size, offset, camera, Vector3D.Forward, default, strip, details);
            Assert.Contains(canvas.Labels, t => t.Text == "[P] Parent");
            Assert.Contains(canvas.Labels, t => t.Text == "[M] Measured");
        }

        [Theory]
        [InlineData(1920, 1080, 1600, 260)]  // Right below the panel.
        [InlineData(3440, 1440, 2670, 200)]  // Left of the panel, inside the column used without one.
        [InlineData(3440, 1440, 2670, 40)]   // Left of the strip.
        public void TagsUseTheRoomAroundThePanel(int width, int height, int x, int y)
        {
            var view = Pair();
            var canvas = new Canvas { Point = new Vector3D(2.0 * x / width - 1, 1 - 2.0 * (y + 25) / height, 0) };
            float panel = PanelWidth(width, height);
            var strip = new RectangleF(width - 16 - panel, 16, panel, 60);
            var details = new RectangleF(width - 16 - panel, 84, panel, 160);
            Assert.True(x > width * .55f && x + 60 < width);
            view.Draw(canvas, 1, new Vector2(width, height), Vector2.Zero, new Vector3D(0, 0, 100),
                Vector3D.Forward, default, strip, details);
            Assert.Contains(canvas.Labels, t => t.Text == "[P] Parent");
            Assert.All(canvas.Labels, t =>
            {
                float right = t.At.X + t.Text.Length * 9;
                foreach (var box in new[] { strip, details })
                    Assert.True(right <= box.X || t.At.Y >= box.Bottom || t.At.Y + 17 <= box.Y);
            });
        }

        [Theory]
        [InlineData(1280, 720)]
        [InlineData(1920, 1080)]
        [InlineData(3440, 1440)]
        public void WithAPanelTheViewWritesNothingButTags(int width, int height)
        {
            var view = Pair();
            foreach (var role in new[] { _client.From, _client.Last.Measured })
            {
                var d = role.Drawing;
                role.Drawing = new MeasureDrawing(d.ToPiece, new BoundingBox(d.Box.Min, d.Box.Max + Vector3.One),
                    d.MeasuredBox, new[] { d.Member(0) });
                role.Moving = true;
            }
            view = new MeasureView(_client, Bind);
            view.Update(1);
            var canvas = new Canvas { Point = new Vector3D(-.6, .35, 0) };
            float panel = PanelWidth(width, height);
            void Paint()
            {
                canvas.Labels.Clear();
                canvas.Lines.Clear();
                view.Draw(canvas, 1, new Vector2(width, height), Vector2.Zero, new Vector3D(0, 0, 100), Vector3D.Forward,
                    default, new RectangleF(width - 16 - panel, 16, panel, 60), new RectangleF(width - 16 - panel, 84, panel, 160));
            }
            foreach (var state in new[] { (true, true), (false, true), (true, false), (false, false) })
            {
                _bound[1].Live = state.Item1;
                _bound[2].Live = state.Item2;
                Paint();
                var tags = new[] { state.Item1 ? "[P] Parent" : null, state.Item2 ? "[M] Measured" : null };
                Assert.Equal(tags.Where(t => t != null), canvas.Labels.Select(l => l.Text));
            }
            _client.Retire(_client.From);
            Paint();
            Assert.Empty(canvas.Labels);
        }

        [Theory]
        [InlineData("binding", false)]
        [InlineData("binding", true)]
        [InlineData("world", false)]
        [InlineData("world", true)]
        [InlineData("place", false)]
        [InlineData("place", true)]
        [InlineData("none", false)]
        public void OutlineIsHiddenExactlyWhenNoLineIsDrawn(string cause, bool child)
        {
            long id = child ? 2 : 1;
            if (cause == "binding") _missingId = id;
            var view = Pair();
            if (cause == "world") _bound[id].Live = false;
            if (cause == "place") _bound[id].World = MatrixD.CreateTranslation(1e13, 0, 0);
            var canvas = new Canvas();
            canvas.Paint(view);
            var lines = canvas.Lines.ToArray();
            var labels = canvas.Labels.ToArray();
            var state = view.Outlines();
            foreach (bool role in new[] { false, true })
            {
                bool hidden = (role ? state.Child : state.From) == OutlineState.Hidden;
                Assert.Equal(cause != "none" && role == child, hidden);
                Assert.Equal(hidden, lines.All(l => l.Child != role));
            }
            canvas.Paint(view);
            Assert.Equal(lines, canvas.Lines);
            Assert.Equal(labels, canvas.Labels);
        }

        [Fact]
        public void ChatPreviewTagsUseOnlyDrawnRowsOfBothRoles()
        {
            var view = Pair();
            var canvas = new Canvas { Point = new Vector3D(.5, 1 - 2.0 * (240 + 25) / 720, 0) };
            canvas.Paint(view);
            Assert.Contains(canvas.Labels, l => l.Text == "[P] Parent");
            Assert.Contains(canvas.Labels, l => l.Text == "[M] Measured");

            // In the same right-hand column a tag may not cover the second role.
            canvas.Point = new Vector3D(.5, 1 - 2.0 * (95 + 25) / 720, 0);
            canvas.Paint(view);
            Assert.Contains(canvas.Labels, l => l.Child && l.Text.StartsWith("[M] Measured  "));
            Assert.DoesNotContain(canvas.Labels, l => l.Text == "[P] Parent" || l.Text == "[M] Measured");

            // Removing the result frees that space immediately.
            for (int i = 0; i < 1200; i++) _client.Update();
            view.Update(1201);
            canvas.Paint(view);
            Assert.Contains(canvas.Labels, l => l.Text == "[P] Parent");
        }

        [Fact]
        public void BindingRetriesOnlyOnUpdateAndNeverUsesTheLastPose()
        {
            _missingId = 1;
            var view = Pair("ground");
            var canvas = new Canvas();
            canvas.Paint(view);
            Assert.Equal(14, canvas.Lines.Count);
            Assert.DoesNotContain(canvas.Labels, x => x.Text.Contains("yaw"));
            Assert.Contains(canvas.Labels, x => x.Text.StartsWith("[P] Parent \u00b7 outline hidden"));
            var strip = new RectangleF(764, 16, 500, 60);
            var details = new RectangleF(764, 84, 500, 160);
            var offset = new Vector2(33, 75);
            canvas.Labels.Clear();
            view.Draw(canvas, 1, new Vector2(1280, 720), offset, new Vector3D(0, 0, 100),
                Vector3D.Forward, default, strip, details);
            Assert.Equal("[M] Measured", Assert.Single(canvas.Labels).Text);
            _missingId = 0;
            for (int i = 2; i < 31; i++) view.Update(i);
            Assert.Equal(2, _attempts);
            view.Update(31);
            _bound[2].World = MatrixD.CreateRotationX(0.6);
            canvas.Paint(view);
            Assert.Equal(28, canvas.Lines.Count);
            Assert.Contains(canvas.Labels, x => x.Text.Contains("Ground \u00b7 XZ and yaw") && x.Text.Contains("pitch/roll"));
            Assert.Contains(canvas.Lines, x => x.Child && x.Style == PreviewLine.Bottom && x.A.Y != x.B.Y);
            var parent = _bound[1];
            parent.Live = false;
            canvas.Paint(view);
            Assert.DoesNotContain(canvas.Lines, x => !x.Child);
            view.Update(32);
            Assert.Equal(1, parent.Stops);
            Assert.Equal(3, _attempts);
            view.Update(61);
            Assert.NotSame(parent, _bound[1]);
            _bound[1].Changed = true;
            _bound[1].Live = false;
            view.Update(62);
            Assert.Null(_client.Last);
            Assert.NotNull(_client.From);
            Assert.Null(_client.From.Drawing);
            Assert.Equal(1, _bound[2].Stops);
            Assert.Single(_copies);
            canvas.Paint(view);
            Assert.Empty(canvas.Lines);
            Deliver("measure fixed");
            view.Update(63);
            Assert.True(view.Active);
            view.Unload();
            view.Unload();
            Assert.All(_bound.Values, b => Assert.Equal(1, b.Stops));
        }

        [Fact]
        public void ExtraChildNeverBindsOrChangesParentOrClipboard()
        {
            _extra = 2;
            var view = Pair();
            Assert.Null(_client.Last);
            Assert.NotNull(_client.From.Drawing);
            Assert.Single(_bound);
            Assert.Single(_copies);
            Assert.True(view.Active);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ReplacingAnAdminBetweenUpdateAndDrawHidesBothRoles(bool connection)
        {
            var view = Pair();
            var canvas = new Canvas();
            canvas.Paint(view);
            Assert.NotEmpty(canvas.Lines);
            if (connection) _world.Peer = new Scrapyard.Engine.Reports.ReportPeer(Guid.NewGuid());
            else _world.Visitor = new object();
            canvas.Paint(view);
            Assert.Empty(canvas.Lines);
            Assert.Empty(canvas.Labels);
            Assert.Null(_client.From);
        }

        [Fact]
        public void AccessIsRecheckedEvenWhilePaused()
        {
            var view = Pair();
            var canvas = new Canvas();
            canvas.Paint(view);
            Assert.NotEmpty(canvas.Lines);
            _world.Denied = true;
            canvas.Paint(view);
            Assert.Empty(canvas.Lines);
            Assert.Empty(canvas.Labels);
            _world.Denied = false;
            view.Update(2);
            Assert.Null(_client.From);
            Assert.All(_bound.Values, b => Assert.Equal(1, b.Stops));
        }

        [Theory]
        [InlineData(1280, 720, 0.75f)]
        [InlineData(1920, 1080, 0.75f)]
        [InlineData(800, 360, 0.75f)]
        [InlineData(800, 360, 0.32f)] // Also force a collision with the detail stack.
        public void PreviewLabelsAvoidVisibleAlertUntilExpiry(int width, int height, float alertY)
        {
            var view = Pair();
            // The tag sits 8 pixels above the projected point and is 17 pixels tall.
            double projectedY = 1 - 2 * (alertY + 16.5 / height);
            var canvas = new Canvas { Point = new Vector3D(width == 800 ? -0.15 : 0, projectedY, 0) };
            var alert = new CommandAlert();
            alert.Observe("ERROR  test", 0);
            var offset = new Vector2(33, 75);
            var bounds = new RectangleF(width / 2f - 115, height * alertY - 16, 230, 32);
            void Paint(int tick)
            {
                canvas.Labels.Clear();
                view.Draw(canvas, 1, new Vector2(width, height), offset, new Vector3D(0, 0, 100),
                    Vector3D.Forward, alert.Visible(tick, 1) == ReplySeverity.Error ? bounds : default);
            }
            Paint(179);
            Assert.NotEmpty(canvas.Lines);
            Assert.Contains(canvas.Labels, l => l.Text.StartsWith("[P] Parent  "));
            Assert.All(canvas.Labels, label =>
            {
                var p = label.At - offset;
                Assert.True(p.X >= bounds.Right || p.X + label.Text.Length * 9 <= bounds.X ||
                    p.Y >= bounds.Bottom || p.Y + 17 <= bounds.Y);
            });
            Paint(180);
            Assert.Contains(canvas.Labels, l => l.Text == "[P] Parent");
        }

        [Fact]
        public void LayoutProtectsReticleAndCachesWidthsWithoutExtendingTime()
        {
            var view = Pair();
            var canvas = new Canvas();
            canvas.Paint(view, 0);
            Assert.Empty(canvas.Lines);
            canvas.Paint(view, 1, 0);
            Assert.Empty(canvas.Labels);
            view.Draw(null, 1, new Vector2(1280, 720), Vector2.Zero, Vector3D.Zero, Vector3D.Forward);
            canvas.MissingFont = true;
            canvas.Paint(view);
            Assert.Empty(canvas.Labels);
            canvas.MissingFont = false;
            canvas.Paint(view);
            Assert.DoesNotContain(canvas.Labels, x => x.Text.Contains("Helper blocks"));
            Assert.Contains(_lines, line => line.Contains("Helper blocks"));
            var tags = canvas.Labels.Where(x => x.Text == "[P] Parent" || x.Text == "[M] Measured").ToArray();
            Assert.Equal(2, tags.Length);
            Assert.True(Math.Abs(tags[0].At.Y - tags[1].At.Y) >= 17);
            Assert.All(tags, x => Assert.True(x.At.Y + 17 <= 75 + 360 - 28));
            canvas.Point = new Vector3D(0, -55.0 / 360, 0);
            canvas.Paint(view);
            Assert.Contains(canvas.Labels, x => x.Text == "[M] Measured");
            Assert.DoesNotContain(canvas.Labels, x => x.Text == "[M] Measured" &&
                x.At.Y < 75 + 360 + 28 && x.At.Y + 17 > 75 + 360 - 28);
            int measures = canvas.Measures;
            canvas.Paint(view, 2);
            Assert.Equal(measures, canvas.Measures);
            view.Draw(canvas, 1, new Vector2(1280, 1024), new Vector2(33, 75), Vector3D.Zero, Vector3D.Forward);
            Assert.True(canvas.Measures > measures);
            measures = canvas.Measures;
            canvas.Paint(view, 1, 800);
            Assert.True(canvas.Measures > measures);
            Assert.All(canvas.Labels, x =>
            {
                Assert.InRange(x.At.X, 33, 833 - x.Text.Length * 9);
                Assert.InRange(x.At.Y, 75, 795 - 17);
            });
            Assert.All(canvas.Labels.GroupBy(x => x.Child), group => Assert.InRange(group.Count(), 1, 5));
            _bound[1].World = _bound[2].World = MatrixD.CreateTranslation(0, 0, 200);
            canvas.Paint(view);
            Assert.Empty(canvas.Projected);
            Assert.NotEmpty(canvas.Labels);
            _bound[2].World = MatrixD.Identity;
            canvas.Point = new Vector3D(double.NaN);
            canvas.Paint(view);
            Assert.DoesNotContain(canvas.Labels, x => x.Text == "[M] Measured");
            canvas.Fault = true;
            Assert.Throws<InvalidOperationException>(() => canvas.Paint(view));
            Assert.NotNull(_client.Last);
            for (int i = 0; i < 1200; i++) { _client.Update(); view.Update(i + 2); }
            Assert.Null(_client.Last);
            Assert.NotNull(_client.From);
            Assert.Single(_copies);
        }

        // Reads the source text of the session's Draw, because drawing runs only on a game
        // client and the in-game cases run on the dedicated server, which draws nothing. It
        // catches the measurement drawn after the signal check or without its guard, as long
        // as the text is written as here; it fails on a mere reformat or a move into a helper
        // and misses a break that keeps the text, such as a condition put around the call or
        // a return before it.
        [Fact]
        public void MeasurementDrawingIsIndependentOfSignalSettings()
        {
            string code = File.ReadAllText(Path.Combine(RepositoryPaths.EngineSource, "..", "Game", "ScrapyardSession.cs"));
            string draw = code.Substring(code.IndexOf("public override void Draw()", StringComparison.Ordinal));
            Assert.True(draw.IndexOf("try { DrawMeasurement(); }", StringComparison.Ordinal) <
                draw.IndexOf("if (_link == null", StringComparison.Ordinal));
            Assert.Contains("try { DrawMeasurement(); }", draw);
            Assert.Contains("_previewGuard.Caught", draw);
            Assert.Contains("_drawGuard.Caught", draw);
            Assert.Contains("StopMeasurementView();", code);
        }
    }
}
