using System;
using Scrapyard.Engine.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Planning
{
    public class MapRectTests
    {
        /// <summary>A rectangle by its full sizes: width along its right, length along its forward.</summary>
        private static MapRect Rect(double x, double y, double width, double length, float degrees = 0)
        {
            return new MapRect(new Vector2D(x, y), new Vector2D(width / 2, length / 2), Headings.FromDegrees(degrees));
        }

        private static void Gap(double expected, MapRect a, MapRect b)
        {
            Assert.Equal(expected, MapRect.Gap(a, b), 9);
            Assert.Equal(expected, MapRect.Gap(b, a), 9);
        }

        [Fact]
        public void SideBySideTheGapIsTheOpenGroundBetween()
        {
            Gap(3, Rect(0, 0, 10, 4), Rect(13, 0, 10, 4));
        }

        [Fact]
        public void ATurnedRectangleIsMeasuredAsItLies()
        {
            // Turned a quarter, the second one is 4 wide on the map: it starts at x = 11.
            Gap(6, Rect(0, 0, 10, 4), Rect(13, 0, 10, 4, 90));
        }

        [Fact]
        public void ALongTurnedRectangleIsNotABoxAroundIt()
        {
            double heading = Headings.FromDegrees(37);
            var bridge = new MapRect(new Vector2D(0, 0), new Vector2D(150, 15), heading);

            // 100 m along the bridge from its centre and 5 m off its long side.
            Vector2D beside = Headings.Turn(new Vector2D(100, 15 + 5 + 1), heading);
            var small = new MapRect(beside, new Vector2D(1, 1), heading);

            // A box around the bridge, with its sides along the map's axes, holds the small one.
            Assert.True(Math.Abs(beside.X) < bridge.Extent(bridge.Centre, new Vector2D(1, 0)));
            Assert.True(Math.Abs(beside.Y) < bridge.Extent(bridge.Centre, new Vector2D(0, 1)));

            Gap(5, bridge, small);
            Assert.False(MapRect.Overlap(bridge, small));
        }

        [Fact]
        public void CornerToCornerTheGapIsTheDiagonal()
        {
            Gap(5, Rect(0, 0, 2, 2), Rect(5, 6, 2, 2));
        }

        [Fact]
        public void TouchingIsNoOverlap()
        {
            MapRect a = Rect(0, 0, 10, 4);
            MapRect b = Rect(10, 0, 10, 4);

            Gap(0, a, b);
            Assert.False(MapRect.Overlap(a, b));
        }

        [Fact]
        public void HalfAMetreIntoEachOtherIsAnOverlap()
        {
            MapRect a = Rect(0, 0, 10, 4);
            MapRect b = Rect(9.5, 0, 10, 4);

            Assert.True(MapRect.Overlap(a, b));
            Assert.True(MapRect.Overlap(b, a));
            Gap(0, a, b);
        }

        [Fact]
        public void OneInsideTheOtherIsAnOverlap()
        {
            MapRect big = Rect(0, 0, 40, 35);
            MapRect small = Rect(3, -2, 2, 2, 30);

            Assert.True(MapRect.Overlap(big, small));
            Assert.True(MapRect.Overlap(small, big));
            Gap(0, big, small);
        }

        [Fact]
        public void ACrossOverlapsThoughNoCornerLiesInside()
        {
            MapRect a = Rect(0, 0, 20, 2);
            MapRect b = Rect(0, 0, 20, 2, 90);

            Assert.True(MapRect.Overlap(a, b));
            Assert.True(MapRect.Overlap(b, a));
            Gap(0, a, b);
        }

        [Theory]
        [InlineData(0.0005, false)]
        [InlineData(0.002, true)]
        public void AnOverlapMustBeDeeperThanTheTolerance(double depth, bool overlap)
        {
            MapRect a = Rect(0, 0, 10, 4);
            MapRect b = Rect(10 - depth, 0, 10, 4, 180);

            Assert.Equal(overlap, MapRect.Overlap(a, b));
        }

        [Fact]
        public void TurnedRectanglesThatMissEachOtherAtACornerDoNotOverlap()
        {
            // The boxes around them overlap; the rectangles don't.
            MapRect a = Rect(0, 0, 10, 10, 45);
            MapRect b = Rect(11, 11, 10, 10, 45);

            Assert.False(MapRect.Overlap(a, b));
            Gap(Math.Sqrt(242) - 10, a, b);
        }

        [Fact]
        public void TheOtherRectanglesEdgesCanPartThemToo()
        {
            // Along the square's own edges the two reach past each other; only the diamond's do part them.
            MapRect square = Rect(0, 0, 10, 10);
            MapRect diamond = Rect(11, 11, 10, 10, 45);

            Assert.False(MapRect.Overlap(square, diamond));
            Assert.False(MapRect.Overlap(diamond, square));
            Gap(6 * Math.Sqrt(2) - 5, square, diamond);
        }

        [Fact]
        public void ACornerFacingTheMiddleOfAShortSide()
        {
            Gap(1, Rect(0, 0, 10, 4), Rect(6 + Math.Sqrt(2), 0, 2, 2, 45));
        }

        [Fact]
        public void PanelsEndToEndAtAnAngleTouchAndDoNotOverlap()
        {
            double heading = Headings.FromDegrees(37);
            Vector2D along = Headings.Turn(new Vector2D(1, 0), heading);
            var start = new Vector2D(412.3, -377.9);

            for (int k = 0; k < 20; k++)
            {
                var one = new MapRect(start + along * (2.5 + 5 * k), new Vector2D(2.5, 0.25), heading);
                var next = new MapRect(start + along * (2.5 + 5 * (k + 1)), new Vector2D(2.5, 0.25), heading);

                Assert.False(MapRect.Overlap(one, next));
                Assert.True(MapRect.Gap(one, next) < 1e-9);
                Assert.True(MapRect.KeepsGap(one, next, 0));
            }
        }

        [Theory]
        [InlineData(0.0005, false)]
        [InlineData(0.002, true)]
        public void TheToleranceHoldsAtAnyHeading(double depth, bool overlap)
        {
            double heading = Headings.FromDegrees(37);
            Vector2D along = Headings.Turn(new Vector2D(1, 0), heading);
            var a = new MapRect(new Vector2D(0, 0), new Vector2D(5, 2), heading);
            var b = new MapRect(along * (10 - depth), new Vector2D(5, 2), heading);

            Assert.Equal(overlap, MapRect.Overlap(a, b));
        }

        [Fact]
        public void ARectangleWithoutWidthIsALine()
        {
            MapRect line = Rect(0, 0, 0, 10);

            Gap(3, line, Rect(4, 0, 2, 2));
            Assert.True(MapRect.Overlap(line, Rect(0, 0, 4, 4)));
            Gap(5, Rect(0, 0, 0, 0), Rect(3, 4, 0, 0));
        }

        [Theory]
        [InlineData(3.0, 3.0, true)]
        [InlineData(3.0, 3.0005, true)]
        [InlineData(3.0, 3.002, false)]
        [InlineData(0.0, 0.0, true)]
        [InlineData(-0.0005, 0.0, true)]
        [InlineData(-0.002, 0.0, false)]
        public void KeepsGapAllowsAMillimetreBothWays(double open, double asked, bool keeps)
        {
            MapRect a = Rect(0, 0, 10, 4);
            MapRect b = Rect(10 + open, 0, 10, 4);

            Assert.Equal(keeps, MapRect.KeepsGap(a, b, asked));
            Assert.Equal(keeps, MapRect.KeepsGap(b, a, asked));
        }

        [Fact]
        public void CornersGoRound()
        {
            MapRect rect = Rect(10, 20, 10, 4, 37);

            // Neighbours are a side apart, never a diagonal.
            for (int i = 0; i < 4; i++)
            {
                double side = Vector2D.Distance(rect.Corner(i), rect.Corner((i + 1) % 4));
                Assert.Equal(i % 2 == 0 ? 10 : 4, side, 9);
            }
        }

        [Fact]
        public void CornersAreTheFourOfTheTurnedRectangle()
        {
            MapRect rect = Rect(10, 20, 10, 4, 90);

            // Turned a quarter clockwise: its right points back (+Y), its forward right (+X).
            var expected = new[]
            {
                new Vector2D(8, 15), new Vector2D(12, 15), new Vector2D(12, 25), new Vector2D(8, 25),
            };
            foreach (Vector2D corner in expected)
            {
                bool found = false;
                for (int i = 0; i < 4; i++)
                    found |= Vector2D.Distance(corner, rect.Corner(i)) < 1e-9;
                Assert.True(found, "no corner at " + corner);
            }
        }

        [Fact]
        public void ExtentIsTheFarthestCornerAlongADirection()
        {
            MapRect rect = Rect(0, 0, 10, 4);

            Assert.Equal(5, rect.Extent(rect.Centre, new Vector2D(1, 0)), 9);
            Assert.Equal(4.6, rect.Extent(rect.Centre, new Vector2D(0.6, 0.8)), 9);
        }

        [Fact]
        public void ExtentIsMeasuredFromThePointGiven()
        {
            MapRect rect = Rect(0, 0, 10, 4);

            // From a pivot 3 m right of the centre the right edge is 2 m away, the left 8.
            var pivot = new Vector2D(3, 0);
            Assert.Equal(2, rect.Extent(pivot, new Vector2D(1, 0)), 9);
            Assert.Equal(8, rect.Extent(pivot, new Vector2D(-1, 0)), 9);
        }

        [Fact]
        public void ReachIsTheFarthestCornersDistance()
        {
            MapRect rect = Rect(0, 0, 10, 4, 37);

            Assert.Equal(Math.Sqrt(29), rect.Reach(rect.Centre), 9);
            Assert.Equal(Math.Sqrt(8 * 8 + 2 * 2), rect.Reach(Headings.Turn(new Vector2D(3, 0), rect.Heading)), 9);
        }
    }
}
