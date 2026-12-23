using System;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Spawning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Spawning
{
    public class ClearedGroundTests
    {
        private static readonly Vector3D Place = new Vector3D(40, 300, -70);

        // No two sides are equally far from the pivot, so none can stand in for another.
        private static readonly BoundingBox Hut = Box(-3, -1, -6, 5, 4, 8);

        // 4 m wide and 30 m long.
        private static readonly BoundingBox Truck = Box(-2, 0, -15, 2, 3, 15);

        private static readonly double Half = Math.Sqrt(0.5);

        private static BoundingBox Box(float x1, float y1, float z1, float x2, float y2, float z2)
        {
            return new BoundingBox(new Vector3(x1, y1, z1), new Vector3(x2, y2, z2));
        }

        private static PlannedPiece Piece(MatrixD world, params BoundingBox?[] grids)
        {
            var measure = new PieceMeasure();
            foreach (BoundingBox? box in grids)
                measure.Grids.Add(new GridMeasure { Box = box, ToPiece = MatrixD.Identity });
            return new PlannedPiece { Structure = new StructureDef { Prefab = "Piece", Piece = measure }, World = world };
        }

        private static MatrixD Level()
        {
            return MatrixD.CreateTranslation(Place);
        }

        // Turned by 45 degrees, its nose 30 degrees down.
        private static MatrixD TurnedAndTilted()
        {
            double cos = Math.Sqrt(0.75);
            return MatrixD.CreateWorld(Place, new Vector3D(cos * Half, -0.5, cos * Half), new Vector3D(0.5 * Half, cos, 0.5 * Half));
        }

        /// <summary>A place given in the piece frame.</summary>
        private static Vector3D At(MatrixD world, double x, double y, double z)
        {
            return world.Translation + x * world.Right + y * world.Up + z * world.Backward;
        }

        // --- one grid -------------------------------------------------------------------

        [Theory]
        [InlineData(0, 0, 0)]
        [InlineData(4, 3, 7)]
        // 2.5 m around it, on each side.
        [InlineData(-5.49, 0, 0)]
        [InlineData(7.49, 0, 0)]
        [InlineData(0, 0, -8.49)]
        [InlineData(0, 0, 10.49)]
        [InlineData(7.49, 0, 10.49)]
        // 10 m below and above it.
        [InlineData(0, -10.99, 0)]
        [InlineData(0, 13.99, 0)]
        public void ATreeAtThePieceIsTaken(double x, double y, double z)
        {
            Assert.True(ClearedGround.Takes(Piece(Level(), Hut), Place + new Vector3D(x, y, z)));
        }

        [Theory]
        [InlineData(-5.51, 0, 0)]
        [InlineData(7.51, 0, 0)]
        [InlineData(0, 0, -8.51)]
        [InlineData(0, 0, 10.51)]
        [InlineData(0, -11.01, 0)]
        [InlineData(0, 14.01, 0)]
        public void ATreeBesideThePieceStays(double x, double y, double z)
        {
            Assert.False(ClearedGround.Takes(Piece(Level(), Hut), Place + new Vector3D(x, y, z)));
        }

        // --- turned and tilted ----------------------------------------------------------

        [Fact]
        public void TheGroundTurnsWithThePiece()
        {
            // Its ends point along +x+z and -x-z.
            PlannedPiece truck = Piece(MatrixD.CreateWorld(Place, new Vector3D(Half, 0, Half), Vector3D.Up), Truck);

            // 14 m along it, then as far out where it would lie turned the other way. That
            // place is in the box along the world's axes too.
            var other = new Vector3D(9.9, 0, -9.9);
            Assert.True(ClearedGround.Takes(truck, Place + new Vector3D(9.9, 0, 9.9)));
            Assert.True(ClearedGround.Takes(truck, Place - new Vector3D(9.9, 0, 9.9)));
            Assert.Equal(ContainmentType.Contains, ClearedGround.Around(truck).Value.Contains(Place + other));
            Assert.False(ClearedGround.Takes(truck, Place + other));
            Assert.False(ClearedGround.Takes(truck, Place - other));
        }

        [Theory]
        [InlineData(0, 0, 17.49, true)]
        [InlineData(0, 0, 17.51, false)]
        [InlineData(0, 0, -17.49, true)]
        [InlineData(0, 0, -17.51, false)]
        [InlineData(4.49, 0, 14, true)]
        [InlineData(4.51, 0, 14, false)]
        [InlineData(-4.49, 0, 14, true)]
        [InlineData(-4.51, 0, 14, false)]
        [InlineData(0, -9.99, 14, true)]
        [InlineData(0, -10.01, 14, false)]
        [InlineData(0, 12.99, -14, true)]
        [InlineData(0, 13.01, -14, false)]
        public void TheGroundTiltsWithThePiece(double x, double y, double z, bool taken)
        {
            MatrixD world = TurnedAndTilted();

            Assert.Equal(taken, ClearedGround.Takes(Piece(world, Truck), At(world, x, y, z)));
        }

        // --- several grids, and none ----------------------------------------------------

        [Theory]
        [InlineData(0, true)]
        [InlineData(20, true)]
        [InlineData(4.4, true)]
        [InlineData(10, false)]
        [InlineData(15.6, true)]
        public void TheGapBetweenTwoGridsStays(double x, bool taken)
        {
            PlannedPiece piece = Piece(Level(), Box(-2, 0, -2, 2, 3, 2), Box(18, 0, -2, 22, 3, 2));

            Assert.Equal(taken, ClearedGround.Takes(piece, Place + new Vector3D(x, 0, 0)));
        }

        [Fact]
        public void AGridWithoutBlocksClearsNothing()
        {
            PlannedPiece piece = Piece(Level(), null, Box(18, 0, -2, 22, 3, 2));

            Assert.False(ClearedGround.Takes(piece, Place));
            Assert.True(ClearedGround.Takes(piece, Place + new Vector3D(20, 0, 0)));
            Assert.Equal(Place + new Vector3D(15.5, -10, -4.5), ClearedGround.Around(piece).Value.Min);
        }

        [Fact]
        public void APieceWithoutABoxClearsNothing()
        {
            foreach (PlannedPiece piece in new[] { Piece(Level()), Piece(Level(), null, null) })
            {
                Assert.Null(ClearedGround.Around(piece));
                Assert.False(ClearedGround.Takes(piece, Place));
            }
        }

        // --- the box around it ----------------------------------------------------------

        [Fact]
        public void TheBoxAroundItIsThatOfAllItsGrids()
        {
            BoundingBoxD around = ClearedGround.Around(Piece(Level(), Hut, Box(18, 2, -2, 22, 9, 2))).Value;

            Assert.Equal(Place + new Vector3D(-5.5, -11, -8.5), around.Min);
            Assert.Equal(Place + new Vector3D(24.5, 19, 10.5), around.Max);
        }

        [Fact]
        public void TheBoxAroundATurnedAndTiltedPieceHoldsEveryCornerAndNoMore()
        {
            MatrixD world = TurnedAndTilted();
            BoundingBoxD corners = BoundingBoxD.CreateInvalid();
            foreach (double x in new[] { -5.5, 7.5 })
            {
                foreach (double y in new[] { -11.0, 14.0 })
                {
                    foreach (double z in new[] { -8.5, 10.5 })
                        corners.Include(At(world, x, y, z));
                }
            }

            BoundingBoxD around = ClearedGround.Around(Piece(world, Hut)).Value;

            Assert.True(Vector3D.Distance(corners.Min, around.Min) < 1e-9, around.Min + " is not " + corners.Min);
            Assert.True(Vector3D.Distance(corners.Max, around.Max) < 1e-9, around.Max + " is not " + corners.Max);
        }

        // --- far from the origin --------------------------------------------------------

        [Fact]
        public void TheSameTreesAreTakenFarFromTheOrigin()
        {
            MatrixD near = TurnedAndTilted();
            FarRun.Check(run =>
            {
                PlannedPiece truck = Piece(run.At("piece", near), Truck);
                run.AtTheLimit("beside it", (side, more) => ClearedGround.Takes(truck, run.At("foot", At(near, side * (4.5 - more), 0, 3))));
                run.AtTheLimit("behind and ahead", (side, more) => ClearedGround.Takes(truck, run.At("foot", At(near, 1, 0, side * (17.5 - more)))));
                run.AtTheLimit("above and below", (side, more) => ClearedGround.Takes(truck, run.At("foot", At(near, 1, 1.5 + side * (11.5 - more), 3))));
            });
        }

        [Fact]
        public void TheBoxAroundItIsTheSameFarFromTheOrigin()
        {
            FarRun.Check(run =>
            {
                BoundingBoxD around = ClearedGround.Around(Piece(run.At("piece", TurnedAndTilted()), Truck, Hut)).Value;
                run.Place("min", around.Min);
                run.Place("max", around.Max);
            });
        }
    }
}
