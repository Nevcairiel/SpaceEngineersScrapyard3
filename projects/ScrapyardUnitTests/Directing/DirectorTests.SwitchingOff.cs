using System.Linq;
using Scrapyard.Engine.Directing;
using Scrapyard.UnitTests.Spawning;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public partial class DirectorTests
    {
        // --- switching off ------------------------------------------------------------------

        [Fact]
        public void SwitchedOffAPlanningJobEndsWithoutDelayASpawningOneFinishesAndTheAttemptStaysOpen()
        {
            _settings.MaxSpawnsInFlight = 2;
            Put(Player(1, OnA(0)));
            To(60);
            PlacementJob spawning = ToSpawning(1);

            Put(Player(2, OnA(-30000)));
            To(120);
            PlacementJob planning = JobOf(2);
            Tick(1);
            Assert.Equal(PlacementState.Running, planning.State);
            Assert.False(planning.Spawning);
            Assert.NotNull(planning.Theme);
            int lines = _log.Count;

            D.Enabled = false;

            Assert.False(D.Enabled);
            Assert.Equal(new[] { spawning }, D.Jobs);
            Assert.Equal(PlacementState.Failed, planning.State);
            PlayerTravel second = Rec(2);
            Assert.False(HasJob(second.Id));
            Assert.Equal(0, second.RetryAt);
            Assert.True(second.Open);
            Assert.Equal(planning.Failure, second.Outcome);
            Assert.Equal("the director was switched off", second.Outcome);
            Assert.Equal(1, D.Themes[Camp].Attempts);
            Assert.Equal(0, D.Themes[Camp].Spawned);
            Assert.Equal(new[]
            {
                "Scrapyard: director: job 2 for player 2: failed: the director was switched off",
                "Scrapyard: director: T/Camp session anchors 0, completed attempts 1",
            }, _log.Skip(lines));

            // Off: no player is read, no record made, no job started; the spawning job finishes.
            _settings.SpawnChancePerTrigger = 0;
            Put(Player(3, OnA(30000)));
            To(300);
            Assert.Null(Rec(3));
            Assert.Equal(new[] { spawning }, D.Jobs);

            // The landing while off finds the player where they are then.
            Put(Player(1, OnA(777)));
            EndSpawn(spawning);
            Tick();
            Assert.Empty(D.Jobs);
            Assert.True(Rec(1).FirstUsed);
            Assert.Equal(OnA(777), Rec(1).Point);
            Assert.Equal(2, D.Themes[Camp].Attempts);
            Assert.Equal(1, D.Themes[Camp].Spawned);

            // On again: the open attempt is tried at the player's next evaluation, without a roll.
            D.Enabled = true;
            To(1019);
            Assert.Null(JobOf(2));
            Tick();
            Assert.NotNull(JobOf(2));
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void SettingEnabledToTheValueItHasDoesNothing()
        {
            Put(Player(1, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(1);
            int lines = _log.Count;

            D.Enabled = true;
            Assert.Same(job, JobOf(1));
            Assert.Equal(lines, _log.Count);

            D.Enabled = false;
            Assert.Same(job, JobOf(1));

            // Its callback comes while off. Setting off again does not take it out: the next
            // update does.
            EndSpawn(job);
            Assert.Equal(PlacementState.Spawned, job.State);
            D.Enabled = false;
            Assert.Same(job, JobOf(1));
            Assert.True(HasJob(1));
            Assert.False(Rec(1).FirstUsed);

            Tick();
            Assert.Empty(D.Jobs);
            Assert.True(Rec(1).FirstUsed);
            Assert.False(D.Enabled);
            Assert.Equal(0, Errors());
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void SwitchingOffTakesAJobThatHasEndedOutWithItsOwnOutcome(bool spawns)
        {
            if (!spawns)
                _factory.Fails("Hut", "it broke");
            Put(Player(7, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(7);
            EndSpawn(job);

            D.Enabled = false;

            Assert.Empty(D.Jobs);
            PlayerTravel record = Rec(7);
            Assert.False(HasJob(record.Id));
            Assert.Equal(1, D.Themes[Camp].Attempts);
            if (spawns)
            {
                Assert.True(record.FirstUsed);
                Assert.False(record.Open);
                Assert.StartsWith("spawned the theme 'T/Camp' as cluster ", record.Outcome);
                Assert.Equal(0, record.RetryAt);
            }
            else
            {
                Assert.Equal(PlacementState.Failed, job.State);
                Assert.False(record.FirstUsed);
                Assert.True(record.Open);
                Assert.Equal(job.Failure, record.Outcome);
                Assert.NotEqual("the director was switched off", record.Outcome);
                Assert.Equal(_table.Now + 3600, record.RetryAt);
            }

            Assert.Equal(0, Errors());
        }

        [Fact]
        public void SwitchingOffAndOnKeepsTheTravelPointAndAPendingRetry()
        {
            // About what follows a landing, not the cooldown it begins.
            _settings.SpawnCooldownTicks = 0;
            _settings.SpawnChancePerTrigger = 1;
            PlayerTravel record = FirstCluster(7, OnA(0));
            Put(Player(7, OnA(6500)));
            TickUntil(() => JobOf(7) != null, 900);
            _factory.Fails("Hut", "it broke");
            EndSpawn(ToSpawning(7));
            Tick();
            long failedAt = _table.Now;
            Assert.Null(JobOf(7));
            Assert.Equal(failedAt + 3600, record.RetryAt);
            Assert.True(record.HasPoint);
            Assert.Equal(OnA(0), record.Point);
            Assert.True(record.Open);
            Assert.True(record.FirstUsed);
            string before = RecordsText();

            D.Enabled = false;
            To(failedAt + 1000);
            D.Enabled = true;

            Assert.Equal(before, RecordsText());

            // The retry comes at the first evaluation at or after its tick: the first run after
            // switching on evaluates, and every 900 ticks from there.
            _factory = new FakePieceFactory();
            long expected = (_table.Now / 60 + 1) * 60;
            while (expected < failedAt + 3600)
                expected += 900;
            TickUntil(() => JobOf(7) != null, 5000);
            Assert.Equal(expected, _table.Now);
            Assert.Equal(0, Errors());
        }
    }
}
