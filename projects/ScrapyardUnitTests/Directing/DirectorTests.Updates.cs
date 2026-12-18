using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.UnitTests.Planning;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public partial class DirectorTests
    {
        // --- who is looked at --------------------------------------------------------------

        [Fact]
        public void EightPlayersAreLookedAtFourARunEachEvery900Ticks()
        {
            for (long id = 1; id <= 8; id++)
                Put(Player(id, OnA(id * 100), safe: true));

            var seen = new Dictionary<long, long>();
            var runs = new List<string>();
            while (_table.Now < 2000)
            {
                Tick();
                var looked = new List<long>();
                foreach (PlayerTravel record in D.Players)
                {
                    long before;
                    if (!seen.TryGetValue(record.Id, out before) || before != record.EvaluateAt)
                        looked.Add(record.Id);
                    seen[record.Id] = record.EvaluateAt;
                }

                if (looked.Count > 0)
                    runs.Add(_table.Now + ": " + string.Join(" ", looked));

                // The first run makes every record but evaluates only four.
                if (_table.Now == 60)
                {
                    Assert.Equal(new long[] { 960, 960, 960, 960, 0, 0, 0, 0 }, D.Players.Select(r => r.EvaluateAt));
                }
            }

            Assert.Equal(new[]
            {
                "60: 1 2 3 4 5 6 7 8", // every record is made in the first run; the first four are evaluated
                "120: 5 6 7 8",
                "960: 1 2 3 4",
                "1020: 5 6 7 8",
                "1860: 1 2 3 4",
                "1920: 5 6 7 8",
            }, runs);
            Assert.Equal(1860 + 900, Rec(1).EvaluateAt);
            Assert.Equal(1920 + 900, Rec(8).EvaluateAt);
        }

        [Fact]
        public void TheOneWhoWaitedLongestIsEvaluatedFirstAndTiesGoByFirstSeen()
        {
            _settings.PlayersPerRun = 2;
            Meet(1, 2, 3, 4);
            Rec(1).EvaluateAt = 50;
            Rec(2).EvaluateAt = 10;
            Rec(3).EvaluateAt = 30;
            Rec(4).EvaluateAt = 10;

            // The world gives them the other way round.
            for (long id = 4; id >= 1; id--)
                Put(Player(id, OnA(id * 20000)));

            To(60);

            // 2 and 4 waited longest; 2 was seen first and gets the one job allowed.
            Assert.Equal(2, D.Jobs.Single().Player);
            Assert.Equal("another placement is in flight", Rec(4).Outcome);
            Assert.Equal(960, Rec(2).EvaluateAt);
            Assert.Equal(960, Rec(4).EvaluateAt);
            Assert.Equal(50, Rec(1).EvaluateAt);
            Assert.Equal(30, Rec(3).EvaluateAt);
            Assert.Equal(new long[] { 1, 2, 3, 4 }, D.Players.Select(r => r.Id));

            To(120);
            Assert.Equal(1020, Rec(1).EvaluateAt);
            Assert.Equal(1020, Rec(3).EvaluateAt);
        }

        [Fact]
        public void TheSameIdentityTwiceFromTheWorldIsTakenOnce()
        {
            _settings.MaxSpawnsInFlight = 5;
            _world.States.Add(Player(7, OnA(0)));
            _world.States.Add(Player(7, OnA(20000)));

            To(60);

            Assert.Single(D.Players);
            Assert.Equal(OnA(0), Rec(7).From);
            Assert.Single(D.Jobs);
            Assert.Equal(0, Errors());
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        public void ARunIntervalBelow1RunsEveryTick(int interval)
        {
            _settings.RunIntervalTicks = interval;
            _settings.EvaluationIntervalTicks = 1;
            Put(Player(7, OnA(0), safe: true));

            Tick();
            Assert.Equal(2, Rec(7).EvaluateAt);
            Tick();
            Assert.Equal(3, Rec(7).EvaluateAt);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void ARunComesAtEachMultipleOfTheInterval()
        {
            _settings.RunIntervalTicks = 7;
            _settings.EvaluationIntervalTicks = 1;
            Put(Player(7, OnA(0), safe: true));

            To(6);
            Assert.Empty(D.Players);
            Tick();
            Assert.Equal(8, Rec(7).EvaluateAt);
            To(13);
            Assert.Equal(8, Rec(7).EvaluateAt);
            Tick();
            Assert.Equal(15, Rec(7).EvaluateAt);
        }

        // --- the jobs part of an update -------------------------------------------------------

        [Fact]
        public void AnEndedJobIsTakenOutWithABudgetOf0AndNoJobIsSteppedThen()
        {
            _settings.MaxSpawnsInFlight = 2;
            Put(Player(1, OnA(0)));
            To(60);
            PlacementJob spawning = ToSpawning(1);
            Put(Player(2, OnA(-30000)));
            To(120);
            PlacementJob waiting = JobOf(2);
            EndSpawn(spawning);
            int calls = _terrainA.Calls;

            Assert.Equal(0, Tick(0));

            Assert.Equal(new[] { waiting }, D.Jobs);
            Assert.True(Rec(1).FirstUsed);
            Assert.False(HasJob(1));
            Assert.Null(waiting.Theme);
            Assert.Equal(calls, _terrainA.Calls);

            Assert.Equal(0, Tick(-5));
            Assert.Null(waiting.Theme);

            Assert.True(Tick(1) >= 1);
            Assert.NotNull(waiting.Theme);
        }

        [Fact]
        public void AJobIsNotSteppedWhenTheEarlierOnesTookTheBudgetAndTheUpdateReturnsWhatTheStepsTook()
        {
            // One on each planet, so that each job's samples are its own terrain's calls.
            _settings.MaxSpawnsInFlight = 2;
            Put(Player(1, OnA(0)));
            Put(Player(2, OnB(0), planet: 2));
            To(60);
            PlacementJob first = JobOf(1), second = JobOf(2);

            int callsA = _terrainA.Calls, callsB = _terrainB.Calls;
            int taken = Tick(1);

            Assert.NotNull(first.Theme);
            Assert.Null(second.Theme);
            Assert.Equal(callsB, _terrainB.Calls);
            Assert.True(_terrainA.Calls - callsA > 1, "the first step took more than the budget of 1");
            Assert.Equal(_terrainA.Calls - callsA, taken);

            // Both stepped: what each step took, a step that took no sample counting 1.
            callsA = _terrainA.Calls;
            callsB = _terrainB.Calls;
            taken = Tick(10000);

            Assert.NotNull(second.Theme);
            Assert.True(_terrainB.Calls - callsB > 1);
            Assert.Equal(Math.Max(_terrainA.Calls - callsA, 1) + Math.Max(_terrainB.Calls - callsB, 1), taken);
        }

        [Fact]
        public void TheGroundSampleOfEachAreaIsInWhatTheUpdateReturns()
        {
            for (int id = 1; id <= 4; id++)
                Put(Player(id, OnA(0)));
            To(59);
            int calls = _terrainA.Calls;

            // The run at 60 counts the area of each of the four; no job is stepped yet.
            int taken = Tick(0);

            Assert.Equal(4, _terrainA.Calls - calls);
            Assert.Equal(4, taken);
        }

        [Fact]
        public void TheUpdateReturnsTheWorkOfItsJobsStepsWithTheirSpotsWithoutASample()
        {
            // The camp is the junk: every plan rejected after 199 spots that take no sample.
            _camp.Weight = 0;
            ThemeDef junk = JunkTheme.Junk(_content);
            junk.Weight = 1;
            Put(Player(1, OnA(0)));
            To(60);
            PlacementJob job = JobOf(1);
            Assert.NotNull(job);
            int calls = _terrainA.Calls;

            int taken = Tick(500);

            // The job's step stops once its work has reached the budget, after the candidate
            // or spot that reached it, of which the hut's is the dearest, at 17 on this
            // ground. The update returns what the step counted, far more than the samples
            // it took.
            Assert.Equal(junk, job.Theme);
            Assert.InRange(taken, 500, 500 + 17 - 1);
            Assert.True(taken > _terrainA.Calls - calls + 2 * 199);
            Assert.Equal(3, job.Candidates);
        }

        // --- the budget of one update ------------------------------------------------------------

        [Fact]
        public void ARunThatIsDueComesAlsoInAnUpdateWhoseJobsTookWork()
        {
            // Player 1's job gets no budget until the update of the next run, in which player 2,
            // on the other planet, is due: each one's samples are their own terrain's calls.
            _settings.MaxSpawnsInFlight = 2;
            Put(Player(1, OnA(0)));
            To(60);
            PlacementJob first = JobOf(1);
            To(119, 0);
            Assert.Null(first.Theme);
            Put(Player(2, OnB(0), planet: 2));
            int callsA = _terrainA.Calls, callsB = _terrainB.Calls;

            int taken = Tick();

            Assert.Equal(120, _table.Now);
            Assert.NotNull(first.Theme);
            Assert.True(_terrainA.Calls - callsA > 1);
            Assert.Equal(120 + 900, Rec(2).EvaluateAt);
            Assert.NotNull(JobOf(2));
            Assert.Equal(1, _terrainB.Calls - callsB);
            Assert.Equal(_terrainA.Calls - callsA + 1, taken);
            Assert.Equal(0, Errors());
        }

        /// <summary>
        /// The camp only on planet A, a junk theme only on planet B, whose plans are rejected
        /// after 199 spots each: a job on B has work for far more than a budget of 600.
        /// </summary>
        private void CampOnAJunkOnB()
        {
            _camp.Conditions = PlanContent.Only("EarthLike");
            ThemeDef junk = JunkTheme.Junk(_content);
            junk.Weight = 1;
            junk.Conditions = PlanContent.Only("Moon");
            _b.Info = PlanContent.Moon;
            _settings.MaxSpawnsInFlight = 2;
        }

        [Fact]
        public void ASecondJobIsSteppedWithWhatTheFirstLeftOfTheBudget()
        {
            const int budget = 600;
            CampOnAJunkOnB();
            Put(Player(1, OnA(0)));
            Put(Player(2, OnB(0), planet: 2));
            To(60);
            PlacementJob first = JobOf(1), second = JobOf(2);
            int callsA = _terrainA.Calls;

            int taken = Tick(budget);

            // The first job planned its camp and spawns, having taken part of the budget: more
            // than the 17 of the dearest spot of a junk plan, so that a step of the second job
            // given the whole budget would end past what the first left.
            Assert.True(first.Spawning);
            int firstWork = _terrainA.Calls - callsA;
            Assert.InRange(firstWork, 18, budget - 20);
            int left = budget - firstWork;

            // The same job alone, with its seed, stepped once with what was left.
            var alone = new DirectorTests();
            alone.CampOnAJunkOnB();
            alone._master = new CountingRandom(1);
            alone._master.Next();
            alone.Put(Player(2, OnB(0), planet: 2));
            alone.To(60);
            PlacementJob reference = alone.JobOf(2);
            Assert.Equal(second.Seed, reference.Seed);
            int referenceWork = alone.Tick(left);

            Assert.Equal(referenceWork, taken - firstWork);
            Assert.Equal(reference.Candidates, second.Candidates);
            Assert.Equal(reference.Samples, second.Samples);
            Assert.True(referenceWork < budget, referenceWork.ToString());
            Assert.Equal(0, Errors());
        }
    }
}
