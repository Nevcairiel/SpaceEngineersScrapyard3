using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Spawning;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public partial class DirectorTests
    {
        // --- the landing: the anchor's arrival consumes the attempt -------------------------

        [Fact]
        public void ALandingIsAppliedOnceAndTheJobStaysInFlightUntilItEnds()
        {
            TwoHuts();
            Put(Player(7, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(7);
            AnchorIn(job);
            Put(Player(7, OnA(100)));

            Tick();

            PlayerTravel record = Rec(7);
            Assert.Same(job, JobOf(7));
            Assert.True(HasJob(record.Id));
            Assert.True(record.FirstUsed);
            Assert.False(record.Open);
            Assert.Equal(OnA(100), record.Point);
            Assert.Equal("spawned the theme 'T/Camp' as cluster " + job.Job.Cluster, record.Outcome);
            Assert.Equal(1, D.Themes[Camp].Spawned);
            Assert.Equal(0, D.Themes[Camp].Attempts);

            // Later updates apply it no more.
            Put(Player(7, OnA(200)));
            To(_table.Now + 100);
            Assert.Equal(OnA(100), record.Point);
            Assert.Equal(1, D.Themes[Camp].Spawned);
            Assert.True(HasJob(record.Id));

            EndSpawn(job);
            Tick();

            Assert.Empty(D.Jobs);
            Assert.False(HasJob(record.Id));
            Assert.Equal(OnA(100), record.Point);
            Assert.Equal(0, record.RetryAt);
            Assert.Equal(1, D.Themes[Camp].Spawned);
            Assert.Equal(1, D.Themes[Camp].Attempts);
            Assert.Equal(0, Errors());
        }

        /// <summary>Three players' jobs, all spawning: the first's and the second's player and the third's, in that order.</summary>
        private PlacementJob[] ThreeSpawning()
        {
            _settings.MaxSpawnsInFlight = 3;
            TwoHuts();
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            Put(Player(3, OnA(30000)));
            To(61);
            PlacementJob[] jobs = { JobOf(1), JobOf(2), JobOf(3) };
            Assert.Equal(jobs, D.Jobs);
            Assert.All(jobs, job => Assert.True(job.Spawning));
            return jobs;
        }

        // The job's spawn is cancelled and calls back: the job has ended.
        private void EndBeforeTheAnchor(PlacementJob job)
        {
            job.Job.Cancel();
            SpawnOf(job).Done(job.Job);
            Assert.Equal(PlacementState.Failed, job.State);
        }

        [Theory]
        [InlineData("update")]
        [InlineData("switching off")]
        public void APassLandsAJobThatCameFromWithinAfterTheJobsBeforeItWereTakenOut(string pass)
        {
            PlacementJob[] jobs = ThreeSpawning();
            AnchorIn(jobs[1]);

            // The second's landing asks for its player: then the first and the second end and
            // are taken out by a switch-off from within, and the third's anchor comes.
            bool once = false;
            _world.OnPlayers = () =>
            {
                if (once)
                    return;
                once = true;
                EndBeforeTheAnchor(jobs[0]);
                EndSpawn(jobs[1]);
                D.Enabled = true;
                D.Enabled = false;
                AnchorIn(jobs[2]);
            };

            if (pass == "update")
                Tick();
            else
                D.Enabled = false;

            Assert.Equal(new[] { jobs[2] }, D.Jobs);
            Assert.False(Rec(2).Open);
            Assert.False(Rec(3).Open);
            Assert.True(Rec(3).FirstUsed);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void ATableRecordWhoseSpawnFailsIsNoLandingAndTheAttemptStaysOpen()
        {
            _factory.Fails("Hut", "it broke");
            Put(Player(7, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(7);

            // The tracker has opened the cluster's record, but the anchor never comes.
            Spawned spawned = SpawnOf(job);
            _table.Open(spawned.Job.Cluster, spawned.Plan);
            Tick();
            PlayerTravel record = Rec(7);
            Assert.False(record.FirstUsed);
            Assert.True(record.Open);
            Assert.True(HasJob(record.Id));

            EndSpawn(job);
            Assert.Equal(PlacementState.Failed, job.State);
            Tick();

            Assert.Empty(D.Jobs);
            Assert.False(HasJob(record.Id));
            Assert.False(record.FirstUsed);
            Assert.True(record.Open);
            Assert.False(record.HasPoint);
            Assert.Equal(_table.Now + 3600, record.RetryAt);
            Assert.Equal(job.Failure, record.Outcome);
            Assert.Equal(1, D.Themes[Camp].Attempts);
            Assert.Equal(0, D.Themes[Camp].Spawned);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void ATableRecordAloneIsNoLandingTheAnchorsOutcomeIs()
        {
            TwoHuts();
            Put(Player(7, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(7);
            Spawned spawned = SpawnOf(job);
            _table.Open(spawned.Job.Cluster, spawned.Plan);

            Tick();
            Assert.False(Rec(7).FirstUsed);
            Assert.True(Rec(7).Open);
            Assert.DoesNotContain(D.Themes, t => t.Value.Spawned > 0);

            AnchorIn(job);
            Tick();
            Assert.True(Rec(7).FirstUsed);
            Assert.False(Rec(7).Open);
            Assert.True(HasJob(7));
            Assert.Equal(1, D.Themes[Camp].Spawned);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void SwitchingOffAppliesALandingThatIsDue()
        {
            TwoHuts();
            Put(Player(7, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(7);
            AnchorIn(job);

            D.Enabled = false;

            Assert.Same(job, JobOf(7));
            Assert.True(Rec(7).FirstUsed);
            Assert.False(Rec(7).Open);
            Assert.True(HasJob(7));
        }

        [Fact]
        public void AnAnchorThatIsOnlyStartedIsNoLanding()
        {
            TwoHuts();
            Put(Player(7, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(7);
            Spawned spawned = SpawnOf(job);
            _factory.Step++;
            spawned.Job.Step(1000);
            Assert.Equal(PieceOutcome.Started, spawned.Job.Outcomes[0]);

            Tick();

            Assert.False(Rec(7).FirstUsed);
            Assert.True(Rec(7).Open);
            Assert.DoesNotContain(D.Themes, t => t.Value.Spawned > 0);
        }

        [Fact]
        public void ALandingThatCallsBackInIsAppliedOnce()
        {
            TwoHuts();
            Put(Player(7, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(7);
            AnchorIn(job);

            // The landing asks the world for the player, and the world switches the director
            // off, whose switch-off looks at the landings that are due.
            bool called = false;
            _world.OnPlayers = () =>
            {
                if (called)
                    return;
                called = true;
                D.Enabled = false;
            };

            Tick();

            Assert.True(called);
            Assert.False(D.Enabled);
            Assert.True(Rec(7).FirstUsed);
            Assert.Equal(1, D.Themes[Camp].Spawned);
        }

        // --- the travel point of a landing lies on the job's planet ----------------------------

        [Theory]
        [InlineData("on another planet")]
        [InlineData("in space")]
        [InlineData("dead")]
        [InlineData("gone")]
        public void ALandingWhileThePlayerIsNotOnTheJobsPlanetTakesTheLastPlaceThereKnown(string where)
        {
            Put(Player(7, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(7);

            // Noted on the job's planet at a new place.
            Put(Player(7, OnA(300)));
            To(960);

            switch (where)
            {
                case "on another planet":
                    Put(Player(7, OnB(0), planet: 2));
                    break;
                case "in space":
                    Put(Player(7, CentreA + Up * 500000, planet: 0));
                    break;
                case "dead":
                    Put(Player(7, Vector3D.Zero, alive: false));
                    break;
                case "gone":
                    Remove(7);
                    break;
            }

            To(1860);
            EndSpawn(job);
            Tick();

            PlayerTravel record = Rec(7);
            if (where == "on another planet")
                Assert.Equal(OnB(0), record.From);
            Assert.Equal(OnA(300), record.Point);
            Assert.Equal(1, record.Planet);
            Assert.True(record.HasPoint);
            Assert.True(record.FirstUsed);
            Assert.False(HasJob(record.Id));
            Assert.Equal(0, Errors());
        }

        // --- the place of a landing and the place kept ------------------------------------------

        [Theory]
        [InlineData("another listed first")]
        [InlineData("listed twice")]
        [InlineData("dead, then listed again")]
        [InlineData("no number")]
        public void ALandingTakesThePlaceOfTheJobsPlayer(string how)
        {
            if (how == "another listed first")
                Put(Player(2, OnA(5000), safe: true));
            Put(Player(7, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(7);

            Vector3D expected;
            if (how == "no number")
            {
                Put(Player(7, new Vector3D(double.NaN, 0, 0)));
                expected = OnA(0);
            }
            else if (how == "dead, then listed again")
            {
                Put(Player(7, OnA(300), alive: false));
                _world.States.Add(Player(7, OnA(600)));
                expected = OnA(0);
            }
            else
            {
                Put(Player(7, OnA(300)));
                if (how == "listed twice")
                    _world.States.Add(Player(7, OnA(600)));
                expected = OnA(300);
            }

            EndSpawn(job);
            Tick();

            Assert.Empty(D.Jobs);
            Assert.Equal(expected, Rec(7).Point);
            Assert.True(Rec(7).FirstUsed);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void AnotherPlayersEvaluationDoesNotMoveTheKeptPlace()
        {
            Put(Player(7, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(7);
            Put(Player(2, OnA(-30000)));
            TickUntil(() => Rec(2) != null && Rec(2).Seen, 200);
            Assert.Equal("another placement is in flight", Rec(2).Outcome);

            Remove(7);
            EndSpawn(job);
            Tick();

            Assert.Equal(OnA(0), Rec(7).Point);
            Assert.Equal(0, Errors());
        }

        // --- the player of a running job ----------------------------------------------------

        [Fact]
        public void APlayerWhoDisconnectsWhileTheirJobRunsGetsTheOutcomeAtWhereTheyWereSeenLast()
        {
            Put(Player(7, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(7);
            Put(Player(7, OnA(300)));
            To(960);
            Assert.Same(job, JobOf(7));
            Assert.Equal(960, Rec(7).NotedAt);

            Put(Player(7, OnA(600)));
            Remove(7);
            EndSpawn(job);
            Tick();

            PlayerTravel record = Rec(7);
            Assert.Empty(D.Jobs);
            Assert.Equal(OnA(300), record.Point);
            Assert.True(record.HasPoint);
            Assert.Equal(1, record.Planet);
            Assert.True(record.FirstUsed);
            Assert.False(record.Open);
            Assert.False(HasJob(record.Id));
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void APlayerWhoIsNotAliveIsNeverNotedAndTheirPointAfterASpawnComesFromWhereTheyWereSeenLast()
        {
            Put(Player(7, Vector3D.Zero, alive: false));
            To(60);
            Assert.False(Rec(7).Seen);

            Put(Player(7, OnA(0)));
            To(960);
            PlacementJob job = ToSpawning(7);

            Put(Player(7, OnA(300)));
            To(1860);
            Assert.Equal(1860, Rec(7).NotedAt);

            Put(Player(7, Vector3D.Zero, alive: false));
            To(2760);
            Assert.Equal(1860, Rec(7).NotedAt);

            EndSpawn(job);
            Tick();

            Assert.Equal(OnA(300), Rec(7).Point);
            Assert.True(Rec(7).FirstUsed);
            Assert.Equal(0, Errors());
        }

        // --- the cooldown after a landing -------------------------------------------------------

        [Theory]
        [InlineData(61, false)]
        [InlineData(60, true)]
        public void ACooldownEndsAtItsTick(long until, bool job)
        {
            Meet(7);
            PlayerTravel record = Rec(7);
            record.CooldownUntil = until;
            Put(Player(7, OnA(0)));

            To(60);

            Assert.Equal(job, JobOf(7) != null);
            Assert.True(record.Seen);
            Assert.Equal(0, record.WaitingSince);
        }

        [Fact]
        public void APlayerInTheirCooldownDoesNotWaitForTheSlot()
        {
            Meet(1, 2);
            Rec(2).CooldownUntil = 10000;
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));

            To(60);

            Assert.NotNull(JobOf(1));
            Assert.Equal(0, Rec(2).WaitingSince);
            Assert.Null(Rec(2).Outcome);
        }

        [Theory]
        [InlineData(7200)]
        [InlineData(1234)]
        [InlineData(1)]
        [InlineData(0)]
        [InlineData(-5)]
        public void TheCooldownBeginsWhenTheAnchorArrivesWithTheSettingThen(int cooldown)
        {
            TwoHuts();
            Put(Player(7, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(7);

            // Read when the landing is applied.
            _settings.SpawnCooldownTicks = cooldown;
            AnchorIn(job);
            Tick();
            long landed = _table.Now;
            long until = cooldown > 0 ? landed + cooldown : 0;
            Assert.True(Rec(7).FirstUsed);
            Assert.Equal(until, Rec(7).CooldownUntil);

            // Not again at the job's end.
            To(landed + 50);
            EndSpawn(job);
            Tick();
            Assert.Empty(D.Jobs);
            Assert.Equal(until, Rec(7).CooldownUntil);
        }

        [Theory]
        [InlineData("a failed job")]
        [InlineData("a full area")]
        [InlineData("the chance says no")]
        [InlineData("a busy slot")]
        [InlineData("a cancelled job")]
        public void OnlyALandingBeginsACooldown(string how)
        {
            switch (how)
            {
                case "a failed job":
                    _gameChecks.Add(new FakeCheck("grids", c => "a grid"));
                    Put(Player(7, OnA(0)));
                    To(60);
                    TickUntil(() => D.Jobs.Count == 0, 100);
                    Assert.StartsWith("no site", Rec(7).Outcome);
                    break;
                case "a full area":
                    _settings.MaxClustersPerArea = 0;
                    Put(Player(7, OnA(0)));
                    To(60);
                    Assert.StartsWith("the area is full", Rec(7).Outcome);
                    break;
                case "the chance says no":
                    _settings.SpawnChancePerTrigger = 0;
                    Meet(7);
                    Known(Rec(7), OnA(10000), 1);
                    Put(Player(7, OnA(0)));
                    To(60);
                    Assert.Equal("the chance said no", Rec(7).Outcome);
                    break;
                case "a busy slot":
                    Put(Player(1, OnA(30000)));
                    Put(Player(7, OnA(0)));
                    To(60);
                    Assert.Equal("another placement is in flight", Rec(7).Outcome);
                    break;
                default:
                    Put(Player(7, OnA(0)));
                    To(60);
                    D.Enabled = false;
                    Assert.Equal("the director was switched off", Rec(7).Outcome);
                    break;
            }

            Assert.Equal(0, Rec(7).CooldownUntil);
        }

        [Fact]
        public void TravelInTheCooldownCountsAndTheJobComesAtTheFirstEvaluationAfterIt()
        {
            _settings.SpawnChancePerTrigger = 1;
            _settings.SpawnCooldownTicks = 3000;
            PlayerTravel record = FirstCluster(7, OnA(0));
            long until = record.CooldownUntil;
            Assert.True(until > _table.Now);
            Put(Player(7, OnA(7000)));

            To(960);
            Assert.Equal(960, record.NotedAt);
            Assert.Null(JobOf(7));
            Assert.Equal(0, record.WaitingSince);

            TickUntil(() => JobOf(7) != null, 5000);
            long first = 60 + 900 * ((until - 60 + 899) / 900);
            Assert.Equal(first, _table.Now);
        }

        [Fact]
        public void SwitchingOffAndOnKeepsTheCooldownAndTheLastJob()
        {
            PlayerTravel record = FirstCluster(7, OnA(0));
            long until = record.CooldownUntil;
            Assert.True(until > 0);
            Assert.Equal(1, record.LastJob);

            D.Enabled = false;
            D.Enabled = true;

            Assert.Equal(until, record.CooldownUntil);
            Assert.Equal(1, record.LastJob);
        }

        [Fact]
        public void ALaterLandingBeginsTheCooldownAgain()
        {
            _settings.SpawnChancePerTrigger = 1;
            PlayerTravel record = FirstCluster(7, OnA(0));
            long first = record.CooldownUntil;
            Assert.True(first > _table.Now);

            Put(Player(7, OnA(7000)));
            TickUntil(() => JobOf(7) != null);
            Assert.True(_table.Now >= first);
            EndSpawn(ToSpawning(7));
            Tick();

            Assert.Null(JobOf(7));
            Assert.Equal(_table.Now + 7200, record.CooldownUntil);
        }

        [Fact]
        public void InTheCooldownTheEvaluationEndsBeforeTheArea()
        {
            _settings.MaxClustersPerArea = 0;
            Meet(7);
            PlayerTravel record = Rec(7);
            record.CooldownUntil = 10000;
            Put(Player(7, OnA(0)));

            To(60);

            Assert.True(record.Seen);
            Assert.Null(record.Outcome);
            Assert.Equal(0, record.RetryAt);
        }

        // --- the owner of the spawn --------------------------------------------------------------

        [Theory]
        [InlineData("SPRT", 42L)]
        [InlineData("DEPO", 4711L)]
        public void TheSpawnIsOwnedByTheFounderOfTheThemesFaction(string faction, long founder)
        {
            ThemeDef depot = _content.Theme("Depot", PlanContent.Slot("Hut"));
            depot.Owner = "DEPO";
            _factions.Founders["DEPO"] = 4711;
            depot.Weight = faction == "DEPO" ? 1 : 0;
            _camp.Weight = faction == "SPRT" ? 1 : 0;
            Put(Player(7, OnA(0)));
            To(60);

            PlacementJob job = ToSpawning(7);

            Assert.Equal(faction == "DEPO" ? "T/Depot" : Camp, job.Theme.Key);
            Assert.Equal(founder, SpawnOf(job).Owner);
        }
    }
}
