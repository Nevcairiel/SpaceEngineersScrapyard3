using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Directing;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public partial class DirectorTests
    {
        // --- jobs in flight ------------------------------------------------------------------

        [Fact]
        public void TwoPlayersSideBySideWithOneJobAllowed()
        {
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(10)));

            To(60);

            Assert.Equal(1, D.Jobs.Single().Player);
            PlayerTravel second = Rec(2);
            Assert.Equal("another placement is in flight", second.Outcome);
            Assert.Equal(0, second.RetryAt);
            Assert.False(HasJob(second.Id));
            Assert.False(second.Open);
            Assert.False(second.FirstUsed);
            Assert.Equal(0, Errors());

            // The first one's job ends; the second, who waits, gets theirs at the first run
            // that begins with the slot free, before their evaluation tick.
            Assert.Equal(60, second.WaitingSince);
            EndSpawn(ToSpawning(1));
            Tick();
            To((_table.Now / 60 + 1) * 60 - 1);
            Assert.Empty(D.Jobs);
            Tick();
            Assert.Equal(2, D.Jobs.Single().Player);
            Assert.True(_table.Now < 960);
        }

        [Fact]
        public void APlayerBehindOneWhoseJobsAlwaysFailIsNotBlocked()
        {
            // Player 1, seen first, is on a planet no theme is for: every job of theirs fails
            // in its first step. Player 2, who waits for the slot, gets it at the next run,
            // when player 1 waits for their retry. A retry delay for the busy slot would keep
            // player 2 out of that run, and their evaluations and retries would then come at
            // the same ticks as player 1's (3651 and 3650 both wait for 4050), so for good.
            _camp.Conditions = PlanContent.Only("EarthLike");
            _b.Info = PlanContent.Moon;
            _settings.PlayersPerRun = 2;
            _settings.RunIntervalTicks = 50;
            _settings.EvaluationIntervalTicks = 1000;
            Put(Player(1, OnB(0), planet: 2));
            Put(Player(2, OnA(0)));

            To(50);
            Assert.Equal(1, D.Jobs.Single().Player);
            Assert.Equal("another placement is in flight", Rec(2).Outcome);
            Tick();
            Assert.StartsWith("no theme for this planet", Rec(1).Outcome);

            TickUntil(() => JobOf(2) != null, 20000);
            Assert.Equal(100, _table.Now);
            EndSpawn(ToSpawning(2));
            Tick();
            Assert.True(Rec(2).FirstUsed);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void APlayerRefusedForABusySlotRollsAtTheFirstRunWithTheSlotFree()
        {
            _settings.SpawnChancePerTrigger = 1;
            var master = new CountingRandom(11);
            _master = master;
            var fresh = new Random(11);
            Meet(1, 2);
            Known(Rec(2), OnA(-40000), 1);
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));

            To(60);
            Assert.Equal(fresh.Next(), JobOf(1).Seed);
            Assert.Equal(1, master.Draws);
            PlayerTravel second = Rec(2);
            Assert.Equal("another placement is in flight", second.Outcome);
            Assert.Equal(0, second.RetryAt);
            Assert.False(second.Open);

            EndSpawn(ToSpawning(1));
            Tick();
            To((_table.Now / 60 + 1) * 60 - 1);
            Assert.Null(JobOf(2));
            Assert.Equal(1, master.Draws);

            Tick();
            Assert.True(_table.Now < 960);
            fresh.NextDouble();
            Assert.Equal(fresh.Next(), JobOf(2).Seed);
            Assert.Equal(3, master.Draws);
            Assert.True(second.Open);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void ALongRunWithTheSlotAlwaysBusyStartsNoJobAndWritesNoLine()
        {
            Put(Player(1, OnA(0)));
            To(60);
            ToSpawning(1);
            Put(Player(2, OnA(-30000)));
            int lines = _log.Count;

            To(100000);

            Assert.Equal(1, D.Jobs.Single().Player);
            PlayerTravel second = Rec(2);
            Assert.Equal("another placement is in flight", second.Outcome);
            Assert.Equal(0, second.RetryAt);
            Assert.False(second.Open);
            Assert.Equal(lines, _log.Count);
        }

        [Fact]
        public void TwoPlayersSideBySideWithTwoJobsAllowedGetSitesThatDoNotOverlap()
        {
            // Every candidate within a metre of the ground under its player, and no player
            // refuses one: each of the second job's overlaps the first one's site.
            _settings.MaxSpawnsInFlight = 2;
            _settings.MinPlayerDistance = -1e9;
            _settings.MinSpawnDistance = -1e6;
            _settings.MaxSpawnDistance = 1;
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(0)));

            To(60);
            Assert.Equal(2, D.Jobs.Count);
            TickUntil(() => JobOf(2) == null, 100);

            Assert.Equal("no site in 24 candidates: players 0, clusters 24, the ground 0", Rec(2).Outcome);
            Assert.True(JobOf(1).Spawning);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void APlayerWithAJobInFlightGetsNoSecondOneWhileASlotIsFree()
        {
            _settings.MaxSpawnsInFlight = 2;
            Put(Player(7, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(7);

            To(960);

            Assert.Equal(new[] { job }, D.Jobs);
            Assert.True(Rec(7).Open);
            Assert.Equal(0, Rec(7).RetryAt);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void AFullAreaWhileTheSlotIsBusyIsAFailedAttempt()
        {
            _settings.MaxClustersPerArea = 1;
            Put(Player(1, OnA(0)));
            To(60);
            Put(Player(2, OnA(10)));

            To(120);

            Assert.Equal(1, D.Jobs.Single().Player);
            Assert.Equal("the area is full (1 of 1)", Rec(2).Outcome);
            Assert.Equal(120 + 3600, Rec(2).RetryAt);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void AFullAreaWaitsTheRetryDelayThatIsSet()
        {
            _settings.RetryDelayTicks = 1234;
            _settings.MaxClustersPerArea = 0;
            Put(Player(7, OnA(0)));

            To(60);

            Assert.Equal(60 + 1234, Rec(7).RetryAt);
            Assert.Equal("the area is full (0 of 0)", Rec(7).Outcome);
        }

        // --- waiting for the slot -------------------------------------------------------------------

        [Fact]
        public void SixteenPlayersGetTheSlotInTurn()
        {
            // One slot, each spawn ended by the test 300 ticks after it began, the chance 1 and
            // every player always far enough. They get the slot in the order they began to
            // wait, so after any time the counts differ by at most one.
            _settings.SpawnChancePerTrigger = 1;
            _settings.TravelDistanceTrigger = 0;
            _settings.SpawnCooldownTicks = 0;
            const int count = 16;
            for (int i = 1; i <= count; i++)
                Put(Player(i, OnA(20000 * i)));
            var began = new Dictionary<PlacementJob, long>();
            var jobs = new int[count + 1];

            for (int t = 0; t < 30000; t++)
            {
                Tick();
                foreach (PlacementJob job in D.Jobs.ToList())
                {
                    long at;
                    if (!began.ContainsKey(job))
                    {
                        jobs[job.Player]++;
                        began[job] = long.MaxValue;
                    }

                    if (!job.Spawning || job.State != PlacementState.Running)
                        continue;
                    at = began[job];
                    if (at == long.MaxValue)
                        began[job] = _table.Now;
                    else if (_table.Now - at >= 300)
                        EndSpawn(job);
                }
            }

            int[] counts = jobs.Skip(1).ToArray();
            Assert.True(counts.Max() - counts.Min() <= 1, string.Join(" ", counts));
            Assert.True(counts.Min() >= 4, string.Join(" ", counts));
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void TheOneWhoWaitsLongestGetsTheFreeSlotWhateverTheirEvaluationTick()
        {
            // Seen in the order 1, 3, 2. Player 2 waits from 120, player 3 from 180 but is due
            // by their evaluation tick first.
            _settings.PlayersPerRun = 1;
            Meet(1, 3, 2);
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            To(120);
            Assert.Equal(120, Rec(2).WaitingSince);
            Assert.Equal(1020, Rec(2).EvaluateAt);

            _settings.EvaluationIntervalTicks = 60;
            Put(Player(3, OnA(30000)));
            To(180);
            _settings.EvaluationIntervalTicks = 900;
            Assert.Equal(180, Rec(3).WaitingSince);
            Assert.Equal(240, Rec(3).EvaluateAt);
            Assert.Equal("another placement is in flight", Rec(3).Outcome);

            PlacementJob job = JobOf(1);
            Assert.True(job.Spawning);
            EndSpawn(job);
            To(240);

            Assert.NotNull(JobOf(2));
            Assert.Equal(0, Rec(2).WaitingSince);
            Assert.Equal(1140, Rec(2).EvaluateAt);
            Assert.Equal(180, Rec(3).WaitingSince);
            Assert.Equal(240, Rec(3).EvaluateAt);
        }

        [Fact]
        public void OfThoseWhoWaitEquallyLongTheOneSeenFirstGetsTheFreeSlot()
        {
            Meet(1, 3, 2);
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            Put(Player(3, OnA(30000)));
            To(60);
            Assert.Equal(60, Rec(2).WaitingSince);
            Assert.Equal(60, Rec(3).WaitingSince);
            PlacementJob job = ToSpawning(1);

            // One a run, with player 3, seen first, made due later than player 2. They wait on
            // from 60.
            _settings.PlayersPerRun = 1;
            To(960);
            _settings.EvaluationIntervalTicks = 2000;
            To(1020);
            _settings.EvaluationIntervalTicks = 900;
            To(1080);
            Assert.Equal(3020, Rec(3).EvaluateAt);
            Assert.Equal(1980, Rec(2).EvaluateAt);
            Assert.Equal(60, Rec(2).WaitingSince);
            Assert.Equal(60, Rec(3).WaitingSince);

            EndSpawn(job);
            To(1140);

            Assert.NotNull(JobOf(3));
            Assert.Equal(60, Rec(2).WaitingSince);
        }

        [Fact]
        public void AWaitingPlayerIsEvaluatedWhenASlotIsFreeAndNotWhenNoneIs()
        {
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            To(60);
            PlacementJob job = ToSpawning(1);

            // Busy until 590: player 2 is due at 960 only.
            To(589);
            Assert.Equal(960, Rec(2).EvaluateAt);
            Assert.Equal(60, Rec(2).WaitingSince);
            EndSpawn(job);
            To(599);
            Assert.Null(JobOf(2));

            Tick();
            Assert.NotNull(JobOf(2));
            Assert.Equal(1500, Rec(2).EvaluateAt);
            Assert.Equal(0, Rec(2).WaitingSince);
        }

        [Fact]
        public void TheWaitingPlayersCountInThePlayersPerRun()
        {
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            Put(Player(3, OnA(30000)));
            Put(Player(4, OnA(60000)));
            To(60);
            Put(Player(5, OnA(-60000)));
            _settings.PlayersPerRun = 2;

            EndSpawn(ToSpawning(1));
            To(120);

            // Player 2 got the slot. With none free, the run went on with the new player 5,
            // due by their evaluation tick; players 3 and 4 wait on, not looked at.
            Assert.NotNull(JobOf(2));
            Assert.True(Rec(5).Seen);
            Assert.Equal(1020, Rec(5).EvaluateAt);
            Assert.Equal(60, Rec(3).WaitingSince);
            Assert.Equal(960, Rec(3).EvaluateAt);
            Assert.Equal(960, Rec(4).EvaluateAt);
        }

        [Fact]
        public void APlayerWhoLeavesAndComesBackWaitsAnew()
        {
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            Put(Player(3, OnA(30000)));
            To(60);
            PlacementJob job = ToSpawning(1);
            Assert.Equal(60, Rec(2).WaitingSince);

            Remove(2);
            To(120);
            Assert.Equal(0, Rec(2).WaitingSince);

            Put(Player(2, OnA(-30000)));
            To(960);
            Assert.Equal(960, Rec(2).WaitingSince);
            Assert.Equal(60, Rec(3).WaitingSince);

            EndSpawn(job);
            To(1020);
            Assert.NotNull(JobOf(3));
            Assert.Equal(960, Rec(2).WaitingSince);
        }

        [Theory]
        [InlineData("dead")]
        [InlineData("in a safe zone")]
        [InlineData("the planet throws")]
        [InlineData("the chance says no")]
        public void AnEvaluationThatEndsElsewhereEndsTheWait(string how)
        {
            if (how == "the chance says no")
            {
                _settings.SpawnChancePerTrigger = 0;
                Meet(1, 2);
                Known(Rec(2), OnA(-40000), 1);
            }

            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            To(60);
            PlacementJob job = ToSpawning(1);
            Assert.Equal(60, Rec(2).WaitingSince);

            switch (how)
            {
                case "dead":
                    Put(Player(2, Vector3D.Zero, alive: false));
                    break;
                case "in a safe zone":
                    Put(Player(2, OnA(-30000), safe: true));
                    break;
                case "the planet throws":
                    _world.PlanetThrows = new InvalidOperationException("the planet throws");
                    break;
                default:
                    // At the first run with the slot free, long before the evaluation tick.
                    EndSpawn(job);
                    To((_table.Now / 60 + 1) * 60);
                    Assert.True(_table.Now < 960);
                    Assert.Equal("the chance said no", Rec(2).Outcome);
                    Assert.Equal(0, Rec(2).WaitingSince);
                    break;
            }

            To(960);

            Assert.Equal(0, Rec(2).WaitingSince);
            Assert.Null(JobOf(2));
        }

        [Theory]
        [InlineData("back within the trigger")]
        [InlineData("a full area")]
        [InlineData("an unknown planet")]
        [InlineData("no up")]
        public void AWaitEndsAtAnyStepThatDoesNotHold(string how)
        {
            // Player 2 has used their first attempt and is far enough from their point at 60.
            Meet(1, 2);
            Known(Rec(2), OnA(-30000), 1);
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-23000)));
            To(60);
            ToSpawning(1);
            Assert.Equal(60, Rec(2).WaitingSince);

            switch (how)
            {
                case "back within the trigger":
                    Put(Player(2, OnA(-30000)));
                    break;
                case "a full area":
                    _settings.MaxClustersPerArea = 0;
                    break;
                case "an unknown planet":
                    Put(Player(2, OnA(-23000), planet: 99));
                    break;
                default:
                    Put(Player(2, CentreA));
                    break;
            }

            To(960);

            Assert.Equal(0, Rec(2).WaitingSince);
            Assert.NotNull(JobOf(1));
        }

        [Fact]
        public void TheWaitOfAPlayerNotListedEndsInARunWithASlotFree()
        {
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            To(60);
            EndSpawn(ToSpawning(1));
            Remove(2);

            To(120);

            Assert.Empty(D.Jobs);
            Assert.Equal(0, Rec(2).WaitingSince);
        }

        [Fact]
        public void ARunAtTick0StillMarksAWait()
        {
            _settings.MaxSpawnsInFlight = 0;
            Put(Player(7, OnA(0)));

            D.Update(10000);

            Assert.Equal(0, _table.Now);
            Assert.Equal("another placement is in flight", Rec(7).Outcome);
            Assert.Equal(1, Rec(7).WaitingSince);
        }

        [Theory]
        [InlineData("switch off and on")]
        [InlineData("unload")]
        public void SwitchingOffOrUnloadingEndsTheWait(string how)
        {
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            To(60);
            ToSpawning(1);
            Assert.Equal(60, Rec(2).WaitingSince);

            if (how == "unload")
            {
                D.Unload();
            }
            else
            {
                D.Enabled = false;
                D.Enabled = true;
            }

            Assert.Equal(0, Rec(2).WaitingSince);
        }

        [Fact]
        public void WithTwoSlotsTheWaitingTakeEachFreedSlotInTurn()
        {
            _settings.MaxSpawnsInFlight = 2;
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            Put(Player(3, OnA(30000)));
            Put(Player(4, OnA(60000)));
            To(60);
            PlacementJob first = JobOf(1), second = JobOf(2);
            Assert.Equal(60, Rec(3).WaitingSince);
            Assert.Equal(60, Rec(4).WaitingSince);

            EndSpawn(ToSpawning(1));
            To(120);
            Assert.NotNull(JobOf(3));
            Assert.Null(JobOf(4));
            Assert.Equal(60, Rec(4).WaitingSince);

            EndSpawn(ToSpawning(2));
            To(180);
            Assert.NotNull(JobOf(4));
            Assert.Equal(0, Rec(4).WaitingSince);
        }

        [Fact]
        public void TheSlotIsAskedForBeforeEachEvaluationOfARun()
        {
            // Players 2 and 3 wait from 60; player 4 comes later, due by their evaluation tick.
            _settings.MaxSpawnsInFlight = 0;
            _settings.PlayersPerRun = 2;
            Put(Player(2, OnA(-30000)));
            Put(Player(3, OnA(30000)));
            To(60);
            Assert.Equal(60, Rec(2).WaitingSince);
            Assert.Equal(60, Rec(3).WaitingSince);

            // Two slots free: both waiters go before player 4 in the one run.
            _settings.MaxSpawnsInFlight = 2;
            Put(Player(4, OnA(60000)));
            To(120);

            Assert.NotNull(JobOf(2));
            Assert.NotNull(JobOf(3));
            Assert.Null(JobOf(4));
            Assert.Equal(0, Rec(4).EvaluateAt);
        }

        [Fact]
        public void TheLongerWaitGoesBeforeTheEarlierLastJob()
        {
            // Player 2 waits from 60, player 3 from 120; player 2's last job is the later one.
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            To(60);
            Put(Player(3, OnA(30000)));
            To(120);
            Assert.Equal(60, Rec(2).WaitingSince);
            Assert.Equal(120, Rec(3).WaitingSince);
            Rec(2).LastJob = 9;
            Assert.Equal(0, Rec(3).LastJob);

            EndSpawn(ToSpawning(1));
            To(180);

            Assert.NotNull(JobOf(2));
            Assert.Null(JobOf(3));
            Assert.Equal(120, Rec(3).WaitingSince);
        }

        [Fact]
        public void APlayerIsEvaluatedOnceARunAtMostWhateverTheEvaluationInterval()
        {
            // An interval below 0 leaves player 1 due before player 2 after their evaluation.
            _settings.EvaluationIntervalTicks = -100;
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));

            To(60);

            Assert.Equal(2, _world.PlanetsAsked.Count);
            Assert.Equal(-40, Rec(1).EvaluateAt);
            Assert.Equal(-40, Rec(2).EvaluateAt);
            Assert.NotNull(JobOf(1));
            Assert.Equal("another placement is in flight", Rec(2).Outcome);
        }

        // --- waiting with many players, several slots and equal waits --------------------------------

        [Fact]
        public void FortyPlayersWithFastSpawnsAreEachEvaluatedAboutEveryInterval()
        {
            // One slot, every spawn ended 5 ticks after it began, everybody always qualifying.
            _settings.SpawnChancePerTrigger = 1;
            _settings.TravelDistanceTrigger = 0;
            _settings.SpawnCooldownTicks = 0;
            _settings.MinPlayerDistance = -1e9;
            const int count = 40;
            for (int i = 1; i <= count; i++)
                Put(Player(i, OnA(9000 * i)));
            var began = new Dictionary<PlacementJob, long>();
            var evaluatedAt = new long[count + 1];
            var nextAt = new long[count + 1];
            var evaluations = new int[count + 1];
            long gap = 0;
            int jobs = 0;

            for (int t = 0; t < 20000; t++)
            {
                Tick();
                foreach (PlacementJob job in D.Jobs.ToList())
                {
                    long at;
                    if (!began.TryGetValue(job, out at))
                    {
                        jobs++;
                        began[job] = at = long.MaxValue;
                    }

                    if (!job.Spawning || job.State != PlacementState.Running)
                        continue;
                    if (at == long.MaxValue)
                        began[job] = _table.Now;
                    else if (_table.Now - at >= 5)
                        EndSpawn(job);
                }

                foreach (PlayerTravel record in D.Players)
                {
                    int id = (int)record.Id;
                    if (record.EvaluateAt == nextAt[id])
                        continue;
                    if (evaluatedAt[id] > 0)
                        gap = Math.Max(gap, _table.Now - evaluatedAt[id]);
                    evaluatedAt[id] = _table.Now;
                    nextAt[id] = record.EvaluateAt;
                    evaluations[id]++;
                }
            }

            // Before the refinement: 2220. Now one interval and two runs.
            Assert.True(jobs > 100, jobs.ToString());
            Assert.True(gap <= 900 + 2 * 60, "the longest gap was " + gap);

            // Every one of the forty, about every interval up to the end of the run: a player
            // left out makes no gap of their own.
            Assert.Equal(Enumerable.Range(1, count).Select(i => (long)i), D.Players.Select(r => r.Id).OrderBy(i => i));
            for (int id = 1; id <= count; id++)
            {
                Assert.True(evaluations[id] >= 20000 / (900 + 2 * 60) - 1, "player " + id + " was evaluated " + evaluations[id] + " times");
                Assert.True(_table.Now - evaluatedAt[id] <= 900 + 2 * 60, "player " + id + " was last evaluated at " + evaluatedAt[id]);
            }
        }

        [Fact]
        public void SixteenPlayersAndThreeSlotsGetTheSlotsInTurn()
        {
            _settings.MaxSpawnsInFlight = 3;
            _settings.SpawnChancePerTrigger = 1;
            _settings.TravelDistanceTrigger = 0;
            _settings.SpawnCooldownTicks = 0;
            const int count = 16;
            for (int i = 1; i <= count; i++)
                Put(Player(i, OnA(20000 * i)));
            var began = new Dictionary<PlacementJob, long>();
            var jobs = new int[count + 1];

            for (int t = 0; t < 40000; t++)
            {
                Tick();
                foreach (PlacementJob job in D.Jobs.ToList())
                {
                    long at;
                    if (!began.TryGetValue(job, out at))
                    {
                        jobs[job.Player]++;
                        began[job] = at = long.MaxValue;
                    }

                    if (!job.Spawning || job.State != PlacementState.Running)
                        continue;
                    if (at == long.MaxValue)
                        began[job] = _table.Now;
                    else if (_table.Now - at >= 300)
                        EndSpawn(job);
                }
            }

            int[] counts = jobs.Skip(1).ToArray();
            Assert.True(counts.Max() - counts.Min() <= 1, string.Join(" ", counts));

            // And served: three slots of about 300 ticks each over 40000 ticks, shared by 16,
            // give each well over 10.
            Assert.True(counts.Min() >= 10, string.Join(" ", counts));
            Assert.Equal(0, Errors());
        }

        [Theory]
        [InlineData(7, 2)]
        [InlineData(0, 3)]
        [InlineData(5, 3)]
        public void OfEqualWaitsTheOneWhoseLastJobIsTheEarlierGoesFirst(long third, long winner)
        {
            // Players 3 and 2, seen in that order, wait from 60; player 2's last job was job 5.
            // Jobs of one run begin at one tick, so it is their number that says which came
            // first; none yet goes before all.
            Meet(1, 3, 2);
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            Put(Player(3, OnA(30000)));
            To(60);
            Assert.Equal(60, Rec(2).WaitingSince);
            Assert.Equal(60, Rec(3).WaitingSince);
            Assert.Equal(1, Rec(1).LastJob);
            Assert.Equal(0, Rec(2).LastJob);
            Rec(2).LastJob = 5;
            Rec(3).LastJob = third;

            EndSpawn(ToSpawning(1));
            To(120);

            Assert.Equal(winner, D.Jobs.Single().Player);
        }
    }
}
