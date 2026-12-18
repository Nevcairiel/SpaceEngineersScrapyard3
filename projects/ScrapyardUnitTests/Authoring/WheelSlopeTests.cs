using System;
using System.Collections.Generic;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Prefabs;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    // A round tyre over a 20 degree slope touches away from the hub.
    public class WheelSlopeTests : ISupportRays
    {
        private const double R = 0.25;
        private static readonly Vector3D N = new Vector3D(Math.Sin(20 * Math.PI / 180), Math.Cos(20 * Math.PI / 180), 0);
        private bool _miss, _disagree, _wide, _missOuter;
        private int _treadDown;
        private SurfaceKind _kind = SurfaceKind.Grid;
        private double _lift;

        public SupportArea Nearby(LiveGroup child, BoundingBoxD bounds, Vector3D down, SurfaceHit floor) => throw new Exception();

        void ISupportRays.Cast(Vector3D start, Vector3D end, List<SurfaceHit> hits)
        {
            var d = end - start;
            if (start.Y < end.Y)
            {
                double x = start.X;
                if (Math.Abs(x) >= R) return;
                double y = -Math.Sqrt(R * R - x * x);
                double f0 = (y - start.Y) / d.Y;
                hits.Add(new SurfaceHit { Kind = SurfaceKind.Grid, Id = 5, Fraction = f0, Point = start + f0 * d,
                    Normal = Vector3D.Normalize(new Vector3D(x, y, 0)) });
                _treadDown = 0;
                return;
            }
            bool tread = start.X < -0.04;
            if (tread)
            {
                _treadDown++;
                bool outer = Math.Abs(start.Z) > 0.1;
                if (outer ? _missOuter : _miss) return;
            }
            double offset = -R - _lift - (_kind == SurfaceKind.Terrain ? 0.05 : 0);
            double f = (offset - Vector3D.Dot(N, start)) / Vector3D.Dot(N, d);
            if (f < 0 || f > 1) return;
            long id = tread && _disagree && _treadDown == 2 ? 92 : 91;
            hits.Add(new SurfaceHit { Kind = _kind, Id = id, Fraction = f, Point = start + f * d, Normal = N });
        }

        private WheelSurvey Read()
        {
            var group = new LiveGroup { Hit = 5, Cell = Vector3I.Zero, Block = "Wheel" };
            var grid = new LiveGrid { Id = 5, Name = "wheel", World = MatrixD.Identity };
            var cell = _wide ? new Vector3I(0, 0, -1) : Vector3I.Zero;
            grid.Data.Blocks.Add(new BlockData
            {
                Min = cell, Type = "Wheel", Up = Base6Directions.Direction.Backward,
                Forward = Base6Directions.Direction.Down, Size = _wide ? new Vector3I(1, 3, 1) : Vector3I.One
            });
            grid.Wheels.Add(cell);
            group.Grids.Add(grid);
            return Support.ReadWheels(group, Vector3D.Down, this);
        }

        [Theory]
        [InlineData(SurfaceKind.Grid, true)]
        [InlineData(SurfaceKind.Grid, false)]
        [InlineData(SurfaceKind.Terrain, true)]
        [InlineData(SurfaceKind.Terrain, false)]
        public void UnconfirmedTreadCannotTurnHubClearanceIntoAGap(SurfaceKind kind, bool miss)
        {
            _kind = kind;
            _miss = miss;
            _disagree = !miss;
            var survey = Read();
            var wheel = Assert.Single(survey.Readings);
            Assert.Equal(2, survey.Samples);
            Assert.Null(wheel.Hit);
            Assert.Null(wheel.Gap);
            Assert.True(survey.Incomplete);
        }

        [Theory]
        [InlineData(SurfaceKind.Grid)]
        [InlineData(SurfaceKind.Terrain)]
        public void RestingTreadOverridesTheGapBelowTheHub(SurfaceKind kind)
        {
            _kind = kind;
            var survey = Read();
            var wheel = Assert.Single(survey.Readings);
            Assert.False(survey.Incomplete);
            Assert.Null(wheel.Gap);
            Assert.Equal(kind, wheel.Hit.Value.Kind);
            Assert.Equal(-R * N.X, wheel.Hit.Value.Point.X, 2);
        }

        [Theory]
        [InlineData(SurfaceKind.Grid)]
        [InlineData(SurfaceKind.Terrain)]
        public void SmallestConfirmedGapExcludesTheRestingOffset(SurfaceKind kind)
        {
            _kind = kind;
            _lift = 0.01;
            var survey = Read();
            var wheel = Assert.Single(survey.Readings);
            Assert.False(survey.Incomplete);
            Assert.Null(wheel.Hit);
            Assert.Equal(_lift, wheel.Gap.Value, 10);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void BothBandsMustConfirmAGapOnAWideTyre(bool missOuter)
        {
            _wide = true;
            _miss = !missOuter;
            _missOuter = missOuter;
            _lift = 0.02;
            var survey = Read();
            var wheel = Assert.Single(survey.Readings);
            Assert.Equal(3, survey.Samples);
            Assert.Null(wheel.Hit);
            Assert.Null(wheel.Gap);
            Assert.True(survey.Incomplete);
        }
    }
}
