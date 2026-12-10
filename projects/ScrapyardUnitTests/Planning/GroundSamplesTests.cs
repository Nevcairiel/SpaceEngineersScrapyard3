using System;
using Scrapyard.Engine.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Planning
{
    public class GroundSamplesTests
    {
        private static readonly Vector3D Right = Vector3D.Right;
        private static readonly Vector3D Forward = Vector3D.Forward;
        private static readonly Vector3D Up = Vector3D.Up;

        /// <summary>A piece at the world's origin, looking along -Z: piece x is world X, piece z world Z.</summary>
        private static GroundFit Under(ITerrain terrain, double minX, double minZ, double maxX, double maxZ, bool quick = false)
        {
            return GroundSamples.Under(terrain, Vector3D.Zero, Right, Forward, Up,
                new Vector2D(minX, minZ), new Vector2D(maxX, maxZ), quick);
        }

        private static double Tan(double degrees)
        {
            return Math.Tan(degrees * Math.PI / 180);
        }

        [Theory]
        [InlineData(0, 5, 3)]
        [InlineData(10, 5, 3)]
        [InlineData(10.01, 5, 5)]
        [InlineData(20, 5, 5)]
        [InlineData(20.01, 5, 7)]
        [InlineData(300, 5, 61)]
        [InlineData(4, 2, 3)]
        [InlineData(4.01, 2, 5)]
        [InlineData(300, 2, 151)]
        public void CountIsTheSmallestOddNumberThatKeepsToTheStep(double length, double step, int count)
        {
            Assert.Equal(count, GroundSamples.Count(length, step));
        }

        [Theory]
        [InlineData(50000, 5, 10001)]
        [InlineData(50001, 5, 10001)]
        [InlineData(1e30, 1, 10001)]
        [InlineData(double.PositiveInfinity, 5, 10001)]
        public void ASideHasAMostNumberOfSamples(double length, double step, int count)
        {
            Assert.Equal(count, GroundSamples.Count(length, step));
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(-3.0)]
        [InlineData(double.NaN)]
        public void AStepThatIsNoneCountsAsTheSmallest(double step)
        {
            Assert.Equal(GroundSamples.Count(40, GroundSamples.SmallestStep), GroundSamples.Count(40, step));
            Assert.Equal(41, GroundSamples.Count(40, step));
        }

        [Theory]
        [InlineData(7.0)]
        [InlineData(50.0)]
        [InlineData(double.PositiveInfinity)]
        public void AStepOverTheLargestCountsAsTheLargest(double step)
        {
            Assert.Equal(9, GroundSamples.Count(40, step));
        }

        [Theory]
        [InlineData(60000, 5.0)]
        [InlineData(120000, 5.0)]
        [InlineData(15000, 2.5)]
        [InlineData(9500, 1.9896)]
        [InlineData(30000, 3.5355)]
        [InlineData(2400, 1.0)]
        [InlineData(500, 1.0)]
        [InlineData(0, 1.0)]
        [InlineData(double.NaN, 1.0)]
        public void TheStepGrowsWithTheSquareRootOfThePlanetsRadius(double radius, double step)
        {
            Assert.Equal(step, GroundSamples.StepFor(radius), 4);
        }

        [Fact]
        public void TheGridKeepsToTheTerrainsStep()
        {
            var moon = new FlatTerrain { SampleStep = 2 };

            // 10 x 10: six steps of 1.67 m each way, where a large planet gets two of 5 m.
            Assert.Equal(49, Under(moon, -5, -5, 5, 5).Samples);
            Assert.Equal(1, Under(new BumpTerrain(moon, new Vector3D(5.0 / 3, 0, 0), 0.5, 1), -5, -5, 5, 5).High, 12);
            Assert.Equal(0, Under(new BumpTerrain(new FlatTerrain(), new Vector3D(5.0 / 3, 0, 0), 0.5, 1), -5, -5, 5, 5).High, 12);
        }

        [Fact]
        public void FlatGroundHasNoHeightAndNoSlope()
        {
            var terrain = new FlatTerrain();

            GroundFit fit = Under(terrain, -5, -5, 5, 5);

            Assert.Equal(0, fit.Low);
            Assert.Equal(0, fit.High);
            Assert.Equal(0, fit.Slope);
            Assert.Equal(9, fit.Samples);
            Assert.Equal(9, terrain.Calls);
        }

        [Fact]
        public void HeightsAreMeasuredFromTheOriginGiven()
        {
            // Ground 2 m above the origin the piece's axes are given at.
            GroundFit fit = Under(new FlatTerrain(2), -5, -5, 5, 5);

            Assert.Equal(2, fit.Low, 12);
            Assert.Equal(2, fit.High, 12);
            Assert.Equal(0, fit.Slope, 9);
        }

        [Fact]
        public void ASlopeIsFoundWithItsAngleAndItsRise()
        {
            GroundFit fit = Under(new SlopeTerrain(10, Vector3D.Right), -10, -5, 10, 5);

            Assert.Equal(10, fit.Slope, 2);
            Assert.Equal(20 * Tan(10), fit.High - fit.Low, 9);
            Assert.Equal(-10 * Tan(10), fit.Low, 9);
            Assert.Equal(5 * 3, fit.Samples);
        }

        [Fact]
        public void TheSlopeIsTheSameForARectangleTurnedAgainstTheFall()
        {
            double turn = 30 * Math.PI / 180;
            var right = new Vector3D(Math.Cos(turn), 0, Math.Sin(turn));
            Vector3D forward = Vector3D.Cross(Up, right);

            GroundFit fit = GroundSamples.Under(new SlopeTerrain(10, Vector3D.Right), Vector3D.Zero, right, forward, Up,
                new Vector2D(-10, -5), new Vector2D(10, 5), false);

            Assert.Equal(10, fit.Slope, 2);

            // The lowest corner is the one furthest down the fall: 10 along right and 5 along
            // forward, which here points 30° towards the fall.
            double furthest = 10 * Math.Cos(turn) + 5 * Math.Sin(turn);
            Assert.Equal(-furthest * Tan(10), fit.Low, 9);
        }

        [Fact]
        public void OneBumpRaisesTheHighestPointButHardlyTheSlope()
        {
            // 1 m high under the corner sample at x = 5, z = 5 only.
            var terrain = new BumpTerrain(new FlatTerrain(), new Vector3D(5, 0, 5), 1, 1);

            GroundFit fit = Under(terrain, -5, -5, 5, 5);

            Assert.Equal(1, fit.High, 12);
            Assert.Equal(0, fit.Low, 12);

            // The plane through all nine: a = b = 5 / (6 * 25).
            Assert.Equal(Math.Atan(Math.Sqrt(2) / 30) * 180 / Math.PI, fit.Slope, 9);
            Assert.True(fit.Slope < 3);
        }

        [Fact]
        public void TheGridFollowsARectangleThatIsNotCentredOnTheOrigin()
        {
            var ground = new FlatTerrain();

            // Samples at x = -2, 1, 4, 7, 10 and z = -8, -5, -2, 1, 4.
            Func<double, double, GroundFit> withBumpAt = (x, z) =>
                Under(new BumpTerrain(ground, new Vector3D(x, 0, z), 0.5, 1), -2, -8, 10, 4);

            Assert.Equal(25, withBumpAt(100, 100).Samples);
            Assert.Equal(1, withBumpAt(10, 4).High, 12);
            Assert.Equal(1, withBumpAt(-2, -8).High, 12);
            Assert.Equal(1, withBumpAt(4, -2).High, 12);

            // Just outside, and where the corners would be if it were centred.
            Assert.Equal(0, withBumpAt(-3, -8).High, 12);
            Assert.Equal(0, withBumpAt(10, 5).High, 12);
            Assert.Equal(0, withBumpAt(-10, -4).High, 12);
            Assert.Equal(0, withBumpAt(-6, 6).High, 12);
        }

        [Fact]
        public void TheQuickLookTakesTheCornersAndTheCentre()
        {
            var terrain = new SlopeTerrain(10, Vector3D.Right);

            GroundFit fit = Under(terrain, -10, -5, 30, 5, quick: true);

            Assert.Equal(5, fit.Samples);
            Assert.Equal(5, terrain.Calls);
            Assert.Equal(10, fit.Slope, 2);
            Assert.Equal(-30 * Tan(10), fit.Low, 9);
            Assert.Equal(10 * Tan(10), fit.High, 9);
        }

        [Fact]
        public void TheQuickLookSeesABumpUnderTheCentreOnly()
        {
            var ground = new FlatTerrain();

            Assert.Equal(1, Under(new BumpTerrain(ground, new Vector3D(10, 0, 0), 0.5, 1), -10, -5, 30, 5, quick: true).High, 12);
            Assert.Equal(0, Under(new BumpTerrain(ground, new Vector3D(0, 0, 0), 0.5, 1), -10, -5, 30, 5, quick: true).High, 12);
        }

        [Fact]
        public void TheQuickLookSeesACornerButNotTheMiddleOfASide()
        {
            var ground = new FlatTerrain();

            Assert.Equal(1, Under(new BumpTerrain(ground, new Vector3D(30, 0, 5), 0.5, 1), -10, -5, 30, 5, quick: true).High, 12);
            Assert.Equal(1, Under(new BumpTerrain(ground, new Vector3D(-10, 0, -5), 0.5, 1), -10, -5, 30, 5, quick: true).High, 12);
            Assert.Equal(0, Under(new BumpTerrain(ground, new Vector3D(30, 0, 0), 0.5, 1), -10, -5, 30, 5, quick: true).High, 12);
            Assert.Equal(0, Under(new BumpTerrain(ground, new Vector3D(10, 0, 5), 0.5, 1), -10, -5, 30, 5, quick: true).High, 12);
        }

        [Fact]
        public void TheQuickLookGivesThePlanesUpToo()
        {
            GroundFit fit = Under(new SlopeTerrain(10, Vector3D.Right), -10, -5, 30, 5, quick: true);

            var expected = new Vector3D(Math.Sin(10 * Math.PI / 180), Math.Cos(10 * Math.PI / 180), 0);
            Assert.True(Vector3D.Distance(expected, fit.Normal) < 1e-9, "got " + fit.Normal);
            Assert.Equal(0, fit.TiltedLow, 9);
            Assert.Equal(0, fit.TiltedHigh, 9);
        }

        [Fact]
        public void EachSideGetsItsOwnNumberOfSamples()
        {
            // 40 x 10: nine columns across x, 5 apart, and three rows across z, 5 apart. With
            // the two numbers swapped the columns would be 20 apart and the rows 1.25.
            var ground = new FlatTerrain();

            Assert.Equal(1, Under(new BumpTerrain(ground, new Vector3D(5, 0, 0), 0.5, 1), -20, -5, 20, 5).High, 12);
            Assert.Equal(0, Under(new BumpTerrain(ground, new Vector3D(0, 0, 1.25), 0.5, 1), -20, -5, 20, 5).High, 12);
            Assert.Equal(9 * 3, Under(ground, -20, -5, 20, 5).Samples);
        }

        [Fact]
        public void SamplesAreTakenAroundTheOriginGiven()
        {
            var origin = new Vector3D(40, 3, -70);
            var ground = new FlatTerrain(5);

            GroundFit level = GroundSamples.Under(ground, origin, Right, Forward, Up,
                new Vector2D(-5, -5), new Vector2D(5, 5), false);

            Assert.Equal(2, level.Low, 12);
            Assert.Equal(2, level.High, 12);
            Assert.Equal(2, level.TiltedLow, 12);
            Assert.Equal(2, level.TiltedHigh, 12);

            // A bump under the corner at x = 5, z = 5 from that origin, and none anywhere near the world's.
            var bumped = new BumpTerrain(ground, new Vector3D(45, 5, -65), 0.5, 1);
            GroundFit fit = GroundSamples.Under(bumped, origin, Right, Forward, Up,
                new Vector2D(-5, -5), new Vector2D(5, 5), false);

            Assert.Equal(3, fit.High, 12);
            Assert.Equal(2, fit.Low, 12);
        }

        [Fact]
        public void OnASphereAwayFromItsTopTheAxesOfAMapFrameWork()
        {
            var centre = new Vector3D(2000, -500, 300);
            var terrain = new SphereTerrain(centre, 1000);
            var frame = new MapFrame(terrain, centre + new Vector3D(300, 800, -650));

            GroundFit fit = GroundSamples.Under(terrain, frame.Origin, frame.Right, frame.Forward, frame.Up,
                new Vector2D(-100, -10), new Vector2D(100, 10), false);

            Assert.Equal(1000.0 * 1000 / Math.Sqrt(1000.0 * 1000 + 100 * 100 + 10 * 10) - 1000, fit.Low, 9);
            Assert.Equal(0, fit.High, 9);
            Assert.Equal(0, fit.Slope, 9);
            Assert.True(Vector3D.Distance(frame.Up, fit.Normal) < 1e-9);
        }

        [Fact]
        public void ASlopeUnderARectangleBesideTheOriginIsFoundTheSame()
        {
            GroundFit fit = Under(new SlopeTerrain(10, new Vector3D(2, 0, 1)), 4, -30, 24, -20);

            Assert.Equal(10, fit.Slope, 9);
        }

        [Fact]
        public void TheOutermostSamplesLieOnTheEdgeItself()
        {
            // Sizes that don't divide evenly: the far edge must still be asked exactly.
            var terrain = new RecordingTerrain();

            // Worked out as min + (max - min) * 2 / 2, these two far edges come out one
            // rounding step short: -1.7999999999999998 and 3.8999999999999995.
            GroundSamples.Under(terrain, Vector3D.Zero, Right, Forward, Up,
                new Vector2D(-5.8, 1.8), new Vector2D(-1.8, 3.9), false);

            Assert.Equal(-5.8, terrain.MinX);
            Assert.Equal(-1.8, terrain.MaxX);
            Assert.Equal(1.8, terrain.MinZ);
            Assert.Equal(3.9, terrain.MaxZ);
            Assert.NotEqual(-1.8, -5.8 + (-1.8 - -5.8) * 2 / 2);
            Assert.True(terrain.WidestStep <= terrain.SampleStep + 1e-12);
        }

        private sealed class RecordingTerrain : ITerrain
        {
            public double MinX = double.MaxValue, MaxX = double.MinValue, MinZ = double.MaxValue, MaxZ = double.MinValue;
            public double WidestStep;
            private Vector3D? _last;

            public double SampleStep
            {
                get { return 3; }
            }

            public Vector3D UpAt(Vector3D point)
            {
                return Vector3D.Up;
            }

            public Vector3D SurfaceAt(Vector3D point)
            {
                MinX = Math.Min(MinX, point.X);
                MaxX = Math.Max(MaxX, point.X);
                MinZ = Math.Min(MinZ, point.Z);
                MaxZ = Math.Max(MaxZ, point.Z);

                // Neighbours in the order asked are one step apart, but for the jump to the next row.
                if (_last.HasValue && point.X == _last.Value.X)
                    WidestStep = Math.Max(WidestStep, Math.Abs(point.Z - _last.Value.Z));
                _last = point;
                return new Vector3D(point.X, 0, point.Z);
            }
        }

        [Fact]
        public void ARectangleWithoutWidthTiltsAlongItsLengthOnly()
        {
            // Falling at 10° towards the diagonal between the piece's right and its back.
            var terrain = new SlopeTerrain(10, new Vector3D(1, 0, 1));

            GroundFit fit = Under(terrain, 0, -5, 0, 5);

            Assert.Equal(Math.Atan(Tan(10) / Math.Sqrt(2)) * 180 / Math.PI, fit.Slope, 9);
        }

        [Fact]
        public void APointHasNoSlope()
        {
            GroundFit fit = Under(new SlopeTerrain(10, Vector3D.Right), 3, 3, 3, 3);

            Assert.Equal(0, fit.Slope);
            Assert.Equal(-3 * Tan(10), fit.Low, 9);
            Assert.Equal(fit.Low, fit.High);
        }

        [Fact]
        public void OnASphereTheGroundFallsAwayTowardsTheCorners()
        {
            // On top of a ball of radius 1000. A corner is d = sqrt(100² + 10²) from the
            // middle and is projected along the line to the centre.
            var terrain = new SphereTerrain(new Vector3D(0, -1000, 0), 1000);

            GroundFit fit = Under(terrain, -100, -10, 100, 10);

            double d2 = 100 * 100 + 10 * 10;
            Assert.Equal(1000.0 * 1000 / Math.Sqrt(1000.0 * 1000 + d2) - 1000, fit.Low, 9);
            Assert.Equal(-5.012, fit.Low, 2);
            Assert.Equal(0, fit.High, 9);
            Assert.Equal(0, fit.Slope, 9);
            Assert.Equal(41 * 5, fit.Samples);
        }

        [Fact]
        public void TheFittedPlanesUpLeansTowardsTheFall()
        {
            // It stands square on the ground, and the ground drops to the piece's right.
            GroundFit fit = Under(new SlopeTerrain(10, Vector3D.Right), -10, -5, 10, 5);

            var expected = new Vector3D(Math.Sin(10 * Math.PI / 180), Math.Cos(10 * Math.PI / 180), 0);
            Assert.True(Vector3D.Distance(expected, fit.Normal) < 1e-9, "got " + fit.Normal);
        }

        [Fact]
        public void TheFittedPlanesUpFollowsAFallTowardsTheBackToo()
        {
            GroundFit fit = Under(new SlopeTerrain(10, Vector3D.Backward), -10, -5, 10, 5);

            var expected = new Vector3D(0, Math.Cos(10 * Math.PI / 180), Math.Sin(10 * Math.PI / 180));
            Assert.True(Vector3D.Distance(expected, fit.Normal) < 1e-9, "got " + fit.Normal);
        }

        [Fact]
        public void MeasuredAlongTheFittedUpASlopeIsLevel()
        {
            GroundFit fit = Under(new SlopeTerrain(10, new Vector3D(2, 0, 1)), -10, -5, 10, 5);

            Assert.Equal(0, fit.TiltedLow, 9);
            Assert.Equal(0, fit.TiltedHigh, 9);
            Assert.True(fit.High - fit.Low > 3);
        }

        [Fact]
        public void MeasuredAlongTheFittedUpABumpOnASlopeStillShows()
        {
            var slope = new SlopeTerrain(10, Vector3D.Right);
            var terrain = new BumpTerrain(slope, slope.SurfaceAt(new Vector3D(0, 0, 0)), 0.5, 1);

            GroundFit fit = Under(terrain, -10, -5, 10, 5);

            // One of 15 samples is 1 m up; the plane's tilt hardly changes.
            Assert.InRange(fit.TiltedHigh - fit.TiltedLow, 0.9, 1.0);
        }

        [Fact]
        public void OnFlatGroundTheFittedUpIsTheUpGiven()
        {
            GroundFit fit = Under(new FlatTerrain(), -5, -5, 5, 5);

            Assert.True(Vector3D.Distance(Up, fit.Normal) < 1e-12);
            Assert.Equal(0, fit.TiltedLow);
            Assert.Equal(0, fit.TiltedHigh);
        }
    }
}
