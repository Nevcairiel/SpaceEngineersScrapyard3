using System;
using Scrapyard.Engine;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Prefabs;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public class ClearanceTests
    {
        [Fact]
        public void ProjectionMatchesEveryCornerInDifferentFrames()
        {
            var random = new Random(104);
            double N() => random.NextDouble() * 2 - 1;
            var origin = new Vector3D(61000000, -700000, 400000);
            for (int n = 0; n < 300; n++)
            {
                var world = MatrixD.CreateRotationX(N() * Math.PI) * MatrixD.CreateRotationY(N() * Math.PI)
                          * MatrixD.CreateRotationZ(N() * Math.PI);
                world.Translation = origin + new Vector3D(N(), N(), N()) * 20;
                var axis = new Vector3D(N(), N(), N());
                var projection = new BoxProjection(world, origin, axis);
                for (int j = 0; j < 5; j++)
                {
                    var min = new Vector3D(N(), N(), N()) * 12;
                    var box = new BoundingBoxD(min, min + new Vector3D(2.4, 0.125, 3.2));
                    double low = double.PositiveInfinity, high = double.NegativeInfinity;
                    for (int i = 0; i < 8; i++)
                    {
                        var point = Vector3D.Transform(box.GetCorner(i), world);
                        double h = Vector3D.Dot(point - origin, axis);
                        low = Math.Min(low, h);
                        high = Math.Max(high, h);
                    }
                    Assert.InRange(Math.Abs(low - projection.Minimum(box.Min, box.Max)), 0, 1e-7);
                    Assert.InRange(Math.Abs(high - projection.Maximum(box.Min, box.Max)), 0, 1e-7);
                }
            }
        }

        [Theory]
        [InlineData(false, 0.5)]
        [InlineData(true, 2.5)]
        public void EmptyCornerOfTiltedHullDoesNotLowerClearancePlane(bool large, double cell)
        {
            var group = SupportTests.Grid(5, 0);
            var grid = group.Grids[0];
            grid.World = MatrixD.CreateRotationZ(Math.PI / 4);
            grid.Data.Large = large;
            foreach (var min in new[] { Vector3I.Up, Vector3I.Right, Vector3I.Right + Vector3I.Up })
                grid.Data.Blocks.Add(new BlockData { Min = min });
            var origin = Vector3D.Zero;
            Assert.Equal(0, SupportEnvelope.Lowest(group, origin, Vector3D.Up), 9);
            // The broad search must still cover the empty corner.
            var bounds = SupportEnvelope.Project(group, origin, Vector3D.Right, Vector3D.Up, Vector3D.Backward);
            Assert.Equal(-cell / Math.Sqrt(2), bounds.Min.Y, 9);
            grid.Data.Blocks.Add(new BlockData { Min = Vector3I.Zero, Subtype = "Slope" });
            Assert.Equal(bounds.Min.Y, SupportEnvelope.Lowest(group, origin, Vector3D.Up), 9);
        }

        [Fact]
        public void SeparateProtrusionsCannotInventALowerCorner()
        {
            var group = SupportTests.Grid(5, 1);
            var grid = group.Grids[0];
            var block = grid.Data.Blocks[0];
            grid.World = MatrixD.CreateRotationZ(Math.PI / 4);
            grid.AddModel(block, new BoundingBoxD(new Vector3D(-0.25), new Vector3D(0.25)));
            Assert.Empty(grid.Models);
            grid.AddModel(block, new BoundingBoxD(new Vector3D(-1, 0, 0), Vector3D.One));
            grid.AddModel(block, new BoundingBoxD(new Vector3D(0, -1, 0), Vector3D.One));
            Assert.Equal(2, grid.Models.Count);
            var broad = SupportEnvelope.Project(group, Vector3D.Zero, Vector3D.Right, Vector3D.Up, Vector3D.Backward);
            Assert.Equal(-Math.Sqrt(2), broad.Min.Y, 9);
            Assert.Equal(-1 / Math.Sqrt(2), SupportEnvelope.Lowest(group, Vector3D.Zero, Vector3D.Up), 9);
            grid.AddModel(block, new BoundingBoxD(new Vector3D(-1, -1, 0), Vector3D.One));
            Assert.Equal(broad.Min.Y, SupportEnvelope.Lowest(group, Vector3D.Zero, Vector3D.Up), 9);
            Assert.Equal(-0.25, GridBoxes.Of(grid.Data, null).Value.Min.Y);
        }

        [Fact]
        public void LowestUsesIndividualMemberTransformsAndTurnedMultiCellBlocks()
        {
            var group = SupportTests.Grid(5, 1);
            var second = SupportTests.Grid(6, 0).Grids[0];
            group.Grids.Add(second);
            var origin = new Vector3D(50000, 0, 60000);
            group.Grids[0].World = MatrixD.CreateTranslation(origin);
            second.World = MatrixD.CreateRotationZ(Math.PI);
            second.World.Translation = origin + Vector3D.Up * 0.25;
            second.Data.Blocks.Add(new BlockData { Size = new Vector3I(4, 1, 1), Up = Base6Directions.Direction.Right });
            Assert.Equal(-1.5, SupportEnvelope.Lowest(group, origin, Vector3D.Up), 9);
            second.World.Translation += Vector3D.Up * 3;
            Assert.Equal(-0.25, SupportEnvelope.Lowest(group, origin, Vector3D.Up), 9);
        }
    }
}
