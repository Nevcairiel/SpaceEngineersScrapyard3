using System;
using System.Collections.Generic;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Prefabs;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    // Intersect the actual tilted solid and a separate plane. No assumptions
    // about where the survey chooses to place a column.
    public class IrregularSupportTests : ISupportRays
    {
        private readonly LiveGroup _group = SupportTests.Grid(5, 0);
        private bool _terrain;
        private Vector3D _up, _origin;

        public SupportArea Nearby(LiveGroup child, BoundingBoxD bounds, Vector3D down, SurfaceHit floor) =>
            _terrain ? new SupportArea { Terrain = { 7 } } : new SupportArea { Grids = { 9 } };

        void ISupportRays.Cast(Vector3D start, Vector3D end, List<SurfaceHit> hits)
        {
            double rise = Vector3D.Dot(end - start, _up);
            if (rise < 0)
            {
                double f = (Vector3D.Dot(_origin - start, _up) - (_terrain ? 0.05 : 0)) / rise;
                if (f >= 0 && f <= 1)
                    hits.Add(new SurfaceHit { Fraction = f, Point = start + (end - start) * f, Normal = _up,
                        Kind = _terrain ? SurfaceKind.Terrain : SurfaceKind.Grid, Id = _terrain ? 7 : 9 });
                return;
            }
            foreach (var grid in _group.Grids)
            {
                var inverse = MatrixD.Invert(grid.World);
                var ray = new RayD(Vector3D.Transform(start, inverse), Vector3D.TransformNormal(_up, inverse));
                foreach (var block in grid.Data.Blocks)
                {
                    var box = GridBoxes.OfBlock(grid.Data, block);
                    var d = ray.Intersects(new BoundingBoxD(box.Min, box.Max));
                    if (d.HasValue && d <= rise)
                        hits.Add(new SurfaceHit { Fraction = d.Value / rise, Point = start + _up * d.Value,
                            Normal = -_up, Kind = SurfaceKind.Grid, Id = grid.Id });
                }
            }
        }

        [Theory]
        [InlineData(20, 0)]
        [InlineData(90, 0)]
        [InlineData(180, 0)]
        [InlineData(0, 90)]
        [InlineData(0, -90)]
        [InlineData(18, 12)]
        public void LowEdgesWorkForBothGridSizesAndAnyHeading(int roll, int pitch)
        {
            var grid = _group.Grids[0];
            for (int z = 0; z < 4; z++)
                grid.Data.Blocks.Add(new BlockData { Min = new Vector3I(-1, 0, z), Size = new Vector3I(3, 1, 1) });
            CheckPose(roll, pitch);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(5)]
        [InlineData(10)]
        [InlineData(20)]
        [InlineData(35)]
        [InlineData(60)]
        [InlineData(90)]
        public void ThinnedHullFindsLowEdgesAndCorners(int roll)
        {
            var grid = _group.Grids[0];
            for (int x = 0; x < 5; x++)
            for (int y = 0; y < 4; y++)
            for (int z = 0; z < 12; z++)
            {
                var cell = new Vector3I(x, y, z);
                grid.Data.Blocks.Add(new BlockData { Min = cell });
                grid.SolidCells.Add(cell);
            }
            CheckPose(roll, 0);
            CheckPose(roll, roll * 0.6);
        }

        private void CheckPose(double roll, double pitch)
        {
            var grid = _group.Grids[0];
            foreach (bool large in new[] { false, true })
            foreach (var frame in new[] { MatrixD.Identity, MatrixD.CreateRotationY(1.1) * MatrixD.CreateRotationZ(0.7) })
            {
                _up = frame.Up;
                _origin = frame == MatrixD.Identity ? Vector3D.Zero : new Vector3D(-352, 8500, 16100);
                grid.Data.Large = large;
                grid.World = MatrixD.CreateRotationZ(roll * Math.PI / 180) * MatrixD.CreateRotationX(pitch * Math.PI / 180) * frame;
                var b = GridBoxes.Of(grid.Data, null).Value;
                var box = new BoundingBoxD(b.Min, b.Max);
                double low = double.MaxValue;
                for (int i = 0; i < 8; i++)
                    low = Math.Min(low, Vector3D.Dot(Vector3D.Transform(box.GetCorner(i), grid.World), _up));
                grid.World.Translation = _origin - low * _up;
                foreach (bool terrain in new[] { true, false })
                {
                    _terrain = terrain;
                    var s = Support.Read(_group, -_up, this);
                    Assert.True(s.Kind == (terrain ? SupportKind.Terrain : SupportKind.Floor),
                        $"Large={large} terrain={terrain} {s.Failure}");
                    grid.Data.Blocks.Reverse();
                }
            }
        }
    }
}
