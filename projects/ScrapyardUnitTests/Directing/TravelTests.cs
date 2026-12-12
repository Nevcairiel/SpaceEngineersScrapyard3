using System;
using Scrapyard.Engine.Directing;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public class TravelTests
    {
        private const double Radius = 60000;
        private static readonly Vector3D Centre = new Vector3D(100000, 200000, -300000);

        private static PlanetGround Ball(long id)
        {
            return new PlanetGround { Id = id, Centre = Centre, Radius = Radius };
        }

        // A point on the ball's surface, the given distance along the surface from the
        // surface's point on the X axis, towards Z, and the given height over the surface.
        private static Vector3D Along(double distance, double height)
        {
            double angle = distance / Radius;
            return Centre + new Vector3D(Math.Cos(angle), 0, Math.Sin(angle)) * (Radius + height);
        }

        private static PlayerState On(long planet, Vector3D position)
        {
            return new PlayerState { Id = 7, Name = "Someone", Alive = true, Position = position, Planet = planet };
        }

        private static PlayerTravel Pointed(long planet, Vector3D point)
        {
            return new PlayerTravel { Id = 7, HasPoint = true, Point = point, Planet = planet };
        }

        [Fact]
        public void AQuarterOfTheBallIsAQuarterOfItsCircumference()
        {
            double distance = Travel.AlongSurface(Centre + new Vector3D(Radius, 0, 0), Centre + new Vector3D(0, Radius, 0), Centre, Radius);
            Assert.InRange(distance, Math.PI / 2 * Radius - 1e-6, Math.PI / 2 * Radius + 1e-6);
        }

        [Fact]
        public void ThePointsAreTakenDownToTheAverageRadius()
        {
            // Over and under the surface, a quarter is still a quarter of the average circumference.
            double distance = Travel.AlongSurface(Centre + new Vector3D(Radius + 5000, 0, 0), Centre + new Vector3D(0, 0, Radius - 3000), Centre, Radius);
            Assert.InRange(distance, Math.PI / 2 * Radius - 1e-6, Math.PI / 2 * Radius + 1e-6);
        }

        [Fact]
        public void TheSamePointFromTwoHeightsIsNoDistance()
        {
            Vector3D up = Vector3D.Normalize(new Vector3D(1, 2, 3));
            double distance = Travel.AlongSurface(Centre + up * Radius, Centre + up * (Radius + 3000), Centre, Radius);
            Assert.InRange(distance, 0, 1e-6);
        }

        [Fact]
        public void TwoPointsOneMetreApartAreOneMetreApart()
        {
            Vector3D up = Vector3D.Normalize(new Vector3D(1, 2, 3));
            Vector3D level = Vector3D.Normalize(Vector3D.Cross(up, new Vector3D(0, 0, 1)));
            Vector3D a = Centre + up * Radius;

            double distance = Travel.AlongSurface(a, a + level, Centre, Radius);

            Assert.InRange(distance, 1 - 1e-6, 1 + 1e-6);
        }

        [Fact]
        public void NoPointYetIsFarEnough()
        {
            var record = new PlayerTravel { Id = 7 };
            Assert.True(Travel.FarEnough(record, On(1, Along(0, 0)), Ball(1), 6000));
        }

        [Fact]
        public void APointOnAnotherPlanetIsFarEnough()
        {
            PlayerTravel record = Pointed(2, Along(0, 0));
            Assert.True(Travel.FarEnough(record, On(1, Along(0, 0)), Ball(1), 6000));
        }

        [Fact]
        public void APointOnAPlanetTheWorldNoLongerHasIsFarEnough()
        {
            // The record's planet is asked for nothing: only the player's planet is given.
            PlayerTravel record = Pointed(99, new Vector3D(5, 5, 5));
            Assert.True(Travel.FarEnough(record, On(1, Along(10, 0)), Ball(1), 6000));
        }

        [Fact]
        public void TheTriggerIsMeasuredAlongTheSurface()
        {
            PlayerTravel record = Pointed(1, Along(0, 0));
            Assert.False(Travel.FarEnough(record, On(1, Along(5999, 0)), Ball(1), 6000));
            Assert.True(Travel.FarEnough(record, On(1, Along(6001, 0)), Ball(1), 6000));
        }

        [Fact]
        public void HeightDoesNotCountTowardsTheTrigger()
        {
            PlayerTravel record = Pointed(1, Along(0, 0));
            Assert.False(Travel.FarEnough(record, On(1, Along(5999, 4000)), Ball(1), 6000));
            Assert.True(Travel.FarEnough(record, On(1, Along(6001, -2000)), Ball(1), 6000));
        }

        [Fact]
        public void APointThatIsNoNumberIsFarEnough()
        {
            PlayerTravel record = Pointed(1, new Vector3D(double.NaN, 0, 0));
            Assert.True(Travel.FarEnough(record, On(1, Along(0, 0)), Ball(1), 6000));
        }

        [Fact]
        public void APlayerOnNoKnownPlanetIsNotFarEnough()
        {
            PlayerTravel record = Pointed(1, Along(0, 0));
            Assert.False(Travel.FarEnough(record, On(0, Along(9000, 0)), Ball(1), 6000));
            Assert.False(Travel.FarEnough(record, On(1, Along(9000, 0)), null, 6000));
            Assert.False(Travel.FarEnough(new PlayerTravel { Id = 7 }, On(0, Along(9000, 0)), null, 6000));
            Assert.False(Travel.FarEnough(new PlayerTravel { Id = 7 }, On(1, Along(9000, 0)), Ball(2), 6000));
        }

        [Fact]
        public void ExactlyTheTriggerIsFarEnough()
        {
            // A quarter circle, where the angle and the product are exact.
            PlayerTravel record = Pointed(1, Centre + new Vector3D(Radius, 0, 0));
            PlayerState state = On(1, Centre + new Vector3D(0, Radius, 0));
            Assert.True(Travel.FarEnough(record, state, Ball(1), Math.PI / 2 * Radius));
            Assert.False(Travel.FarEnough(record, state, Ball(1), Math.PI / 2 * Radius + 1e-6));
        }

        [Fact]
        public void APointAtThePlanetsCentreIsFarEnough()
        {
            Assert.True(Travel.FarEnough(Pointed(1, Centre), On(1, Along(10, 0)), Ball(1), 6000));
            Assert.True(Travel.FarEnough(Pointed(1, Centre + new Vector3D(0.5, -0.5, 0.5)), On(1, Along(10, 0)), Ball(1), 6000));
        }

        [Fact]
        public void APlanetWithoutARadiusIsFarEnough()
        {
            PlayerTravel record = Pointed(1, Along(0, 0));
            foreach (double radius in new[] { 0, -1, double.NaN })
            {
                var planet = new PlanetGround { Id = 1, Centre = Centre, Radius = radius };
                Assert.True(Travel.FarEnough(record, On(1, Along(10, 0)), planet, 6000));
            }
        }

        [Fact]
        public void TheFirstNoteGivesNoHeading()
        {
            var record = new PlayerTravel { Id = 7 };
            Vector3D position = Along(0, 0);

            Travel.Note(record, position, new Vector3D(1, 0, 0), 50);

            Assert.True(record.Seen);
            Assert.Equal(position, record.Last);
            Assert.Equal(position, record.From);
            Assert.Equal(Vector3D.Zero, record.Heading);
        }

        [Fact]
        public void ALaterWayReplacesTheHeading()
        {
            var up = new Vector3D(0, 1, 0);
            var record = new PlayerTravel { Id = 7 };
            Travel.Note(record, Vector3D.Zero, up, 50);
            Travel.Note(record, new Vector3D(60, 0, 0), up, 50);
            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);
            Assert.Equal(new Vector3D(60, 0, 0), record.From);

            Travel.Note(record, new Vector3D(60, 0, 70), up, 50);

            Assert.Equal(new Vector3D(0, 0, 1), record.Heading);
            Assert.Equal(new Vector3D(60, 0, 70), record.From);
        }

        [Fact]
        public void SlowTravelAddsUp()
        {
            var up = new Vector3D(0, 1, 0);
            var record = new PlayerTravel { Id = 7 };
            Travel.Note(record, Vector3D.Zero, up, 50);
            Travel.Note(record, new Vector3D(30, 0, 0), up, 50);
            Assert.Equal(Vector3D.Zero, record.Heading);
            Assert.Equal(Vector3D.Zero, record.From);
            Assert.Equal(new Vector3D(30, 0, 0), record.Last);

            Travel.Note(record, new Vector3D(60, 0, 0), up, 50);

            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);
            Assert.Equal(new Vector3D(60, 0, 0), record.From);
        }

        [Fact]
        public void OutAndBackSetsNone()
        {
            var up = new Vector3D(0, 1, 0);
            var record = new PlayerTravel { Id = 7 };
            Travel.Note(record, Vector3D.Zero, up, 50);
            Travel.Note(record, new Vector3D(30, 0, 0), up, 50);

            Travel.Note(record, Vector3D.Zero, up, 50);

            Assert.Equal(Vector3D.Zero, record.Heading);
            Assert.Equal(Vector3D.Zero, record.From);
        }

        [Fact]
        public void ExactlySeenSetsAHeading()
        {
            var up = new Vector3D(0, 1, 0);
            var record = new PlayerTravel { Id = 7 };
            Travel.Note(record, Vector3D.Zero, up, 50);

            Travel.Note(record, new Vector3D(0, 0, -50), up, 50);

            Assert.Equal(new Vector3D(0, 0, -1), record.Heading);
        }

        [Fact]
        public void AKeptHeadingIsMadeLevelAtTheNewUp()
        {
            var record = new PlayerTravel { Id = 7 };
            Travel.Note(record, Vector3D.Zero, new Vector3D(0, 1, 0), 50);
            Travel.Note(record, new Vector3D(60, 0, 0), new Vector3D(0, 1, 0), 50);

            Vector3D up = Vector3D.Normalize(new Vector3D(1, 1, 0));
            Travel.Note(record, new Vector3D(70, 0, 0), up, 50);

            Vector3D expected = Vector3D.Normalize(new Vector3D(1, -1, 0));
            Assert.InRange((record.Heading - expected).Length(), 0, 1e-12);
            Assert.InRange(record.Heading.Dot(up), -1e-12, 1e-12);
            Assert.Equal(new Vector3D(60, 0, 0), record.From);
        }

        [Fact]
        public void AKeptHeadingAlongTheNewUpBecomesZero()
        {
            var record = new PlayerTravel { Id = 7 };
            Travel.Note(record, Vector3D.Zero, new Vector3D(0, 1, 0), 50);
            Travel.Note(record, new Vector3D(60, 0, 0), new Vector3D(0, 1, 0), 50);

            Travel.Note(record, new Vector3D(70, 0, 0), new Vector3D(1, 0, 0), 50);

            Assert.Equal(Vector3D.Zero, record.Heading);
        }

        [Fact]
        public void AWayOfInfiniteLengthKeepsTheHeading()
        {
            var up = new Vector3D(0, 1, 0);
            var record = new PlayerTravel { Id = 7 };
            Travel.Note(record, Vector3D.Zero, up, 50);
            Travel.Note(record, new Vector3D(60, 0, 0), up, 50);

            Travel.Note(record, new Vector3D(60, 0, 1e200), up, 50);

            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);
            Assert.Equal(new Vector3D(60, 0, 0), record.From);
            Assert.Equal(new Vector3D(60, 0, 1e200), record.Last);
        }

        [Fact]
        public void APositionThatIsNoNumberKeepsTheHeadingAndTheStart()
        {
            var up = new Vector3D(0, 1, 0);
            var record = new PlayerTravel { Id = 7 };
            Travel.Note(record, Vector3D.Zero, up, 50);
            Travel.Note(record, new Vector3D(60, 0, 0), up, 50);

            Travel.Note(record, new Vector3D(double.NaN, 0, double.PositiveInfinity), up, 50);
            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);
            Assert.Equal(new Vector3D(60, 0, 0), record.From);

            Travel.Note(record, new Vector3D(60, 0, 60), up, 50);
            Assert.Equal(new Vector3D(0, 0, 1), record.Heading);
        }

        [Fact]
        public void AStartThatIsNoNumberIsReplacedByThePosition()
        {
            var up = new Vector3D(0, 1, 0);
            var record = new PlayerTravel { Id = 7 };
            Travel.Note(record, new Vector3D(double.NaN, 0, 0), up, 50);
            Assert.Equal(Vector3D.Zero, record.Heading);

            Travel.Note(record, Vector3D.Zero, up, 50);
            Assert.Equal(Vector3D.Zero, record.From);
            Assert.Equal(Vector3D.Zero, record.Heading);

            Travel.Note(record, new Vector3D(60, 0, 0), up, 50);
            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);

            // A start set by hand to infinity is replaced as well, and the heading kept.
            record.From = new Vector3D(double.PositiveInfinity, 0, 0);
            Travel.Note(record, new Vector3D(100, 0, 0), up, 50);
            Assert.Equal(new Vector3D(100, 0, 0), record.From);
            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);
        }

        [Fact]
        public void SixtyMetresSetALevelHeadingOfLengthOne()
        {
            Vector3D up = Vector3D.Normalize(new Vector3D(1, 1, 1));
            Vector3D level = Vector3D.Normalize(new Vector3D(1, -1, 0));
            var record = new PlayerTravel { Id = 7 };
            Vector3D start = new Vector3D(10, 20, 30);
            Travel.Note(record, start, up, 50);

            // Sixty metres level and a climb of twenty.
            Vector3D end = start + level * 60 + up * 20;
            Travel.Note(record, end, up, 50);

            Assert.InRange(record.Heading.Length(), 1 - 1e-12, 1 + 1e-12);
            Assert.InRange(record.Heading.Dot(up), -1e-12, 1e-12);
            Assert.InRange((record.Heading - level).Length(), 0, 1e-12);
            Assert.Equal(end, record.Last);
        }

        [Fact]
        public void FortyMetresKeepTheOldHeading()
        {
            var up = new Vector3D(0, 1, 0);
            var record = new PlayerTravel { Id = 7 };
            Travel.Note(record, Vector3D.Zero, up, 50);
            Travel.Note(record, new Vector3D(60, 0, 0), up, 50);
            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);

            Travel.Note(record, new Vector3D(60, 0, 40), up, 50);

            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);
            Assert.Equal(new Vector3D(60, 0, 40), record.Last);
        }

        [Fact]
        public void OnlyTheLevelPartCounts()
        {
            // Sixty metres in all, forty-five of them level.
            var up = new Vector3D(0, 1, 0);
            var record = new PlayerTravel { Id = 7 };
            Travel.Note(record, Vector3D.Zero, up, 50);

            Travel.Note(record, new Vector3D(0, Math.Sqrt(60 * 60 - 45 * 45), 45), up, 50);

            Assert.Equal(Vector3D.Zero, record.Heading);
        }

        [Fact]
        public void AClimbStraightUpSetsNoHeading()
        {
            var up = new Vector3D(0, 1, 0);
            var record = new PlayerTravel { Id = 7 };
            Travel.Note(record, Vector3D.Zero, up, 50);

            Travel.Note(record, new Vector3D(0, 500, 0), up, 50);

            Assert.Equal(Vector3D.Zero, record.Heading);
            Assert.Equal(new Vector3D(0, 500, 0), record.Last);
        }
    }
}
