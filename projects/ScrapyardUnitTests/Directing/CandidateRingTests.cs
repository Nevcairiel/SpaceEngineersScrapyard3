using System;
using Scrapyard.Engine.Directing;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public class CandidateRingTests
    {
        private const double Radius = 60000;
        private const double Nearest = 2600;
        private const double Farthest = 10000;
        private static readonly Vector3D Centre = new Vector3D(100000, 200000, -300000);

        // The player stands over the ball's point on its X axis; north is +Y, east is +Z.
        private static readonly Vector3D Up = new Vector3D(1, 0, 0);
        private static readonly Vector3D Player = Centre + Up * Radius;
        private static readonly Vector3D East = new Vector3D(0, 0, 1);

        // The level direction from the point under the player towards a centre.
        private static Vector3D Way(Vector3D player, Vector3D centre, Vector3D ballCentre)
        {
            Vector3D up = Vector3D.Normalize(player - ballCentre);
            Vector3D to = centre - ballCentre;
            return Vector3D.Normalize(to - up * to.Dot(up));
        }

        [Fact]
        public void EveryCentreLiesInTheRingAtTheAverageRadius()
        {
            var random = new Random(1);
            for (int i = 0; i < 2000; i++)
            {
                Vector3D centre = CandidateRing.Centre(Player, Centre, Radius, East, Nearest, Farthest, random);

                double along = Travel.AlongSurface(Player, centre, Centre, Radius);
                Assert.InRange(along, Nearest - 1e-3, Farthest + 1e-3);
                Assert.InRange((centre - Centre).Length(), Radius - 1e-3, Radius + 1e-3);
            }
        }

        [Fact]
        public void APlayerHighUpIsMeasuredFromThePointUnderThem()
        {
            Vector3D high = Centre + Up * (Radius + 3000);
            Vector3D under = Player;
            var random = new Random(2);
            for (int i = 0; i < 2000; i++)
            {
                Vector3D centre = CandidateRing.Centre(high, Centre, Radius, Vector3D.Zero, Nearest, Farthest, random);

                double along = Travel.AlongSurface(under, centre, Centre, Radius);
                Assert.InRange(along, Nearest - 1e-3, Farthest + 1e-3);
                Assert.InRange((centre - Centre).Length(), Radius - 1e-3, Radius + 1e-3);
            }
        }

        [Fact]
        public void TheDistanceIsEvenByArea()
        {
            // By area on the ball, the cosine of the angle from the player is even between
            // those of the two distances: half the centres lie beyond its middle.
            double near = Math.Cos(Nearest / Radius);
            double far = Math.Cos(Farthest / Radius);
            double middle = (near + far) / 2;
            var random = new Random(3);

            int inner = 0;
            for (int i = 0; i < 10000; i++)
            {
                Vector3D centre = CandidateRing.Centre(Player, Centre, Radius, East, Nearest, Farthest, random);
                if (Vector3D.Normalize(centre - Centre).Dot(Up) > middle)
                    inner++;
            }

            // 5000 expected, with a standard deviation of 50.
            Assert.InRange(inner, 4700, 5300);
        }

        [Fact]
        public void OnASmallBallTheRingIsEvenByAreaOnTheBall()
        {
            // A ball of 3 km: the ring from 2.5 to 9 km is most of it. Even on a flat disc,
            // only about 28 % would lie inside the ball's middle of the ring.
            const double small = 3000;
            Vector3D player = Centre + Up * small;
            double near = Math.Cos(2500 / small);
            double far = Math.Cos(9000 / small);
            double middle = (near + far) / 2;
            var random = new Random(4);

            int inner = 0;
            for (int i = 0; i < 10000; i++)
            {
                Vector3D centre = CandidateRing.Centre(player, Centre, small, East, 2500, 9000, random);

                double along = Travel.AlongSurface(player, centre, Centre, small);
                Assert.InRange(along, 2500 - 1e-6, 9000 + 1e-6);
                Assert.InRange((centre - Centre).Length(), small - 1e-6, small + 1e-6);
                if (Vector3D.Normalize(centre - Centre).Dot(Up) > middle)
                    inner++;
            }

            Assert.InRange(inner, 4700, 5300);
        }

        [Fact]
        public void ARingBeyondTheFarSideEndsThere()
        {
            // Half the circumference of a ball of 2 km is about 6.3 km: no centre is further.
            const double small = 2000;
            Vector3D player = Centre + Up * small;
            var random = new Random(5);
            for (int i = 0; i < 2000; i++)
            {
                Vector3D centre = CandidateRing.Centre(player, Centre, small, East, 2500, 9000, random);

                double along = Travel.AlongSurface(player, centre, Centre, small);
                Assert.InRange(along, 2500 - 1e-6, Math.PI * small + 1e-6);
                Assert.InRange((centre - Centre).Length(), small - 1e-6, small + 1e-6);
            }
        }

        [Fact]
        public void WithAHeadingMostLieAheadAndSomeBehind()
        {
            var random = new Random(6);
            int within60 = 0;
            int behind = 0;
            int ahead30 = 0;
            int behind30 = 0;
            double cos30 = Math.Cos(Math.PI / 6);
            for (int i = 0; i < 10000; i++)
            {
                Vector3D centre = CandidateRing.Centre(Player, Centre, Radius, East, Nearest, Farthest, random);
                double dot = Way(Player, centre, Centre).Dot(East);
                if (dot > 0.5)
                    within60++;
                if (dot < 0)
                    behind++;
                if (dot > cos30)
                    ahead30++;
                if (dot < -cos30)
                    behind30++;
            }

            // Within 60°: 5556 expected. Behind: 2500. Within 30° ahead: 3056, behind: 278.
            Assert.True(within60 > 5000, "within 60°: " + within60);
            Assert.True(behind > 1000, "behind: " + behind);
            Assert.True(ahead30 > 5 * behind30, "within 30° ahead: " + ahead30 + ", behind: " + behind30);
        }

        [Fact]
        public void WithoutAHeadingTheFourQuartersAreNearEven()
        {
            var random = new Random(7);
            var quarters = new int[4];
            for (int i = 0; i < 10000; i++)
            {
                Vector3D centre = CandidateRing.Centre(Player, Centre, Radius, Vector3D.Zero, Nearest, Farthest, random);
                Vector3D way = Way(Player, centre, Centre);
                quarters[(way.Y >= 0 ? 0 : 1) + (way.Z >= 0 ? 0 : 2)]++;
            }

            // 2500 expected in each, with a standard deviation of about 43.
            foreach (int quarter in quarters)
                Assert.InRange(quarter, 2200, 2800);
        }

        [Fact]
        public void TheSameGeneratorGivesTheSameCentres()
        {
            var first = new Random(8);
            var second = new Random(8);
            for (int i = 0; i < 100; i++)
            {
                Vector3D heading = i % 2 == 0 ? East : Vector3D.Zero;
                Assert.Equal(
                    CandidateRing.Centre(Player, Centre, Radius, heading, Nearest, Farthest, first),
                    CandidateRing.Centre(Player, Centre, Radius, heading, Nearest, Farthest, second));
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ACentreTakesThreeDraws(bool heading)
        {
            var random = new Random(9);
            var fresh = new Random(9);
            fresh.NextDouble();
            fresh.NextDouble();
            fresh.NextDouble();

            CandidateRing.Centre(Player, Centre, Radius, heading ? East : Vector3D.Zero, Nearest, Farthest, random);

            Assert.Equal(fresh.NextDouble(), random.NextDouble());
        }

        [Fact]
        public void AHeadingThatIsNotLevelIsMadeLevel()
        {
            Vector3D tilted = Vector3D.Normalize(East + Up * 3);
            var level = new Random(10);
            var steep = new Random(10);
            for (int i = 0; i < 100; i++)
            {
                Vector3D a = CandidateRing.Centre(Player, Centre, Radius, East, Nearest, Farthest, level);
                Vector3D b = CandidateRing.Centre(Player, Centre, Radius, tilted * 7, Nearest, Farthest, steep);
                Assert.InRange((a - b).Length(), 0, 1e-6);
            }
        }

        [Fact]
        public void AHeadingStraightUpIsNoHeading()
        {
            var none = new Random(11);
            var up = new Random(11);
            for (int i = 0; i < 100; i++)
            {
                Vector3D a = CandidateRing.Centre(Player, Centre, Radius, Vector3D.Zero, Nearest, Farthest, none);
                Vector3D b = CandidateRing.Centre(Player, Centre, Radius, Up * 5, Nearest, Farthest, up);
                Assert.Equal(a, b);
            }
        }

        [Fact]
        public void AHeadingThatIsNoNumberIsNoHeading()
        {
            var none = new Random(12);
            var nan = new Random(12);
            var infinite = new Random(12);
            for (int i = 0; i < 100; i++)
            {
                Vector3D a = CandidateRing.Centre(Player, Centre, Radius, Vector3D.Zero, Nearest, Farthest, none);
                Vector3D b = CandidateRing.Centre(Player, Centre, Radius, new Vector3D(0, double.NaN, 1), Nearest, Farthest, nan);
                Vector3D c = CandidateRing.Centre(Player, Centre, Radius, new Vector3D(0, double.PositiveInfinity, 0), Nearest, Farthest, infinite);
                Assert.Equal(a, b);
                Assert.Equal(a, c);
            }
        }


        [Fact]
        public void AHeadingAtOrJustOverTheEdgeIsAHeadingAndJustUnderIsNone()
        {
            // The level part of each is along +Y: 1e-6, 1.01e-6 and 0.99e-6 long. The up at the
            // player is exactly +X, so the level part of the first is exactly 1e-6.
            Vector3D exact = new Vector3D(5, 1e-6, 0);
            Vector3D over = new Vector3D(5, 1.01e-6, 0);
            Vector3D under = new Vector3D(5, 0.99e-6, 0);
            Assert.Equal(1e-6, (exact - Up * exact.Dot(Up)).Length());
            var none = new Random(14);
            var withExact = new Random(14);
            var withOver = new Random(14);
            var withUnder = new Random(14);
            var level = new Random(14);
            for (int i = 0; i < 100; i++)
            {
                Vector3D a = CandidateRing.Centre(Player, Centre, Radius, Vector3D.Zero, Nearest, Farthest, none);
                Vector3D b = CandidateRing.Centre(Player, Centre, Radius, over, Nearest, Farthest, withOver);
                Vector3D c = CandidateRing.Centre(Player, Centre, Radius, under, Nearest, Farthest, withUnder);
                Vector3D d = CandidateRing.Centre(Player, Centre, Radius, new Vector3D(0, 1, 0), Nearest, Farthest, level);
                Vector3D e = CandidateRing.Centre(Player, Centre, Radius, exact, Nearest, Farthest, withExact);
                Assert.Equal(a, c);
                Assert.InRange((b - d).Length(), 0, 1e-6);
                Assert.InRange((e - d).Length(), 0, 1e-6);
            }

            // Over the edge the turn is another one than without a heading: most centres differ.
            var first = new Random(15);
            var second = new Random(15);
            int differ = 0;
            for (int i = 0; i < 100; i++)
            {
                Vector3D a = CandidateRing.Centre(Player, Centre, Radius, Vector3D.Zero, Nearest, Farthest, first);
                Vector3D b = CandidateRing.Centre(Player, Centre, Radius, over, Nearest, Farthest, second);
                if ((a - b).Length() > 1)
                    differ++;
            }
            Assert.True(differ > 90, "differ: " + differ);
        }

        private static bool Finite(Vector3D point)
        {
            return !double.IsNaN(point.X) && !double.IsNaN(point.Y) && !double.IsNaN(point.Z)
                && !double.IsInfinity(point.X) && !double.IsInfinity(point.Y) && !double.IsInfinity(point.Z);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ARadiusOfZeroGivesThePlanetsCentre(bool heading)
        {
            var random = new Random(16);
            for (int i = 0; i < 10; i++)
                Assert.Equal(Centre, CandidateRing.Centre(Player, Centre, 0, heading ? East : Vector3D.Zero, Nearest, Farthest, random));
        }

        [Fact]
        public void ARadiusOfZeroAndADistanceOfZeroGiveNoNumber()
        {
            var random = new Random(17);
            Assert.False(Finite(CandidateRing.Centre(Player, Centre, 0, East, 0, Farthest, random)));
            Assert.False(Finite(CandidateRing.Centre(Player, Centre, 0, East, Nearest, 0, random)));
        }

        [Fact]
        public void ARadiusBelowZeroGivesThePointOppositeThePlayer()
        {
            var random = new Random(18);
            for (int i = 0; i < 10; i++)
            {
                Vector3D point = CandidateRing.Centre(Player, Centre, -5000, East, Nearest, Farthest, random);
                Assert.InRange((point - (Centre - Up * 5000)).Length(), 0, 1e-6);
            }
        }

        [Fact]
        public void APlayerAtThePlanetsCentreGivesNoNumber()
        {
            var random = new Random(19);
            Assert.False(Finite(CandidateRing.Centre(Centre, Centre, Radius, East, Nearest, Farthest, random)));
            Assert.False(Finite(CandidateRing.Centre(Centre, Centre, Radius, Vector3D.Zero, Nearest, Farthest, random)));
        }

        [Fact]
        public void InputThatIsNotANumberGivesNoNumber()
        {
            var nowhere = new Vector3D(double.NaN, double.NaN, double.NaN);
            var random = new Random(20);
            Assert.False(Finite(CandidateRing.Centre(nowhere, Centre, Radius, East, Nearest, Farthest, random)));
            Assert.False(Finite(CandidateRing.Centre(Player, nowhere, Radius, East, Nearest, Farthest, random)));
            Assert.False(Finite(CandidateRing.Centre(Player, Centre, double.NaN, East, Nearest, Farthest, random)));
            Assert.False(Finite(CandidateRing.Centre(Player, Centre, Radius, East, double.NaN, Farthest, random)));
            Assert.False(Finite(CandidateRing.Centre(Player, Centre, Radius, East, Nearest, double.NaN, random)));
        }

        [Fact]
        public void AnInfiniteRadiusGivesNoFiniteNumber()
        {
            var random = new Random(21);
            Assert.False(Finite(CandidateRing.Centre(Player, Centre, double.PositiveInfinity, East, Nearest, Farthest, random)));
        }

        [Fact]
        public void AnInfiniteDistanceIsTakenToHalfTheCircumference()
        {
            var random = new Random(22);
            for (int i = 0; i < 100; i++)
            {
                Vector3D point = CandidateRing.Centre(Player, Centre, Radius, East, Nearest, double.PositiveInfinity, random);
                Assert.True(Finite(point));
                Assert.InRange(Travel.AlongSurface(Player, point, Centre, Radius), Nearest - 1e-3, Math.PI * Radius + 1e-3);
            }

            // Both distances beyond it: the point straight opposite the player.
            Vector3D opposite = CandidateRing.Centre(Player, Centre, Radius, East, double.PositiveInfinity, double.PositiveInfinity, random);
            Assert.InRange((opposite - (Centre - Up * Radius)).Length(), 0, 1e-6);
        }
    }
}
