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

        private const long Life = 7200;

        // A note on planet 1 at tick 0 with the default life: as notes were before headings expired.
        private static void Note(PlayerTravel record, Vector3D position, Vector3D up, double seen)
        {
            Travel.Note(record, 1, position, up, 0, seen, Life);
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
        public void NoPointYetIsFarEnoughWhateverPointAndPlanetTheRecordHolds()
        {
            // A record without a point, whose point and planet would say 10 m.
            var record = new PlayerTravel { Id = 7, HasPoint = false, Point = Along(0, 0), Planet = 1 };
            Assert.True(Travel.FarEnough(record, On(1, Along(10, 0)), Ball(1), 6000));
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
        public void APointExactlyAMetreFromTheCentreIsMeasuredFrom()
        {
            // On the ray from the centre through the player: no distance along the surface.
            PlayerTravel record = Pointed(1, Centre + new Vector3D(1, 0, 0));
            Assert.Equal(1, (record.Point - Centre).LengthSquared());
            Assert.False(Travel.FarEnough(record, On(1, Along(0, 0)), Ball(1), 6000));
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

            Note(record, position, new Vector3D(1, 0, 0), 50);

            Assert.True(record.Seen);
            Assert.Equal(position, record.From);
            Assert.Equal(Vector3D.Zero, record.Heading);
        }

        [Fact]
        public void ALaterWayReplacesTheHeading()
        {
            var up = new Vector3D(0, 1, 0);
            var record = new PlayerTravel { Id = 7 };
            Note(record, Vector3D.Zero, up, 50);
            Note(record, new Vector3D(60, 0, 0), up, 50);
            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);
            Assert.Equal(new Vector3D(60, 0, 0), record.From);

            Note(record, new Vector3D(60, 0, 70), up, 50);

            Assert.Equal(new Vector3D(0, 0, 1), record.Heading);
            Assert.Equal(new Vector3D(60, 0, 70), record.From);
        }

        [Fact]
        public void SlowTravelAddsUp()
        {
            var up = new Vector3D(0, 1, 0);
            var record = new PlayerTravel { Id = 7 };
            Note(record, Vector3D.Zero, up, 50);
            Note(record, new Vector3D(30, 0, 0), up, 50);
            Assert.Equal(Vector3D.Zero, record.Heading);
            Assert.Equal(Vector3D.Zero, record.From);

            Note(record, new Vector3D(60, 0, 0), up, 50);

            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);
            Assert.Equal(new Vector3D(60, 0, 0), record.From);
        }

        [Fact]
        public void OutAndBackSetsNone()
        {
            var up = new Vector3D(0, 1, 0);
            var record = new PlayerTravel { Id = 7 };
            Note(record, Vector3D.Zero, up, 50);
            Note(record, new Vector3D(30, 0, 0), up, 50);

            Note(record, Vector3D.Zero, up, 50);

            Assert.Equal(Vector3D.Zero, record.Heading);
            Assert.Equal(Vector3D.Zero, record.From);
        }

        [Fact]
        public void ExactlySeenSetsAHeading()
        {
            var up = new Vector3D(0, 1, 0);
            var record = new PlayerTravel { Id = 7 };
            Note(record, Vector3D.Zero, up, 50);

            Note(record, new Vector3D(0, 0, -50), up, 50);

            Assert.Equal(new Vector3D(0, 0, -1), record.Heading);
        }

        [Fact]
        public void AKeptHeadingIsMadeLevelAtTheNewUp()
        {
            var record = new PlayerTravel { Id = 7 };
            Note(record, Vector3D.Zero, new Vector3D(0, 1, 0), 50);
            Note(record, new Vector3D(60, 0, 0), new Vector3D(0, 1, 0), 50);

            Vector3D up = Vector3D.Normalize(new Vector3D(1, 1, 0));
            Note(record, new Vector3D(70, 0, 0), up, 50);

            Vector3D expected = Vector3D.Normalize(new Vector3D(1, -1, 0));
            Assert.InRange((record.Heading - expected).Length(), 0, 1e-12);
            Assert.InRange(record.Heading.Dot(up), -1e-12, 1e-12);
            Assert.Equal(new Vector3D(60, 0, 0), record.From);
        }

        [Fact]
        public void AKeptHeadingAlongTheNewUpBecomesZero()
        {
            var record = new PlayerTravel { Id = 7 };
            Note(record, Vector3D.Zero, new Vector3D(0, 1, 0), 50);
            Note(record, new Vector3D(60, 0, 0), new Vector3D(0, 1, 0), 50);

            Note(record, new Vector3D(70, 0, 0), new Vector3D(1, 0, 0), 50);

            Assert.Equal(Vector3D.Zero, record.Heading);
        }

        [Fact]
        public void AKeptHeadingNearlyAlongTheNewUpBecomesZero()
        {
            // Less than 1e-6 of the heading is left level at the new up, though not nothing.
            var record = new PlayerTravel { Id = 7 };
            Note(record, Vector3D.Zero, new Vector3D(0, 1, 0), 50);
            Note(record, new Vector3D(60, 0, 0), new Vector3D(0, 1, 0), 50);
            Vector3D up = Vector3D.Normalize(new Vector3D(1, 1e-7, 0));
            Vector3D heading = record.Heading;
            double left = (heading - up * heading.Dot(up)).Length();
            Assert.InRange(left, 1e-9, 1e-6);

            Note(record, new Vector3D(70, 0, 0), up, 50);

            Assert.Equal(Vector3D.Zero, record.Heading);
        }

        [Fact]
        public void AWayOfInfiniteLengthKeepsTheHeading()
        {
            var up = new Vector3D(0, 1, 0);
            var record = new PlayerTravel { Id = 7 };
            Note(record, Vector3D.Zero, up, 50);
            Note(record, new Vector3D(60, 0, 0), up, 50);

            Note(record, new Vector3D(60, 0, 1e200), up, 50);

            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);
            Assert.Equal(new Vector3D(60, 0, 0), record.From);
        }

        [Fact]
        public void APositionThatIsNoNumberKeepsTheHeadingAndTheStart()
        {
            var up = new Vector3D(0, 1, 0);
            var record = new PlayerTravel { Id = 7 };
            Note(record, Vector3D.Zero, up, 50);
            Note(record, new Vector3D(60, 0, 0), up, 50);

            Note(record, new Vector3D(double.NaN, 0, double.PositiveInfinity), up, 50);
            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);
            Assert.Equal(new Vector3D(60, 0, 0), record.From);

            Note(record, new Vector3D(60, 0, 60), up, 50);
            Assert.Equal(new Vector3D(0, 0, 1), record.Heading);
        }

        [Fact]
        public void AStartThatIsNoNumberIsReplacedByThePosition()
        {
            var up = new Vector3D(0, 1, 0);
            var record = new PlayerTravel { Id = 7 };
            Note(record, new Vector3D(double.NaN, 0, 0), up, 50);
            Assert.Equal(Vector3D.Zero, record.Heading);

            Note(record, Vector3D.Zero, up, 50);
            Assert.Equal(Vector3D.Zero, record.From);
            Assert.Equal(Vector3D.Zero, record.Heading);

            Note(record, new Vector3D(60, 0, 0), up, 50);
            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);

            // A start set by hand to infinity is replaced as well, and the heading kept.
            record.From = new Vector3D(double.PositiveInfinity, 0, 0);
            Note(record, new Vector3D(100, 0, 0), up, 50);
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
            Note(record, start, up, 50);

            // Sixty metres level and a climb of twenty.
            Vector3D end = start + level * 60 + up * 20;
            Note(record, end, up, 50);

            Assert.InRange(record.Heading.Length(), 1 - 1e-12, 1 + 1e-12);
            Assert.InRange(record.Heading.Dot(up), -1e-12, 1e-12);
            Assert.InRange((record.Heading - level).Length(), 0, 1e-12);
            Assert.Equal(end, record.From);
        }

        [Fact]
        public void FortyMetresKeepTheOldHeading()
        {
            var up = new Vector3D(0, 1, 0);
            var record = new PlayerTravel { Id = 7 };
            Note(record, Vector3D.Zero, up, 50);
            Note(record, new Vector3D(60, 0, 0), up, 50);
            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);

            Note(record, new Vector3D(60, 0, 40), up, 50);

            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);
            Assert.Equal(new Vector3D(60, 0, 0), record.From);
        }

        [Fact]
        public void OnlyTheLevelPartCounts()
        {
            // Sixty metres in all, forty-five of them level.
            var up = new Vector3D(0, 1, 0);
            var record = new PlayerTravel { Id = 7 };
            Note(record, Vector3D.Zero, up, 50);

            Note(record, new Vector3D(0, Math.Sqrt(60 * 60 - 45 * 45), 45), up, 50);

            Assert.Equal(Vector3D.Zero, record.Heading);
        }

        [Fact]
        public void AClimbStraightUpSetsNoHeading()
        {
            var up = new Vector3D(0, 1, 0);
            var record = new PlayerTravel { Id = 7 };
            Note(record, Vector3D.Zero, up, 50);

            Note(record, new Vector3D(0, 500, 0), up, 50);

            Assert.Equal(Vector3D.Zero, record.Heading);
            Assert.Equal(Vector3D.Zero, record.From);
        }

        // --- the heading's life and the planet of the notes --------------------------------

        private static readonly Vector3D Level = new Vector3D(0, 1, 0);

        [Fact]
        public void TheFirstNoteRemembersItsPlanet()
        {
            var record = new PlayerTravel { Id = 7 };

            Travel.Note(record, 3, Vector3D.Zero, Level, 100, 50, Life);

            Assert.Equal(3, record.NotedPlanet);
            Assert.Equal(Vector3D.Zero, record.From);
            Assert.Equal(Vector3D.Zero, record.Heading);
        }

        [Fact]
        public void AHeadingIsThereOneTickBeforeItsLifeEndsAndGoneAtItWithTheStartUnchanged()
        {
            var record = new PlayerTravel { Id = 7 };
            Travel.Note(record, 1, Vector3D.Zero, Level, 0, 50, Life);
            Travel.Note(record, 1, new Vector3D(60, 0, 0), Level, 100, 50, Life);
            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);
            Assert.Equal(100, record.HeadingSetAt);

            Travel.Note(record, 1, new Vector3D(70, 0, 0), Level, 100 + Life - 1, 50, Life);
            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);

            Travel.Note(record, 1, new Vector3D(80, 0, 0), Level, 100 + Life, 50, Life);
            Assert.Equal(Vector3D.Zero, record.Heading);
            Assert.Equal(new Vector3D(60, 0, 0), record.From);
        }

        [Fact]
        public void AWalkerAtSixtyMetresANoteKeepsAHeadingThroughout()
        {
            var record = new PlayerTravel { Id = 7 };
            for (int i = 0; i < 30; i++)
            {
                Travel.Note(record, 1, new Vector3D(60 * i, 0, 0), Level, 900 * i, 50, Life);
                if (i > 0)
                    Assert.Equal(new Vector3D(1, 0, 0), record.Heading);
            }
        }

        [Fact]
        public void ASlowWalkerGetsAHeadingEverySecondNoteAndKeepsItInBetween()
        {
            var record = new PlayerTravel { Id = 7 };
            for (int i = 0; i < 30; i++)
            {
                Travel.Note(record, 1, new Vector3D(30 * i, 0, 0), Level, 900 * i, 50, Life);
                if (i > 1)
                    Assert.Equal(new Vector3D(1, 0, 0), record.Heading);
                if (i > 0 && i % 2 == 0)
                    Assert.Equal(900 * i, record.HeadingSetAt);
            }

            Assert.Equal(900 * 28, record.HeadingSetAt);
        }

        [Fact]
        public void ANoteJustUnderTheLifeAfterThePreviousOneGoesOnFromTheStart()
        {
            var record = new PlayerTravel { Id = 7 };
            Travel.Note(record, 1, Vector3D.Zero, Level, 0, 50, Life);
            Travel.Note(record, 1, new Vector3D(100, 0, 0), Level, 100, 50, Life);
            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);

            // Twenty kilometres north, one tick before the gap is the life.
            var far = new Vector3D(100, 0, 20000);
            Travel.Note(record, 1, far, Level, 100 + Life - 1, 50, Life);

            Assert.Equal(new Vector3D(0, 0, 1), record.Heading);
            Assert.Equal(far, record.From);
            Assert.Equal(100 + Life - 1, record.HeadingSetAt);
            Assert.Equal(100 + Life - 1, record.NotedAt);
        }

        [Fact]
        public void ANoteTheLifeAfterThePreviousOneStartsTheWayAnew()
        {
            var record = new PlayerTravel { Id = 7 };
            Travel.Note(record, 1, Vector3D.Zero, Level, 0, 50, Life);
            Travel.Note(record, 1, new Vector3D(100, 0, 0), Level, 100, 50, Life);
            Assert.Equal(100, record.NotedAt);

            // As after a long death: twenty kilometres north, the life after the last note.
            var far = new Vector3D(100, 0, 20000);
            Travel.Note(record, 1, far, Level, 100 + Life, 50, Life);

            Assert.Equal(Vector3D.Zero, record.Heading);
            Assert.Equal(far, record.From);
            Assert.Equal(1, record.NotedPlanet);
            Assert.Equal(100 + Life, record.NotedAt);

            // The way goes on from there.
            Travel.Note(record, 1, far + new Vector3D(60, 0, 0), Level, 1000 + Life, 50, Life);
            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);
        }

        [Fact]
        public void ASlowWalkerNotedRegularlyIsNotStartedAnew()
        {
            // Thirty metres every 900 ticks, for longer than the life: the way adds up across it.
            var record = new PlayerTravel { Id = 7 };
            for (int i = 0; i < 30; i++)
            {
                Travel.Note(record, 1, new Vector3D(30 * i, 0, 0), Level, 900 * i, 50, Life);
                Assert.Equal(900 * i, record.NotedAt);
                Assert.Equal(new Vector3D(i % 2 == 0 ? 30 * i : 30 * (i - 1), 0, 0), record.From);
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        public void WithALifeOfZeroOrBelowNoGapStartsTheWayAnew(long life)
        {
            var record = new PlayerTravel { Id = 7 };
            Travel.Note(record, 1, Vector3D.Zero, Level, 0, 50, life);
            Travel.Note(record, 1, new Vector3D(0, 0, 60), Level, 1000000, 50, life);

            Assert.Equal(new Vector3D(0, 0, 1), record.Heading);
            Assert.Equal(new Vector3D(0, 0, 60), record.From);
        }

        [Fact]
        public void AStartThatIsNoNumberWithAnExpiredHeadingClearsIt()
        {
            var record = new PlayerTravel { Id = 7 };
            Travel.Note(record, 1, Vector3D.Zero, Level, 0, 50, Life);
            Travel.Note(record, 1, new Vector3D(60, 0, 0), Level, 100, 50, Life);
            Travel.Note(record, 1, new Vector3D(70, 0, 0), Level, 100 + Life - 1, 50, Life);
            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);
            record.From = new Vector3D(double.NaN, 0, 0);

            Travel.Note(record, 1, new Vector3D(80, 0, 0), Level, 100 + Life, 50, Life);

            Assert.Equal(Vector3D.Zero, record.Heading);
            Assert.Equal(new Vector3D(80, 0, 0), record.From);
        }

        [Fact]
        public void AfterAnExpirySlowTravelThatHadBegunStillAddsUp()
        {
            var record = new PlayerTravel { Id = 7 };
            Travel.Note(record, 1, Vector3D.Zero, Level, 0, 50, Life);
            Travel.Note(record, 1, new Vector3D(0, 0, 60), Level, 100, 50, Life);

            // Standing there, noted every 900 ticks.
            for (int i = 1; i < 8; i++)
                Travel.Note(record, 1, new Vector3D(0, 0, 60), Level, 100 + 900 * i, 50, Life);
            Assert.Equal(new Vector3D(0, 0, 1), record.Heading);

            // Thirty metres east at the expiry: no heading, the start stays.
            Travel.Note(record, 1, new Vector3D(30, 0, 60), Level, 100 + Life, 50, Life);
            Assert.Equal(Vector3D.Zero, record.Heading);
            Assert.Equal(new Vector3D(0, 0, 60), record.From);

            // Twenty more: fifty from the kept start.
            Travel.Note(record, 1, new Vector3D(50, 0, 60), Level, 200 + Life, 50, Life);
            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);
            Assert.Equal(200 + Life, record.HeadingSetAt);
        }

        [Fact]
        public void ANoteOnAnotherPlanetClearsTheHeadingAndStartsTheWayThere()
        {
            var record = new PlayerTravel { Id = 7 };
            Travel.Note(record, 1, Vector3D.Zero, Level, 0, 50, Life);
            Travel.Note(record, 1, new Vector3D(60, 0, 0), Level, 100, 50, Life);

            var there = new Vector3D(1000000, 0, 0);
            Travel.Note(record, 2, there, Level, 200, 50, Life);
            Assert.Equal(Vector3D.Zero, record.Heading);
            Assert.Equal(there, record.From);
            Assert.Equal(2, record.NotedPlanet);

            // Measured on the new planet only.
            Travel.Note(record, 2, there + new Vector3D(0, 0, 30), Level, 300, 50, Life);
            Assert.Equal(Vector3D.Zero, record.Heading);
            Travel.Note(record, 2, there + new Vector3D(0, 0, 60), Level, 400, 50, Life);
            Assert.Equal(new Vector3D(0, 0, 1), record.Heading);

            // Back on the first planet is a change again.
            Travel.Note(record, 1, new Vector3D(60, 0, 0), Level, 500, 50, Life);
            Assert.Equal(Vector3D.Zero, record.Heading);
            Assert.Equal(new Vector3D(60, 0, 0), record.From);
            Assert.Equal(1, record.NotedPlanet);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        public void ALifeOfZeroOrBelowKeepsAHeadingOnlyInTheNoteThatSetsIt(long life)
        {
            var record = new PlayerTravel { Id = 7 };
            Travel.Note(record, 1, Vector3D.Zero, Level, 0, 50, life);
            Travel.Note(record, 1, new Vector3D(60, 0, 0), Level, 100, 50, life);
            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);

            // Even in the same tick.
            Travel.Note(record, 1, new Vector3D(70, 0, 0), Level, 100, 50, life);
            Assert.Equal(Vector3D.Zero, record.Heading);

            Travel.Note(record, 1, new Vector3D(120, 0, 0), Level, 200, 50, life);
            Assert.Equal(new Vector3D(1, 0, 0), record.Heading);

            // Even when the clock is behind the tick that set it.
            Travel.Note(record, 1, new Vector3D(130, 0, 0), Level, 150, 50, life);
            Assert.Equal(Vector3D.Zero, record.Heading);
        }
    }
}
