using System;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Planning
{
    public class PieceStandTests
    {
        private static readonly Vector3D Site = new Vector3D(0, 300, 0);

        // On the plane fakes, up is +Y and the map frame's forward is -X, its right -Z.
        private static readonly Vector3D MapRight = new Vector3D(0, 0, -1);
        private static readonly Vector3D MapForward = new Vector3D(-1, 0, 0);

        private FakeTerrain _terrain = new FlatTerrain();
        private MapFrame _frame;
        private int _callsBefore;

        private Standing Stand(StructureDef structure, double x = 0, double y = 0, float degrees = 0, bool quick = false)
        {
            _frame = new MapFrame(_terrain, Site);
            _callsBefore = _terrain.Calls;
            return PieceStand.At(_terrain, _frame, structure, new Vector2D(x, y), Headings.FromDegrees(degrees), quick);
        }

        /// <summary>A point of the piece frame in the world, as the piece stands.</summary>
        private static Vector3D InWorld(Standing standing, double x, double y, double z)
        {
            return Vector3D.Transform(new Vector3D(x, y, z), standing.World);
        }

        /// <summary>A point on level ground, by a piece's x and z at the site with heading 0.</summary>
        private static Vector3D Ground(double x, double z, double height = 0)
        {
            return x * MapRight - z * MapForward + new Vector3D(0, height, 0);
        }

        /// <summary>How far a point lies above the terrain; negative when under it.</summary>
        private double Above(Vector3D point)
        {
            return point.Y - _terrain.SurfaceAt(point).Y;
        }

        private static double Tan(double degrees)
        {
            return Math.Tan(degrees * Math.PI / 180);
        }

        private static void Same(Vector3D expected, Vector3D actual, double within = 1e-9)
        {
            Assert.True(Vector3D.Distance(expected, actual) < within, "expected " + expected + ", got " + actual);
        }

        private static PlanBuilder Building()
        {
            return PlanBuilder.Box(10, 4, 10).Static();
        }

        private static PlanBuilder Vehicle()
        {
            return PlanBuilder.Box(10, 4, 10);
        }

        // --- level ground ---------------------------------------------------------------

        [Fact]
        public void AStaticPieceIsSunkByItsGroundOffset()
        {
            Standing standing = Stand(Building().GroundOffset(-2).Build(), 12, -7, 37);

            Assert.Null(standing.Failure);
            Assert.Equal(-2, standing.Bottom, 12);
            Same(_frame.ToWorld(new Vector2D(12, -7)) - 2 * Vector3D.Up, standing.World.Translation);
            Same(Vector3D.Up, standing.World.Up);
            Same(_frame.DirectionToWorld(Headings.FromDegrees(37)), standing.World.Forward);
            Same(Vector3D.Cross(standing.World.Forward, standing.World.Up), standing.World.Right);
        }

        [Theory]
        [InlineData(0f)]
        [InlineData(-0.2f)]
        [InlineData(1f)]
        public void AStaticPieceIsAlwaysBuriedHalfAMetreAndNeverLifted(float offset)
        {
            Assert.Equal(-0.5, Stand(Building().GroundOffset(offset).Build()).Bottom, 12);
        }

        [Fact]
        public void ADeeperOffsetBuriesAStaticPieceDeeper()
        {
            Assert.Equal(-2, Stand(Building().GroundOffset(-2).Build()).Bottom, 12);
        }

        [Theory]
        [InlineData(-0.5f, 0.0)]
        [InlineData(0f, 0.0)]
        [InlineData(1f, 1.0)]
        public void ADynamicPieceIsLiftedButNeverSunk(float offset, double bottom)
        {
            Standing standing = Stand(Vehicle().GroundOffset(offset).Build());

            Assert.Equal(bottom, standing.Bottom, 12);
            Same(new Vector3D(0, bottom, 0), standing.World.Translation);
        }

        [Fact]
        public void TheBottomOfTheBoxNotThePivotIsSetOnTheGround()
        {
            // A box that reaches 0.5 m below its pivot, as a Pivot with a y would leave it.
            StructureDef structure = Vehicle().Build();
            structure.Piece.Box = new BoundingBox(new Vector3(-5, -0.5f, -5), new Vector3(5, 3.5f, 5));

            Standing standing = Stand(structure);

            Assert.Equal(0, standing.Bottom, 12);
            Same(new Vector3D(0, 0.5, 0), standing.World.Translation);
        }

        [Fact]
        public void TheFootprintIsTheBoxSeenFromAboveTurnedToTheHeading()
        {
            Standing standing = Stand(PlanBuilder.Box(10, 4, 6).Build(), 12, -7, 90);

            Assert.Equal(new Vector2D(12, -7), standing.Footprint.Centre);
            Assert.Equal(new Vector2D(5, 3), standing.Footprint.Half);
            Assert.Equal(Headings.FromDegrees(90), standing.Footprint.Heading);
        }

        // --- slopes: static -------------------------------------------------------------

        [Theory]
        [InlineData(0f)]
        [InlineData(-0.2f)]
        public void OnASlopeAStaticPieceGoesDownToHalfAMetreUnderTheLowestGround(float offset)
        {
            // Falling 5° towards the piece's right.
            _terrain = new SlopeTerrain(5, MapRight);

            Standing standing = Stand(Building().GroundOffset(offset).Build());

            Assert.Equal(-5 * Tan(5) - 0.5, standing.Bottom, 9);
            Assert.Equal(-5 * Tan(5), standing.Low, 9);
            Assert.Equal(5 * Tan(5), standing.High, 9);
            Assert.Equal(5, standing.Slope, 9);
            Same(Vector3D.Up, standing.World.Up);

            // The low edge of the bottom is 0.5 m in the ground, the high edge deeper by the fall.
            Assert.Equal(-0.5, Above(InWorld(standing, 5, 0, 3)), 9);
            Assert.Equal(-0.5 - 10 * Tan(5), Above(InWorld(standing, -5, 0, 3)), 9);
        }

        [Fact]
        public void TheOffsetIsHowDeepTheHighestGroundIsBuriedAtLeast()
        {
            // 0.35 m between the lowest and the highest ground, much less than the 2 m asked:
            // the highest ground is buried by the 2 m, the lowest by what is left of them.
            _terrain = new SlopeTerrain(2, MapRight);

            Standing standing = Stand(Building().GroundOffset(-2).Build());

            Assert.Equal(5 * Tan(2) - 2, standing.Bottom, 9);
            Assert.Equal(-2, Above(InWorld(standing, -5, 0, 3)), 9);
            Assert.Equal(-(2 - 10 * Tan(2)), Above(InWorld(standing, 5, 0, 3)), 9);
        }

        [Fact]
        public void TheOffsetAndTheSlopeAreNotAdded()
        {
            // 0.87 m between the lowest and the highest ground. With the half metre under the
            // lowest, the highest is 1.37 m in: an offset of -1 is used up by that, and one
            // of -2 takes the piece 0.63 m further down.
            _terrain = new SlopeTerrain(5, MapRight);

            Assert.Equal(-5 * Tan(5) - 0.5, Stand(Building().GroundOffset(-1).Build()).Bottom, 9);
            Assert.Equal(5 * Tan(5) - 2, Stand(Building().GroundOffset(-2).Build()).Bottom, 9);
        }

        [Fact]
        public void WhereThePivotStandsUnderAStaticPieceDoesNotMoveIt()
        {
            _terrain = new SlopeTerrain(2, MapRight);
            StructureDef centred = Building().GroundOffset(-2).Build();
            StructureDef offCentre = Building().GroundOffset(-2).PivotAt(4, 0).Build();

            // The same box over the same ground: the second one's pivot is 4 m downhill.
            Standing one = Stand(centred);
            Standing two = Stand(offCentre, x: 4);

            Assert.Equal(InWorld(one, 5, 0, 3).Y, InWorld(two, 1, 0, 3).Y, 9);
        }

        [Fact]
        public void ADynamicPieceIsLiftedOffTheSlopeAlongItsOwnUp()
        {
            _terrain = new SlopeTerrain(5, MapRight);

            Standing standing = Stand(Vehicle().GroundOffset(1).Build());

            Assert.Equal(1, standing.Bottom, 9);
            foreach (int x in new[] { -5, 5 })
            {
                Vector3D corner = InWorld(standing, x, 0, 3);
                Assert.Equal(1, Vector3D.Dot(corner - _terrain.SurfaceAt(corner), standing.World.Up), 9);
            }
        }

        // --- slopes: dynamic ------------------------------------------------------------

        [Fact]
        public void ADynamicPieceLiesOnTheSlope()
        {
            _terrain = new SlopeTerrain(5, new Vector3D(2, 0, 1));

            Standing standing = Stand(Vehicle().Build(), 0, 0, 37);

            Assert.Null(standing.Failure);
            Assert.Equal(5, Math.Acos(Vector3D.Dot(standing.World.Up, Vector3D.Up)) * 180 / Math.PI, 9);
            Assert.Equal(0, Vector3D.Dot(standing.World.Forward, standing.World.Up), 12);
            Assert.Equal(0, standing.Bottom, 9);
            Assert.Equal(0, standing.High - standing.Low, 9);

            // Seen from above it still looks where its heading says.
            Vector3D level = standing.World.Forward - Vector3D.Up * standing.World.Forward.Y;
            Same(_frame.DirectionToWorld(Headings.FromDegrees(37)), Vector3D.Normalize(level));

            foreach (int x in new[] { -5, 5 })
                foreach (int z in new[] { -5, 5 })
                    Assert.Equal(0, Above(InWorld(standing, x, 0, z)), 3);
        }

        [Theory]
        [InlineData(0f, 0f)]
        [InlineData(0f, 3f)]
        [InlineData(13f, -2f)]
        public void TheFootprintOfADynamicPieceOnASlopeIsTheRectangleAroundItAsItLies(float pivotX, float pivotZ)
        {
            _terrain = new SlopeTerrain(25, new Vector3D(2, 0, 1));
            StructureDef structure = Vehicle().PivotAt(pivotX, pivotZ).Build();
            double heading = Headings.FromDegrees(37);

            Standing standing = Stand(structure, 4, -6, 37);

            // Every corner of the box, seen from above, lies in it, and one reaches each side.
            MapRect footprint = standing.Footprint;
            Assert.Equal(heading, footprint.Heading);
            var reach = new Vector2D(0, 0);
            foreach (Vector3 corner in structure.Piece.Box.GetCorners())
            {
                Vector3D world = Vector3D.Transform((Vector3D)corner, standing.World) - _frame.Origin;
                var onMap = new Vector2D(Vector3D.Dot(world, _frame.Right), -Vector3D.Dot(world, _frame.Forward));
                Vector2D inRect = Headings.Turn(onMap - footprint.Centre, -heading);
                reach = Vector2D.Max(reach, new Vector2D(Math.Abs(inRect.X), Math.Abs(inRect.Y)));
            }

            Assert.Equal(footprint.Half.X, reach.X, 9);
            Assert.Equal(footprint.Half.Y, reach.Y, 9);

            // It is not the level rectangle: the box leans downhill by its height.
            MapRect level = PieceStand.FootprintAt(structure, new Vector2D(4, -6), heading);
            Assert.True(Vector2D.Distance(level.Centre, footprint.Centre) > 0.5);
        }

        [Theory]
        [InlineData(0f, 0f, 20)]
        [InlineData(4f, -3f, 23)]
        [InlineData(5f, 5f, 12)]
        public void WithThePivotUnderItADynamicPieceStaysWithinItsReach(float pivotX, float pivotZ, double degrees)
        {
            // On the steepest slope its limits allow, with a bump that uses up its height variation.
            var slope = new SlopeTerrain(degrees, new Vector3D(2, 0, 1));
            _terrain = new BumpTerrain(slope, slope.SurfaceAt(Ground(-pivotX, -pivotZ)), 1, 1.9);
            StructureDef structure = Vehicle().PivotAt(pivotX, pivotZ).Limits(25, 2).GroundOffset(1).Build();

            foreach (int heading in new[] { 0, 37, 90, 180, 233 })
            {
                Standing standing = Stand(structure, 0, 0, heading);

                Assert.Null(standing.Failure);
                Assert.True(standing.Footprint.Reach(Vector2D.Zero) <= PieceStand.ReachOf(structure));
            }
        }

        [Fact]
        public void ADynamicPieceThatLiesFurtherFromItsPivotThanItsLimitsAllowFails()
        {
            // The pivot lies 3 m beside the box, on a pillar 30 m high: seen along the slope's
            // normal the ground under the box is far below it, and so is the piece.
            var slope = new SlopeTerrain(20, MapRight);
            _terrain = new BumpTerrain(slope, slope.SurfaceAt(Ground(0, 0)), 2, 30);
            StructureDef structure = Vehicle().PivotAt(8, 0).Limits(25, 0.5f).Build();

            Standing standing = Stand(structure);

            Assert.StartsWith("it lies ", standing.Failure);
            Assert.EndsWith(" m further from its pivot than its limits allow", standing.Failure);

            // The same piece on the slope alone is fine.
            _terrain = slope;
            Assert.Null(Stand(structure).Failure);
        }

        [Fact]
        public void OnLevelGroundTheFootprintOfADynamicPieceIsTheLevelRectangle()
        {
            StructureDef structure = Vehicle().PivotAt(3, -2).Build();

            Standing standing = Stand(structure, 4, -6, 37);

            MapRect level = PieceStand.FootprintAt(structure, new Vector2D(4, -6), Headings.FromDegrees(37));
            Assert.True(Vector2D.Distance(level.Centre, standing.Footprint.Centre) < 1e-9);
            Assert.True(Vector2D.Distance(level.Half, standing.Footprint.Half) < 1e-9);
        }

        [Fact]
        public void AStaticPieceOnASlopeKeepsTheLevelFootprint()
        {
            _terrain = new SlopeTerrain(25, new Vector3D(2, 0, 1));
            StructureDef structure = Building().Build();

            Standing standing = Stand(structure, 4, -6, 37);

            Assert.Equal(PieceStand.FootprintAt(structure, new Vector2D(4, -6), Headings.FromDegrees(37)).Centre, standing.Footprint.Centre);
            Assert.Equal(new Vector2D(5, 5), standing.Footprint.Half);
        }

        [Fact]
        public void ADynamicPieceAcrossBumpsStaysLevelAndClearsThem()
        {
            // 1 m up under all four corners: the plane through the samples is level.
            ITerrain ground = new FlatTerrain();
            foreach (int x in new[] { -5, 5 })
                foreach (int z in new[] { -5, 5 })
                    ground = new BumpTerrain(ground, Ground(x, z), 1, 1);
            _terrain = (FakeTerrain)ground;

            Standing standing = Stand(Vehicle().Build());

            Same(Vector3D.Up, standing.World.Up);
            Assert.Equal(1, standing.Bottom, 12);
            Assert.Equal(1, standing.High, 12);
            Assert.Equal(0, standing.Low, 12);
            Assert.Equal(0, Above(InWorld(standing, 5, 0, 5)), 9);
            Assert.Equal(1, Above(InWorld(standing, 0, 0, 0)), 9);
        }

        [Fact]
        public void ForADynamicPieceTheHeightVariationIsMeasuredFromItsOwnBottom()
        {
            // 2.1 m from the lowest to the highest corner, but as level as a table for
            // something that lies on it.
            _terrain = new SlopeTerrain(12, MapRight);

            Assert.Null(Stand(Vehicle().Limits(90, 0.5f).Build()).Failure);
            Assert.Contains("height variation", Stand(Building().Limits(90, 0.5f).Build()).Failure);
        }

        [Fact]
        public void ABumpOnASlopeStillCountsAgainstADynamicPiece()
        {
            var slope = new SlopeTerrain(12, MapRight);
            _terrain = new BumpTerrain(slope, slope.SurfaceAt(Ground(5, 5)), 1, 1);

            Standing standing = Stand(Vehicle().Limits(90, 0.5f).Build());

            // The one raised corner tips the fitted plane a little towards itself, so less
            // than the bump's full metre is left between the highest and the lowest sample.
            Assert.Contains("height variation", standing.Failure);
            Assert.InRange(standing.High - standing.Low, 0.78, 0.85);
        }

        // --- limits -----------------------------------------------------------------------

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void GroundSteeperThanMaxSlopeFails(bool isStatic)
        {
            _terrain = new SlopeTerrain(12, MapRight);
            PlanBuilder piece = (isStatic ? Building() : Vehicle()).Limits(10, 1000);

            Assert.Equal("slope 12.0° over MaxSlope 10°", Stand(piece.Build()).Failure);
        }

        [Fact]
        public void GroundThatDiffersMoreThanMaxHeightVariationFails()
        {
            _terrain = new BumpTerrain(new FlatTerrain(), Ground(5, 5), 1, 4);

            Assert.Equal("height variation 4.0 m over MaxHeightVariation 3 m", Stand(Building().Limits(90, 3).Build()).Failure);
        }

        [Fact]
        public void WhereBothAreOverTheHeightVariationIsNamed()
        {
            _terrain = new SlopeTerrain(30, MapRight);

            Assert.StartsWith("height variation", Stand(Building().Limits(10, 3).Build()).Failure);
        }

        [Fact]
        public void WithinBothLimitsThereIsNoFailure()
        {
            _terrain = new SlopeTerrain(8, MapRight);

            Assert.Null(Stand(Building().Limits(10, 3).Build()).Failure);
        }

        [Fact]
        public void ALimitThatIsMetExactlyIsKept()
        {
            _terrain = new BumpTerrain(new FlatTerrain(), Ground(5, 5), 1, 3);

            Assert.Null(Stand(Building().Limits(90, 3).Build()).Failure);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AMaxSlopeOfNinetySwitchesTheSlopeCheckOff(bool isStatic)
        {
            _terrain = new SlopeTerrain(60, MapRight);

            Assert.Null(Stand((isStatic ? Building() : Vehicle()).Limits(90, 1000).Build()).Failure);
        }

        [Fact]
        public void NumbersInAFailureAreWrittenTheSameUnderEveryCulture()
        {
            var before = System.Globalization.CultureInfo.CurrentCulture;
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            try
            {
                _terrain = new SlopeTerrain(12.5, MapRight);
                Assert.Equal("slope 12.5° over MaxSlope 7.5°", Stand(Building().Limits(7.5f, 1000).Build()).Failure);
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentCulture = before;
            }
        }

        // --- small grids ----------------------------------------------------------------

        private static BoundingBox GridBox(float minX, float maxX)
        {
            return new BoundingBox(new Vector3(minX, 0, -1), new Vector3(maxX, 1, 1));
        }

        [Fact]
        public void ASmallGridOnTheUphillSideOfAStaticPieceIsInTheGround()
        {
            // The piece goes down to 0.5 m under the lowest ground at x = 5, 0.94 m under its
            // pivot's. The small grid starts 0.7 m above the bottom, at x from -5 to -3, where
            // the ground is up to 1.37 m above the bottom.
            _terrain = new SlopeTerrain(5, MapRight);

            Standing standing = Stand(Building().SmallGrid(GridBox(-5, -3), 0.7f).Build());

            Assert.Equal("a small grid reaches 0.67 m into the ground", standing.Failure);
        }

        [Fact]
        public void ASmallGridOnTheDownhillSideIsFree()
        {
            _terrain = new SlopeTerrain(5, MapRight);

            Assert.Null(Stand(Building().SmallGrid(GridBox(3, 5), 0.7f).Build()).Failure);
        }

        [Fact]
        public void ASmallGridMayReachFiveCentimetresIntoTheGround()
        {
            // On level ground, sunk 0.5 m: a grid 0.45 m above the bottom is 0.05 m in, one at 0.44 is 0.06 m in.
            Assert.Null(Stand(Building().SmallGrid(GridBox(3, 5), 0.45f).Build()).Failure);
            Assert.Equal("a small grid reaches 0.06 m into the ground",
                Stand(Building().SmallGrid(GridBox(3, 5), 0.44f).Build()).Failure);
        }

        [Fact]
        public void ASmallGridOutsideANarrowedFootprintIsCheckedWhereItIs()
        {
            // The box ends at x = 5; the small grid hangs out to x from 7 to 9, over a bump.
            _terrain = new BumpTerrain(new FlatTerrain(), Ground(8, 0), 0.5, 1);

            Standing standing = Stand(Building().SmallGrid(GridBox(7, 9), 0.2f).Build());

            Assert.Equal("a small grid reaches 1.30 m into the ground", standing.Failure);
            Assert.Equal(0, standing.High, 12);
        }

        [Fact]
        public void ADynamicPiecesSmallGridsAreNotChecked()
        {
            _terrain = new BumpTerrain(new FlatTerrain(), Ground(8, 0), 0.5, 1);

            Standing standing = Stand(Vehicle().SmallGrid(GridBox(7, 9), 0.2f).Build());

            Assert.Null(standing.Failure);
            Assert.Equal(1 + 9, standing.Samples);
        }

        [Fact]
        public void TheSmallGridCheckComesAfterTheTerrainLimits()
        {
            _terrain = new SlopeTerrain(12, MapRight);

            Standing standing = Stand(Building().Limits(10, 1000).SmallGrid(GridBox(-5, -3), 0.2f).Build());

            Assert.StartsWith("slope", standing.Failure);
            Assert.Equal(1 + 9, standing.Samples);
        }

        // --- the pivot --------------------------------------------------------------------

        [Fact]
        public void WithThePivotOffCentreSamplesAndFootprintFollowTheBox()
        {
            // The pivot 3 m right of the middle: the box reaches from x = -8 to 2.
            StructureDef structure = Building().PivotAt(3, 0).Build();

            Standing level = Stand(structure, 12, -7, 90);
            Assert.Equal(new Vector2D(12, -7) + Headings.Turn(new Vector2D(-3, 0), Headings.FromDegrees(90)), level.Footprint.Centre);
            Assert.Equal(new Vector2D(5, 5), level.Footprint.Half);

            _terrain = new BumpTerrain(new FlatTerrain(), Ground(-8, 0), 0.5, 1);
            Assert.Equal(1, Stand(structure).High, 12);

            _terrain = new BumpTerrain(new FlatTerrain(), Ground(8, 0), 0.5, 1);
            Assert.Equal(0, Stand(structure).High, 12);
        }

        [Fact]
        public void TheGroundAtThePivotCountsThoughItIsNoPointOfTheGrid()
        {
            // The pivot at x = 1.5 lies between the grid's samples, on a bump of its own.
            _terrain = new BumpTerrain(new FlatTerrain(), Ground(0, 0), 0.5, 1);
            StructureDef structure = Building().PivotAt(1.5f, 0).Limits(90, 0.5f).Build();

            Standing standing = Stand(structure);

            // Seen from the pivot on its bump, all the ground under the box is 1 m down.
            Assert.Equal(-1, standing.Low, 12);
            Assert.Equal(0, standing.High, 12);
            Assert.StartsWith("height variation 1.0 m", standing.Failure);
        }

        [Theory]
        [InlineData(true, 0f, -1.5)]
        [InlineData(true, -0.5f, -1.5)]
        [InlineData(true, -2f, -3.0)]
        [InlineData(false, 0f, -1.0)]
        [InlineData(false, 0.5f, -0.5)]
        public void APivotOutsideTheBoxDoesNotCount(bool isStatic, float offset, double bottom)
        {
            // The pivot lies 3 m beside the box, on a bump 1 m above the ground the box is on.
            _terrain = new BumpTerrain(new FlatTerrain(), Ground(0, 0), 2, 1);
            PlanBuilder piece = (isStatic ? Building() : Vehicle()).PivotAt(8, 0).Limits(90, 0.5f).GroundOffset(offset);

            Standing standing = Stand(piece.Build());

            // The piece is set by the ground it covers, and the bump is not held against it.
            Assert.Null(standing.Failure);
            Assert.Equal(bottom, standing.Bottom, 12);
            Assert.Equal(-1, standing.Low, 12);
            Assert.Equal(-1, standing.High, 12);
        }

        [Fact]
        public void APivotOnTheEdgeOfTheBoxCounts()
        {
            // The pivot on the box's right edge, between two samples of the grid, on a bump.
            _terrain = new BumpTerrain(new FlatTerrain(), Ground(0, 0), 0.5, 1);

            Standing standing = Stand(Vehicle().PivotAt(5, 1.5f).Build());

            Assert.Equal(-1, standing.Low, 12);
            Assert.Equal(0, standing.High, 12);
            Assert.Equal(0, standing.Bottom, 12);
        }

        [Fact]
        public void WithThePivotBehindTheMiddleSamplesAndFootprintFollowTheBox()
        {
            // The pivot 3 m behind the middle: the box reaches from z = -8 in front to 2 behind.
            StructureDef structure = Building().PivotAt(0, 3).Build();

            Standing level = Stand(structure, 12, -7, 90);
            Assert.Equal(new Vector2D(12, -7) + Headings.Turn(new Vector2D(0, -3), Headings.FromDegrees(90)), level.Footprint.Centre);
            Same(_frame.ToWorld(level.Footprint.Centre), InWorld(level, 0, 0.5, -3));

            _terrain = new BumpTerrain(new FlatTerrain(), Ground(0, -8), 0.5, 1);
            Assert.Equal(1, Stand(structure).High, 12);

            _terrain = new BumpTerrain(new FlatTerrain(), Ground(0, 8), 0.5, 1);
            Assert.Equal(0, Stand(structure).High, 12);

            // And a pivot behind the box, on a bump of its own, does not count.
            _terrain = new BumpTerrain(new FlatTerrain(), Ground(0, 0), 2, 1);
            Standing outside = Stand(Vehicle().PivotAt(0, 8).Build());
            Assert.Equal(-1, outside.High, 12);
            Assert.Equal(-1, outside.Bottom, 12);
        }

        // --- the quick look ---------------------------------------------------------------

        [Fact]
        public void TheQuickLookTakesSixSamplesAndLeavesSmallGridsOut()
        {
            _terrain = new BumpTerrain(new FlatTerrain(), Ground(8, 0), 0.5, 1);
            StructureDef structure = PlanBuilder.Box(40, 4, 30).Static().SmallGrid(GridBox(7, 9), 0.2f).Build();

            Standing quick = Stand(structure, quick: true);

            Assert.Null(quick.Failure);
            Assert.Equal(6, quick.Samples);
            Assert.Equal(6, _terrain.Calls - _callsBefore);
            Assert.NotNull(Stand(structure).Failure);
        }

        [Fact]
        public void TheQuickLookHoldsTheSameLimits()
        {
            _terrain = new SlopeTerrain(12, MapRight);

            Assert.Equal("slope 12.0° over MaxSlope 10°", Stand(Building().Limits(10, 1000).Build(), quick: true).Failure);
            Assert.StartsWith("height variation", Stand(Building().Limits(90, 1).Build(), quick: true).Failure);
        }

        // --- samples ----------------------------------------------------------------------

        [Fact]
        public void SamplesAreThePivotTheGridAndEachSmallGrid()
        {
            // 40 x 30 at 5 m steps: 9 x 7. The small grid, 2 x 2: 3 x 3.
            StructureDef structure = PlanBuilder.Box(40, 4, 30).Static().SmallGrid(GridBox(7, 9), 0.2f).Build();

            Standing standing = Stand(structure);

            Assert.Equal(1 + 63 + 9, standing.Samples);
            Assert.Equal(standing.Samples, _terrain.Calls - _callsBefore);
        }

        // --- a planet ---------------------------------------------------------------------

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void OnASphereAPieceStandsByTheUpWhereItIs(bool isStatic)
        {
            var centre = new Vector3D(2000, -500, 300);
            var sphere = new SphereTerrain(centre, 1000);
            _terrain = sphere;
            var frame = new MapFrame(sphere, centre + new Vector3D(300, 800, -650));
            StructureDef structure = (isStatic ? Building() : Vehicle()).Build();

            Standing standing = PieceStand.At(sphere, frame, structure, new Vector2D(400, 0), Headings.FromDegrees(37), false);

            // 400 m along the map from the site the up differs by 21.8°.
            Vector3D ground = sphere.SurfaceAt(frame.ToWorld(new Vector2D(400, 0)));
            Vector3D up = sphere.UpAt(ground);
            Assert.Equal(Math.Atan(0.4) * 180 / Math.PI, Math.Acos(Vector3D.Dot(up, frame.Up)) * 180 / Math.PI, 6);
            Same(up, standing.World.Up);
            Assert.Equal(0, Vector3D.Dot(standing.World.Forward, up), 12);
            Assert.Null(standing.Failure);

            // It looks where the map says, as near as the ground there allows.
            Vector3D asked = frame.DirectionToWorld(Headings.FromDegrees(37));
            Same(Vector3D.Normalize(asked - up * Vector3D.Dot(asked, up)), standing.World.Forward);

            // The corners are 7.07 m from the pivot; the ball falls away 0.025 m there.
            Assert.Equal(1000.0 * 1000 / Math.Sqrt(1000.0 * 1000 + 50) - 1000, standing.Low, 9);
            Assert.Equal(isStatic ? standing.Low - 0.5 : 0, standing.Bottom, 9);
            Same(ground + up * standing.Bottom, standing.World.Translation);
        }

        // --- ground that can't be read ----------------------------------------------------

        private sealed class NoTerrain : ITerrain
        {
            public double SampleStep
            {
                get { return 5; }
            }

            public Vector3D UpAt(Vector3D point)
            {
                // As on a planet that failed to load: the surface is its centre, and the up there has no direction.
                return Vector3D.Normalize(point - point);
            }

            public Vector3D SurfaceAt(Vector3D point)
            {
                return Vector3D.Zero;
            }
        }

        [Theory]
        [InlineData(true, true)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(false, false)]
        public void GroundThatCantBeReadFailsWhateverTheLimits(bool isStatic, bool quick)
        {
            var terrain = new NoTerrain();
            StructureDef structure = (isStatic ? Building() : Vehicle()).Build();

            Standing standing = PieceStand.At(terrain, new MapFrame(terrain, Site), structure, new Vector2D(0, 0), 0, quick);

            Assert.Equal("the ground could not be read", standing.Failure);
        }

        private sealed class HoleTerrain : ITerrain
        {
            private readonly FlatTerrain _inner = new FlatTerrain();

            public double SampleStep
            {
                get { return 5; }
            }

            public Vector3D UpAt(Vector3D point)
            {
                return Vector3D.Up;
            }

            public Vector3D SurfaceAt(Vector3D point)
            {
                // One sample of the grid has no answer.
                bool corner = Math.Abs(point.X) > 4 && Math.Abs(point.Z) > 4 && point.X > 0 && point.Z > 0;
                return corner ? new Vector3D(double.NaN) : _inner.SurfaceAt(point);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void OneSampleThatCantBeReadFailsThePiece(bool isStatic)
        {
            var terrain = new HoleTerrain();
            StructureDef structure = (isStatic ? Building() : Vehicle()).Build();

            Standing standing = PieceStand.At(terrain, new MapFrame(terrain, Site), structure, new Vector2D(0, 0), 0, false);

            Assert.Equal("the ground could not be read", standing.Failure);
        }

        // --- small grids, and a footprint too large to sample -------------------------------------

        [Fact]
        public void EverySmallGridIsLookedAtNotOnlyTheFirst()
        {
            // The first lies on the downhill side and is free, the second on the uphill side is not.
            _terrain = new SlopeTerrain(5, MapRight);

            Standing standing = Stand(Building().SmallGrid(GridBox(3, 5), 0.7f).SmallGrid(GridBox(-5, -3), 0.7f).Build());

            Assert.Equal("a small grid reaches 0.67 m into the ground", standing.Failure);
        }

        [Theory]
        [InlineData(-0.55f, null)]
        [InlineData(-0.56f, "a small grid reaches 0.06 m into the ground")]
        public void ASmallGridsHeightCountsFromThePivotWhereverTheBottomOfTheBoxIs(float lowest, string failure)
        {
            // The box reaches 1 m below the pivot. On level ground its bottom is sunk half a
            // metre, so the pivot is half a metre above the ground, and a small grid that
            // starts 0.55 m below the pivot is 0.05 m in.
            StructureDef structure = Building().SmallGrid(GridBox(3, 5), lowest).Build();
            structure.Piece.Box = new BoundingBox(new Vector3(-5, -1, -5), new Vector3(5, 3, 5));

            Standing standing = Stand(structure);

            Assert.Equal(-0.5, standing.Bottom, 12);
            Assert.Equal(failure, standing.Failure);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void APieceWhoseFootprintWouldTakeTooManySamplesStandsNowhere(bool isStatic)
        {
            // 100 km wide and 100 m long, as a number written wrong in a content file gives:
            // 10001 × 21 samples, a side having 10001 at most.
            PlanBuilder builder = PlanBuilder.Box(100000, 4, 100);
            StructureDef structure = (isStatic ? builder.Static() : builder).Build();

            Standing standing = Stand(structure);

            Assert.Equal("the ground under it would take 210021 terrain samples, more than the 100000 one piece may take", standing.Failure);
            Assert.Equal(0, _terrain.Calls - _callsBefore);
        }

        [Fact]
        public void APieceWithASmallGridWhoseGroundWouldTakeTooManySamplesStandsNowhere()
        {
            // The piece is 10 m square; a small grid of it, written wrong, is 100 km wide and
            // 100 m long: 20001 × 21 samples.
            StructureDef structure = Building().SmallGrid(new BoundingBox(new Vector3(-50000, 0, -50), new Vector3(50000, 1, 50)), 0.7f).Build();

            Standing standing = Stand(structure);

            Assert.Equal("the ground under one of its small grids would take more terrain samples than one piece may take", standing.Failure);
        }
    }
}
