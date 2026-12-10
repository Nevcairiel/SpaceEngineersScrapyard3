using System;
using Scrapyard.Engine.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Planning
{
    public class HeadingsTests
    {
        private static void Same(Vector2D expected, Vector2D actual)
        {
            Assert.True(Vector2D.Distance(expected, actual) < 1e-12, "expected " + expected + ", got " + actual);
        }

        [Fact]
        public void HeadingZeroLooksForwardOnTheMap()
        {
            Same(new Vector2D(0, -1), Headings.Direction(0));
        }

        [Fact]
        public void AQuarterClockwiseLooksRight()
        {
            Same(new Vector2D(1, 0), Headings.Direction(Headings.FromDegrees(90)));
        }

        [Theory]
        [InlineData(0f)]
        [InlineData(90f)]
        [InlineData(180f)]
        [InlineData(270f)]
        [InlineData(359f)]
        public void OfGivesBackTheHeadingOfADirection(float degrees)
        {
            double heading = Headings.FromDegrees(degrees);

            Assert.Equal(heading, Headings.Of(Headings.Direction(heading)), 12);
        }

        [Fact]
        public void OfIsNeverNegative()
        {
            // Just left of forward: atan2 gives a small negative angle.
            double heading = Headings.Of(new Vector2D(-0.001, -1));

            Assert.InRange(heading, Math.PI, 2 * Math.PI);
            Assert.True(heading < 2 * Math.PI);
        }

        [Fact]
        public void OfNeverGivesAFullTurn()
        {
            // So little left of forward that the angle plus a full turn rounds to the full turn.
            Assert.Equal(0, Headings.Of(new Vector2D(-1e-16, -1)));
        }

        [Fact]
        public void OfGivesNoNegativeZero()
        {
            double heading = Headings.Of(new Vector2D(-0.0, -1));

            Assert.Equal("0", heading.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            Assert.False(1 / heading < 0);
        }

        [Fact]
        public void APiecesRightTurnedAQuarterClockwisePointsBack()
        {
            Same(new Vector2D(0, 1), Headings.Turn(new Vector2D(1, 0), Headings.FromDegrees(90)));
        }

        [Fact]
        public void APiecesForwardTurnsToItsHeadingsDirection()
        {
            double heading = Headings.FromDegrees(37);

            // Forward is -z in a piece frame.
            Same(Headings.Direction(heading), Headings.Turn(new Vector2D(0, -1), heading));
        }

        [Fact]
        public void DegreesBecomeRadiansInDouble()
        {
            // MathHelper.ToRadians works in float and gives 1.5707963705 for 90.
            Assert.Equal(Math.PI / 2, Headings.FromDegrees(90), 15);
        }
    }
}
