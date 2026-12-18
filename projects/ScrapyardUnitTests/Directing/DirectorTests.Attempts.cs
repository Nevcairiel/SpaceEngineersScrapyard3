using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Tracking;
using Scrapyard.UnitTests.Planning;
using Scrapyard.UnitTests.Spawning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public partial class DirectorTests
    {
        // --- the first attempt and travel --------------------------------------------------

        [Fact]
        public void ADirectorMadeAnewOverATableWithClustersGivesAPlayerAnAttemptAtTheFirstEvaluationWithoutTheChance()
        {
            // As after a restart: the table comes back with its clusters, one of them in the
            // player's area, and the director knows no one. The chance would say no to any roll.
            _settings.SpawnChancePerTrigger = 0;
            var master = new CountingRandom(5);
            _master = master;
            OpenRecord(OnA(5000));
            OpenRecord(OnA(40000));
            Put(Player(7, OnA(0)));

            To(60);

            Assert.Equal(2, _table.Live.Count);
            PlacementJob job = D.Jobs.Single();
            Assert.Equal(7, job.Player);
            Assert.True(Rec(7).Open);
            Assert.False(Rec(7).FirstUsed);

            // The job's seed is the only draw: no roll.
            Assert.Equal(1, master.Draws);
            Assert.Equal(new Random(5).Next(), job.Seed);
        }

        [Fact]
        public void ANewPlayerOnAPlanetGetsAJobAtTheirFirstEvaluationWithoutARoll()
        {
            _settings.SpawnChancePerTrigger = 0;
            var master = new CountingRandom(5);
            _master = master;
            Put(Player(7, OnA(0)));

            To(59);
            Assert.Empty(D.Jobs);
            Assert.Empty(D.Players);

            Tick();

            PlacementJob job = D.Jobs.Single();
            Assert.Equal(7, job.Player);
            Assert.Equal(1, job.Id);
            Assert.Same(_a, job.Planet);
            Assert.Equal(new Random(5).Next(), job.Seed);
            Assert.Equal(1, master.Draws);

            // It is stepped from the next update on.
            Assert.Null(job.Theme);

            PlayerTravel record = Rec(7);
            Assert.True(record.Open);
            Assert.True(HasJob(record.Id));
            Assert.False(record.FirstUsed);
            Assert.Equal(60 + 900, record.EvaluateAt);
            Assert.Equal(OnA(0), record.From);
            Assert.Equal(60, record.NotedAt);

            Tick();
            Assert.NotNull(job.Theme);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void ASecondJobComesOnlyAfterTheTriggerDistance()
        {
            // About what follows a landing, not the cooldown it begins.
            _settings.SpawnCooldownTicks = 0;
            _settings.SpawnChancePerTrigger = 1;
            PlayerTravel record = FirstCluster(7, OnA(0));
            Assert.Single(_spawns);

            Put(Player(7, OnA(5900)));
            To(_table.Now + 2000);
            Assert.Empty(D.Jobs);

            Put(Player(7, OnA(6100)));
            To(_table.Now + 900);
            Assert.Equal(7, D.Jobs.Single().Player);
            Assert.Equal(2, D.Jobs.Single().Id);
            Assert.True(record.Open);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void APlayerWhoStaysGetsNoSecondJob()
        {
            _settings.SpawnChancePerTrigger = 1;
            FirstCluster(7, OnA(0));

            To(_table.Now + 10000);

            Assert.Empty(D.Jobs);
            Assert.Single(_spawns);
        }

        [Fact]
        public void WithAChanceOf0ThePointMovesAndTheNextTriggerDistanceIsNeededAgain()
        {
            // About what follows a landing, not the cooldown it begins.
            _settings.SpawnCooldownTicks = 0;
            _settings.SpawnChancePerTrigger = 1;
            PlayerTravel record = FirstCluster(7, OnA(0));
            _settings.SpawnChancePerTrigger = 0;

            Put(Player(7, OnA(6500)));
            TickUntil(() => record.Outcome == "the chance said no", 900);

            Assert.Empty(D.Jobs);
            Assert.Equal(OnA(6500), record.Point);
            Assert.True(record.HasPoint);
            Assert.Equal(1, record.Planet);
            Assert.False(record.Open);
            Assert.Equal(0, record.RetryAt);

            _settings.SpawnChancePerTrigger = 1;
            Put(Player(7, OnA(12000)));
            To(_table.Now + 1800);
            Assert.Empty(D.Jobs);

            Put(Player(7, OnA(12600)));
            To(_table.Now + 900);
            Assert.Single(D.Jobs);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void WithAChanceOf1AJobComes()
        {
            // About what follows a landing, not the cooldown it begins.
            _settings.SpawnCooldownTicks = 0;
            _settings.SpawnChancePerTrigger = 1;
            PlayerTravel record = FirstCluster(7, OnA(0));

            Put(Player(7, OnA(6500)));
            To(_table.Now + 900);

            Assert.Equal(7, D.Jobs.Single().Player);
            Assert.True(record.Open);
            Assert.True(HasJob(record.Id));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AFailedJobWaitsTheRetryDelayThenTriesAgainWithoutARollWhetherThePlayerStaysOrGoesBackToThePoint(bool back)
        {
            // About what follows a landing, not the cooldown it begins.
            _settings.SpawnCooldownTicks = 0;
            _settings.SpawnChancePerTrigger = 1;
            PlayerTravel record = FirstCluster(7, OnA(0));
            Put(Player(7, OnA(6500)));
            TickUntil(() => JobOf(7) != null, 900);
            long evaluated = _table.Now;
            _settings.SpawnChancePerTrigger = 0;

            _factory.Fails("Hut", "it broke");
            PlacementJob job = ToSpawning(7);
            EndSpawn(job);
            Tick();

            Assert.Empty(D.Jobs);
            Assert.Equal(_table.Now + 3600, record.RetryAt);
            Assert.Contains("it broke", record.Outcome);
            Assert.Equal(job.Failure, record.Outcome);
            Assert.True(record.Open);
            Assert.False(HasJob(record.Id));
            Assert.Equal(OnA(0), record.Point);

            // Where the attempt failed, or back at the travel point, which counts for nothing
            // while the attempt is open. The retry comes at the first evaluation at or after its
            // tick: every 900 ticks from the one that made the job.
            _factory = new FakePieceFactory();
            if (back)
                Put(Player(7, OnA(0)));
            long expected = evaluated;
            while (expected < record.RetryAt)
                expected += 900;
            while (_table.Now < record.RetryAt)
            {
                Tick();
                Assert.Empty(D.Jobs);
            }

            TickUntil(() => D.Jobs.Count > 0, 900);
            Assert.Equal(expected, _table.Now);
            Assert.Equal(7, D.Jobs.Single().Player);
            Assert.NotEqual("the chance said no", record.Outcome);
            Assert.Equal(OnA(0), record.Point);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void AFirstAttemptThatFailsIsFreeAgain()
        {
            _settings.SpawnChancePerTrigger = 0;
            var master = new CountingRandom(5);
            _master = master;
            var fresh = new Random(5);
            _factory.Fails("Hut", "it broke");
            Put(Player(7, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(7);
            Assert.Equal(fresh.Next(), job.Seed);
            EndSpawn(job);
            Tick();

            PlayerTravel record = Rec(7);
            Assert.False(record.FirstUsed);
            Assert.True(record.Open);
            Assert.False(record.HasPoint);
            Assert.Equal(_table.Now + 3600, record.RetryAt);
            Assert.Equal(1, master.Draws);

            // The second attempt, at the first evaluation at or after the retry's tick, is free
            // too: its seed is the only draw, no roll before it.
            _factory = new FakePieceFactory();
            long expected = 60;
            while (expected < record.RetryAt)
                expected += 900;
            TickUntil(() => JobOf(7) != null, 5000);
            Assert.Equal(expected, _table.Now);
            Assert.Equal(2, master.Draws);
            Assert.Equal(fresh.Next(), JobOf(7).Seed);
            EndSpawn(ToSpawning(7));
            Tick();
            Assert.True(record.FirstUsed);
            Assert.False(record.Open);
            Assert.Equal(2, master.Draws);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void AJobThatFailsWaitsTheRetryDelayThatIsSet()
        {
            _settings.RetryDelayTicks = 1234;
            _gameChecks.Add(new FakeCheck("grids", c => "a grid"));
            Put(Player(7, OnA(0)));
            To(60);

            TickUntil(() => D.Jobs.Count == 0, 100);

            Assert.StartsWith("no site in 24 candidates", Rec(7).Outcome);
            Assert.Equal(_table.Now + 1234, Rec(7).RetryAt);
        }

        [Fact]
        public void WhenTheClusterSpawnedThePointMovesToWhereThePlayerIsThen()
        {
            _settings.SpawnChancePerTrigger = 1;
            Put(Player(7, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(7);

            // Moved since the last evaluation, which comes again at 960 only.
            Put(Player(7, OnA(1234)));
            EndSpawn(job);
            Tick();
            Assert.True(_table.Now < 960);

            PlayerTravel record = Rec(7);
            Assert.Equal(OnA(1234), record.Point);
            Assert.Equal(60, record.NotedAt);
            Assert.True(record.HasPoint);
            Assert.Equal(1, record.Planet);
            Assert.True(record.FirstUsed);
            Assert.False(record.Open);
            Assert.False(HasJob(record.Id));
            Assert.Equal("spawned the theme 'T/Camp' as cluster " + job.Job.Cluster, record.Outcome);
            Assert.Equal(1, D.Themes[Camp].Attempts);
            Assert.Equal(1, D.Themes[Camp].Spawned);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void AnotherPlanetCountsAsFarEnoughAndRolls()
        {
            // About what follows a landing, not the cooldown it begins.
            _settings.SpawnCooldownTicks = 0;
            _settings.SpawnChancePerTrigger = 1;
            var master = new CountingRandom(3);
            _master = master;
            PlayerTravel record = FirstCluster(7, OnA(0));
            int draws = master.Draws;
            _settings.SpawnChancePerTrigger = 0;

            Put(Player(7, OnB(0), planet: 2));
            TickUntil(() => record.Outcome == "the chance said no", 900);

            Assert.Equal(draws + 1, master.Draws);
            Assert.Equal(2, record.Planet);
            Assert.Equal(OnB(0), record.Point);
            Assert.Empty(D.Jobs);
        }

        [Theory]
        [InlineData("dead")]
        [InlineData("safe zone")]
        [InlineData("no gravity")]
        [InlineData("unknown planet")]
        [InlineData("at the centre")]
        [InlineData("no number")]
        public void APlayerWhoCantBeEvaluatedIsNotNotedAndWaitsNoDelay(string how)
        {
            _settings.SpawnChancePerTrigger = 0;
            PlayerState state = Player(7, OnA(0));
            switch (how)
            {
                case "dead":
                    state.Alive = false;
                    break;
                case "safe zone":
                    state.InSafeZone = true;
                    break;
                case "no gravity":
                    state.Planet = 0;
                    break;
                case "unknown planet":
                    state.Planet = 77;
                    break;
                case "at the centre":
                    state.Position = CentreA;
                    break;
                case "no number":
                    state.Position = new Vector3D(double.NaN, 0, 0);
                    break;
            }

            Put(state);
            To(60);

            PlayerTravel record = Rec(7);
            Assert.NotNull(record);
            Assert.Equal(960, record.EvaluateAt);
            Assert.False(record.Seen);
            Assert.Null(record.Outcome);
            Assert.Equal(0, record.RetryAt);
            Assert.False(record.Open);
            Assert.Empty(D.Jobs);

            Put(Player(7, OnA(0)));
            To(959);
            Assert.Empty(D.Jobs);
            Tick();
            Assert.Single(D.Jobs);
            Assert.Equal(0, Errors());
        }

        // --- the master generator -----------------------------------------------------------

        [Fact]
        public void TheChanceIsDrawnOnlyWhereItDecidesAndEachSeedFollowsIt()
        {
            // About what follows a landing, not the cooldown it begins.
            _settings.SpawnCooldownTicks = 0;
            _settings.SpawnChancePerTrigger = 1;
            _master = new Random(1234);
            var fresh = new Random(1234);

            // The first attempt: a seed, no roll.
            Put(Player(7, OnA(0)));
            To(60);
            Assert.Equal(fresh.Next(), D.Jobs.Single().Seed);
            EndSpawn(ToSpawning(7));
            Tick();

            // Not far enough, and dead: nothing drawn.
            To(1860);
            Put(Player(7, OnA(6500), alive: false));
            To(2760);

            // Far enough, but the area is full: a failed attempt, nothing drawn.
            _settings.MaxClustersPerArea = 0;
            Put(Player(7, OnA(6500)));
            To(3660);
            PlayerTravel record = Rec(7);
            Assert.StartsWith("the area is full", record.Outcome);
            Assert.Equal(3660 + 3600, record.RetryAt);

            // After the delay: a roll, then a seed.
            _settings.MaxClustersPerArea = 10;
            To(7259);
            Assert.Empty(D.Jobs);
            Tick();
            fresh.NextDouble();
            Assert.Equal(fresh.Next(), D.Jobs.Single().Seed);
            Assert.Equal(fresh.Next(), _master.Next());
            Assert.Equal(0, Errors());
        }

        // --- the shipped chance ------------------------------------------------------------------

        [Theory]
        [InlineData(0.59, true)]
        [InlineData(0.6, false)]
        [InlineData(0.61, false)]
        public void TheShippedChanceGivesAJobForARollBelowItAndNoneForOneAtOrAboveIt(double roll, bool job)
        {
            // About what follows a landing, not the cooldown it begins.
            _settings.SpawnCooldownTicks = 0;

            // The chance the director ships with, not the one the fixture states.
            _settings.SpawnChancePerTrigger = new DirectorSettings().SpawnChancePerTrigger;
            Assert.Equal(0.6, _settings.SpawnChancePerTrigger);
            var master = new ScriptedRandom();
            master.Doubles.Enqueue(roll);
            _master = master;
            PlayerTravel record = FirstCluster(7, OnA(0));
            Assert.Equal(1, master.Draws);

            Put(Player(7, OnA(6500)));
            TickUntil(() => master.Draws > 1, 900);

            if (job)
            {
                PlacementJob made = D.Jobs.Single();
                Assert.Equal(7, made.Player);
                Assert.Equal(1001, made.Seed);
                Assert.Equal(3, master.Draws);
                Assert.True(record.Open);
                Assert.Equal(OnA(0), record.Point);
                Assert.Equal(1002, master.Next());
            }
            else
            {
                Assert.Empty(D.Jobs);
                Assert.Equal(2, master.Draws);
                Assert.False(record.Open);
                Assert.Equal(OnA(6500), record.Point);
                Assert.Equal("the chance said no", record.Outcome);
                Assert.Equal(1001, master.Next());
            }

            Assert.Empty(master.Doubles);
            Assert.Equal(0, Errors());
        }

        // --- a record on a planet that is gone ----------------------------------------------

        [Theory]
        [InlineData(1.0)]
        [InlineData(0.0)]
        public void ARecordOnAPlanetTheWorldNoLongerHasIsFarEnoughAndRolls(double chance)
        {
            _settings.SpawnChancePerTrigger = chance;
            var master = new CountingRandom(9);
            _master = master;
            Meet(7);
            Known(Rec(7), OnA(10), 99);
            Put(Player(7, OnA(0)));

            To(60);

            PlayerTravel record = Rec(7);
            Assert.DoesNotContain(99L, _world.PlanetsAsked);
            if (chance > 0)
            {
                Assert.Equal(7, D.Jobs.Single().Player);
                Assert.Equal(2, master.Draws);
                Assert.Equal(99, record.Planet);
            }
            else
            {
                Assert.Empty(D.Jobs);
                Assert.Equal(1, master.Draws);
                Assert.Equal("the chance said no", record.Outcome);
                Assert.Equal(1, record.Planet);
                Assert.Equal(OnA(0), record.Point);
            }

            Assert.Equal(0, Errors());
        }

        // --- a heading does not outlive the travel it came from ----------------------------

        [Fact]
        public void AnOpenAttemptRetriedAfterTheHeadingsLifeHasNoHeading()
        {
            _gameChecks.Add(new FakeCheck("grids", c => "a grid"));
            Put(Player(7, OnA(0)));
            To(60);
            PlacementJob first = JobOf(7);
            TickUntil(() => D.Jobs.Count == 0, 100);

            // Walked a hundred metres east, then stopped.
            Put(Player(7, OnA(100)));
            To(960);
            PlayerTravel record = Rec(7);
            Assert.NotEqual(Vector3D.Zero, record.Heading);
            Assert.Equal(960, record.HeadingSetAt);

            // The retry within the heading's life gets the heading.
            TickUntil(() => JobOf(7) != null, 5000);
            PlacementJob second = JobOf(7);
            Assert.NotSame(first, second);
            Assert.True(_table.Now - 960 < _settings.HeadingLifeTicks);
            Vector3D heading = record.Heading;
            Assert.NotEqual(Vector3D.Zero, heading);
            Vector3D asked = FirstAsked(_terrainA, () => Tick());
            Assert.InRange((asked - FirstCandidate(second, OnA(100), heading, CentreA, RadiusA)).Length(), 0, 1e-6);
            Assert.True((asked - FirstCandidate(second, OnA(100), Vector3D.Zero, CentreA, RadiusA)).Length() > 1);

            // The one after it, past the life, gets none.
            TickUntil(() => D.Jobs.Count == 0, 100);
            TickUntil(() => JobOf(7) != null, 6000);
            PlacementJob third = JobOf(7);
            Assert.True(_table.Now - 960 >= _settings.HeadingLifeTicks);
            Assert.Equal(Vector3D.Zero, record.Heading);
            asked = FirstAsked(_terrainA, () => Tick());
            Assert.InRange((asked - FirstCandidate(third, OnA(100), Vector3D.Zero, CentreA, RadiusA)).Length(), 0, 1e-6);
            Assert.True((asked - FirstCandidate(third, OnA(100), heading, CentreA, RadiusA)).Length() > 1);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void APlayerWhoChangesPlanetGetsAJobThereWithoutTheOldHeading()
        {
            // About what follows a landing, not the cooldown it begins.
            _settings.SpawnCooldownTicks = 0;
            _settings.SpawnChancePerTrigger = 1;
            _terrainB.Asked = new List<Vector3D>();
            FirstCluster(7, OnA(0));
            Put(Player(7, OnA(100)));
            To(960);
            Vector3D heading = Rec(7).Heading;
            Assert.NotEqual(Vector3D.Zero, heading);

            Put(Player(7, OnB(0), planet: 2));
            TickUntil(() => JobOf(7) != null, 900);

            PlacementJob job = JobOf(7);
            Assert.Same(_b, job.Planet);
            Assert.Equal(Vector3D.Zero, Rec(7).Heading);
            Assert.Equal(OnB(0), Rec(7).From);
            Assert.Equal(2, Rec(7).NotedPlanet);
            Vector3D asked = FirstAsked(_terrainB, () => Tick());
            Assert.InRange((asked - FirstCandidate(job, OnB(0), Vector3D.Zero, CentreB, RadiusB)).Length(), 0, 1e-6);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void TheHeadingsLifeIsTheOneSet()
        {
            // A life of 1000: kept at the next evaluation, 900 later; gone at the one after.
            _settings.HeadingLifeTicks = 1000;
            FirstCluster(7, OnA(0));
            Put(Player(7, OnA(100)));
            To(960);
            Vector3D heading = Rec(7).Heading;
            Assert.NotEqual(Vector3D.Zero, heading);

            To(1860);
            Assert.NotEqual(Vector3D.Zero, Rec(7).Heading);
            To(2760);
            Assert.Equal(Vector3D.Zero, Rec(7).Heading);
        }

        [Fact]
        public void TheTravelSeenIsTheOneSetNow()
        {
            Assert.NotNull(D);
            _settings.TravelSeen = 80;
            Put(Player(7, OnA(0)));
            To(60);

            // 60 m: less than the 80 set now.
            Put(Player(7, OnA(60)));
            To(960);
            Assert.Equal(Vector3D.Zero, Rec(7).Heading);
            Assert.Equal(OnA(0), Rec(7).From);

            // Another 30 m adds up to 90.
            Put(Player(7, OnA(90)));
            To(1860);
            Assert.NotEqual(Vector3D.Zero, Rec(7).Heading);
            Assert.Equal(1860, Rec(7).HeadingSetAt);
            Assert.Equal(OnA(90), Rec(7).From);
        }

        // --- a note after a long gap -----------------------------------------------------------

        [Fact]
        public void APlayerDeadForLongerThanTheHeadingsLifeWhoRespawnsFarAwayGetsAJobWithoutAHeading()
        {
            _settings.SpawnChancePerTrigger = 1;
            FirstCluster(7, OnA(0));
            Put(Player(7, OnA(100)));
            To(960);
            Assert.NotEqual(Vector3D.Zero, Rec(7).Heading);
            Assert.Equal(960, Rec(7).NotedAt);

            Put(Player(7, Vector3D.Zero, alive: false));
            To(9000);
            Assert.Equal(960, Rec(7).NotedAt);

            // Twenty kilometres west of where they were noted last.
            Put(Player(7, OnA(-20000)));
            TickUntil(() => JobOf(7) != null, 900);

            PlacementJob job = JobOf(7);
            Assert.Equal(Vector3D.Zero, Rec(7).Heading);
            Assert.Equal(OnA(-20000), Rec(7).From);
            Vector3D asked = FirstAsked(_terrainA, () => Tick());
            Assert.InRange((asked - FirstCandidate(job, OnA(-20000), Vector3D.Zero, CentreA, RadiusA)).Length(), 0, 1e-6);
            Assert.True((asked - FirstCandidate(job, OnA(-20000), -East, CentreA, RadiusA)).Length() > 1);
            Assert.Equal(0, Errors());
        }

        // --- the records -------------------------------------------------------------------------

        [Fact]
        public void APlayerWhoLeavesAndComesBackKeepsTheirPointFirstAttemptHeadingAndCooldown()
        {
            _settings.SpawnChancePerTrigger = 1;
            PlayerTravel record = FirstCluster(7, OnA(0));
            Put(Player(7, OnA(300)));
            TickUntil(() => record.Heading != Vector3D.Zero, 2000);
            Vector3D point = record.Point, heading = record.Heading;
            long until = record.CooldownUntil, noted = record.NotedAt;
            Assert.True(until > _table.Now + 3000);

            // Gone for 30 runs, as at a relog.
            Remove(7);
            To(_table.Now + 1800);
            Assert.Same(record, Rec(7));
            Assert.True(record.HasPoint);
            Assert.Equal(point, record.Point);
            Assert.True(record.FirstUsed);
            Assert.Equal(until, record.CooldownUntil);

            // Back where they left, within the heading's life.
            Put(Player(7, OnA(300)));
            TickUntil(() => record.NotedAt > noted, 2000);
            Assert.True(record.NotedAt - noted < _settings.HeadingLifeTicks);
            Assert.Equal(point, record.Point);
            Assert.Equal(1, record.Planet);
            Assert.True(record.FirstUsed);
            Assert.Equal(until, record.CooldownUntil);
            Assert.InRange((record.Heading - heading).Length(), 0, 1e-9);
            Assert.Null(JobOf(7));
        }

        [Fact]
        public void AnOpenAttemptThatFailedStaysOpenOverALeaveAndAnotherPlanetAndComesWhenItsRetryIsDue()
        {
            _settings.SpawnChancePerTrigger = 1;
            _settings.SpawnCooldownTicks = 0;
            var master = new CountingRandom(3);
            _master = master;
            bool refusing = false;
            _gameChecks.Add(new FakeCheck("grids", c => refusing ? "a grid" : null));
            PlayerTravel record = FirstCluster(7, OnA(0));

            // An attempt earned by travel, whose job finds no site.
            refusing = true;
            Put(Player(7, OnA(7000)));
            TickUntil(() => JobOf(7) != null, 2000);
            TickUntil(() => JobOf(7) == null, 2000);
            Assert.True(record.Open);
            long retry = record.RetryAt;
            Assert.True(retry > _table.Now);
            int draws = master.Draws;
            refusing = false;
            _settings.SpawnChancePerTrigger = 0;

            // Gone for a while, then back on planet B.
            Remove(7);
            To(_table.Now + 600);
            Put(Player(7, OnB(0), planet: 2));
            TickUntil(() => record.NotedPlanet == 2, 2000);
            Assert.True(_table.Now < retry);
            Assert.True(record.Open);
            Assert.Equal(retry, record.RetryAt);
            Assert.Null(JobOf(7));
            Assert.Equal(draws, master.Draws);

            // At the first evaluation from the retry tick on, without a roll: the seed is the only draw.
            TickUntil(() => JobOf(7) != null, 5000);
            Assert.True(_table.Now >= retry);
            Assert.Same(_b, JobOf(7).Planet);
            Assert.Equal(draws + 1, master.Draws);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ADirectorMadeAnewOverARestoredTableGivesAFreshPlayerAnAttemptOnlyWithRoomInTheArea(bool full)
        {
            _settings.SpawnChancePerTrigger = 0;
            _settings.MaxClustersPerArea = 2;

            // Two clusters with an ownable grid each, placed, as a session saves them: in the
            // player's area, or far from it.
            var before = new ClusterTable();
            Vector3D centre = full ? OnA(3000) : OnA(40000);
            for (int i = 0; i < 2; i++)
            {
                long id = before.TakeId();
                before.Open(id, PlanAt(centre + East * (100 * i)));
                before.Add(id, new TrackedGrid { EntityId = 100 + i, Piece = 0, Grid = 0, Structure = "A/Barn", Ownable = true });
                before.Placed(id);
            }
            for (int i = 0; i < 100; i++)
                before.Tick();

            // Read and matched to the world, as the tracker's load does it.
            string error;
            ClusterTable restored = TableText.Read(TableText.Write(before), out error);
            Assert.Null(error);
            restored.Loaded(id => true, id => false);
            Assert.Equal(2, restored.Live.Count);
            Assert.All(restored.Live, r => Assert.False(r.Placing));

            var master = new CountingRandom(5);
            var director = new Director(_content.Registry, restored, _world, _factions, _gameChecks, Spawn, _settings, master, line => _log.Add(line));
            Put(Player(7, OnA(0)));
            for (int i = 0; i < 60 && director.Players.Count == 0; i++)
            {
                restored.Tick();
                director.Update(10000);
            }

            PlayerTravel record = director.Players.Single();
            if (full)
            {
                Assert.Empty(director.Jobs);
                Assert.Equal("the area is full (2 of 2)", record.Outcome);
                Assert.Equal(0, master.Draws);
            }
            else
            {
                Assert.Equal(7, director.Jobs.Single().Player);
                Assert.True(record.Open);
                Assert.Equal(1, master.Draws);
            }

            Assert.False(record.FirstUsed);
        }

        // --- nothing can be placed for a long time ------------------------------------------

        [Theory]
        [InlineData("no site")]
        [InlineData("no theme")]
        [InlineData("no founder")]
        [InlineData("the area is full")]
        public void ALongRunInWhichNothingCanBePlacedMakesOneAttemptPerRetryDelay(string why)
        {
            switch (why)
            {
                case "no site":
                    _gameChecks.Add(new FakeCheck("grids", c => "a grid"));
                    break;
                case "no theme":
                    _camp.Conditions = PlanContent.Only("Moon");
                    break;
                case "no founder":
                    _factions.Founders.Clear();
                    break;
                case "the area is full":
                    _settings.MaxClustersPerArea = 0;
                    break;
            }

            string reason = why == "no site" ? "no site in 24 candidates"
                : why == "no theme" ? "no theme for this planet (EarthLike)"
                : why == "no founder" ? "the faction 'SPRT' that would own it does not exist in this world"
                : "the area is full (0 of 0)";

            Meet(7);
            Known(Rec(7), OnA(0), 1);
            Rec(7).Open = true;
            Put(Player(7, OnA(0)));

            // Each retry is set the delay after the failure, and the next attempt comes at the
            // first evaluation at or after it: the evaluations are at 60 and every 900 ticks.
            var jobs = new HashSet<long>();
            var retries = new HashSet<long>();
            long retryAt = 0;
            while (_table.Now < 100000)
            {
                Tick();
                foreach (PlacementJob job in D.Jobs)
                {
                    if (jobs.Add(job.Id))
                        Assert.Equal(FirstEvaluationFrom(retryAt), _table.Now);
                }

                if (Rec(7).RetryAt != retryAt)
                {
                    if (why == "the area is full")
                        Assert.Equal(FirstEvaluationFrom(retryAt), _table.Now);
                    Assert.Equal(_table.Now + 3600, Rec(7).RetryAt);
                    Assert.StartsWith(reason, Rec(7).Outcome);
                    retryAt = Rec(7).RetryAt;
                }

                retries.Add(Rec(7).RetryAt);
            }

            retries.Remove(0);
            int attempts = why == "the area is full" ? retries.Count : jobs.Count;
            Assert.InRange(attempts, 20, 100000 / 3600 + 1);
            Assert.Equal(why == "the area is full" ? 0 : attempts, jobs.Count);
            Assert.Equal(attempts, retries.Count);

            PlayerTravel record = Rec(7);
            Assert.True(record.HasPoint);
            Assert.Equal(OnA(0), record.Point);
            Assert.True(record.Open);
            Assert.True(record.FirstUsed);
            Assert.NotNull(record.Outcome);
            Assert.Empty(_spawns);
            Assert.Equal(0, Errors());
        }

        // The first tick of the evaluations at 60, 960, 1860 … at or after this one.
        private static long FirstEvaluationFrom(long tick)
        {
            long at = 60;
            while (at < tick)
                at += 900;
            return at;
        }
    }
}
