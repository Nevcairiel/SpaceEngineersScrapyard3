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
        // --- the best of several sites -----------------------------------------------------------

        /// <summary>Smooth ground in rings around points, and teeth no hut stands on everywhere else.</summary>
        private sealed class RingsTerrain : FakeTerrain
        {
            private struct Ring
            {
                public Vector3D Centre;
                public double From, To;
            }

            private readonly SphereTerrain _ball = new SphereTerrain(Centre, Radius);
            private readonly List<Ring> _rings = new List<Ring>();

            /// <summary>Called with every point asked for, before it is answered.</summary>
            public Action<Vector3D> Before;

            public RingsTerrain Clear(Vector3D centre, double from, double to)
            {
                _rings.Add(new Ring { Centre = centre, From = from, To = to });
                return this;
            }

            public override Vector3D UpAt(Vector3D point)
            {
                return _ball.UpAt(point);
            }

            protected override Vector3D Surface(Vector3D point)
            {
                if (Before != null)
                    Before(point);
                Vector3D surface = _ball.SurfaceAt(point);
                foreach (Ring ring in _rings)
                {
                    double distance = Vector3D.Distance(surface, ring.Centre);
                    if (distance >= ring.From && distance <= ring.To)
                        return surface;
                }

                double tooth = Vector3D.Distance(surface, From) / 4;
                return surface + _ball.UpAt(surface) * (3 * (tooth - Math.Floor(tooth)));
            }
        }

        // How far the ground is smooth around a site at which so many of the hamlet's pieces stand.
        private static readonly double[] SmoothFor = { 0, 12, 50, 90, 140 };

        // A hut and three more, each in a ring of its own further out.
        private ThemeDef Hamlet()
        {
            ThemeDef theme = _content.Theme("Hamlet", PlanContent.Slot("Hut"), PlanContent.Slot("Hut", PlanContent.Scatter(20, 25)),
                PlanContent.Slot("Hut", PlanContent.Scatter(60, 65)), PlanContent.Slot("Hut", PlanContent.Scatter(100, 105)));
            theme.Owner = "SPRT";
            return theme;
        }

        /// <summary>The first candidates of a job with this theme, on the smooth ball.</summary>
        private static List<Vector3D> CandidatesWith(Func<PlacementJobTests, ThemeDef> theme, int count)
        {
            var tests = new PlacementJobTests();
            theme(tests);
            tests._settings.MaxCandidatesPerJob = count;
            FakeCheck all = tests.Check("all", c => "no");
            ToSpawn(tests.Job());
            List<Vector3D> sites = all.Asked.Select(c => c.Centre).ToList();
            Assert.Equal(count, sites.Count);
            for (int i = 0; i < count; i++)
            {
                for (int j = 0; j < i; j++)
                    Assert.True(Vector3D.Distance(sites[i], sites[j]) > 500, "two candidates share their ground");
            }

            return sites;
        }

        /// <summary>Ground on which so many of the hamlet's four pieces stand at each candidate in turn. 0: not even the first.</summary>
        private static RingsTerrain Standing(List<Vector3D> sites, params int[] pieces)
        {
            var terrain = new RingsTerrain();
            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i] > 0)
                    terrain.Clear(sites[i], 0, SmoothFor[pieces[i]]);
            }

            return terrain;
        }

        private static List<Vector3D> HamletSites(int count = 6)
        {
            return CandidatesWith(t => t.Hamlet(), count);
        }

        private void SpawnedAt(PlacementJob job, Vector3D site, int pieces, int candidates)
        {
            Assert.True(job.Spawning);
            ClusterPlan plan = _spawned.Single();
            Assert.True(Vector3D.Distance(site, plan.Site) < 1e-6);
            Assert.Equal(pieces, plan.Pieces.Count);
            Assert.Equal(candidates, job.Candidates);
            Reservation reservation = _reservations.All.Single();
            Assert.Equal(plan.Centre, reservation.Centre);
            Assert.Equal(PlanExtent.Of(plan), reservation.Radius);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(0)]
        [InlineData(-1)]
        public void WithOnePlanOrLessAJobTakesItsFirstSiteWithItsHoles(int plans)
        {
            ThemeDef hamlet = Hamlet();
            List<Vector3D> sites = HamletSites();
            _settings.PlansPerJob = plans;
            foreach (int budget in new[] { 1, 50, 10000 })
            {
                _spawned.Clear();
                _log.Clear();
                _terrain = Standing(sites, 2, 4, 4, 4);
                PlacementJob job = Job();
                List<string> steps = Steps(job, budget);

                SpawnedAt(job, sites[0], 2, 1);
                Assert.Equal(2, _spawned[0].Dropped.Count);
                Assert.DoesNotContain(_log, line => line.Contains("earlier rejections"));
                Assert.Equal(Reference(hamlet, 5, budget, Standing(sites, 2, 4, 4, 4)), steps);
            }
        }

        [Fact]
        public void TheStepsOfAJobThatKeepsPlansAreThoseOfTheReference()
        {
            ThemeDef hamlet = Hamlet();
            List<Vector3D> sites = HamletSites();
            var grounds = new[]
            {
                new[] { 2, 3, 4, 1 },
                new[] { 2, 0, 4, 1 },
                new[] { 1, 2, 3, 2, 3, 3 },
                new[] { 3, 0, 0, 3, 0, 1 },
            };
            int kept = 0, several = 0;
            foreach (int[] ground in grounds)
            {
                foreach (int plans in new[] { 2, 4 })
                {
                    foreach (int budget in new[] { 1, 7, 50, 500, 10000 })
                    {
                        _settings.PlansPerJob = plans;
                        _terrain = Standing(sites, ground);
                        PlacementJob job = Job();
                        List<string> steps = Steps(job, budget);

                        Assert.True(job.Spawning);
                        Assert.Equal(Reference(hamlet, 5, budget, Standing(sites, ground)), steps);
                        if (job.Candidates > 1)
                            kept++;
                        if (steps.Count > 1)
                            several++;
                    }
                }
            }

            Assert.Equal(40, kept);
            Assert.True(several >= 24);
        }

        [Fact]
        public void ACompletePlanIsSpawnedAtOnce()
        {
            Hamlet();
            List<Vector3D> sites = HamletSites();
            _terrain = Standing(sites, 4, 4, 4, 4);
            PlacementJob job = Job();

            ToSpawn(job);

            SpawnedAt(job, sites[0], 4, 1);
        }

        [Fact]
        public void APlanWithAHoleIsKeptAndACompleteOneSpawned()
        {
            Hamlet();
            List<Vector3D> sites = HamletSites();
            _terrain = Standing(sites, 3, 4, 4, 4);
            PlacementJob job = Job();

            ToSpawn(job);

            SpawnedAt(job, sites[1], 4, 2);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void OfFourWithHolesTheOneWithTheMostPiecesIsSpawned(int best)
        {
            Hamlet();
            List<Vector3D> sites = HamletSites();
            int[] pieces = { 2, 1, 2, 1, 4 };
            pieces[best] = 3;
            _terrain = Standing(sites, pieces);
            FakeCheck check = Check("players");
            PlacementJob job = Job();

            ToSpawn(job);

            SpawnedAt(job, sites[best], 3, 4);
            Assert.Equal(4, check.AtCandidates.Count());
            SiteCandidate last = check.Asked.Single(c => c.Plan != null);
            Assert.Same(_spawned[0], last.Plan);
            Assert.Equal(_spawned[0].Centre, last.Centre);
        }

        [Fact]
        public void OfEqualsTheFirstIsSpawned()
        {
            Hamlet();
            List<Vector3D> sites = HamletSites();
            _terrain = Standing(sites, 1, 3, 3, 3);
            PlacementJob job = Job();

            ToSpawn(job);

            SpawnedAt(job, sites[1], 3, 4);
        }

        // A hut, a barn that has two huts of its own, and two huts far out.
        private ThemeDef Farm()
        {
            _content.Structure("Barn", PlanBuilder.Box(10, 4, 10).Static().Limits(20, 0.5f), PlanContent.Slot("Hut", PlanContent.Scatter(2, 6), 2, 2));
            ThemeDef theme = _content.Theme("Farm", PlanContent.Slot("Hut"), PlanContent.Slot("Barn", PlanContent.Scatter(60, 65)),
                PlanContent.Slot("Hut", PlanContent.Scatter(200, 205), 2, 2));
            theme.Owner = "SPRT";
            return theme;
        }

        [Fact]
        public void APieceThatWasNeverTriedCountsAsMissing()
        {
            Farm();
            List<Vector3D> sites = CandidatesWith(t => t.Farm(), 2);
            _settings.PlansPerJob = 2;

            // At the first site only the barn is dropped, but the huts it would have had are missing too.
            _terrain = new RingsTerrain().Clear(sites[0], 0, 12).Clear(sites[0], 190, 250).Clear(sites[1], 0, 130);
            var made = new List<ClusterPlan>();
            foreach (Vector3D site in sites)
            {
                var plan = new PlanJob(ClusterRoll.Roll(_content.Registry, _content.Registry.Themes.Values.Single(), PlanContent.EarthLike, 5), _terrain, site);
                Assert.Equal(PlanState.Planned, plan.Step(int.MaxValue));
                made.Add(plan.Plan);
            }

            Assert.Equal(new[] { 1, 2 }, made.Select(p => p.Dropped.Count));
            PlacementJob job = Job();

            ToSpawn(job);

            SpawnedAt(job, sites[1], 4, 2);
        }

        [Fact]
        public void SitesWithoutAPlanAreNotCounted()
        {
            Hamlet();
            List<Vector3D> sites = HamletSites(8);

            // The ground refuses the second and the fifth, a check the third.
            _terrain = Standing(sites, 1, 0, 4, 2, 0, 1, 3, 4);
            Check("players", c => Vector3D.Distance(c.Centre, sites[2]) < 1 ? "too close" : null);
            PlacementJob job = Job();

            ToSpawn(job);

            SpawnedAt(job, sites[6], 3, 7);
            Assert.Contains("Scrapyard: director: job 3 for player 7: earlier rejections: players 1, the ground 2, less complete 3", _log);
        }

        [Theory]
        [InlineData(1, 0, 2)]
        [InlineData(3, 1, 3)]
        public void WhenTheCandidatesRunOutTheKeptPlanIsSpawned(int candidates, int best, int pieces)
        {
            Hamlet();
            List<Vector3D> sites = HamletSites();
            _settings.MaxCandidatesPerJob = candidates;
            foreach (int budget in new[] { 1, 10000 })
            {
                _spawned.Clear();
                _terrain = Standing(sites, 2, 3, 0, 4);
                PlacementJob job = Job();

                ToSpawn(job, budget);

                SpawnedAt(job, sites[best], pieces, candidates);
            }
        }

        [Fact]
        public void ThePlanThatIsRefusedAtTheEndFailsTheJob()
        {
            Hamlet();
            List<Vector3D> sites = HamletSites();
            _terrain = Standing(sites, 1, 3, 2, 1);
            FakeCheck check = Check("players", c => c.Plan != null && c.Plan.Pieces.Count == 3 ? "too close" : null);
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("the site was no longer free before the spawn: players: too close", job.Failure);
            Assert.Single(check.Asked, c => c.Plan != null);
            Assert.Empty(_spawned);
            Assert.Empty(_reservations.All);
        }

        [Fact]
        public void BetweenAKeptPlanAndTheNextCandidateNothingIsReserved()
        {
            Hamlet();
            List<Vector3D> sites = HamletSites();
            _terrain = Standing(sites, 3, 2, 1, 2);
            var reserved = new List<int>();
            Check("clusters", c =>
            {
                reserved.Add(_reservations.All.Count);
                return null;
            });
            PlacementJob job = Job();

            ToSpawn(job);

            // The last is the check of the plan, whose site is reserved by then.
            Assert.Equal(new[] { 0, 0, 0, 0, 1 }, reserved);
            SpawnedAt(job, sites[0], 3, 4);
            EndSpawn();
            Assert.Empty(_reservations.All);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ACancelWithAPlanKeptSpawnsNothing(bool fromTheTerrain)
        {
            Hamlet();
            List<Vector3D> sites = HamletSites();
            RingsTerrain terrain = Standing(sites, 3, 3, 3, 3);
            _terrain = terrain;
            PlacementJob job = null;
            if (fromTheTerrain)
            {
                // At a piece of the second site's plan.
                terrain.Before = point =>
                {
                    double distance = Vector3D.Distance(Centre + Vector3D.Normalize(point - Centre) * Radius, sites[1]);
                    if (distance > 20 && distance < 200)
                        job.Cancel("enough");
                };
            }

            Check("players", c =>
            {
                if (!fromTheTerrain && job.Candidates == 2)
                    job.Cancel("enough");
                return null;
            });
            job = Job();

            ToSpawn(job);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("enough", job.Failure);
            Assert.Equal(2, job.Candidates);
            Assert.Empty(_spawned);
            Assert.Empty(_reservations.All);
        }

        [Fact]
        public void AnErrorWithAPlanKeptFailsTheJob()
        {
            Hamlet();
            _terrain = Standing(HamletSites(), 3, 3, 3, 3);
            PlacementJob job = null;
            Check("players", c =>
            {
                if (job.Candidates == 2)
                    throw new InvalidOperationException("the check throws");
                return null;
            });
            job = Job();

            ToSpawn(job);

            AssertFailedUnexpectedly(job, "the check throws");
            Assert.Empty(_spawned);
        }

        [Fact]
        public void ABudgetOfOneGivesTheSamePlanAsTenThousandWhenPlansAreKept()
        {
            Hamlet();
            List<Vector3D> sites = HamletSites();
            foreach (int budget in new[] { 1, 0, 10000 })
            {
                _terrain = Standing(sites, 1, 0, 3, 2, 3);
                PlacementJob job = Job();
                ToSpawn(job, budget);
                Assert.Equal(5, job.Candidates);
                Assert.Equal(_spawned.Last().Centre, _reservations.All.Single().Centre);
            }

            Assert.True(Vector3D.Distance(sites[2], _spawned[0].Site) < 1e-6);
            foreach (ClusterPlan plan in _spawned)
            {
                Assert.Equal(_spawned[0].Site, plan.Site);
                Assert.Equal(_spawned[0].Pieces.Select(p => p.World), plan.Pieces.Select(p => p.World));
            }
        }

        [Theory]
        [InlineData(new[] { 0, 4 }, "the ground 1")]
        [InlineData(new[] { 3, 4 }, "the ground 0, less complete 1")]
        [InlineData(new[] { 3, 1, 0, 2, 1 }, "the ground 1, less complete 3")]
        public void TheLogCountsTheLessCompleteSites(int[] pieces, string counts)
        {
            Hamlet();
            _terrain = Standing(HamletSites(), pieces);
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(new[]
            {
                "Scrapyard: director: job 3 for player 7: the theme 'T/Hamlet' with seed 5",
                "Scrapyard: director: job 3 for player 7: earlier rejections: " + counts,
                "Scrapyard: director: job 3 for player 7: spawning the theme 'T/Hamlet' with seed 5 at " + G17(_spawned[0].Site),
            }, _log);
        }
    }
}
