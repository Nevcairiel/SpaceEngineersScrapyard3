using System;
using System.Collections.Generic;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Prefabs;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    // Ideal round tread on an inclined plane. Intersections do not use
    // the survey's proposed radius or the wheel's rotating cell corners.
    public class WheelSupportTests : ISupportRays
    {
        private double _radius;
        private Vector3D _hub, _normal;
        private bool _terrain, _groove;
        private int _positions, _casts;

        SupportArea ISupportRays.Nearby(LiveGroup child, BoundingBoxD bounds, Vector3D down, SurfaceHit floor) =>
            _terrain ? new SupportArea { Terrain = { 7 } } : new SupportArea { Grids = { 9 } };

        void ISupportRays.Cast(Vector3D a, Vector3D b, List<SurfaceHit> hits)
        {
            _casts++;
            if (a.Y < b.Y)
            {
                _positions++;
                double z = a.Z - _hub.Z;
                double radius = _radius;
                if (_groove && Math.Abs(Math.Abs(a.X - _hub.X) - 0.28) > 0.06) radius -= 0.033;
                if (Math.Abs(z) > radius) return;
                double y = _hub.Y - Math.Sqrt(radius * radius - z * z);
                double f = (y - a.Y) / (b.Y - a.Y);
                if (f < 0 || f > 1) return;
                hits.Add(new SurfaceHit { Point = a + f * (b - a), Fraction = f,
                    Kind = SurfaceKind.Grid, Id = 5, Normal = new Vector3D(0, y - _hub.Y, z) / radius });
                return;
            }
            double t = (Vector3D.Dot(a, _normal) + (_terrain ? 0.05 : 0)) / Vector3D.Dot(a - b, _normal);
            if (t >= 0 && t <= 1)
                hits.Add(new SurfaceHit { Point = a + t * (b - a), Fraction = t, Normal = _normal,
                    Kind = _terrain ? SurfaceKind.Terrain : SurfaceKind.Grid, Id = _terrain ? 7 : 9 });
        }

        [Theory]
        [InlineData(false, 3)]
        [InlineData(false, 5)]
        [InlineData(true, 3)]
        [InlineData(true, 5)]
        public void WheelClearanceIsIndependentOfSpinEvenWithATiltedAxle(bool large, int diameter)
        {
            var group = SupportTests.Grid(5, 0);
            var grid = group.Grids[0];
            grid.Data.Large = large;
            var block = new BlockData { Size = new Vector3I(diameter, 1, diameter),
                Min = new Vector3I(-diameter / 2, 0, -diameter / 2) };
            grid.Data.Blocks.Add(block);
            grid.Wheels.Add(block.Min);
            grid.RoundWheels.Add(block.Min, new BoundingBoxD(Vector3D.Zero, Vector3D.Zero));
            var origin = new Vector3D(5000, 60, -352);
            double half = large ? 1.25 : 0.25;
            foreach (double tilt in new[] { 0, 0.3, Math.PI / 2 })
            foreach (int spin in new[] { 0, 12, 37, 45, 53, 90, 180 })
            {
                grid.World = MatrixD.CreateRotationY(spin * Math.PI / 180) * MatrixD.CreateRotationZ(Math.PI / 2 - tilt);
                grid.World.Translation = origin;
                var b = SupportEnvelope.Project(group, origin, Vector3D.Right, Vector3D.Up, Vector3D.Backward);
                Assert.Equal(b.Min.Y, SupportEnvelope.Lowest(group, origin, Vector3D.Up), 8);
                Assert.Equal(-half * (diameter * Math.Cos(tilt) + Math.Sin(tilt)), b.Min.Y, 8);
                Assert.Equal(half * (diameter * Math.Sin(tilt) + Math.Cos(tilt)), b.Max.X, 8);
                Assert.Equal(half * diameter, b.Max.Z, 8);
                Assert.Equal(half * diameter, GridBoxes.Of(grid.Data, null).Value.Max.X);
            }
        }

        [Fact]
        public void UnknownWheelsKeepSquareCornersAndOtherBlocksKeepTheirModels()
        {
            var group = SupportTests.Grid(5, 0);
            var grid = group.Grids[0];
            grid.World = MatrixD.CreateRotationY(Math.PI / 4) * MatrixD.CreateRotationZ(Math.PI / 2);
            grid.Data.Blocks.Add(new BlockData { Min = new Vector3I(-1, 0, -1), Size = new Vector3I(3, 1, 3) });
            grid.Wheels.Add(grid.Data.Blocks[0].Min);
            var box = SupportEnvelope.Project(group, Vector3D.Zero, Vector3D.Right, Vector3D.Up, Vector3D.Backward);
            Assert.Equal(-0.75 * Math.Sqrt(2), box.Min.Y, 8);
            Assert.Equal(box.Min.Y, SupportEnvelope.Lowest(group, Vector3D.Zero, Vector3D.Up), 8);
            grid.RoundWheels.Add(grid.Data.Blocks[0].Min,
                new BoundingBoxD(new Vector3D(-0.8, -0.5, -0.7), new Vector3D(0.7, 0.3, 0.7)));
            box = SupportEnvelope.Project(group, Vector3D.Zero, Vector3D.Right, Vector3D.Up, Vector3D.Backward);
            Assert.Equal(-0.8, box.Min.Y, 8);
            Assert.Equal(0.5, box.Max.X, 8);
            Assert.Equal(-0.8, grid.SupportBounds().Value.Min.X, 8);
            grid.Data.Blocks.Add(new BlockData { Min = new Vector3I(-4, 0, -4) });
            grid.AddModel(grid.Data.Blocks[1], new BoundingBoxD(Vector3D.Zero, new Vector3D(1, 5, 1)));
            box = SupportEnvelope.Project(group, Vector3D.Zero, Vector3D.Right, Vector3D.Up, Vector3D.Backward);
            Assert.Equal(-5, box.Min.X, 8);
            Assert.Equal(-2.25 * Math.Sqrt(2), box.Min.Y, 8);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(15)]
        [InlineData(-12)]
        public void RecessedCentreIsClearWhileTreadBandRestsOnPlane(int pitch)
        {
            var group = SupportTests.Grid(5, 0);
            var grid = group.Grids[0];
            _groove = true;
            _radius = 1.12;
            var block = new BlockData { Type = "Wheel", Size = new Vector3I(5, 3, 5), Min = new Vector3I(-2, -1, -2) };
            grid.Data.Blocks.Add(block);
            grid.Wheels.Add(block.Min);
            _normal = MatrixD.CreateRotationX(pitch * Math.PI / 180).Up;
            foreach (bool terrain in new[] { false, true })
            foreach (double lift in new[] { 0, 0.02 })
            {
                _terrain = terrain;
                _hub = _normal * (_radius + lift);
                grid.World = MatrixD.CreateRotationZ(Math.PI / 2);
                grid.World.Translation = _hub;
                var result = Support.Read(group, Vector3D.Down, this);
                Assert.Equal(lift > 0 ? SupportKind.Uncertain : terrain ? SupportKind.Terrain : SupportKind.Floor, result.Kind);
                Assert.InRange(result.Samples, 2, 3);
                Assert.InRange(result.Casts, 4, 7);
            }
        }

        [Theory]
        [InlineData(false, 3)]
        [InlineData(false, 5)]
        [InlineData(true, 3)]
        [InlineData(true, 5)]
        public void TreadMustActuallyTouchOnBothSidesOfASlope(bool large, int diameter)
        {
            var group = SupportTests.Grid(5, 0);
            var grid = group.Grids[0];
            grid.Data.Large = large;
            _radius = (large ? 2.5 : 0.5) * diameter / 2;
            var block = new BlockData { Type = "Wheel", Size = new Vector3I(diameter, 1, diameter),
                Min = new Vector3I(-diameter / 2, 0, -diameter / 2) };
            grid.Data.Blocks.Add(block);
            grid.Wheels.Add(block.Min);
            foreach (bool terrain in new[] { true, false })
            foreach (int pitch in new[] { -15, -12, -10, -5, 0, 5, 10, 12, 15 })
            foreach (double lift in new[] { 0, 0.02 })
            {
                _terrain = terrain;
                _normal = MatrixD.CreateRotationX(pitch * Math.PI / 180).Up;
                _hub = _normal * (_radius + lift);
                grid.World = MatrixD.CreateRotationY(0.65) * MatrixD.CreateRotationZ(Math.PI / 2);
                grid.World.Translation = _hub;
                _positions = _casts = 0;
                var result = Support.Read(group, Vector3D.Down, this);
                Assert.Equal(lift > 0 ? SupportKind.Uncertain : terrain ? SupportKind.Terrain : SupportKind.Floor, result.Kind);
                Assert.Equal(_casts, result.Casts);
                Assert.Equal(_positions, result.Samples);
                Assert.InRange(result.Samples, 1, 3);
                Assert.InRange(result.Casts, 2, 7);
                if (lift == 0 && !terrain) Assert.Equal(9L, result.SupportingGrid);
                else Assert.Null(result.SupportingGrid);
            }
        }
    }
}
