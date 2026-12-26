using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public partial class PlacementJobTests
    {
        // --- the budget of a step ----------------------------------------------------------------

        [Fact]
        public void ABudgetOfOneSampleAStepGivesTheSameSiteAsTenThousand()
        {
            Camp("Camp", 1);
            Camp("Depot", 2);
            Camp("Yard", 3);
            List<Vector3D> learnt = CandidatesOf(5, 3);

            var sites = new List<ClusterPlan>();
            var themes = new List<ThemeDef>();
            foreach (int budget in new[] { 1, 0, -5, 10000 })
            {
                _terrain = new RidgeTerrain(new SphereTerrain(Centre, Radius), learnt[2], 100, 3, 4);
                PlacementJob job = Job();
                ToSpawn(job, budget);

                Assert.True(job.Spawning);
                Assert.Equal(3, job.Candidates);
                sites.Add(_spawned.Last());
                themes.Add(job.Theme);
            }

            Assert.Equal(learnt[2], sites[0].Site);
            for (int i = 1; i < sites.Count; i++)
            {
                Assert.Same(themes[0], themes[i]);
                Assert.Equal(sites[0].Site, sites[i].Site);
                Assert.Equal(sites[0].Centre, sites[i].Centre);
                Assert.True(sites[0].Pieces[0].World == sites[i].Pieces[0].World);
            }
        }

        [Fact]
        public void WhenEverySpotTakesASampleTheWorkAStepReturnsIsTheTerrainsCalls()
        {
            // The camp's every candidate and spot takes a sample, so the work, which counts
            // a spot without one as 1, comes to the samples; Samples counts them all along.
            Camp();
            List<Vector3D> learnt = CandidatesOf(5, 3);
            foreach (int budget in new[] { 1, 7, 10000 })
            {
                var terrain = new RidgeTerrain(new SphereTerrain(Centre, Radius), learnt[2], 100, 3, 4);
                _terrain = terrain;
                PlacementJob job = Job();

                // A step returns 1 at least for any work it did.
                for (int i = 0; i < 100000 && !job.Spawning; i++)
                {
                    int before = terrain.Calls;
                    int work = job.Step(budget);
                    Assert.Equal(Math.Max(terrain.Calls - before, 1), work);
                    Assert.Equal(terrain.Calls, job.Samples);
                }

                Assert.True(job.Spawning);
            }
        }

        [Fact]
        public void ACandidateRefusedByACheckCostsOneSample()
        {
            Camp();
            Check("players", c => "no");
            PlacementJob job = Job();

            Assert.Equal(4, job.Step(10000));
            Assert.Equal(4, job.Candidates);
            Assert.Equal(4, _terrain.Calls);
        }

        [Fact]
        public void NoMoreThanCandidatesPerTickAreRefusedInOneStep()
        {
            Camp();
            _settings.CandidatesPerTick = 3;
            Check("players", c => "no");
            PlacementJob job = Job();

            job.Step(10000);
            Assert.Equal(3, job.Candidates);
            job.Step(10000);
            Assert.Equal(6, job.Candidates);
        }

        [Fact]
        public void ABudgetOfOneRefusesOneCandidateAStep()
        {
            Camp();
            Check("players", c => "no");
            PlacementJob job = Job();

            Assert.Equal(1, job.Step(1));
            Assert.Equal(1, job.Candidates);
        }

        [Fact]
        public void StepTakesNothingWhileItSpawnsAndAfterTheEnd()
        {
            Camp();
            PlacementJob job = Job();
            ToSpawn(job);
            int calls = _terrain.Calls;

            Assert.Equal(0, job.Step(10000));

            EndSpawn();
            Assert.Equal(0, job.Step(10000));
            Assert.Equal(calls, _terrain.Calls);
        }

        [Fact]
        public void NoCandidatesPerTickStillRefusesOneAStep()
        {
            Camp();
            _settings.CandidatesPerTick = 0;
            Check("players", c => "no");
            PlacementJob job = Job();

            job.Step(10000);
            Assert.Equal(1, job.Candidates);
            job.Step(10000);
            Assert.Equal(2, job.Candidates);
        }

        [Fact]
        public void ABudgetOfIntMinValueIsABudgetOfZero()
        {
            Camp();
            List<Vector3D> learnt = CandidatesOf(5, 3);
            var steps = new List<int>[2];
            int[] budgets = { 0, int.MinValue };
            for (int b = 0; b < 2; b++)
            {
                _terrain = new RidgeTerrain(new SphereTerrain(Centre, Radius), learnt[2], 100, 3, 4);
                PlacementJob job = Job();
                steps[b] = new List<int>();
                for (int i = 0; i < 100000 && !job.Spawning; i++)
                    steps[b].Add(job.Step(budgets[b]));
                Assert.True(job.Spawning);
            }

            Assert.Equal(steps[0], steps[1]);
            Assert.True(steps[0].Count > 3);
        }

        // --- the work a step counts --------------------------------------------------------------

        /// <summary>
        /// What the job's steps should give, worked out here from PlanJob stepped in one call
        /// with the rest of the budget, for a job without checks: per step, the work it
        /// returns, as PlanJob counts it, and the candidates drawn by its end. Stops when a plan is complete, when
        /// as many plans are made as a job compares, or when the candidates are used up.
        /// </summary>
        private List<string> Reference(ThemeDef theme, int seed, int budget, ITerrain terrain)
        {
            var random = new Random(Seeds.Mix(~seed));
            Assert.Same(theme, ThemePick.From(_content.Registry, PlanContent.EarthLike, random, new List<string>()));
            RolledCluster rolled = ClusterRoll.Roll(_content.Registry, theme, PlanContent.EarthLike, seed);
            var steps = new List<string>();
            int candidates = 0, plans = 0;
            PlanJob plan = null;
            while (true)
            {
                int spent = 0, refused = 0;
                bool worked = false, ended = false;
                while (true)
                {
                    if (plan == null)
                    {
                        if (candidates >= _settings.MaxCandidatesPerJob)
                        {
                            ended = true;
                            break;
                        }

                        if (worked && (refused >= _settings.CandidatesPerTick || spent >= budget))
                            break;

                        worked = true;
                        spent++;
                        candidates++;
                        Vector3D point = CandidateRing.Centre(From, Centre, Radius, Heading, _settings.MinSpawnDistance + rolled.RadiusBound, _settings.MaxSpawnDistance, random);
                        plan = new PlanJob(rolled, terrain, terrain.SurfaceAt(point));
                    }

                    worked = true;
                    int before = plan.Cost;
                    PlanState state = plan.Step(budget - spent);
                    spent += plan.Cost - before;
                    if (state == PlanState.Running)
                        break;
                    if (state == PlanState.Planned && (plan.Plan.Dropped.Count == 0 || ++plans >= _settings.PlansPerJob))
                    {
                        ended = true;
                        break;
                    }

                    plan = null;
                }

                steps.Add(Math.Max(spent, 1) + " " + candidates);
                if (ended)
                    return steps;
            }
        }

        private List<string> Steps(PlacementJob job, int budget)
        {
            var steps = new List<string>();
            for (int i = 0; i < 100000 && job.State == PlacementState.Running && !job.Spawning; i++)
            {
                int samples = job.Step(budget);
                steps.Add(samples + " " + job.Candidates);
            }

            return steps;
        }

        // The most one spot of the junk's plan costs: the hut's, the first.
        private int JunkSpotAtMost(ThemeDef junk)
        {
            var plan = new PlanJob(ClusterRoll.Roll(_content.Registry, junk, PlanContent.EarthLike, 5), new SphereTerrain(Centre, Radius), Centre + Up * Radius);
            plan.Step(1);
            Assert.True(plan.Cost > 1);
            return plan.Cost;
        }

        [Fact]
        public void SpotsWithoutASampleAreWorkAndEndTheStepNearItsBudget()
        {
            ThemeDef junk = JunkTheme.Junk(_content);
            PlacementJob job = Job();

            int work = job.Step(500);

            // The step ends once its work has reached the budget, after the candidate or spot
            // that reached it: a candidate costs 1, and no spot more than the hut's.
            Assert.InRange(work, 500, 500 + JunkSpotAtMost(junk) - 1);
            Assert.Equal(3, job.Candidates);

            // The work is what a PlanJob stepped with the rest of the budget counts, and more
            // than the samples, which are the terrain's calls.
            Assert.Equal(Reference(junk, 5, 500, new SphereTerrain(Centre, Radius))[0], work + " " + job.Candidates);
            Assert.Equal(_terrain.Calls, job.Samples);
            Assert.True(work > job.Samples + 2 * 199);
        }

        [Fact]
        public void ABudgetLeftAfterARejectedPlanStartsTheNextCandidateInTheSameStep()
        {
            ThemeDef camp = Camp();
            Func<ITerrain> ridges = () => new RidgeTerrain(new SphereTerrain(Centre, Radius), Centre + Up * Radius, 0, 3, 4);
            _terrain = (FakeTerrain)ridges();
            PlacementJob job = Job();

            int samples = job.Step(51);

            Assert.Equal(2, job.Candidates);
            Assert.Equal(Reference(camp, 5, 51, ridges())[0], samples + " " + job.Candidates);
        }

        [Fact]
        public void TheStepsAreThoseOfAPlanJobSteppedInOneCall()
        {
            ThemeDef village = Village();
            _settings.MaxCandidatesPerJob = 8;

            // Flat within 6 km of the point under the player, ridges beyond: some plans are
            // rejected, some are made.
            Func<FakeTerrain> terrain = () => new RidgeTerrain(new SphereTerrain(Centre, Radius), Centre + Up * Radius, 6000, 3, 4);
            int rejectedSome = 0, plannedSome = 0;
            foreach (int seed in new[] { 1, 2, 3, 4, 5, 6 })
            {
                foreach (int budget in new[] { 1, 7, 30, 51, 200, 10000 })
                {
                    _terrain = terrain();
                    PlacementJob job = Job(seed: seed);
                    List<string> steps = Steps(job, budget);

                    Assert.Equal(Reference(village, seed, budget, terrain()), steps);
                    if (job.Candidates > 1)
                        rejectedSome++;
                    if (job.Spawning)
                        plannedSome++;
                }
            }

            Assert.True(rejectedSome > 0);
            Assert.True(plannedSome > 0);
        }

        [Fact]
        public void OneStepGoesOnFromARejectedPlanAndPlansTheNextCandidate()
        {
            Camp();
            List<Vector3D> learnt = CandidatesOf(5, 2);
            var terrain = new RidgeTerrain(new SphereTerrain(Centre, Radius), learnt[1], 100, 3, 4) { Asked = new List<Vector3D>() };
            _terrain = terrain;
            PlacementJob job = Job();

            job.Step(10000);

            Assert.True(job.Spawning);
            Assert.Equal(2, job.Candidates);

            // The first candidate's ground, its plan's samples, the second's ground, its plan's.
            Assert.True(Vector3D.Distance(terrain.Asked[0], learnt[0]) < 1e-6);
            int second = terrain.Asked.FindIndex(1, point => Vector3D.Distance(point, learnt[1]) < 1e-6);
            Assert.True(second > 1);
            Assert.True(terrain.Asked.Count > second + 1);
        }
    }
}
