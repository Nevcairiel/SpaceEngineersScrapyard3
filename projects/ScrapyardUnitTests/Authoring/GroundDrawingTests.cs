using System;
using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Hud;
using Scrapyard.Engine.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public sealed partial class GroundDeliveryTests
    {
        private static readonly Vector2 WindowOrigin = new(43, 82);

        private static void NearPixel(Vector2 expected, Vector2 actual) =>
            Assert.True((expected - actual).Length() < .01f, $"Expected {expected}, got {actual}");

        [Theory]
        [InlineData(1920, 1080, 55)]
        [InlineData(3440, 1440, 80)]
        public void BothBottomPerimetersMatchTheProjectedCellEdges(int width, int height, int degrees)
        {
            // Four large cells across X and three across Z. The live grid
            // origin is at cell zero, half a cell above the bottom face.
            Start();
            _world.Target.Grids[0].Data.Blocks.RemoveAll(b => b.Min.Z == 3);
            Enter(" -1.5");
            DeliverGround();
            var eye = new Vector3D(3, 10, 32);
            double fov = degrees * Math.PI / 180;
            var projection = MatrixD.CreateLookAt(eye, eye + Vector3D.Forward, Vector3D.Up) *
                MatrixD.CreatePerspectiveFieldOfView(fov, width / (double)height, .1, 200);
            var canvas = new SurfaceCanvas { Projection = p => Vector3D.Transform(p, projection) };
            new GroundView().Draw(canvas, Draft, new Vector2(width, height), WindowOrigin,
                eye, Vector3D.Forward, default, default, default);

            // Compute ideal pixels analytically, independently of the
            // projection matrix, captured bounds and standing transform.
            double focal = height / (2 * Math.Tan(fov / 2));
            Vector2 Pixel(double x, double y, double z)
            {
                double scale = focal / (eye.Z - z);
                return WindowOrigin + new Vector2((float)(width / 2 + (x - eye.X) * scale),
                    (float)(height / 2 - (y - eye.Y) * scale));
            }

            void Check(GroundLine kind, Color colour, double y)
            {
                var corners = new[] { Pixel(-1.25, y, -1.25), Pixel(8.75, y, -1.25),
                    Pixel(8.75, y, 6.25), Pixel(-1.25, y, 6.25) };
                var edges = canvas.Edges.Where(l => l.Kind == kind && l.Colour == colour).ToList();
                Assert.Equal(4, edges.Count);
                for (int i = 0; i < 4; i++)
                {
                    var p = corners[i];
                    var q = corners[(i + 1) % 4];
                    Assert.Contains(edges, e => (e.A - p).Length() < .01 && (e.B - q).Length() < .01 ||
                        (e.A - q).Length() < .01 && (e.B - p).Length() < .01);
                }
            }
            Check(GroundLine.Bottom, MeterColours.Ruler, -1.25);
            Check(GroundLine.Prediction, OverlayColours.Amber, 10 - 1.5);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void OffscreenEdgesEndAtViewportBoundary(bool horizontal)
        {
            Inspect();
            var canvas = new SurfaceCanvas
            {
                Projection = v => new Vector3D(v.X * (horizontal ? .2 : .05), v.Z * (horizontal ? .05 : .2), 0)
            };
            new GroundView().Draw(canvas, Draft, new Vector2(1920, 1080), WindowOrigin,
                Vector3D.Backward * 100, Vector3D.Forward, default, default, default);
            foreach (var kind in new[] { GroundLine.Bottom, GroundLine.Prediction })
            {
                var lines = canvas.Edges.Where(l => l.Kind == kind).ToArray();
                Assert.Equal(3, lines.Length);
                var points = lines.SelectMany(l => new[] { l.A - WindowOrigin, l.B - WindowOrigin }).ToArray();
                Assert.All(points, p =>
                {
                    Assert.InRange(p.X, -.01f, 1920.01f);
                    Assert.InRange(p.Y, -.01f, 1080.01f);
                });
                Assert.Equal(2, points.Count(p => horizontal ? Math.Abs(p.X - 1920) < .01 : Math.Abs(p.Y) < .01));
            }
        }

        [Fact]
        public void OutlineIsSplitAroundEveryDrawnPanel()
        {
            Inspect();
            var view = Draw4d(new RectangleF(980, 0, 40, 1080), new RectangleF(1100, 0, 60, 1080),
                new RectangleF(1320, 0, 80, 1080));
            foreach (var kind in new[] { GroundLine.Bottom, GroundLine.Prediction })
            {
                var spans = view.Edges.Where(l => l.Kind == kind && l.A.X != l.B.X)
                    .Select(l => (Left: Math.Min(l.A.X, l.B.X) - WindowOrigin.X,
                        Right: Math.Max(l.A.X, l.B.X) - WindowOrigin.X)).OrderBy(l => l.Left).ToArray();
                Assert.Equal(8, spans.Length);
                // Both horizontal edges, with three pixels of clearance.
                var expected = new[] { (882, 977), (1023, 1097), (1163, 1317), (1403, 1506) };
                for (int i = 0; i < spans.Length; i++)
                {
                    Assert.Equal(expected[i / 2].Item1, spans[i].Left, 2);
                    Assert.Equal(expected[i / 2].Item2, spans[i].Right, 2);
                }
            }
        }

        [Fact]
        public void RefreshRequiredHidesGeometryEvenWhileBound()
        {
            SixWheels();
            Draft.RequireRefresh();
            Assert.True(Draft.Visible && Draft.NeedsRefresh);
            var canvas = Draw4d();
            Assert.Empty(canvas.Points);
            Assert.Empty(canvas.Lines);
            Assert.Empty(canvas.Edges);
            Assert.Empty(canvas.Labels);
        }

        [Fact]
        public void DrawOnlyOptionalSamplesOutsideReservedLabels()
        {
            Inspect();
            var trace = Draft.Snapshot.Trace;
            trace.Low = trace.High = 0;
            trace.Points[0] = Vector3D.Zero;
            trace.Count = 1;
            var first = Draw4d();
            var label = Assert.Single(first.Labels);
            Assert.StartsWith("Low/high ", label.Text);
            var centre = label.At + first.Measure(label.Text) / 2 - WindowOrigin;
            trace.Points[1] = new Vector3D((centre.X - 960) / 62.4, 0, (540 - centre.Y) / 35.1);
            trace.Points[2] = Vector3D.Right * 5;
            trace.Points[3] = Vector3D.Forward * 5;
            trace.Count = 4;
            var canvas = Draw4d();
            var dots = canvas.Lines.Where(l => l.Width == 4).Select(l => (l.A + l.B) / 2).ToArray();
            Assert.Equal(2, dots.Length);
            NearPixel(WindowOrigin + new Vector2(1272, 540), dots[0]);
            NearPixel(WindowOrigin + new Vector2(960, 715.5f), dots[1]);
        }

        [Fact]
        public void TerrainLeaderEndpointTakesPrecedenceOverExtremumCaption()
        {
            SelectedWheel(false);
            _world.SupportType = SurfaceKind.Terrain;
            Enter(" 0.25");
            DeliverGround();
            var trace = Draft.Snapshot.Trace;
            var hit = Draft.Marker(0).Hit.Value;
            Assert.Equal(SurfaceKind.Terrain, hit.Kind);
            trace.Low = trace.High = 0;
            // Put the hit inside the first candidate for the low/high caption.
            trace.Points[0] = hit.Point - new Vector3D(60 / 62.4, 0, 18 / 35.1);
            var canvas = Draw4d();
            Assert.Contains(canvas.Labels, l => l.Text == "Terrain" && l.Colour == MeterColours.Copy);
            Assert.Contains("grid 0 · terrain 1", Details4d());
            var label = canvas.Labels.Single(l => l.Text.StartsWith("Low"));
            var size = canvas.Measure(label.Text);
            var end = Assert.Single(canvas.Lines, l => l.Width == 2).B;
            Assert.True(end.X < label.At.X || end.X > label.At.X + size.X ||
                end.Y < label.At.Y || end.Y > label.At.Y + size.Y);
        }

        [Fact]
        public void DisplayUsesMinimumAcrossMultipleVerifiedGaps()
        {
            SixWheels(gaps: true);
            Assert.Contains("0.02 m min · 6 confirmed", Details4d());
            _world.Floors.Remove(999);
            Draft.Observe();
            Assert.Contains("0.04 m min · 3 confirmed", Details4d());
        }

        [Theory]
        [InlineData(1920, 1080)]
        [InlineData(3440, 1440)]
        public void PartialSurveyShowsCheckedCountBesideAlert(int width, int height)
        {
            _world.Target = GroundWireTests.PacketGroup(10, 16, 9);
            var tyre = _world.Target.Grids[1];
            tyre.World = MatrixD.CreateRotationZ(Math.PI / 2) * tyre.World;
            _world.Underside = _ => tyre.Id;
            _world.Gap = .02;
            _world.Floors[999] = new GroundBody { World = MatrixD.Identity };
            Link();
            Enter(" 0.25");
            DeliverGround();
            Assert.Equal(9, Draft.Snapshot.Wheels.Total);
            Assert.Equal(8, Draft.Snapshot.Wheels.Readings.Count);
            Show();
            Input.Sample(new ToolButtons { WheelReset = true });
            var alert = new RectangleF(width - 500, height * .70f, 450, 96);
            _layout4d.Prepare(new Vector2(width, height), alert, _ground, _tool, Wheel(), true);
            Assert.True(_layout4d.ShowStrip && _layout4d.ShowDetails);
            string text = TextOf(_layout4d.Details);
            Assert.Contains("Wheels checked 8 of 9", text);
            Assert.Contains("0.02 m min", text);
            Assert.Contains("unresolved", text);
            Assert.Contains("Wheel reset", text);
            Assert.Contains("positive offset ignored", text);
            Assert.Contains("retained", text);
            Assert.True(_layout4d.Details.Bounds.Bottom <= alert.Y);
        }
    }

    public sealed partial class GroundCopyTests
    {
        private SurfaceCanvas DrawTrial()
        {
            var canvas = new SurfaceCanvas();
            new GroundView().Draw(canvas, _draft, new Vector2(1920, 1080), Vector2.Zero,
                Vector3D.Backward * 100, Vector3D.Forward, default, default, default);
            return canvas;
        }

        [Fact]
        public void VariationFailureLabelsBothHeightsWithoutAnAmberPerimeter()
        {
            _terrain.Ramp = .5;
            var reply = Inspect();
            Assert.Equal(StandingFailure.Variation, reply.Standing.Code);
            var view = DrawTrial();
            Assert.Contains(view.Labels, l => l.Text == "Low -2.50 m");
            Assert.Contains(view.Labels, l => l.Text == "High +2.50 m");
            Assert.DoesNotContain(view.Edges, l => l.Kind == GroundLine.Prediction);
            Assert.Equal(4, view.Edges.Count(l => l.Kind == GroundLine.Bottom));
        }

        [Fact]
        public void SmallGridObstructionMarksTheRecordedPeak()
        {
            TrackedShed();
            var reply = Inspect();
            Assert.Equal(StandingFailure.SmallGrid, reply.Standing.Code);
            var canvas = DrawTrial();
            Assert.Contains(canvas.Edges, e => e.Kind == GroundLine.Prediction);
            var peak = reply.Obstruction.Value;
            var p = canvas.Project(peak);
            var pixel = new Vector2((float)((1 + p.X) * 960), (float)((1 - p.Y) * 540));
            var dot = Assert.Single(canvas.Lines, l => l.Width == 8 && l.Colour == OverlayColours.Red);
            Assert.True(((dot.A + dot.B) / 2 - pixel).Length() < .01);
            Assert.Contains(canvas.Labels, l => l.Text == "Small grid");
        }
    }
}
