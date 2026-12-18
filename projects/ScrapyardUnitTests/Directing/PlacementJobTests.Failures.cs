using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public partial class PlacementJobTests
    {
        // --- failures -----------------------------------------------------------------

        [Fact]
        public void GroundTooSteepEverywhereFailsAfterAllCandidatesWithTheCounts()
        {
            Camp();
            Check("players");
            Check("safezones");
            _terrain = new RidgeTerrain(new SphereTerrain(Centre, Radius), Centre + Up * Radius, 0, 3, 4);
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("no site in 24 candidates: players 0, safezones 0, the ground 24", job.Failure);
            Assert.Equal(24, job.Candidates);
            Assert.Empty(_spawned);
            Assert.Empty(_reservations.All);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void TheCountsMixRefusingChecksAndRejectedPlans()
        {
            Camp();
            _settings.MaxCandidatesPerJob = 10;
            PlacementJob job = null;
            Check("players", c => job.Candidates <= 2 ? "near" : null);
            Check("grids", c => job.Candidates == 3 || job.Candidates == 7 ? "a grid" : null);
            Check("clusters");
            _terrain = new TrickTerrain(new RidgeTerrain(new SphereTerrain(Centre, Radius), Centre + Up * Radius, 0, 3, 4)) { NoNumber = call => call == 4 };
            job = Job();

            ToSpawn(job);

            // Candidate 4 has a ground point that is no number; 5, 6 and 8 to 10 are rejected by the planner.
            Assert.Equal("no site in 10 candidates: players 2, grids 2, clusters 0, the ground 6", job.Failure);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void AGroundPointThatIsNoNumberRefusesTheCandidateWithoutAskingTheChecks()
        {
            Camp();
            FakeCheck check = Check("players");
            _terrain = new TrickTerrain(new SphereTerrain(Centre, Radius)) { NoNumber = call => true };
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal("no site in 24 candidates: players 0, the ground 24", job.Failure);
            Assert.Empty(check.Asked);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void ACheckThatRefusesOnlyWithThePlanFailsTheJobBeforeTheSpawn()
        {
            Camp();
            Check("players");
            Check("grids", c => c.Plan != null ? "a grid came" : null);
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("the site was no longer free before the spawn: grids: a grid came", job.Failure);
            Assert.Empty(_spawned);
            Assert.Empty(_reservations.All);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void ASpawnJobWhoseAnchorFailsGivesFailed()
        {
            Camp();
            _factory.Fails("Hut", "it broke");
            PlacementJob job = Job();

            ToSpawn(job);
            EndSpawn();

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal(_spawnJob.Failures[0], job.Failure);
            Assert.Contains("it broke", job.Failure);
            Assert.Empty(_reservations.All);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void ASpawnJobWithTwoFailuresGivesTheFirst()
        {
            // The anchor started, then the spawn cancelled with a reason: the anchor fails
            // with it, and the reason follows as a line of its own.
            Camp();
            PlacementJob job = Job();
            ToSpawn(job);
            _factory.Step++;
            _spawnJob.Step(1000);
            Assert.Equal(PieceOutcome.Started, _spawnJob.Outcomes[0]);
            _spawnJob.Cancel("stop");
            Assert.Equal(2, _spawnJob.Failures.Count);
            Assert.Equal("stop", _spawnJob.Failures[1]);

            _done(_spawnJob);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal(_spawnJob.Failures[0], job.Failure);
            Assert.EndsWith("Hut: stop", job.Failure);
        }

        [Fact]
        public void AnAnchorAddedInASpawnJobThatFailedGivesSpawned()
        {
            _content.Theme("Camp", PlanContent.Slot("Hut"), PlanContent.Slot("Hut", PlanContent.Scatter(20, 30))).Owner = "SPRT";
            PlacementJob job = Job();
            ToSpawn(job);
            Assert.Equal(2, _spawned.Single().Pieces.Count);

            _factory.Step++;
            _spawnJob.Step(1000);
            _factory.Step++;
            _spawnJob.Step(1000);
            Assert.Equal(PieceOutcome.Added, _spawnJob.Outcomes[0]);
            Assert.Equal(PieceOutcome.Started, _spawnJob.Outcomes[1]);
            _spawnJob.Cancel("stop");
            Assert.Equal(SpawnState.Failed, _spawnJob.State);
            _done(_spawnJob);

            Assert.Equal(PlacementState.Spawned, job.State);
            Assert.Null(job.Failure);
        }

        [Fact]
        public void TheSpawnIsOwnedByTheFounderTheFactionsGive()
        {
            Camp();
            _factions.Founders["SPRT"] = 4711;
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.True(job.Spawning);
            Assert.Equal(new[] { 4711L }, _owners);
        }

        [Fact]
        public void ASpawnJobCancelledWithoutWordsGivesAPlainSentence()
        {
            Camp();
            PlacementJob job = Job();

            ToSpawn(job);
            _spawnJob.Cancel();
            _done(_spawnJob);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("the cluster's anchor did not come into the world", job.Failure);
        }

        [Fact]
        public void NoThemeForThePlanet()
        {
            ThemeDef moon = Camp("MoonBase");
            moon.Conditions = PlanContent.Only("Moon");
            PlacementJob job = Job();

            Assert.Equal(1, job.Step(10000));

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("no theme for this planet (EarthLike)", job.Failure);
            Assert.Null(job.Theme);
            Assert.Equal(0, job.Candidates);
            Assert.Equal(0, _terrain.Calls);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void AThemeWhoseRollIsNullIsPassedOverForTheNext()
        {
            ThemeDef camp = Camp();
            ThemeDef empty = _content.Theme("Empty", PlanContent.Slot("Hut", conditions: PlanContent.Only("Moon")));
            empty.Owner = "SPRT";
            empty.Weight = 1000;
            PlacementJob job = Job();

            // The job's generator picks the theme whose roll is null first.
            Assert.Same(empty, ThemePick.From(_content.Registry, PlanContent.EarthLike, new Random(Seeds.Mix(~5)), null));

            ToSpawn(job);

            Assert.Same(camp, job.Theme);
            Assert.True(job.Spawning);
            Assert.Single(_log, line => line.Contains(": the theme '"));
            Assert.DoesNotContain(_log, line => line.Contains("Empty"));
        }

        [Fact]
        public void OnlyThemesWhoseRollIsNullIsNoTheme()
        {
            ThemeDef empty = _content.Theme("Empty", PlanContent.Slot("Hut", conditions: PlanContent.Only("Moon")));
            empty.Owner = "SPRT";
            PlacementJob job = Job();

            job.Step(10000);

            Assert.Equal("no theme for this planet (EarthLike)", job.Failure);
            Assert.Null(job.Theme);
        }

        [Fact]
        public void ThemesThatCannotBeRolledArePassedOverWithTheDrawsOfOnePickAfterAnother()
        {
            // Four themes whose anchors can't be rolled on EarthLike, heavier than the one
            // that can, added out of key order. Worked out here: each draw by weight over
            // the themes left in ordinal key order, the weights summed in that order; a theme
            // that can't be rolled is taken out and the next number drawn. Then the first
            // candidate from the same generator.
            ThemeDef camp = Camp("Camp", 1);
            var empties = new List<ThemeDef>();
            foreach (string id in new[] { "Quarry", "Bunker", "Wreck", "Depot" })
            {
                ThemeDef empty = _content.Theme(id, PlanContent.Slot("Hut", conditions: PlanContent.Only("Moon")));
                empty.Owner = "SPRT";
                empty.Weight = id.Length + 2;
                empties.Add(empty);
            }

            var all = new List<ThemeDef>(empties) { camp };
            all.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            int seedsWithTwoPassed = 0;
            for (int seed = 1; seed <= 40; seed++)
            {
                var random = new Random(Seeds.Mix(~seed));
                var left = new List<ThemeDef>(all);
                int passedOver = 0;
                while (true)
                {
                    double total = 0;
                    foreach (ThemeDef theme in left)
                        total += theme.Weight;
                    double drawn = random.NextDouble() * total;
                    ThemeDef picked = left[left.Count - 1];
                    double passed = 0;
                    for (int i = 0; i < left.Count - 1; i++)
                    {
                        passed += left[i].Weight;
                        if (drawn < passed)
                        {
                            picked = left[i];
                            break;
                        }
                    }

                    if (picked == camp)
                        break;
                    left.Remove(picked);
                    passedOver++;
                }

                if (passedOver >= 2)
                    seedsWithTwoPassed++;
                Vector3D point = CandidateRing.Centre(From, Centre, Radius, Heading, _settings.MinSpawnDistance + Bound(camp, seed), _settings.MaxSpawnDistance, random);

                var terrain = new SphereTerrain(Centre, Radius) { Asked = new List<Vector3D>() };
                _terrain = terrain;
                PlacementJob job = Job(seed: seed);
                job.Step(10000);

                Assert.Same(camp, job.Theme);
                Assert.Equal(point, terrain.Asked[0]);
            }

            // The case that matters is there: several themes passed over before one rolls.
            Assert.InRange(seedsWithTwoPassed, 5, 40);
        }

        [Fact]
        public void ManyThemesThatCannotBeRolledEndTheJobInItsFirstStep()
        {
            for (int i = 0; i < 400; i++)
            {
                ThemeDef empty = _content.Theme("Empty" + i.ToString("D3"), PlanContent.Slot("Hut", conditions: PlanContent.Only("Moon")));
                empty.Owner = "SPRT";
            }

            PlacementJob job = Job();

            Assert.Equal(1, job.Step(10000));
            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("no theme for this planet (EarthLike)", job.Failure);
            Assert.Null(job.Theme);
            Assert.Equal(0, _terrain.Calls);
        }

        [Fact]
        public void AFactionThatIsMissing()
        {
            Camp(owner: "GONE");
            PlacementJob job = Job();

            job.Step(10000);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("the faction 'GONE' that would own it does not exist in this world", job.Failure);
            Assert.Equal(0, _terrain.Calls);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void AFactionWithoutFounder()
        {
            Camp();
            _factions.Founders["SPRT"] = 0;
            PlacementJob job = Job();

            job.Step(10000);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("the faction 'SPRT' that would own it has no founder, so its grids would belong to nobody", job.Failure);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void AFactionWithAPlayerAsFounder()
        {
            Camp();
            _factions.Founders["SPRT"] = 4711;
            _factions.Players.Add(4711);
            PlacementJob job = Job();

            job.Step(10000);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("the faction 'SPRT' that would own it has a player as its founder, so its grids would belong to that player", job.Failure);
            Assert.Equal(0, _terrain.Calls);
            Assert.Empty(_owners);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void ABoundLargerThanTheRing()
        {
            ThemeDef camp = Camp();
            _settings.MaxSpawnDistance = 2505;
            PlacementJob job = Job();

            job.Step(10000);

            double bound = Bound(camp);
            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("the cluster's radius bound of " + bound.ToString("0.##", CultureInfo.InvariantCulture) + " m and the MinSpawnDistance of 2500 m make "
                + (2500 + bound).ToString("0.##", CultureInfo.InvariantCulture) + " m, more than the MaxSpawnDistance of 2505 m", job.Failure);
            Assert.Equal(0, _terrain.Calls);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void ARingAsNarrowAsTheBoundStillGivesACandidate()
        {
            ThemeDef camp = Camp();
            _settings.MaxSpawnDistance = _settings.MinSpawnDistance + Bound(camp);
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(1, job.Candidates);
            Assert.True(job.Spawning);
        }

        [Fact]
        public void SpawnGivingNoJobFails()
        {
            Camp();
            _spawn = (plan, owner, done) => null;
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("the spawn was not started: no spawn job was given", job.Failure);
            Assert.False(job.Spawning);
            Assert.Empty(_reservations.All);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void NoCandidatesPerJobFailsInTheFirstStep()
        {
            Camp();
            _settings.MaxCandidatesPerJob = 0;
            Check("players");
            PlacementJob job = Job();

            job.Step(10000);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("no site in 0 candidates: players 0, the ground 0", job.Failure);
            Assert.Equal(0, _terrain.Calls);
        }

        // --- the guards of the first step ------------------------------------------------

        [Fact]
        public void NoPlanetFailsAtOnce()
        {
            Camp();
            var job = new PlacementJob(3, Player, 5, From, Heading, null, Parts());

            Assert.Equal(1, job.Step(10000));

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("there is no planet", job.Failure);
            Assert.Equal(0, Errors());
        }

        [Theory]
        [InlineData(0, "the planet's radius of 0 m is not above 0")]
        [InlineData(-5, "the planet's radius of -5 m is not above 0")]
        [InlineData(double.NaN, "the planet's radius is no finite number")]
        [InlineData(double.PositiveInfinity, "the planet's radius is no finite number")]
        public void APlanetRadiusThatIsNoFiniteNumberAboveZeroFailsAtOnce(double radius, string failure)
        {
            Camp();
            PlacementJob job = Job(planet: Planet(radius));

            job.Step(10000);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal(failure, job.Failure);
            Assert.Null(job.Theme);
            Assert.Equal(0, _terrain.Calls);
            Assert.Equal(0, Errors());
        }

        [Theory]
        [InlineData(double.NaN)]
        [InlineData(double.NegativeInfinity)]
        public void AFromThatIsNoNumberFailsAtOnce(double x)
        {
            Camp();
            PlacementJob job = Job(from: new Vector3D(x, 0, 0));

            job.Step(10000);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("the player's position is no finite number", job.Failure);
            Assert.Equal(0, _terrain.Calls);
            Assert.Equal(0, Errors());
        }

        // --- points that mean nothing ------------------------------------------------------

        [Fact]
        public void APlayerAtThePlanetsCentreGivesCandidatesThatAreNotGivenToTheTerrain()
        {
            Camp();
            FakeCheck check = Check("players");
            PlacementJob job = Job(from: Centre);

            int samples = ToSpawn(job);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("no site in 24 candidates: players 0, the ground 24", job.Failure);
            Assert.Equal(0, _terrain.Calls);
            Assert.Empty(check.Asked);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void APlanetCentreThatIsNoNumberFailsAtOnce()
        {
            Camp();
            PlanetGround planet = Planet();
            planet.Centre = new Vector3D(double.NaN, 0, 0);
            PlacementJob job = Job(planet: planet);

            Assert.Equal(1, job.Step(10000));

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("the planet's centre is no finite number", job.Failure);
            Assert.Null(job.Theme);
            Assert.Equal(0, Errors());
        }
    }
}
