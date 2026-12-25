using System;
using System.Linq;
using Scrapyard.Engine.Authoring;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public sealed partial class GroundCopyTests
    {
        [Fact]
        public void InvalidAxleCannotEarnSpinAllowance()
        {
            var trace = new MotionTrace();
            var body = new GroundBody { World = MatrixD.Identity, Axis = Vector3D.Zero };
            Assert.False(body.Stationary(true, trace));
            Assert.Equal(MotionFailure.InvalidAxle, trace.Reason);
        }

        [Fact]
        public void LookingThroughTheBoxClipsBothSidesWithoutInventingAnOrigin()
        {
            Inspect();
            var eye = new Vector3D(3.75, 0, 3.75);
            var view = MatrixD.CreateLookAt(eye, eye + Vector3D.Forward, Vector3D.Up) *
                MatrixD.CreatePerspectiveFieldOfView(Math.PI / 2, 2, .5, 200);
            var canvas = new SurfaceCanvas { Near = .5, Projection = p => Vector3D.Transform(p, view) };
            new GroundView().Draw(canvas, _draft, new Vector2(1600, 800), Vector2.Zero, eye,
                Vector3D.Forward, default, default, default);
            var edges = canvas.Edges.Where(l => l.Kind == GroundLine.Bottom).ToArray();
            Assert.Equal(3, edges.Length);
            Assert.Contains(edges, l => l.A == new Vector2(400, 500) && l.B == new Vector2(1200, 500));
            Assert.Contains(edges, l => l.B == new Vector2(1600, 600));
            Assert.Contains(edges, l => l.A == new Vector2(0, 600));
        }

        private sealed class StationTerrain : Scrapyard.UnitTests.Planning.FakeTerrain
        {
            public override Vector3D UpAt(Vector3D p) => Vector3D.Up;
            protected override Vector3D Surface(Vector3D p)
                => new(p.X, p.X < 0 ? -1.27 : p.X > 8 ? .08 : 0, p.Z);
        }

        [Theory]
        [InlineData(0, -1.77)]
        [InlineData(-1.85f, -1.77)]
        [InlineData(-2, -1.92)]
        public void BurialClampUsesTheUnroundedTerrain(float draft, double bottom)
        {
            _settings.StaticBurial = .5f;
            _planet.Terrain = new StationTerrain();
            var reply = Inspect(offset: draft);
            Assert.Equal(.08, reply.Standing.High, 6);
            Assert.Equal(-1.27, reply.Standing.Low, 6);
            Assert.Equal(bottom, reply.Standing.Bottom, 6);
        }

        [Fact]
        public void ReferenceAndWatchFailuresIdentifyTheObservedMember()
        {
            Wheel();
            Inspect();
            var trace = new MotionTrace();
            _world.Parent.Grids[0].Linear = Vector3D.Right;
            _draft.Observe(trace);
            Assert.Equal(MotionFailure.LinearSpeed, trace.Reason);
            Assert.Equal(_world.Parent.Grids[0].Id, trace.Member);
            _world.Parent.Grids[0].Linear = Vector3D.Zero;
            Assert.True(_draft.Receive(Run(_draft.Check()), true));
            _world.Bindings.Last().Current = false;
            _draft.Observe(trace = new MotionTrace());
            Assert.Equal(MotionFailure.Watch, trace.Reason);
            Assert.Equal(0, trace.Member); // No member read on the client.
            _world.Watches.Last().Current = false;
            _ground.Observation = new MotionTrace();
            _ground.Update();
            Assert.Equal(MotionFailure.Watch, _ground.Observation.Reason);
            Assert.Equal(_world.Parent.Grids[0].Id, _ground.Observation.Member);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AuthoredFootprintCannotReplaceSelectedGroup(bool shrink)
        {
            TrackedShed();
            var box = _shed.Box;
            box.Min.X = shrink ? -1 : -40;
            box.Max.X = shrink ? 1 : 40;
            _shed.Box = box;
            var reply = Inspect(offset: -.75f);
            var view = DrawTrial();
            var grey = view.Edges.Where(e => e.Kind == GroundLine.Bottom).ToArray();
            Assert.Equal(4, grey.Length);
            Assert.Equal(-1.25, grey.Min(e => e.Start.X), 6);
            Assert.Equal(8.75, grey.Max(e => e.Start.X), 6);
            var amber = view.Edges.Where(e => e.Kind == GroundLine.Prediction).ToArray();
            Assert.NotEmpty(amber);
            Assert.DoesNotContain(view.Edges, e => e.Kind == GroundLine.Guide);
            Assert.All(amber, e => Assert.Equal(reply.Standing.Bottom, e.Start.Y, 6));
        }

        [Fact]
        public void NearTangentSurvivesButHiddenEdgesAndInvalidProjectionsDoNotDraw()
        {
            Inspect();
            SurfaceCanvas Draw(double z, double near, bool bad = false)
            {
                var canvas = new SurfaceCanvas { Near = near };
                if (bad) canvas.Projection = _ => new Vector3D(double.NaN);
                new GroundView().Draw(canvas, _draft, new Vector2(1920,1080), Vector2.Zero,
                    Vector3D.Backward * z, Vector3D.Forward, default, default, default);
                return canvas;
            }
            Assert.Single(Draw(-.75, .5).Edges, e => e.Kind == GroundLine.Bottom);
            Assert.Empty(Draw(-.76, .5).Edges);
            Assert.Empty(Draw(100, double.NaN).Edges);
            Assert.Empty(Draw(100, .5, true).Edges);
        }
    }

    public sealed partial class GroundDeliveryTests
    {
        [Theory]
        [InlineData(false, 1920, 1080, 60)]
        [InlineData(true, 3440, 1440, 75)]
        public void EveryCornerProjectsAndRibbonKeepsPixelWidth(bool direct, int width, int height, int degrees)
        {
            Inspect(direct);
            var eye = new Vector3D(-7, 10, 35);
            double fov = degrees * Math.PI / 180;
            double focal = height / (2 * Math.Tan(fov / 2));
            var projection = MatrixD.CreateLookAt(eye, eye + Vector3D.Forward, Vector3D.Up) *
                MatrixD.CreatePerspectiveFieldOfView(fov, width / (double)height, .05, 200);
            var canvas = new SurfaceCanvas { Projection = p => Vector3D.Transform(p, projection) };
            _world.OnBodyRead = () => throw new Exception("Reading during Draw");
            new GroundView().Draw(canvas, Draft, new Vector2(width, height), WindowOrigin, eye,
                Vector3D.Forward, default, default, default);

            Vector2 Pixel(Vector3D p) => WindowOrigin + new Vector2(
                (float)(width * .5 + focal * (p.X-eye.X)/(eye.Z-p.Z)),
                (float)(height * .5 - focal * (p.Y-eye.Y)/(eye.Z-p.Z)));
            Assert.Equal(20, canvas.Edges.Count);
            void Check(GroundLine kind, Vector3D start, Vector3D end)
            {
                var edge = Assert.Single(canvas.Edges, e => e.Kind == kind &&
                    (e.Start - start).Length() < 1e-6 && (e.End - end).Length() < 1e-6);
                NearPixel(Pixel(start), edge.A);
                NearPixel(Pixel(end), edge.B);
                int widthPixels = kind == GroundLine.Prediction ? 3 : kind == GroundLine.Guide ? 1 : 2;
                Assert.Equal(kind == GroundLine.Guide ? 0 : 2, edge.DashWidth);
                var quad = edge.Ribbon(Vector3D.Right, Vector3D.Up, focal);
                Assert.InRange(Math.Abs((Pixel(quad.Point3) - Pixel(quad.Point0)).Length() - widthPixels), 0, .001);
                Assert.InRange(Math.Abs((Pixel(quad.Point2) - Pixel(quad.Point1)).Length() - widthPixels), 0, .001);
                NearPixel(edge.A, (Pixel(quad.Point3) + Pixel(quad.Point0)) / 2);
                NearPixel(edge.B, (Pixel(quad.Point2) + Pixel(quad.Point1)) / 2);
            }
            var bottom = new[] { new Vector3D(-1.25,-1.25,-1.25), new Vector3D(8.75,-1.25,-1.25),
                new Vector3D(8.75,-1.25,8.75), new Vector3D(-1.25,-1.25,8.75) };
            for (int i = 0; i < 4; i++)
            {
                var p = bottom[i];
                var q = bottom[(i + 1) % 4];
                var rise = Vector3D.Up * 2.5;
                var shift = Vector3D.Up * 9.75;
                Check(GroundLine.Bottom, p, q);
                Check(GroundLine.Frame, p, p + rise);
                Check(GroundLine.Frame, p + rise, q + rise);
                Check(GroundLine.Prediction, p + shift, q + shift);
                Check(GroundLine.Guide, p + shift, p);
            }
            Assert.Contains("Bottom shift  +9.75 m", Details4d());
        }

        [Theory]
        [InlineData(.08, true)]  // 16 mm horizontal change at the edge.
        [InlineData(.12, false)] // 36 mm.
        public void TiltedLiveFrameLabelsTheCentreAndSkipsSkewedGuides(double angle, bool guides)
        {
            Start();
            _world.Target.Grids[0].World = MatrixD.CreateRotationZ(angle);
            Enter(" -1.5");
            DeliverGround();
            string text = Details4d();
            Assert.Contains("at centre", text);
            Assert.Equal(!guides, text.Contains("Grey selected group"));
            Assert.Equal(guides ? 4 : 0, Draw4d().Edges.Count(e => e.Kind == GroundLine.Guide));
        }

        [Fact]
        public void CutsAtDifferentDepthsReprojectToThePanelMargins()
        {
            Inspect();
            var eye = new Vector3D(-3, 0, 12);
            var projection = MatrixD.CreateLookAt(eye, eye + Vector3D.Forward, Vector3D.Up) *
                MatrixD.CreatePerspectiveFieldOfView(Math.PI / 2, 2, .05, 200);
            var canvas = new SurfaceCanvas { Projection = p => Vector3D.Transform(p, projection) };
            new GroundView().Draw(canvas, Draft, new Vector2(1600, 800), WindowOrigin, eye, Vector3D.Forward,
                new RectangleF(880, 0, 5, 800), new RectangleF(920, 0, 8, 800), new RectangleF(970, 0, 10, 800));
            var parts = canvas.Edges.Where(e => e.Kind == GroundLine.Bottom &&
                Math.Abs(e.Start.X + 1.25) < 1e-6 && Math.Abs(e.End.X + 1.25) < 1e-6).ToArray();
            Assert.Equal(4, parts.Length);
            foreach (var edge in parts)
            {
                void Check(Vector3D world, Vector2 pixel)
                {
                    double f = 400 / (12 - world.Z);
                    NearPixel(WindowOrigin + new Vector2((float)(800 + f * 1.75), (float)(400 + f * 1.25)), pixel);
                }
                Check(edge.Start, edge.A);
                Check(edge.End, edge.B);
            }
            Assert.Equal(new[] { 983, 931, 888 }, parts.Take(3).Select(e => (int)Math.Round(e.B.X - WindowOrigin.X)));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void GreyUsesAllRotatedMembersAndKeepsTheOriginalFrame(bool direct)
        {
            Start(direct);
            var other = SupportTests.Grid(2, 1).Grids.Single();
            other.Data.Large = true;
            other.World = MatrixD.CreateRotationY(Math.PI / 4) * MatrixD.CreateTranslation(11, 3, 2);
            _world.Target.Grids.Add(other);
            Enter(" -1.5");
            DeliverGround();
            GroundEdge[] Grey() => Draw4d().Edges.Where(e => e.Kind == GroundLine.Bottom || e.Kind == GroundLine.Frame).ToArray();
            var first = Grey();
            Assert.Equal(12, first.Length);
            Assert.Equal(11 + 1.25 * Math.Sqrt(2), first.Max(e => e.Start.X), 5);
            Assert.Equal(4.25, first.Max(e => e.Start.Y), 5);
            other.World.Translation += Vector3D.Right * .005;
            Draft.Observe();
            Assert.Equal(first, Grey());
            Enter(" -1.5");
            DeliverGround();
            Assert.Equal(.005, Grey().Max(e => e.Start.X) - first.Max(e => e.Start.X), 6);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void VerifiedCopyRetainsGreyWhileShiftUsesTheReplyPose(bool direct)
        {
            Inspect(direct);
            var first = Draw4d().Edges.Where(e => e.Kind == GroundLine.Bottom).ToArray();
            _world.Target.Grids[0].World.Translation += Vector3D.Up * .01;
            Enter(" copy");
            DeliverGround();
            Assert.Single(_copies);
            Assert.Equal(first, Draw4d().Edges.Where(e => e.Kind == GroundLine.Bottom));
            Assert.Contains("Bottom shift  +9.74 m", Details4d());
            Draft.RequireRefresh();
            Assert.DoesNotContain("Bottom shift", Details4d());
            Assert.Empty(Draw4d().Edges);
        }

        [Theory]
        [InlineData(1920,1080)]
        [InlineData(3440,1440)]
        public void ServerSurveyWithPendingOffsetAndFeedbackFitsBesideAlert(int width, int height)
        {
            _world.Target = GroundWireTests.PacketGroup(64, 128, 9);
            var tyre = _world.Target.Grids[1];
            tyre.World = MatrixD.CreateRotationZ(Math.PI / 2) * tyre.World;
            _world.Underside = _ => tyre.Id;
            _world.Gap = .02;
            _world.Floors[999] = new GroundBody { World = MatrixD.Identity };
            Link();
            Enter(" .25");
            DeliverGround();
            Assert.True(Draft.Visible && !Draft.Local);
            WheelInput(1);
            Assert.True(Draft.Pending);
            Input.Sample(new ToolButtons { WheelReset = true });
            var alert = new RectangleF(width - 500, height * .70f, 450, 96);
            _layout4d.Prepare(new Vector2(width, height), alert, _ground, _tool, Wheel(), true);
            Assert.True(_layout4d.ShowStrip && _layout4d.ShowDetails);
            string text = TextOf(_layout4d.Details);
            foreach (var s in new[] { "Requested", "Server adjustments", "Wheel reset", "positive offset ignored",
                "Wheels checked 8 of 9", "confirmed", "unresolved", "Bottom shift", LiveFrame })
                Assert.Contains(s, text);
            Assert.True(_layout4d.Details.Bounds.Bottom <= alert.Y);
            Assert.DoesNotContain("Copy", TextOf(_layout4d.Strip));
        }

        [Theory]
        [InlineData(1920, 1080)]
        [InlineData(3440, 1440)]
        public void TheFullestGroundPanelKeepsTheWarning(int width, int height)
        {
            // As above, with a tracked piece of a structure that has poses and another group.
            var target = GroundWireTests.PacketGroup(64, 128, 9);
            var tyre = target.Grids[1];
            tyre.World = MatrixD.CreateRotationZ(Math.PI / 2) * tyre.World;
            var service = Warehouse();
            var data = new Scrapyard.Engine.Prefabs.PrefabData();
            foreach (var grid in target.Grids)
            {
                grid.Data.Saved = grid.World;
                data.Grids.Add(grid.Data);
            }

            var def = new Scrapyard.Engine.Content.Definitions.StructureDef { Mod = "T", Id = "Mill", MaxSlope = 25, MaxHeightVariation = 3 };
            def.Piece = Scrapyard.Engine.Prefabs.PieceMeasurer.Measure(data, def, null, null, new System.Collections.Generic.List<Scrapyard.Engine.Prefabs.PieceProblem>());
            def.Piece.Grids.Add(new Scrapyard.Engine.Prefabs.GridMeasure
            {
                Blocks = 1, BlocksInFile = 1, Box = new BoundingBox(new Vector3(0, 30, 0), new Vector3(2, 32, 2))
            });
            def.Piece.Components = Enumerable.Range(0, 65).Select(i => i < 64 ? 0 : 64).ToArray();
            _content.Structures.Add(def.Key, def);
            Tips("Mill");
            var record = new Scrapyard.Engine.Tracking.ClusterRecord { Id = 2 };
            for (int i = 0; i < 64; i++)
                record.Grids.Add(new Scrapyard.Engine.Tracking.TrackedGrid { EntityId = target.Grids[i].Id, Grid = i, Structure = def.Key });
            _table = new Scrapyard.Engine.Tracking.ClusterTable(0, 3, new[] { record }, new Scrapyard.Engine.Tracking.EndedCluster[0]);
            service = new SelectionService(_world, _content, _table);

            _world.Target = target;
            _world.Underside = _ => tyre.Id;
            _world.Gap = .02;
            _world.Floors[999] = new GroundBody { World = MatrixD.Identity };
            Link(service: service);
            Enter(" .25");
            DeliverGround();
            Assert.True(Draft.Visible && !Draft.Local);
            Assert.True(Draft.Snapshot.Identity.HasPoses);
            WheelInput(1);
            Input.Sample(new ToolButtons { WheelReset = true });
            var alert = new RectangleF(width - 500, height * .70f, 450, 96);
            _layout4d.Prepare(new Vector2(width, height), alert, _ground, _tool, Wheel(), true);
            Assert.True(_layout4d.ShowStrip && _layout4d.ShowDetails);
            string text = TextOf(_layout4d.Details);
            foreach (var s in new[] { "Requested", "Server adjustments", "Wheel reset", "positive offset ignored",
                "Wheels checked 8 of 9", "confirmed", "unresolved", "Frame Tracked \u00b7 other groups respawn", PosesRow })
                Assert.Contains(s, text);
            Assert.True(_layout4d.Details.Bounds.Bottom <= alert.Y);
        }

        [Fact]
        public void LabelledDotsRespectPanelsAndCaptionsStayInsideTheViewport()
        {
            Inspect();
            var trace = Draft.Snapshot.Trace;
            trace.Low = 0;
            trace.High = 1;
            trace.Count = 2;
            trace.Points[0] = Vector3D.Zero;
            trace.Points[1] = Vector3D.Right * 15;
            var canvas = Draw4d(new RectangleF(940, 530, 40, 20));
            Assert.Single(canvas.Lines, l => l.Width == 8);
            var high = Assert.Single(canvas.Labels);
            Assert.StartsWith("High ", high.Text);
            Assert.True(high.At.X + canvas.Measure(high.Text).X < WindowOrigin.X + 1920);
        }
    }
}
