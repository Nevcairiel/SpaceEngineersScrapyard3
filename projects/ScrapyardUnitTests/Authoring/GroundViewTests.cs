using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Hud;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    internal sealed class SurfaceCanvas : IGroundCanvas
    {
        public readonly List<(Vector2 A, Vector2 B, int Width, Color Colour)> Lines = new();
        public readonly List<(string Text, Vector2 At, Color Colour)> Labels = new();
        public readonly List<Vector3D> Points = new();
        public readonly List<GroundEdge> Edges = new();
        public double Near { get; set; } = .05;
        public void Edge(GroundEdge edge) => Edges.Add(edge);
        public Func<Vector3D, Vector3D> Projection;
        public Vector3D Project(Vector3D p)
        {
            Points.Add(p);
            if (Projection != null) return Projection(p);
            return new Vector3D(p.X * .065, (p.Z + p.Y * .25) * .065, 0);
        }
        public Vector2 Measure(string text) => new(text.Length * 8, 18);
        public void Label(string text, Vector2 at, Color colour) => Labels.Add((text, at, colour));
        public void Stroke(Vector2 start, Vector2 end, int width, Color colour)
            => Lines.Add((start, end, width, colour));
    }

    public sealed partial class GroundDeliveryTests
    {
        // place: where a test puts the vehicle's grids and the deck, given where they are here.
        private void SixWheels(bool gaps = false, Func<MatrixD, MatrixD> place = null)
        {
            SelectedWheel(false);
            _tool = new ToolControls(_client, () => _focus);
            _input.BindAuthoring(_ground, _client, _reports);
            _client.Update();
            for (int i = 1; i < 6; i++)
            {
                var wheel = SupportTests.Grid(i + 2, 1).Grids.Single();
                var block = Assert.Single(wheel.Data.Blocks);
                block.Type = "Wheel";
                wheel.Wheels.Add(block.Min);
                wheel.World = MatrixD.CreateTranslation(i % 2 == 0 ? 2 : -2, 0, 2 - i / 2 * 2);
                _world.Parent.Grids.Add(wheel);
            }
            if (gaps)
            {
                foreach (var grid in _world.Parent.Grids.Skip(1))
                    grid.World = MatrixD.CreateRotationZ(Math.PI / 2) * grid.World;
                _world.Gap = .02;
                _world.OuterGap = .04;
            }
            _world.Floors[998] = new GroundBody { World = MatrixD.Identity };
            _world.DeckEdge = 0;
            if (place != null)
            {
                foreach (var grid in _world.Parent.Grids) grid.World = place(grid.World);
                foreach (long id in _world.Floors.Keys.ToList())
                {
                    var body = _world.Floors[id];
                    body.World = place(body.World);
                    _world.Floors[id] = body;
                }
                _world.DeckEdge = place(MatrixD.Identity).Translation.X;
            }
            _world.Underside = p => _world.Parent.Grids.Skip(1).OrderBy(g =>
                Vector3D.DistanceSquared(p, GroundBody.From(g).Hub)).First().Id;
            Enter(" 0.25");
            DeliverGround();
            Assert.True(Draft.Visible, string.Join(" / ", _lines));
            Assert.All(Enumerable.Range(0, 6), i =>
            {
                if (gaps) Assert.NotNull(Draft.Marker(i)?.Gap);
                else Assert.NotNull(Draft.Marker(i)?.Hit);
            });
        }

        private readonly GroundLayout _layout4d = new(Extent);
        private string Details4d()
        {
            _layout4d.Prepare(new Vector2(1920, 1080), default, _ground, _tool, Wheel(), true);
            Assert.True(_layout4d.ShowDetails);
            return TextOf(_layout4d.Details);
        }

        private SurfaceCanvas Draw4d(RectangleF alert = default, RectangleF strip = default,
            RectangleF details = default, bool behind = false, int width = 1920)
        {
            var canvas = new SurfaceCanvas();
            new GroundView().Draw(canvas, Draft, new Vector2(width, 1080), new Vector2(43, 82),
                Vector3D.Backward * 100, behind ? Vector3D.Backward : Vector3D.Forward, alert, strip, details);
            return canvas;
        }

        [Fact]
        public void LostSixWheelCopyDoesNotRestoreSurveyAcrossAdjustAndToolChange()
        {
            SixWheels();
            Enter(" copy");
            var lost = AnswerGround();
            _ground.Cancel();
            Enter(" copy");
            DeliverGround();
            _ground.Receive(lost, true);
            Assert.Equal(GroundStatus.Stale, Draft.Snapshot.Status);
            Assert.Empty(_copies);
            void Unavailable()
            {
                Assert.Contains("Support survey unavailable", Details4d());
                Assert.Empty(Draw4d().Edges);
                Assert.DoesNotContain("Wheel hits", Details4d());
                Assert.All(Enumerable.Range(0, 6), i => Assert.Null(Draft.Marker(i)));
                Assert.DoesNotContain(Draw4d().Labels, l => l.Text == "Grid");
            }
            Unavailable();
            _world.Floors[999] = new GroundBody { World = MatrixD.CreateTranslation(1, 0, 0) };
            Switch();
            Assert.Equal(AuthorTool.Measure, _tool.Active);
            Tick();
            Switch();
            Assert.Equal(AuthorTool.Ground, _tool.Active);
            Assert.True(Draft.Adjust(1, false, out var adjustment));
            Assert.Null(adjustment);
            Unavailable();
            Draft.Presented(Draft.View);
            Enter(" copy");
            DeliverGround();
            Assert.DoesNotContain("Support survey unavailable", Details4d());
            Assert.Contains("6/6", Details4d());
        }

        [Fact]
        public void CurrentSurveyLosesOnlyTheAffectedDeck()
        {
            SixWheels();
            Assert.Contains("6/6", Details4d());
            _world.Floors.Remove(998);
            Draft.Observe();
            Assert.Contains("3/6", Details4d());
            Assert.Contains("unresolved", Details4d());
            Assert.True(Draft.Visible);
            Assert.Equal(3, Draw4d().Labels.Count(l => l.Text == "Grid"));
        }

        [Theory]
        [InlineData(1920)]
        [InlineData(3440)]
        public void DrawsTheActualHitsAndBothBoxesWithViewportOffset(int width)
        {
            SixWheels();
            var canvas = Draw4d(width: width);
            Assert.Equal(6, canvas.Labels.Count(l => l.Text == "Grid"));
            Assert.Contains(canvas.Labels, l => l.Text.StartsWith("Low"));
            Assert.Equal(4, canvas.Edges.Count(l => l.Kind == GroundLine.Bottom));
            Assert.Equal(4, canvas.Edges.Count(l => l.Kind == GroundLine.Prediction && l.Colour == OverlayColours.Amber));
            foreach (var mark in Draft.Snapshot.Wheels.Readings)
            {
                var point = mark.Hit.Value.Point;
                Assert.Contains(point, canvas.Points);
                var p = canvas.Project(point);
                var expected = new Vector2((float)((1 + p.X) * width * .5) + 43, (float)((1 - p.Y) * 540) + 82);
                Assert.Contains(canvas.Lines, l => l.Width == 2 && l.B == expected);
            }
            Assert.Empty(Draw4d(behind: true).Points);
            var all = new RectangleF(0, 0, width, 1080);
            Assert.Empty(Draw4d(alert: all).Labels);
            Assert.Empty(Draw4d(strip: all).Labels);
            Assert.Empty(Draw4d(details: all).Labels);
            _world.MissingBody = true;
            Draft.Observe();
            Assert.Empty(Draw4d().Lines);
            Assert.Empty(Draw4d().Edges);
        }

        [Fact]
        public void LocalAdjustmentMovesOnlyThePredictedBottom()
        {
            SixWheels();
            var before = Draw4d();
            Assert.True(Draft.Adjust(1, false, out var adjustment));
            Assert.Null(adjustment);
            var after = Draw4d();
            Assert.Equal(before.Edges.Where(l => l.Kind == GroundLine.Bottom), after.Edges.Where(l => l.Kind == GroundLine.Bottom));
            var original = before.Edges.Where(l => l.Kind == GroundLine.Prediction).ToArray();
            var raised = after.Edges.Where(l => l.Kind == GroundLine.Prediction).ToArray();
            Assert.Equal(4, original.Length);
            Assert.Equal(4, raised.Length);
            // Flat ground. One notch moves each corner up 0.25 m at the
            // canvas Y scale, independently of the game's pose transform.
            var shift = new Vector2(0, -.25f * .25f * .065f * 540);
            for (int i = 0; i < original.Length; i++)
            {
                Assert.True((raised[i].A - original[i].A - shift).Length() < .001);
                Assert.True((raised[i].B - original[i].B - shift).Length() < .001);
            }
        }

        [Fact]
        public void VerifiedClearanceIsDistinctFromMissingSupport()
        {
            var wheel = SelectedWheel(false);
            wheel.World = MatrixD.CreateRotationZ(Math.PI / 2) * wheel.World;
            _world.Gap = .02;
            Enter(" 0.25");
            DeliverGround();
            Assert.NotNull(Draft.Marker(0)?.Gap);
            Assert.Contains("Gap at probes", Details4d());
            Assert.DoesNotContain("unresolved", Details4d());
            Assert.DoesNotContain(Draw4d().Lines, l => l.Width == 2);
            _world.Floors.Clear();
            Draft.Observe();
            Assert.DoesNotContain("Gap at probes", Details4d());
            Assert.Contains("unresolved", Details4d());
        }

        [Fact]
        public void ThinnedTracePreservesBothInteriorExtrema()
        {
            Inspect();
            var trace = Draft.Snapshot.Trace;
            trace.Total = trace.Count + 12;
            trace.Low = 1;
            trace.High = 2;
            trace.Points[1] = new Vector3D(-1, .2, 0);
            trace.Points[2] = new Vector3D(1, .3, 0);
            Assert.Contains("retained", Details4d());
            var canvas = Draw4d();
            foreach (var index in new[] { trace.Low, trace.High })
            {
                var point = trace.Points[index];
                Assert.Contains(point, canvas.Points);
                var p = canvas.Project(point);
                var centre = new Vector2((float)((1 + p.X) * 960) + 43, (float)((1 - p.Y) * 540) + 82);
                Assert.Contains(canvas.Lines, l => l.Width == 8 && (l.A + l.B) * .5f == centre);
            }
            Assert.Contains(canvas.Labels, l => l.Text.StartsWith("Low "));
            Assert.Contains(canvas.Labels, l => l.Text.StartsWith("High "));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void LeaderAvoidsExistingExtremumLabelEvenIfItsOwnCaptionCannotFit(bool crowded)
        {
            SelectedWheel(false);
            Enter(" 0.25");
            DeliverGround();
            var trace = Draft.Snapshot.Trace;
            trace.Low = trace.High = 0;
            var hit = Draft.Marker(0).Hit.Value.Point;
            // Put a low/high label across the preferred upper route.
            trace.Points[0] = hit - Vector3D.Right * (105.5 / 62.4);
            var y = (float)((1 - (hit.Z + hit.Y * .25) * .065) * 540);
            var view = Draw4d(crowded ? new RectangleF(1119, 0, 801, 1080) : default,
                crowded ? new RectangleF(980, y + 9, 60, 30) : default);
            Assert.Equal(!crowded, view.Labels.Any(l => l.Text == "Grid"));
            var label = view.Labels.Single(l => l.Text.StartsWith("Low"));
            var size = view.Measure(label.Text);
            var tick = view.Lines.Single(l => l.Width == 3 && l.Colour == OverlayColours.Cyan);
            Assert.True(tick.A.X < label.At.X - 2 || tick.A.X > label.At.X + size.X + 2 ||
                tick.B.Y < label.At.Y - 2 || tick.A.Y > label.At.Y + size.Y + 2);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(2)]
        [InlineData(5)]
        [InlineData(8)]
        [InlineData(14)]
        [InlineData(-2)]
        [InlineData(-5)]
        [InlineData(-8)]
        public void NearbyExtremumLeavesRoomForTheWheelTick(double pixels)
        {
            SelectedWheel(false);
            Enter(" 0.25");
            DeliverGround();
            var trace = Draft.Snapshot.Trace;
            trace.Low = trace.High = 0;
            var hit = Draft.Marker(0).Hit.Value.Point;
            trace.Points[0] = hit - Vector3D.Right * (pixels / 62.4);
            var view = Draw4d();
            Assert.Single(view.Lines, l => l.Width == 2);
            Assert.Single(view.Lines, l => l.Width == 8);
            Assert.Contains(view.Labels, l => l.Text.StartsWith("Low"));
        }

        [Fact]
        public void LiftedWheelWithoutConfirmedGapHasNoTick()
        {
            var wheel = SelectedWheel(false);
            wheel.World.Translation += Vector3D.Up;
            _world.Gap = 2;
            Enter(" 0.25");
            DeliverGround();
            var mark = Assert.Single(Draft.Snapshot.Wheels.Readings);
            Assert.Null(mark.Hit);
            Assert.Null(mark.Gap);
            Assert.Contains("unresolved", Details4d());
            Assert.DoesNotContain(Draw4d().Lines, l => l.Width == 2);
        }
    }
}
