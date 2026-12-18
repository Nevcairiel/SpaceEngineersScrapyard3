using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Planning
{
    public class StandingTraversalTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PivotThenRowsFromTheMinimumCornerWithExactEdges(bool quick)
        {
            var terrain = new FlatTerrain();
            var frame = new MapFrame(terrain, Vector3D.Zero);
            terrain.Asked = new List<Vector3D>();
            var piece = PlanBuilder.Box(12, 4, 8).Static().Build();
            var result = PieceStand.At(terrain, frame, piece, Vector2D.Zero, 0, quick);
            var expected = new List<Vector3D> { frame.Origin };
            foreach (int x in new[] { -6, -3, 0, 3, 6 })
                foreach (int z in new[] { -4, 0, 4 })
                    if (!quick || (x == 0 && z == 0) || (x * x == 36 && z != 0))
                        expected.Add(frame.Origin + x * frame.Right - z * frame.Forward);
            Assert.Equal(expected, terrain.Asked);
            Assert.Equal(expected.Count, result.Samples);
            Assert.Null(result.Failure);
        }

        [Fact]
        public void FirstBuriedSmallGridStopsTheSearchAfterTheMainFit()
        {
            var terrain = new FlatTerrain();
            var frame = new MapFrame(terrain, Vector3D.Zero);
            var small = new BoundingBox(new Vector3(10, 0, 10), new Vector3(11, 1, 11));
            var piece = PlanBuilder.Box(2, 4, 2).Static().SmallGrid(small, 0)
                .SmallGrid(small, -1).Build();
            var result = PieceStand.At(terrain, frame, piece, Vector2D.Zero, 0, false);
            Assert.Equal(19, result.Samples);
            Assert.Equal(20, terrain.Calls);
            Assert.Contains("a small grid reaches", result.Failure);
            Assert.Equal(-0.5, result.Bottom);
        }

        [Theory]
        [InlineData(1, 1)]
        [InlineData(13, 3)]
        [InlineData(4, 97)]
        [InlineData(500, 500)]
        public void SlicesMatchEveryQueryAndResultBit(int calls, int reductions)
        {
            var small = new BoundingBox(new Vector3(15, 0, 15), new Vector3(18, 1, 20));
            foreach (var builder in new[] {
                PlanBuilder.Box(14, 3, 33), PlanBuilder.Box(16, 5, 11).Static().PivotAt(42, 56),
                PlanBuilder.Box(8, 4, 6).Static().SmallGrid(small, 3).SmallGrid(small, 0),
                PlanBuilder.Box(6, 1, 8).Limits(1, 0.1f), PlanBuilder.Box(12, 4, 30).PivotAt(33, 14),
                PlanBuilder.Box(1660, 2, 1660), PlanBuilder.Box(1570, 1, 1580) })
            foreach (var t in new FakeTerrain[] { new FlatTerrain(), new SlopeTerrain(14, new Vector3D(1, 0, 2)),
                new SphereTerrain(Vector3D.Zero, 9500) })
            {
                var frame = new MapFrame(t, new Vector3D(0, 9500, 0));
                var definition = builder.Build();
                var expected = t.Asked = new List<Vector3D>();
                var full = PieceStand.At(t, frame, definition, Vector2D.Zero, 0.154, false);
                t.Asked = new List<Vector3D>();
                var preview = new StandingPreview(t, frame, definition, 0.154);
                int ticks = 0, reduced = 0;
                while (!preview.Complete)
                {
                    Assert.Null(preview.Result);
                    Assert.Null(preview.Trace);
                    int left = calls, remaining = reductions, before = t.Calls;
                    preview.Advance(ref left, ref remaining);
                    Assert.InRange(left, 0, calls);
                    Assert.InRange(remaining, 0, reductions);
                    Assert.Equal(t.Calls - before, calls - left);
                    reduced += reductions - remaining;
                    Assert.True(++ticks <= 2 * full.Samples);
                }
                Assert.Equal(Math.Max(0, full.Samples - 1), reduced);
                var actual = preview.Result.Value;
                Assert.Equal(full.Samples, actual.Samples);
                Assert.Equal(full.Failure, actual.Failure);
                Assert.Equal(full.Footprint, actual.Footprint);
                Assert.Equal(full.World, actual.World);
                Assert.Equal(BitConverter.DoubleToInt64Bits(full.Low), BitConverter.DoubleToInt64Bits(actual.Low));
                Assert.Equal(BitConverter.DoubleToInt64Bits(full.High), BitConverter.DoubleToInt64Bits(actual.High));
                Assert.Equal(BitConverter.DoubleToInt64Bits(full.Bottom), BitConverter.DoubleToInt64Bits(actual.Bottom));
                Assert.Equal(BitConverter.DoubleToInt64Bits(full.Slope), BitConverter.DoubleToInt64Bits(actual.Slope));
                Assert.True(expected.SequenceEqual(t.Asked));
                if (full.Samples == 0) Assert.Null(preview.Trace);
                if (t is FlatTerrain && full.Failure?.Contains("a small grid reaches") == true)
                    Assert.Contains(preview.Trace.Obstruction.Value, t.Asked.Skip(10).Select(t2 => new Vector3D(t2.X, 0, t2.Z)));
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ThinningKeepsInteriorExtremaAlongTheStandingAxis(bool building)
        {
            var slope = new SlopeTerrain(9, Vector3D.Right);
            var dip = new BumpTerrain(slope, new Vector3D(5, 0, 10), 1, -3);
            var terrain = new BumpTerrain(dip, new Vector3D(10, 0, -5), 2, 4);
            var frame = new MapFrame(terrain, Vector3D.Zero);
            var box = PlanBuilder.Box(60, 3, 60);
            if (building) box.Static();
            var preview = new StandingPreview(terrain, frame, box.Build(), 0);
            int calls = 170, reductions = 169;
            Assert.True(preview.Advance(ref calls, ref reductions));
            var trace = preview.Trace;
            Assert.True(trace.Thinned);
            Assert.Equal(64, trace.Count);
            Assert.Equal(170, trace.Total);
            Assert.Contains(Vector3D.Zero, trace.Points);
            var result = preview.Result.Value;
            Assert.Equal(result.Low, Vector3D.Dot(trace.Points[trace.Low], result.World.Up), 10);
            Assert.Equal(result.High, Vector3D.Dot(trace.Points[trace.High], result.World.Up), 10);
            if (!building)
            {
                Assert.Equal(5, trace.Points[trace.Low].X);
                Assert.Equal(10, trace.Points[trace.High].X);
            }
            Assert.Equal(4, trace.Points.Count(p => Math.Abs(p.X) == 30 && Math.Abs(p.Z) == 30));
        }
    }
}
