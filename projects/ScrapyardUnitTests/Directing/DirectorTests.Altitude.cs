using System.Linq;
using Scrapyard.Engine.Directing;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public partial class DirectorTests
    {
        // --- how high a player is -------------------------------------------------------------

        // A place this far east of the top, and this high over the ball.
        private static Vector3D Over(double east, double height)
        {
            return CentreA + Vector3D.Normalize(OnA(east) - CentreA) * (RadiusA + height);
        }

        [Theory]
        [InlineData(3999, true)]
        [InlineData(4001, false)]
        public void APlayerGetsAnAttemptUpToTheHighestAltitude(double height, bool gets)
        {
            _settings.MaxPlayerAltitude = 4000;
            Put(Player(7, Over(0, height)));

            To(60);

            Assert.Equal(gets, JobOf(7) != null);
            Assert.Equal(0, Errors());
        }

        [Theory]
        [InlineData(2000, 5000, true)]
        [InlineData(-2000, 3000, false)]
        public void TheAltitudeIsOverTheGroundUnderThePlayer(double ground, double height, bool gets)
        {
            _settings.MaxPlayerAltitude = 4000;
            _terrainA.Fix(Over(0, height), Over(0, ground));
            Put(Player(7, Over(0, height)));

            To(60);

            Assert.Equal(gets, JobOf(7) != null);
        }

        [Fact]
        public void GroundThatIsNoNumberIsNotTooFarDown()
        {
            _settings.MaxPlayerAltitude = 4000;
            _terrainA.Fix(Over(0, 20000), new Vector3D(double.NaN, 0, 0));
            Put(Player(7, Over(0, 20000)));

            To(60);

            Assert.NotNull(JobOf(7));
        }

        [Fact]
        public void TooHighIsNoFailedAttemptAndDrawsNothing()
        {
            _master = new ScriptedRandom();
            _settings.MaxPlayerAltitude = 4000;
            PlayerTravel record = FirstCluster(7, OnA(0));
            To(record.CooldownUntil);
            string outcome = record.Outcome;
            Vector3D point = record.Point;
            long retry = record.RetryAt;
            int draws = ((ScriptedRandom)_master).Draws;

            // 30 km, five times the distance of the trigger.
            for (int km = 1; km <= 30; km++)
            {
                Put(Player(7, Over(km * 1000, 10000)));
                To(_table.Now + 900);
            }

            Assert.Empty(D.Jobs);
            Assert.Equal(draws, ((ScriptedRandom)_master).Draws);
            Assert.Equal(outcome, record.Outcome);
            Assert.Equal(point, record.Point);
            Assert.Equal(retry, record.RetryAt);
            Assert.False(record.Open);
            Assert.NotEqual(Vector3D.Zero, record.Heading);

            // Down again: the way up there counts, for one attempt with its roll.
            ((ScriptedRandom)_master).Doubles.Enqueue(0);
            Put(Player(7, OnA(30000)));
            To(_table.Now + 960);

            Assert.NotNull(JobOf(7));
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void TooHighComesBeforeAFullArea()
        {
            _settings.MaxPlayerAltitude = 4000;
            _settings.MaxClustersPerArea = 0;
            Put(Player(7, Over(0, 20000)));

            To(60);

            Assert.Null(Rec(7).Outcome);
            Assert.Equal(0, Rec(7).RetryAt);
        }

        [Fact]
        public void APlayerWhoIsTooHighWaitsForNoSlot()
        {
            _settings.MaxPlayerAltitude = 4000;
            _settings.MaxSpawnsInFlight = 0;
            Put(Player(7, Over(0, 20000)));

            To(60);

            Assert.Null(Rec(7).Outcome);
            Assert.Equal(0, Rec(7).WaitingSince);
        }

        [Fact]
        public void AnOpenAttemptWaitsUntilThePlayerIsDown()
        {
            _settings.MaxPlayerAltitude = 4000;
            Meet(7);
            Rec(7).Open = true;
            Put(Player(7, Over(0, 20000)));

            To(60);

            Assert.Empty(D.Jobs);
            Assert.True(Rec(7).Open);

            Put(Player(7, OnA(0)));
            To(_table.Now + 960);
            Assert.NotNull(JobOf(7));
        }

        [Fact]
        public void AJobGoesOnWhenItsPlayerClimbs()
        {
            _settings.MaxPlayerAltitude = 4000;
            Put(Player(7, OnA(0)));
            TickUntil(() => JobOf(7) != null);
            PlacementJob job = JobOf(7);
            Put(Player(7, Over(0, 20000)));

            Assert.Same(job, ToSpawning(7));
            EndSpawn(job);
            Tick();

            Assert.Equal(PlacementState.Spawned, job.State);
            Assert.True(Rec(7).FirstUsed);
        }

        [Fact]
        public void ARequestAsksForNoAltitude()
        {
            _settings.MaxPlayerAltitude = 4000;
            Put(Player(1, Over(0, 20000)));

            Assert.Null(Ask());

            Assert.Equal(1, Assert.Single(D.Jobs).Player);
        }
    }
}
