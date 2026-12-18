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
        // --- a job that spawns ---------------------------------------------------------

        [Fact]
        public void AJobOnSmoothGroundSpawnsAtItsFirstCandidateInTheRing()
        {
            ThemeDef camp = Camp();
            FakeCheck check = Check("players");
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(PlacementState.Running, job.State);
            Assert.True(job.Spawning);
            Assert.Same(_spawnJob, job.Job);
            Assert.Same(camp, job.Theme);
            Assert.Equal(1, job.Candidates);
            Assert.Single(_spawned);
            Assert.Equal(new[] { (long)Founder }, _owners);

            ClusterPlan plan = _spawned[0];
            double along = AlongSurface(plan.Site);
            Assert.InRange(along, _settings.MinSpawnDistance + Bound(camp), _settings.MaxSpawnDistance);
            Assert.Equal(check.AtCandidates.Single().Centre, plan.Site);

            EndSpawn();

            Assert.Equal(PlacementState.Spawned, job.State);
            Assert.False(job.Spawning);
            Assert.Null(job.Failure);
            Assert.Empty(_reservations.All);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void ThePlanGivenToSpawnIsTheOnePlanJobMakesForTheThemeSeedAndSite()
        {
            ThemeDef camp = Camp();
            PlacementJob job = Job(seed: 11);

            ToSpawn(job);

            ClusterPlan plan = _spawned.Single();
            PlanJob again = PlanRun.ToEnd(ClusterRoll.Roll(_content.Registry, camp, PlanContent.EarthLike, 11), new SphereTerrain(Centre, Radius), plan.Site);
            Assert.Equal(PlanState.Planned, again.State);
            Assert.Equal(11, plan.Seed);
            Assert.Equal(again.Plan.PlanSeed, plan.PlanSeed);
            Assert.Equal(again.Plan.Centre, plan.Centre);
            Assert.Equal(again.Plan.Pieces.Count, plan.Pieces.Count);
            for (int i = 0; i < plan.Pieces.Count; i++)
                Assert.True(again.Plan.Pieces[i].World == plan.Pieces[i].World);
        }

        [Fact]
        public void TheSameSeedGivesTheSameThemeAndSite()
        {
            Camp("Camp", 1);
            Camp("Depot", 2);
            Camp("Yard", 3);

            PlacementJob first = Job(seed: 23);
            ToSpawn(first);
            PlacementJob second = Job(seed: 23, id: 4);
            ToSpawn(second);

            Assert.Same(first.Theme, second.Theme);
            Assert.Equal(_spawned[0].Site, _spawned[1].Site);
        }

        [Fact]
        public void TheChecksAreAskedWithTheCandidateAsTheJobSeesIt()
        {
            ThemeDef camp = Camp();
            FakeCheck check = Check("players");
            PlanetGround planet = Planet();
            PlacementJob job = Job(planet: planet);

            ToSpawn(job);

            SiteCandidate asked = check.AtCandidates.Single();
            Assert.Equal(3, asked.Job);
            Assert.Equal(Player, asked.Player);
            Assert.Same(planet, asked.Planet);
            Assert.Same(camp, asked.Theme);
            Assert.Equal(Bound(camp), asked.Radius);
            Assert.Null(asked.Plan);
        }

        [Fact]
        public void TheChecksAreAskedAgainWithThePlanItsCentreAndExtent()
        {
            ThemeDef camp = Camp();
            FakeCheck check = Check("players");
            PlacementJob job = Job();

            ToSpawn(job);

            ClusterPlan plan = _spawned.Single();
            SiteCandidate again = check.Asked.Last();
            Assert.Same(plan, again.Plan);
            Assert.Equal(plan.Centre, again.Centre);
            Assert.Equal(PlanExtent.Of(plan), again.Radius);
            Assert.Same(camp, again.Theme);
            Assert.Equal(2, check.Asked.Count);
        }

        [Fact]
        public void OnGroundAboveTheAverageRadiusTheCandidatesAreTakenToTheGround()
        {
            Camp();
            List<Vector3D> learnt = CandidatesOf(5, 1);
            Vector3D first = Centre + Vector3D.Normalize(learnt[0] - Centre) * (Radius + 1500);

            _terrain = new SphereTerrain(Centre, Radius + 1500);
            FakeCheck check = Check("near", c => Vector3D.Distance(c.Centre, first) < 400 ? "within 400 m of the first" : null);
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.True(job.Spawning);
            Assert.Equal(2, job.Candidates);
            foreach (SiteCandidate asked in check.Asked)
                Assert.Equal(Radius + 1500, Vector3D.Distance(asked.Centre, Centre), 6);
            Assert.True(Vector3D.Distance(check.Asked[0].Centre, first) < 1e-6);
            Assert.Equal(Radius + 1500, Vector3D.Distance(_spawned.Single().Site, Centre), 6);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void ACheckThatRefusesTheFirstThreeCandidatesGivesTheFourth()
        {
            Camp();
            PlacementJob job = null;
            FakeCheck check = Check("players", c => c.Plan == null && job.Candidates <= 3 ? "someone is near" : null);
            job = Job();

            ToSpawn(job);

            Assert.True(job.Spawning);
            Assert.Equal(4, job.Candidates);
            Assert.Equal(check.AtCandidates.ElementAt(3).Centre, _spawned.Single().Site);
            Assert.Equal(CandidatesOf(5, 4)[3], _spawned.Single().Site);
        }

        [Fact]
        public void PlanetIsThePlanetGiven()
        {
            PlanetGround planet = Planet();
            Assert.Same(planet, Job(planet: planet).Planet);
        }

        [Fact]
        public void TheThemeAndTheFirstCandidateComeFromTheJobsGeneratorInThatOrder()
        {
            Camp("Camp", 1);
            Camp("Depot", 2);
            Camp("Yard", 3);
            foreach (int seed in new[] { 1, 2, 3, 4, 5, 6 })
            {
                var random = new Random(Seeds.Mix(~seed));
                ThemeDef theme = ThemePick.From(_content.Registry, PlanContent.EarthLike, random, null);
                Vector3D point = CandidateRing.Centre(From, Centre, Radius, Heading, _settings.MinSpawnDistance + Bound(theme, seed), _settings.MaxSpawnDistance, random);

                var terrain = new SphereTerrain(Centre, Radius) { Asked = new List<Vector3D>() };
                _terrain = terrain;
                PlacementJob job = Job(seed: seed);
                job.Step(10000);

                Assert.Same(theme, job.Theme);
                Assert.Equal(point, terrain.Asked[0]);
            }
        }

        // --- the reservation -----------------------------------------------------------

        [Fact]
        public void TheReservationIsTheGroundPointWhileItPlansAndThePlansWhileItSpawns()
        {
            ThemeDef camp = Camp();
            FakeCheck check = Check("players");
            PlacementJob job = Job();

            job.Step(1);

            Assert.True(job.State == PlacementState.Running && !job.Spawning);
            Reservation planning = _reservations.All.Single();
            Assert.Equal(3, planning.Job);
            Assert.Equal(check.Asked[0].Centre, planning.Centre);
            Assert.Equal(Bound(camp), planning.Radius);

            ToSpawn(job, 1);

            ClusterPlan plan = _spawned.Single();
            Reservation spawning = _reservations.All.Single();
            Assert.Equal(plan.Centre, spawning.Centre);
            Assert.Equal(PlanExtent.Of(plan), spawning.Radius);

            EndSpawn();
            Assert.Empty(_reservations.All);
        }

        [Fact]
        public void AJobWhoseOnlyPlanIsRejectedHoldsNoReservationAtItsEnd()
        {
            Camp();
            _settings.MaxCandidatesPerJob = 1;
            _terrain = new RidgeTerrain(new SphereTerrain(Centre, Radius), Centre + Up * Radius, 0, 3, 4);
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Empty(_reservations.All);
        }

        [Fact]
        public void TheReservationIsAtThePlanWhenTheChecksAreAskedAgain()
        {
            Camp();
            var seen = new List<Reservation>();
            Check("clusters", c =>
            {
                if (c.Plan != null)
                    seen.AddRange(_reservations.All);
                return null;
            });
            PlacementJob job = Job();

            ToSpawn(job);

            ClusterPlan plan = _spawned.Single();
            Reservation reservation = seen.Single();
            Assert.Equal(3, reservation.Job);
            Assert.Equal(plan.Centre, reservation.Centre);
            Assert.Equal(PlanExtent.Of(plan), reservation.Radius);
        }

        [Fact]
        public void ARejectedPlanReleasesItsReservationBeforeTheNextCandidate()
        {
            Camp();
            List<Vector3D> learnt = CandidatesOf(5, 2);
            _terrain = new RidgeTerrain(new SphereTerrain(Centre, Radius), learnt[1], 100, 3, 4);
            PlacementJob job = null;
            var seen = new List<Reservation>();
            bool observed = false;
            Check("clusters", c =>
            {
                if (c.Plan == null && job.Candidates == 2)
                {
                    observed = true;
                    seen.AddRange(_reservations.All);
                }

                return null;
            });
            job = Job();

            ToSpawn(job);

            Assert.True(job.Spawning);
            Assert.Equal(2, job.Candidates);
            Assert.True(observed);
            Assert.Empty(seen);
        }
    }
}
