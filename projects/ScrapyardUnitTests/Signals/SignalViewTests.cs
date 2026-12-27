using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Signals;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Signals
{
    public class SignalViewTests
    {
        private readonly SignalView _view = new SignalView();
        private SignalDisplay _display = new SignalDisplay(new SignalSettings { VisibleSeconds = 3 });
        private SignalFrame _frame = new SignalFrame { Forward = Vector3D.Forward, Right = Vector3D.Right, Up = Vector3D.Up, Size = new Vector2(3440, 1440) };
        private SignalMarker[] _markers = { Marker(5000) };
        private readonly List<string> _drawn = new List<string>();
        private SignalGlyph _glyph;
        private int _projections;
        private Vector3D _projected;

        private static SignalMarker Marker(double metres)
        {
            return new SignalMarker { Id = 1, Label = "Épave", Colour = 0xffc341, Centre = new Vector3D(0, 0, -metres) };
        }

        private bool Draw(long tick, int hud = 1, bool ready = true, long revision = 1)
        {
            _drawn.Clear();
            _projections = 0;
            _view.Draw(tick, hud, ready ? _frame : (SignalFrame?)null, _display, _markers,
                point => { _projections++; return _projected; },
                glyph => { _glyph = glyph; _drawn.Add(glyph.Distance); }, revision);
            return _drawn.Count != 0;
        }

        [Fact]
        public void OnlyTheFirstDrawableMarkerStartsAPulseForEachRevision()
        {
            Assert.False(Draw(0, 0));
            Assert.True(Draw(180));
            Assert.False(Draw(360));
            Assert.False(Draw(361, ready: false, revision: 3));
            Assert.False(Draw(400, 0, revision: 3));
            _markers = new[] { Marker(9000) };
            Assert.False(Draw(600, revision: 3));
            _markers = new[] { Marker(5000) };
            _projected = new Vector3D(double.NaN);
            Assert.False(Draw(800, revision: 3));
            _projected = Vector3D.Zero;
            Assert.True(Draw(990, revision: 3));
            Assert.True(Draw(1169, revision: 3));
            Assert.False(Draw(1170, revision: 3));
            // No Draw between off/on, and the next set has the same size.
            Assert.True(Draw(1171, revision: 5));
            Assert.False(Draw(1351, revision: 5));
        }

        [Fact]
        public void ASetThatGrowsWithoutANewRevisionDrawsEveryMarker()
        {
            // A cluster found or ended changes the set at the same revision.
            Assert.True(Draw(0));
            Assert.Equal("5 km", Assert.Single(_drawn));
            _markers = new[] { Marker(5000), Marker(6000), Marker(7000) };

            Assert.True(Draw(1));
            Assert.Equal(new[] { "5 km", "6 km", "7 km" }, _drawn);
        }

        [Fact]
        public void FirstCompleteReadyFrameStartsOneClockThatDrawCallsDoNotAdvance()
        {
            _markers = null;
            Assert.False(Draw(0));
            _markers = Array.Empty<SignalMarker>();
            Assert.False(Draw(1000));
            _markers = new[] { Marker(5000) };
            Assert.False(Draw(1200, ready: false));
            Assert.True(Draw(1550));
            for (int i = 0; i < 200; i++)
                Assert.True(Draw(1729));
            Assert.False(Draw(1730));
            Assert.Equal(0, _projections);
            _markers = _markers.ToArray();
            Assert.False(Draw(1800));
            _markers = null;
            Assert.False(Draw(1900));
            _markers = new[] { Marker(6000) };
            Assert.False(Draw(2449));
            Assert.True(Draw(2450));
            Assert.Equal("6 km", Assert.Single(_drawn));
        }

        [Fact]
        public void HiddenRemovalsAndBodyLossNeverResurrectAnOldMarker()
        {
            Assert.True(Draw(0));
            Assert.False(Draw(1, ready: false));
            Assert.True(Draw(2));
            _markers = Array.Empty<SignalMarker>();
            Assert.False(Draw(200));
            Assert.False(Draw(900));
            _markers = new[] { Marker(4000) };
            Assert.False(Draw(1080));
            Assert.False(Draw(1800, ready: false));
            Assert.True(Draw(1801));
            Assert.Equal("4 km", Assert.Single(_drawn));
        }

        [Fact]
        public void DurationAndIntervalUseLongTicksAndTheOriginalOrigin()
        {
            const long start = 3000000000;
            Assert.True(Draw(start));
            _display.IntervalSeconds = int.MaxValue;
            _display.VisibleSeconds = int.MaxValue - 1;
            long next = start + 60L * int.MaxValue;
            Assert.True(Draw(next - 61));
            Assert.False(Draw(next - 60));
            Assert.True(Draw(next));
            _display.VisibleSeconds = 0;
            Assert.False(Draw(next));
        }

        [Theory]
        [InlineData(0, false)]
        [InlineData(1, true)]
        [InlineData(2, true)]
        [InlineData(3, false)]
        public void HudModesDoNotResetTheClock(int mode, bool visible)
        {
            Assert.True(Draw(0));
            Assert.Equal(visible, Draw(1, mode));
            Assert.False(Draw(180));
            Assert.True(Draw(900));
        }

        [Theory]
        [InlineData(7999.9, true)]
        [InlineData(8000, true)]
        [InlineData(8000.1, false)]
        [InlineData(double.NaN, false)]
        [InlineData(double.NegativeInfinity, false)]
        [InlineData(double.MaxValue, false)]
        public void VisibleRangeIsInclusiveFromTheCamera(double metres, bool expected)
        {
            _frame.Body = new Vector3D(0, 0, 1000);
            _markers = new[] { Marker(metres) };
            Assert.Equal(expected, Draw(0));
            Assert.Equal(expected ? 1 : 0, _projections);
        }

        [Fact]
        public void SwitchingToADroneUpdatesDotsAndArrowsWithinTheSamePulse()
        {
            _markers = new[] { Marker(3500), Marker(8500) };
            Assert.True(Draw(0));
            Assert.Equal("3.5 km", Assert.Single(_drawn));
            _frame.Camera.Z = -4000;
            Assert.True(Draw(1));
            Assert.Equal(new[] { "500 m", "4.5 km" }, _drawn);
            Assert.Equal(1, _projections);
            Assert.Null(_glyph.Angle);

            _frame.Camera.Z = -12000;
            Assert.True(Draw(2));
            Assert.Equal("3.5 km", Assert.Single(_drawn));
            Assert.NotNull(_glyph.Angle);
            Assert.Equal(0, _projections);
            _frame.Camera = _markers[0].Centre;
            Assert.True(Draw(3));
            Assert.Equal("5 km", Assert.Single(_drawn));
            _frame.Camera = _frame.Body;
            Assert.False(Draw(180));
            Assert.True(Draw(900));
            Assert.Equal("3.5 km", Assert.Single(_drawn));
        }

        [Theory]
        [InlineData(0, 0, 3440, 1440, 0, 0, 1720, 720)]
        [InlineData(-1, 1, 1920, 1080, 4, 8, 47, 32)]
        [InlineData(1, -1, 1920, 1080, 4, 8, 1881, 1064)]
        [InlineData(0.25, 0.5, 1920, 1080, 10, 5, 1210, 275)]
        [InlineData(-0.5, -0.5, 3440, 1440, 0, 0, 860, 1080)]
        public void MapsViewportIncludingEdges(double x, double y, int width, int height, int left, int top, int px, int py)
        {
            _frame.Size = new Vector2(width, height);
            _frame.Offset = new Vector2(left, top);
            _projected = new Vector3D(x, y, 0);
            Assert.True(Draw(1));
            Assert.Equal(px, _glyph.X);
            Assert.Equal(py, _glyph.Y);
            Assert.Equal(0xffc341, _glyph.Colour);
            if (Math.Abs(x) == 1 && Math.Abs(y) == 1)
                Assert.Equal(Math.Atan2(-y * height, x * width), _glyph.Angle.Value, 6);
            else
                Assert.Null(_glyph.Angle);
        }

        [Fact]
        public void RejectsInvalidViewsAndProjections()
        {
            foreach (var point in new[] { new Vector3D(double.PositiveInfinity, 0, 0), new Vector3D(double.NaN) })
            {
                _projected = point;
                Assert.False(Draw(1));
                Assert.Equal(1, _projections);
            }
            _projected = Vector3D.Zero;
            _frame.Size.X = 0;
            Assert.False(Draw(2));
            _frame.Size.X = float.PositiveInfinity;
            Assert.False(Draw(2));
            _frame.Size.X = 1920;
            _frame.Offset.Y = float.NaN;
            Assert.False(Draw(2));
            _frame.Offset.Y = 0;
            _frame.Forward = Vector3D.Zero;
            Assert.False(Draw(2));
            Assert.Equal(0, _projections);
        }

        [Fact]
        public void CacheTracksTheDisplayedValueAcrossReplacements()
        {
            Assert.True(Draw(0));
            string text = _drawn.Single();
            _markers = new[] { Marker(5000.49) };
            Assert.True(Draw(1));
            Assert.Same(text, _drawn.Single());
            _markers[0].Label = "Bergung";
            Assert.True(Draw(2));
            Assert.Equal("Bergung", _glyph.Label);
            Assert.Equal("5 km", Assert.Single(_drawn));
            _frame.Body.Z = 55;
            Assert.True(Draw(3));
            Assert.Same(text, _drawn.Single());
            _frame.Camera.Z = 55;
            Assert.True(Draw(4));
            Assert.Equal("5.1 km", Assert.Single(_drawn));
        }

        [Theory]
        [InlineData(0.5, "0.5 m")]
        [InlineData(835.84, "835.8 m")]
        [InlineData(999, "999 m")]
        [InlineData(1000, "1 km")]
        [InlineData(4920, "4.9 km")]
        [InlineData(4970, "5 km")]
        [InlineData(5050, "5.1 km")]
        public void CompactDistancesHaveAtMostOneDecimal(double metres, string expected)
        {
            _markers = new[] { Marker(metres) };
            Assert.True(Draw(0));
            Assert.Equal(expected, _glyph.Distance);
        }

        [Theory]
        [InlineData(0.06, 1)]
        [InlineData(0.18, 0.25)]
        [InlineData(0.30, 0)]
        [InlineData(-0.9, 0)]
        public void NameFadesByDistanceFromCrosshairButDistanceStays(double x, float opacity)
        {
            _projected.X = x;
            Assert.True(Draw(0));
            Assert.Equal(opacity, _glyph.NameOpacity, 4);
            Assert.Equal(opacity > 0 ? "Épave" : null, _glyph.Label);
            Assert.Equal("5 km", _glyph.Distance);
            Assert.Null(_glyph.Angle);
        }

        [Theory]
        [InlineData(1.1, 0, 3416, 720)]
        [InlineData(-2, 0, 24, 720)]
        [InlineData(0, 2, 1720, 24)]
        [InlineData(0, -2, 1720, 1416)]
        public void ArrowsStayInsideAndTurnBackIntoDots(double x, double y, int px, int py)
        {
            _projected = new Vector3D(x, y, 0);
            Assert.True(Draw(0));
            Assert.Equal(px, _glyph.X);
            Assert.Equal(py, _glyph.Y);
            Assert.NotNull(_glyph.Angle);
            Assert.Null(_glyph.Label);
            var position = _glyph.DistancePosition(_frame.Offset, _frame.Size, new Vector2(80, 20));
            Assert.InRange(position.X, 40, 3400);
            Assert.Equal(py == 1416 ? py - 32 : py + 12, position.Y);
            Assert.False(Draw(180));
            _projected = Vector3D.Zero;
            Assert.True(Draw(900));
            Assert.Null(_glyph.Angle);
            Assert.Equal("Épave", _glyph.Label);
        }

        [Theory]
        [InlineData(1, 0, 0, 3416, 720)]
        [InlineData(-1, 0, 3, 24, 720)]
        [InlineData(0, 1, 3, 1720, 24)]
        [InlineData(0, -1, 3, 1720, 1416)]
        [InlineData(0, 0, 3, 3416, 720)]
        public void SideAndRearDirectionsNeverProjectOrMirror(double x, double y, double z, int px, int py)
        {
            _markers[0].Centre = new Vector3D(x, y, z);
            Assert.True(Draw(0));
            Assert.Equal(0, _projections);
            Assert.Equal(px, _glyph.X);
            Assert.Equal(py, _glyph.Y);
            Assert.Null(_glyph.Label);
            // Both signs of pi point left.
            double expected = Math.Atan2(py - 720, px - 1720);
            Assert.Equal(1, Math.Cos(_glyph.Angle.Value - expected), 6);
        }
    }
}
