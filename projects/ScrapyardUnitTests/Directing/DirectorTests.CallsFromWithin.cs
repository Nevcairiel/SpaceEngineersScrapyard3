using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Directing;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public partial class DirectorTests
    {
        // --- calls from within ------------------------------------------------------------------

        private const string ThemeLine = "the theme 'T/Camp' with seed";

        [Fact]
        public void SwitchingOffFromWithinAJobsStepTakesItOutOnce()
        {
            Put(Player(7, OnA(0)));
            To(60);
            PlacementJob job = JobOf(7);
            _onLine = line =>
            {
                if (line.Contains(ThemeLine))
                    D.Enabled = false;
            };

            Tick();

            Assert.Empty(D.Jobs);
            Assert.Equal(PlacementState.Failed, job.State);
            PlayerTravel record = Rec(7);
            Assert.False(HasJob(record.Id));
            Assert.True(record.Open);
            Assert.Equal(0, record.RetryAt);
            Assert.Equal("the director was switched off", record.Outcome);
            Assert.Equal(1, D.Themes[Camp].Attempts);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void UnloadingFromWithinTheJobsPartStartsNoRunAfterIt()
        {
            _settings.MaxSpawnsInFlight = 2;
            Put(Player(1, OnA(0)));
            To(60);
            PlacementJob job = JobOf(1);

            // Not stepped before the next run's tick.
            To(119, 0);
            Assert.Null(job.Theme);
            Put(Player(2, OnA(-30000)));
            int lines = -1;
            _onLine = line =>
            {
                if (!line.Contains(ThemeLine))
                    return;
                lines = _log.Count;
                D.Unload();
            };

            Tick();

            // The job's step went on, and nothing of it was written.
            Assert.Equal(lines, _log.Count);
            Assert.Equal(120, _table.Now);
            Assert.NotNull(job.Theme);
            Assert.Empty(D.Jobs);
            Assert.Null(Rec(2));

            // The step went on to its spawn, which started nothing.
            Assert.Empty(_spawns);
            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("the spawn was not started: no spawn job was given", job.Failure);
        }

        [Theory]
        [InlineData("unload")]
        [InlineData("switch off")]
        public void UnloadingOrSwitchingOffFromWithinAnEvaluationMakesNoJobAndEndsTheRun(string how)
        {
            _settings.MaxSpawnsInFlight = 2;
            var master = new CountingRandom(3);
            _master = master;
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            _terrainA.OnSurface = point =>
            {
                if (point != OnA(0))
                    return;
                if (how == "unload")
                    D.Unload();
                else
                    D.Enabled = false;
            };

            To(60);

            Assert.Empty(D.Jobs);
            Assert.False(HasJob(1));
            Assert.True(Rec(1).Seen);
            Assert.False(Rec(2).Seen);
            Assert.Empty(_spawns);

            // Ended right after the ground was asked: no delay, no roll, no attempt opened.
            Assert.False(Rec(1).Open);
            Assert.Equal(0, Rec(1).RetryAt);
            Assert.Null(Rec(1).Outcome);
            Assert.Equal(0, master.Draws);
            Assert.Equal(0, Errors());

            // The run ended there: player 2 was not looked at.
            Assert.Equal(0, Rec(2).EvaluateAt);
            Assert.Equal(new long[] { 1 }, _world.PlanetsAsked);
        }

        [Fact]
        public void SwitchingOffFromWithinThePlanetsCallNotesNothing()
        {
            Put(Player(1, OnA(0)));
            _world.OnPlanet = () => D.Enabled = false;

            To(60);

            Assert.False(Rec(1).Seen);
            Assert.Empty(_terrainA.Asked);
            Assert.Empty(D.Jobs);
        }

        [Fact]
        public void SwitchingOffFromWithinTheRollMakesNoJob()
        {
            _settings.SpawnChancePerTrigger = 1;
            var master = new CountingRandom(3);
            _master = master;
            master.OnDouble = () => D.Enabled = false;
            Meet(1);
            Known(Rec(1), OnA(10000), 1);
            Put(Player(1, OnA(0)));

            To(60);

            Assert.Equal(1, master.Draws);
            Assert.Empty(D.Jobs);
            Assert.False(HasJob(1));
            Assert.Empty(_spawns);
        }

        [Fact]
        public void UnloadingFromWithinAStepStepsNoOtherJob()
        {
            _settings.MaxSpawnsInFlight = 2;
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            To(60);
            PlacementJob first = JobOf(1), second = JobOf(2);
            _onLine = line =>
            {
                if (line.Contains("job 1 for player 1: " + ThemeLine))
                    D.Unload();
            };

            Tick();

            Assert.NotNull(first.Theme);
            Assert.Null(second.Theme);
            Assert.Equal(0, second.Candidates);
        }

        [Fact]
        public void UnloadingFromWithinASwitchOffCancelsNoOtherJob()
        {
            _settings.MaxSpawnsInFlight = 2;
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            To(60);
            PlacementJob first = JobOf(1), second = JobOf(2);
            _onLine = line =>
            {
                if (line.Contains("job 1 for player 1: failed: "))
                    D.Unload();
            };

            D.Enabled = false;

            Assert.Equal(PlacementState.Failed, first.State);
            Assert.Equal(PlacementState.Running, second.State);
            Assert.Empty(D.Jobs);
        }

        [Fact]
        public void AJobThatEndsInItsStepLeavesTheNextJobItsStepInTheSameUpdate()
        {
            _settings.MaxSpawnsInFlight = 2;
            _settings.MaxCandidatesPerJob = 1;
            _gameChecks.Add(new FakeCheck("grids", c => c.Player == 1 ? "a grid" : null));
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            To(60);
            PlacementJob first = JobOf(1), second = JobOf(2);

            Tick();

            Assert.Equal(PlacementState.Failed, first.State);
            Assert.Same(second, D.Jobs.Single());
            Assert.NotNull(second.Theme);
        }

        [Fact]
        public void SwitchingOffFromWithinASwitchOffCancelsEveryJobWithoutAnError()
        {
            _settings.MaxSpawnsInFlight = 3;
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            Put(Player(3, OnA(30000)));
            To(60);
            List<PlacementJob> jobs = D.Jobs.ToList();
            Assert.Equal(3, jobs.Count);
            _onLine = line =>
            {
                if (!line.Contains("job 1 for player 1: failed: "))
                    return;
                D.Enabled = true;
                D.Enabled = false;
            };

            D.Enabled = false;

            Assert.Equal(0, Errors());
            Assert.Empty(D.Jobs);
            Assert.All(jobs, job => Assert.Equal(PlacementState.Failed, job.State));
            foreach (long id in new long[] { 1, 2, 3 })
            {
                Assert.Equal("the director was switched off", Rec(id).Outcome);
                Assert.Equal(0, Rec(id).RetryAt);
                Assert.True(Rec(id).Open);
            }
        }

        [Fact]
        public void ACallFromWithinAnUpdateKeepsItToOneErrorLine()
        {
            Put(Player(1, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(1);
            To((_table.Now / 60 + 1) * 60 - 1);
            EndSpawn(job);
            _world.PlayersThrow = new InvalidOperationException("the world throws");
            _onLine = line =>
            {
                if (!line.StartsWith("Scrapyard: error:", StringComparison.Ordinal))
                    return;
                D.Enabled = false;
                D.Enabled = true;
            };

            // The landing can't find the player, then the run can't read the players.
            Tick();

            Assert.Equal(0, _table.Now % 60);
            Assert.Empty(D.Jobs);
            Assert.Equal(1, Errors());
            Assert.StartsWith("Scrapyard: error: director: finding player 1 for the landing of job 1 failed: ", _log.Single(line => line.StartsWith("Scrapyard: error:", StringComparison.Ordinal)));
        }

        // --- an update from within ---------------------------------------------------------------

        [Fact]
        public void AnUpdateFromWithinTheTerrainDoesNothing()
        {
            _settings.MaxSpawnsInFlight = 2;
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            Put(Player(9, OnA(60000)));
            To(60);
            Assert.Equal(60, Rec(9).WaitingSince);
            PlacementJob first = JobOf(1), second = JobOf(2);
            TickUntil(() => first.Spawning && second.Spawning, 100);
            EndSpawn(first);
            EndSpawn(second);
            // What the update from within returned, asserted outside: the director catches what
            // throws in an evaluation, an assertion's failure too.
            int nested = 0;
            int returned = -1;
            _terrainA.OnSurface = point =>
            {
                if (point != OnA(60000) || nested > 0)
                    return;
                nested++;
                returned = D.Update(10000);
            };

            To(120);

            Assert.Equal(1, nested);
            Assert.Equal(0, returned);
            Assert.Equal(1, D.Jobs.Count(j => j.Player == 9));
            Assert.True(D.Jobs.Count <= 2);
        }

        [Fact]
        public void AnUpdateFromWithinTheRollDoesNothing()
        {
            _settings.SpawnChancePerTrigger = 1;
            var master = new CountingRandom(3);
            _master = master;
            Meet(1, 2);
            Known(Rec(2), OnA(-40000), 1);
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            To(60);
            Assert.Equal(60, Rec(2).WaitingSince);
            EndSpawn(ToSpawning(1));
            // Asserted outside, as above.
            int nested = 0;
            int returned = -1;
            master.OnDouble = () =>
            {
                if (nested > 0)
                    return;
                nested++;
                returned = D.Update(10000);
            };

            To(120);

            Assert.Equal(1, nested);
            Assert.Equal(0, returned);
            Assert.Equal(2, D.Jobs.Single().Player);
        }
    }
}
