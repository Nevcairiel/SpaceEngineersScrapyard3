using System;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public class PlanExtentTests
    {
        private static readonly Vector3D Centre = new Vector3D(100000, 200000, -300000);

        private static ClusterPlan Plan(double radius)
        {
            return new ClusterPlan { Centre = Centre, Radius = radius };
        }

        private static PlannedPiece Piece(StructureDef structure, MatrixD world)
        {
            return new PlannedPiece { Structure = structure, World = world };
        }

        [Fact]
        public void APlanOfOnePieceReachesItsFarthestBoxCorner()
        {
            // A box 10 wide, 4 high and 10 long on its pivot, the pivot 3 m off the centre:
            // x from -2 to 8, y from 0 to 4, z from -5 to 5.
            ClusterPlan plan = Plan(1);
            plan.Pieces.Add(Piece(PlanBuilder.Box(10, 4, 10).Build(), MatrixD.CreateTranslation(Centre + new Vector3D(3, 0, 0))));

            Assert.Equal(Math.Sqrt(8 * 8 + 4 * 4 + 5 * 5), PlanExtent.Of(plan), 6);
        }

        [Fact]
        public void ATallPieceOnATiltedParentReachesFurtherThanTheRadius()
        {
            // The footprint on the map is 8 m from the site; the piece is 40 m high and leans
            // over by 45°, 20 m off the centre.
            ClusterPlan plan = Plan(8);
            plan.Pieces.Add(Piece(PlanBuilder.Box(4, 4, 4).Build(), MatrixD.CreateTranslation(Centre)));
            MatrixD tilted = MatrixD.CreateRotationZ(-Math.PI / 4) * MatrixD.CreateTranslation(Centre + new Vector3D(20, 0, 0));
            plan.Pieces.Add(Piece(PlanBuilder.Box(4, 40, 4).Build(), tilted));

            double extent = PlanExtent.Of(plan);

            // The top's far corner: x from the lean, 2 m out from the middle and 40 m up.
            Vector3D corner = Vector3D.Transform(new Vector3D(2, 40, 2), tilted);
            Assert.Equal((corner - Centre).Length(), extent, 6);
            Assert.True(extent > 40, "extent: " + extent);
        }

        [Fact]
        public void TheBlocksCountWhereTheFootprintIsNarrower()
        {
            StructureDef structure = PlanBuilder.Box(10, 4, 10).Build();
            structure.Piece.Box = new BoundingBox(new Vector3(-1, 0, -1), new Vector3(1, 4, 1));
            ClusterPlan plan = Plan(1);
            plan.Pieces.Add(Piece(structure, MatrixD.CreateTranslation(Centre)));

            Assert.Equal(Math.Sqrt(5 * 5 + 4 * 4 + 5 * 5), PlanExtent.Of(plan), 6);
        }

        [Fact]
        public void TheFarthestCornerCanBeAMixedOne()
        {
            // A box from x -10 to 1, y 0 to 20, z -1 to 3, turned half round the y axis, so a
            // corner (x, y, z) goes to (-x, y, -z), then moved 5 m along x: it lies at
            // (5 - x, y, -z). The farthest is (-10, 20, 3), the least x with the most y and z:
            // 15² + 20² + 3² = 634.
            StructureDef structure = PlanBuilder.Box(1, 1, 1).Build();
            structure.Piece.MeasuredBox = new BoundingBox(new Vector3(-10, 0, -1), new Vector3(1, 20, 3));
            ClusterPlan plan = Plan(1);
            plan.Pieces.Add(Piece(structure, MatrixD.CreateRotationY(Math.PI) * MatrixD.CreateTranslation(Centre + new Vector3D(5, 0, 0))));

            Assert.Equal(Math.Sqrt(634), PlanExtent.Of(plan), 6);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        [InlineData(6)]
        [InlineData(7)]
        public void EachCornerCanBeTheOnlyFarthest(int corner)
        {
            // A box 1 by 2 by 3 m, moved so that the plan's centre is the corner opposite the
            // one given: that one alone lies the whole diagonal away, the square root of 14.
            var min = new Vector3(-1, 2, 5);
            var max = new Vector3(0, 4, 8);
            var opposite = new Vector3D((corner & 1) == 0 ? max.X : min.X, (corner & 2) == 0 ? max.Y : min.Y, (corner & 4) == 0 ? max.Z : min.Z);
            StructureDef structure = PlanBuilder.Box(1, 1, 1).Build();
            structure.Piece.MeasuredBox = new BoundingBox(min, max);
            ClusterPlan plan = Plan(1);
            plan.Pieces.Add(Piece(structure, MatrixD.CreateTranslation(Centre - opposite)));

            Assert.Equal(Math.Sqrt(14), PlanExtent.Of(plan), 6);
        }

        [Fact]
        public void ACornerWhoseDistanceIsNotANumberIsPassedOver()
        {
            ClusterPlan plan = Plan(1);
            MatrixD broken = MatrixD.CreateTranslation(Centre);
            broken.M41 = double.NaN;
            plan.Pieces.Add(Piece(PlanBuilder.Box(10, 4, 10).Build(), broken));
            plan.Pieces.Add(Piece(PlanBuilder.Box(10, 4, 10).Build(), MatrixD.CreateTranslation(Centre + new Vector3D(3, 0, 0))));

            Assert.Equal(Math.Sqrt(8 * 8 + 4 * 4 + 5 * 5), PlanExtent.Of(plan), 6);
        }

        [Fact]
        public void ARadiusThatIsNotANumberGivesNoNumber()
        {
            ClusterPlan plan = Plan(double.NaN);
            plan.Pieces.Add(Piece(PlanBuilder.Box(10, 4, 10).Build(), MatrixD.CreateTranslation(Centre)));

            Assert.True(double.IsNaN(PlanExtent.Of(plan)));
        }

        [Fact]
        public void TheExtentIsNeverUnderTheRadius()
        {
            ClusterPlan plan = Plan(100);
            plan.Pieces.Add(Piece(PlanBuilder.Box(10, 4, 10).Build(), MatrixD.CreateTranslation(Centre)));

            Assert.Equal(100, PlanExtent.Of(plan));
        }

        [Fact]
        public void APlanWithoutPiecesIsItsRadius()
        {
            Assert.Equal(42, PlanExtent.Of(Plan(42)));
        }

        [Fact]
        public void APieceWithoutAStructureOrAMeasureAddsNothing()
        {
            ClusterPlan plan = Plan(5);
            StructureDef unmeasured = PlanBuilder.Box(10, 4, 10).Build();
            unmeasured.Piece = null;
            plan.Pieces.Add(Piece(null, MatrixD.CreateTranslation(Centre + new Vector3D(500, 0, 0))));
            plan.Pieces.Add(Piece(unmeasured, MatrixD.CreateTranslation(Centre + new Vector3D(500, 0, 0))));

            Assert.Equal(5, PlanExtent.Of(plan));
        }

        [Fact]
        public void EveryPieceIsLookedAt()
        {
            ClusterPlan plan = Plan(1);
            plan.Pieces.Add(Piece(PlanBuilder.Box(2, 2, 2).Build(), MatrixD.CreateTranslation(Centre)));
            plan.Pieces.Add(Piece(PlanBuilder.Box(2, 2, 2).Build(), MatrixD.CreateTranslation(Centre + new Vector3D(0, 0, -100))));
            plan.Pieces.Add(Piece(PlanBuilder.Box(2, 2, 2).Build(), MatrixD.CreateTranslation(Centre + new Vector3D(10, 0, 0))));

            Assert.Equal(Math.Sqrt(1 * 1 + 2 * 2 + 101 * 101), PlanExtent.Of(plan), 6);
        }
    }
}
