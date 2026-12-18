using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.UnitTests.Planning;
using Scrapyard.UnitTests.Spawning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public class PlacementJobTests
    {
        private static readonly Vector3D Centre = new Vector3D(100000, 200000, -300000);
        private const double Radius = 60000;
        private static readonly Vector3D Up = new Vector3D(0, 1, 0);
        private static readonly Vector3D From = Centre + Up * (Radius + 2);
        private static readonly Vector3D Heading = new Vector3D(1, 0, 0);
        private const int Founder = 42;
        private const long Player = 7;

        /// <summary>Another terrain whose ground is no number for its first calls, or that throws at one call.</summary>
        private sealed class TrickTerrain : FakeTerrain
        {
            private readonly ITerrain _inner;

            /// <summary>The call, counted from 1, that throws. 0: none.</summary>
            public int ThrowsAt;

            /// <summary>The calls, counted from 1, that give a point that is no number. Null: none.</summary>
            public Func<int, bool> NoNumber;

            public TrickTerrain(ITerrain inner)
            {
                _inner = inner;
                SampleStep = inner.SampleStep;
            }

            public override Vector3D UpAt(Vector3D point)
            {
                return _inner.UpAt(point);
            }

            protected override Vector3D Surface(Vector3D point)
            {
                if (Calls == ThrowsAt)
                    throw new InvalidOperationException("the terrain throws");
                if (NoNumber != null && NoNumber(Calls))
                    return new Vector3D(double.NaN, 0, 0);
                return _inner.SurfaceAt(point);
            }
        }

        private readonly PlanContent _content = new PlanContent();
        private readonly DirectorSettings _settings = new DirectorSettings();
        private readonly Reservations _reservations = new Reservations();
        private readonly List<ISiteCheck> _checks = new List<ISiteCheck>();
        private readonly List<string> _log = new List<string>();
        private readonly FakeFactions _factions = new FakeFactions { Founders = { { "SPRT", Founder } } };
        private readonly FakePieceFactory _factory = new FakePieceFactory();
        private FakeTerrain _terrain = new SphereTerrain(Centre, Radius);
        private Action<string> _logTo;

        // What the fake Spawn was given and gave.
        private readonly List<ClusterPlan> _spawned = new List<ClusterPlan>();
        private readonly List<long> _owners = new List<long>();
        private Action<SpawnJob> _done;
        private SpawnJob _spawnJob;
        private Func<ClusterPlan, long, Action<SpawnJob>, SpawnJob> _spawn;

        public PlacementJobTests()
        {
            _content.Structure("Hut", PlanBuilder.Box(10, 4, 10).Static().Limits(20, 0.5f));
            _logTo = line => _log.Add(line);
            _spawn = Spawn;
        }

        private SpawnJob Spawn(ClusterPlan plan, long owner, Action<SpawnJob> done)
        {
            _spawned.Add(plan);
            _owners.Add(owner);
            _done = done;
            _spawnJob = new SpawnJob(plan, owner, _factory, 12);
            return _spawnJob;
        }

        private ThemeDef Camp(string id = "Camp", float weight = 1, string owner = "SPRT")
        {
            ThemeDef theme = _content.Theme(id, PlanContent.Slot("Hut"));
            theme.Weight = weight;
            theme.Owner = owner;
            return theme;
        }

        private FakeCheck Check(string name, Func<SiteCandidate, string> refuse = null)
        {
            var check = new FakeCheck(name, refuse);
            _checks.Add(check);
            return check;
        }

        private PlanetGround Planet(double radius = Radius)
        {
            return new PlanetGround { Id = 1, Centre = Centre, Radius = radius, Info = PlanContent.EarthLike, Terrain = _terrain };
        }

        private PlacementParts Parts()
        {
            return new PlacementParts
            {
                Content = _content.Registry,
                Settings = _settings,
                Checks = _checks,
                Reservations = _reservations,
                Factions = _factions,
                Spawn = (plan, owner, done) => _spawn(plan, owner, done),
                Log = line => _logTo(line),
            };
        }

        private PlacementJob Job(int seed = 5, long id = 3, PlanetGround planet = null, Vector3D? from = null)
        {
            return new PlacementJob(id, Player, seed, from ?? From, Heading, planet ?? Planet(), Parts());
        }

        /// <summary>Steps the job until it spawns or has ended. Returns what the steps said they took.</summary>
        private static int ToSpawn(PlacementJob job, int budget = 10000)
        {
            int samples = 0;
            for (int i = 0; i < 100000 && job.State == PlacementState.Running && !job.Spawning; i++)
                samples += job.Step(budget);
            Assert.True(job.State != PlacementState.Running || job.Spawning, "the job neither spawned nor ended");
            return samples;
        }

        /// <summary>Steps the spawn job to its end and calls the job back.</summary>
        private void EndSpawn()
        {
            for (int i = 0; i < 100 && _spawnJob.State == SpawnState.Running; i++)
            {
                _factory.Step++;
                _spawnJob.Step(1000);
            }

            _done(_spawnJob);
        }

        private const string Failed = "Scrapyard: director: job 3 for player 7: failed: ";

        private int Errors()
        {
            return _log.Count(line => line.StartsWith("Scrapyard: error:", StringComparison.Ordinal));
        }

        private static string G17(Vector3D point)
        {
            CultureInfo invariant = CultureInfo.InvariantCulture;
            return point.X.ToString("G17", invariant) + " " + point.Y.ToString("G17", invariant) + " " + point.Z.ToString("G17", invariant);
        }

        // How far along the surface at the average radius a point lies from the one under the player.
        private static double AlongSurface(Vector3D point)
        {
            Vector3D a = Vector3D.Normalize(point - Centre), b = Vector3D.Normalize(From - Centre);
            return Math.Acos(Math.Max(-1, Math.Min(1, a.Dot(b)))) * Radius;
        }

        private double Bound(ThemeDef theme, int seed = 5)
        {
            return ClusterRoll.Roll(_content.Registry, theme, PlanContent.EarthLike, seed).RadiusBound;
        }

        /// <summary>The centres of the first candidates of a job, on the smooth ball, as the checks see them.</summary>
        private List<Vector3D> CandidatesOf(int seed, int count)
        {
            var asked = new List<Vector3D>();
            var tests = new PlacementJobTests();
            tests.Camp();
            tests._settings.MaxCandidatesPerJob = count;
            tests.Check("all", c =>
            {
                asked.Add(c.Centre);
                return "no";
            });
            PlacementJob job = tests.Job(seed);
            ToSpawn(job);
            Assert.Equal(count, asked.Count);
            return asked;
        }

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
        public void AFactionAPlayerFounded()
        {
            Camp();
            _factions.Founders["SPRT"] = 4711;
            _factions.Players.Add(4711);
            PlacementJob job = Job();

            job.Step(10000);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("the faction 'SPRT' that would own it was founded by a player: a players' faction has the tag, so the game did not create the mod's own, and its grids would belong to that player", job.Failure);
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

        // --- the spawn's callback ---------------------------------------------------------

        [Fact]
        public void DoneCalledInsideSpawnEndsTheJob()
        {
            Camp();
            _spawn = (plan, owner, done) =>
            {
                SpawnJob spawned = Spawn(plan, owner, done);
                EndSpawn();
                return spawned;
            };
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(PlacementState.Spawned, job.State);
            Assert.Same(_spawnJob, job.Job);
            Assert.False(job.Spawning);
            Assert.Empty(_reservations.All);
            Assert.Single(_log, line => line.EndsWith(": spawned as cluster 12", StringComparison.Ordinal));
        }

        [Fact]
        public void DoneCalledInsideASpawnThatGivesNoJobStillCounts()
        {
            Camp();
            _spawn = (plan, owner, done) =>
            {
                Spawn(plan, owner, done);
                EndSpawn();
                return null;
            };
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(PlacementState.Spawned, job.State);
            Assert.Same(_spawnJob, job.Job);
        }

        [Fact]
        public void DoneASecondTimeChangesNothing()
        {
            Camp();
            PlacementJob job = Job();
            ToSpawn(job);
            EndSpawn();
            int lines = _log.Count;

            _spawnJob.Cancel("later");
            _done(_spawnJob);
            _done(null);

            Assert.Equal(PlacementState.Spawned, job.State);
            Assert.Null(job.Failure);
            Assert.Equal(lines, _log.Count);
        }

        // --- Cancel ------------------------------------------------------------------------

        [Fact]
        public void CancelWhileItPlans()
        {
            Camp();
            PlacementJob job = Job();
            job.Step(1);
            Assert.NotEmpty(_reservations.All);
            int lines = _log.Count;

            job.Cancel("the director was switched off");

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("the director was switched off", job.Failure);
            Assert.Empty(_reservations.All);
            Assert.Equal(lines + 1, _log.Count);
            Assert.Equal("Scrapyard: director: job 3 for player 7: failed: the director was switched off", _log.Last());
            Assert.Equal(0, job.Step(10000));
            Assert.Empty(_spawned);
        }

        [Fact]
        public void CancelWhileItPicksCandidates()
        {
            Camp();
            Check("players", c => "no");
            PlacementJob job = Job();
            job.Step(10000);

            job.Cancel("stop");

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("stop", job.Failure);
            Assert.Single(_log, line => line.StartsWith(Failed, StringComparison.Ordinal));
        }

        [Fact]
        public void CancelBeforeTheFirstStep()
        {
            Camp();
            PlacementJob job = Job();

            job.Cancel("stop");

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("stop", job.Failure);
            Assert.Null(job.Theme);
            Assert.Equal(new[] { "Scrapyard: director: job 3 for player 7: failed: stop" }, _log);
            Assert.Equal(0, job.Step(10000));
            Assert.Equal(0, _terrain.Calls);
        }

        [Fact]
        public void CancelWhileItSpawnsDoesNothing()
        {
            Camp();
            PlacementJob job = Job();
            ToSpawn(job);
            int lines = _log.Count;

            job.Cancel("stop");

            Assert.Equal(PlacementState.Running, job.State);
            Assert.True(job.Spawning);
            Assert.NotEmpty(_reservations.All);
            Assert.Equal(lines, _log.Count);

            EndSpawn();
            Assert.Equal(PlacementState.Spawned, job.State);
        }

        [Fact]
        public void CancelAfterTheEndDoesNothing()
        {
            Camp();
            PlacementJob job = Job();
            ToSpawn(job);
            EndSpawn();
            int lines = _log.Count;

            job.Cancel("stop");

            Assert.Equal(PlacementState.Spawned, job.State);
            Assert.Null(job.Failure);
            Assert.Equal(lines, _log.Count);
        }

        // --- the log -----------------------------------------------------------------------

        [Fact]
        public void TheLogHasTheThemeTheSpawnAndTheEnd()
        {
            Camp();
            PlacementJob job = Job(seed: 9);

            ToSpawn(job);
            EndSpawn();

            Assert.Equal(new[]
            {
                "Scrapyard: director: job 3 for player 7: the theme 'T/Camp' with seed 9",
                "Scrapyard: director: job 3 for player 7: spawning the theme 'T/Camp' with seed 9 at " + G17(_spawned[0].Site),
                "Scrapyard: director: job 3 for player 7: spawned as cluster 12",
            }, _log);
        }

        [Fact]
        public void AFailureIsLoggedWithItsReason()
        {
            Camp(owner: "GONE");
            PlacementJob job = Job();

            job.Step(10000);

            Assert.Equal(new[]
            {
                "Scrapyard: director: job 3 for player 7: the theme 'T/Camp' with seed 5",
                "Scrapyard: director: job 3 for player 7: failed: the faction 'GONE' that would own it does not exist in this world",
            }, _log);
        }

        [Fact]
        public void AJobThatSpawnsAtItsThirdCandidateLogsTheEarlierRejectionsBeforeItSpawns()
        {
            Camp();
            int asked = 0;
            Check("players", c => c.Plan == null && ++asked <= 2 ? "too close" : null);
            Check("grids");
            PlacementJob job = Job(seed: 9);

            ToSpawn(job);

            Assert.Equal(3, job.Candidates);
            Assert.Equal(new[]
            {
                "Scrapyard: director: job 3 for player 7: the theme 'T/Camp' with seed 9",
                "Scrapyard: director: job 3 for player 7: earlier rejections: players 2, grids 0, the ground 0",
                "Scrapyard: director: job 3 for player 7: spawning the theme 'T/Camp' with seed 9 at " + G17(_spawned[0].Site),
            }, _log);
        }

        // The debug switch the session gives every job: the field is the core's own.
        private static PlacementParts TraceOff(PlacementParts parts)
        {
            typeof(PlacementParts).GetField("Trace", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(parts, (Func<bool>)(() => false));
            return parts;
        }

        [Fact]
        public void WithTheTraceOffAJobThatSpawnsWritesNoLine()
        {
            Camp();
            var job = new PlacementJob(3, Player, 5, From, Heading, Planet(), TraceOff(Parts()));

            ToSpawn(job);
            EndSpawn();

            Assert.Equal(PlacementState.Spawned, job.State);
            Assert.Empty(_log);
        }

        [Fact]
        public void WithTheTraceOffAJobThatFailsWritesNoLine()
        {
            Camp(owner: "GONE");
            var job = new PlacementJob(3, Player, 5, From, Heading, Planet(), TraceOff(Parts()));

            job.Step(10000);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Empty(_log);
        }

        [Fact]
        public void WithTheTraceOffAJobThatFailsUnexpectedlyStillWritesItsErrorLine()
        {
            Camp();
            Check("grids", c => { throw new InvalidOperationException("the check throws"); });
            var job = new PlacementJob(3, Player, 5, From, Heading, Planet(), TraceOff(Parts()));

            job.Step(10000);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Single(_log);
            Assert.StartsWith("Scrapyard: error: director: job 3 for player 7 failed unexpectedly: ", _log[0], StringComparison.Ordinal);
            Assert.Contains("the check throws", _log[0]);
        }

        [Fact]
        public void AnUnexpectedFailureIsReportedWithoutTheExceptionsText()
        {
            // Exception details stay on the server: the reports show a fixed sentence.
            Camp();
            Check("grids", c => { throw new InvalidOperationException("the check throws"); });
            PlacementJob job = Job();

            job.Step(10000);

            Assert.Equal("failed unexpectedly: InvalidOperationException: the check throws", job.Failure);
            Assert.Equal("Spawn failed. Check the server log.", job.ReportFailure);
        }

        [Fact]
        public void AnOrdinaryFailureIsReportedAsItIs()
        {
            Camp(owner: "GONE");
            PlacementJob job = Job();

            job.Step(10000);

            Assert.Equal("the faction 'GONE' that would own it does not exist in this world", job.Failure);
            Assert.Equal(job.Failure, job.ReportFailure);
        }

        [Fact]
        public void ALogThatThrowsLosesItsLinesAndNothingElse()
        {
            Camp();
            _logTo = line => { throw new InvalidOperationException("the log throws"); };
            PlacementJob job = Job();

            ToSpawn(job);
            EndSpawn();

            Assert.Equal(PlacementState.Spawned, job.State);
        }

        [Fact]
        public void NoLogLosesItsLinesAndNothingElse()
        {
            Camp();
            PlacementParts parts = Parts();
            parts.Log = null;
            var job = new PlacementJob(3, Player, 5, From, Heading, Planet(), parts);

            ToSpawn(job);
            EndSpawn();

            Assert.Equal(PlacementState.Spawned, job.State);
        }

        // --- what throws ---------------------------------------------------------------------

        private void AssertFailedUnexpectedly(PlacementJob job, string message)
        {
            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("failed unexpectedly: InvalidOperationException: " + message, job.Failure);
            Assert.False(job.Spawning);
            Assert.Empty(_reservations.All);
            Assert.Equal(1, Errors());
            Assert.Contains(_log, line => line.StartsWith("Scrapyard: error:", StringComparison.Ordinal) && line.Contains(message));
            Assert.Equal(0, job.Step(10000));
        }

        [Fact]
        public void ACheckThatThrows()
        {
            Camp();
            Check("grids", c => { throw new InvalidOperationException("the check throws"); });
            PlacementJob job = Job();

            Assert.Equal(1, job.Step(10000));

            AssertFailedUnexpectedly(job, "the check throws");
        }

        [Fact]
        public void ACheckThatThrowsWithThePlan()
        {
            Camp();
            Check("grids", c =>
            {
                if (c.Plan != null)
                    throw new InvalidOperationException("the check throws");
                return null;
            });
            PlacementJob job = Job();

            ToSpawn(job);

            AssertFailedUnexpectedly(job, "the check throws");
            Assert.Empty(_spawned);
        }

        [Fact]
        public void ATerrainThatThrowsAtTheGroundPoint()
        {
            Camp();
            _terrain = new TrickTerrain(new SphereTerrain(Centre, Radius)) { ThrowsAt = 1 };
            PlacementJob job = Job();

            job.Step(10000);

            AssertFailedUnexpectedly(job, "the terrain throws");
        }

        [Fact]
        public void ATerrainThatThrowsWhileItPlans()
        {
            Camp();
            _terrain = new TrickTerrain(new SphereTerrain(Centre, Radius)) { ThrowsAt = 3 };
            PlacementJob job = Job();

            job.Step(10000);

            AssertFailedUnexpectedly(job, "the terrain throws");
        }

        [Fact]
        public void FactionsThatThrow()
        {
            Camp();
            _factions.Throws = new InvalidOperationException("the factions throw");
            PlacementJob job = Job();

            job.Step(10000);

            AssertFailedUnexpectedly(job, "the factions throw");
        }

        [Fact]
        public void AThemePickThatThrows()
        {
            PlacementParts parts = Parts();
            parts.Content = null;
            var job = new PlacementJob(3, Player, 5, From, Heading, Planet(), parts);

            job.Step(10000);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.StartsWith("failed unexpectedly: NullReferenceException: ", job.Failure);
            Assert.Equal(1, Errors());
        }

        [Fact]
        public void ASpawnThatThrows()
        {
            Camp();
            _spawn = (plan, owner, done) => { throw new InvalidOperationException("the spawn throws"); };
            PlacementJob job = Job();

            ToSpawn(job);

            AssertFailedUnexpectedly(job, "the spawn throws");
        }

        [Fact]
        public void NoErrorLineInAnOrdinaryFailure()
        {
            Camp();
            Check("players", c => "no");
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal(0, Errors());
        }

        // --- cancelled from within what the job calls ------------------------------------

        private void AssertCancelledFromWithin(PlacementJob job)
        {
            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("off", job.Failure);
            Assert.Empty(_reservations.All);
            Assert.Empty(_spawned);
            Assert.Single(_log, line => line.StartsWith(Failed, StringComparison.Ordinal));
            Assert.Equal(0, Errors());
            Assert.Equal(0, job.Step(10000));
            Assert.Empty(_reservations.All);
        }

        [Fact]
        public void ACheckThatCancelsAtACandidate()
        {
            Camp();
            PlacementJob job = null;
            Check("players", c =>
            {
                job.Cancel("off");
                return null;
            });
            FakeCheck after = Check("grids");
            job = Job();

            ToSpawn(job);

            AssertCancelledFromWithin(job);
            Assert.Empty(after.Asked);
            Assert.Equal(1, job.Candidates);
        }

        [Fact]
        public void ACheckThatCancelsAtTheReCheck()
        {
            Camp();
            PlacementJob job = null;
            Check("players", c =>
            {
                if (c.Plan != null)
                    job.Cancel("off");
                return null;
            });
            job = Job();

            ToSpawn(job);

            AssertCancelledFromWithin(job);
        }

        [Fact]
        public void ALogThatCancelsAtTheThemeLine()
        {
            Camp();
            PlacementJob job = null;
            _logTo = line =>
            {
                _log.Add(line);
                if (line.Contains(": the theme '"))
                    job.Cancel("off");
            };
            job = Job();

            ToSpawn(job);

            AssertCancelledFromWithin(job);
            Assert.Equal(0, _terrain.Calls);
        }

        [Fact]
        public void ALogThatCancelsAtTheSpawningLineFindsAJobThatSpawns()
        {
            Camp();
            PlacementJob job = null;
            _logTo = line =>
            {
                _log.Add(line);
                if (line.Contains(": spawning the theme '"))
                    job.Cancel("off");
            };
            job = Job();

            ToSpawn(job);

            Assert.True(job.Spawning);
            Assert.Single(_spawned);
            EndSpawn();
            Assert.Equal(PlacementState.Spawned, job.State);
        }

        [Fact]
        public void ATerrainThatCancels()
        {
            Camp();
            PlacementJob job = null;
            var terrain = new TrickTerrain(new SphereTerrain(Centre, Radius));
            terrain.NoNumber = call =>
            {
                if (call == 1)
                    job.Cancel("off");
                return false;
            };
            _terrain = terrain;
            FakeCheck check = Check("players");
            job = Job();

            ToSpawn(job);

            AssertCancelledFromWithin(job);
            Assert.Empty(check.Asked);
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

        // --- what throws after the end, and an exception whose text throws -----------------

        private sealed class BadTextException : Exception
        {
            public override string Message
            {
                get { throw new InvalidOperationException("no message"); }
            }

            public override string ToString()
            {
                throw new InvalidOperationException("no text");
            }
        }

        [Fact]
        public void ASpawnThatCallsBackAndThenThrowsKeepsSpawned()
        {
            Camp();
            _spawn = (plan, owner, done) =>
            {
                Spawn(plan, owner, done);
                EndSpawn();
                throw new InvalidOperationException("the spawn throws late");
            };
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(PlacementState.Spawned, job.State);
            Assert.Null(job.Failure);
            Assert.Empty(_reservations.All);
            Assert.Equal(1, Errors());
            Assert.Single(_log, line => line.StartsWith("Scrapyard: error: director: job 3 for player 7: something threw after the job had ended as Spawned, and that outcome stands: ",
                StringComparison.Ordinal) && line.Contains("the spawn throws late"));
            Assert.DoesNotContain(_log, line => line.Contains("failed unexpectedly"));
        }

        [Fact]
        public void ALateDoneAfterASpawnThatThrewChangesNothing()
        {
            Camp();
            _spawn = (plan, owner, done) =>
            {
                Spawn(plan, owner, done);
                throw new InvalidOperationException("the spawn throws");
            };
            PlacementJob job = Job();
            ToSpawn(job);
            int lines = _log.Count;

            EndSpawn();

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("failed unexpectedly: InvalidOperationException: the spawn throws", job.Failure);
            Assert.Equal(lines, _log.Count);
            Assert.Empty(_reservations.All);
        }

        [Fact]
        public void AnExceptionWhoseTextThrowsDoesNotLeaveStep()
        {
            Camp();
            Check("grids", c => { throw new BadTextException(); });
            PlacementJob job = Job();

            Assert.Equal(1, job.Step(10000));

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("failed unexpectedly: BadTextException", job.Failure);
            Assert.Empty(_reservations.All);
            Assert.Single(_log, line => line == "Scrapyard: error: director: job 3 for player 7 failed unexpectedly: BadTextException (its text could not be read)");
        }

        // --- the planet, the reservation, the draws, unrollable themes, zero limits, a throwing log ---

        [Fact]
        public void PlanetIsThePlanetGiven()
        {
            PlanetGround planet = Planet();
            Assert.Same(planet, Job(planet: planet).Planet);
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
        public void CancelWithoutAReason()
        {
            Camp();
            PlacementJob job = Job();

            job.Cancel(null);

            Assert.Equal("it was cancelled", job.Failure);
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

        [Fact]
        public void ALogThatThrowsOnAFailingPathChangesNothingElse()
        {
            Camp(owner: "GONE");
            _logTo = line => { throw new InvalidOperationException("the log throws"); };
            PlacementJob job = Job();

            job.Step(10000);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("the faction 'GONE' that would own it does not exist in this world", job.Failure);
            Assert.Empty(_reservations.All);
        }

        [Fact]
        public void ALogThatThrowsOnTheUnexpectedPathChangesNothingElse()
        {
            Camp();
            Check("grids", c =>
            {
                if (c.Plan != null)
                    throw new InvalidOperationException("the check throws");
                return null;
            });
            _logTo = line => { throw new InvalidOperationException("the log throws"); };
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("failed unexpectedly: InvalidOperationException: the check throws", job.Failure);
            Assert.Empty(_reservations.All);
            Assert.Empty(_spawned);
        }

        // --- calls from within, budgets, one-line reasons and rejected plans --------------

        /// <summary>A check whose name is asked for calls the test back.</summary>
        private sealed class NamingCheck : ISiteCheck
        {
            public Action Named;

            public string Name
            {
                get
                {
                    if (Named != null)
                        Named();
                    return "named";
                }
            }

            public string Refuse(SiteCandidate candidate)
            {
                return null;
            }
        }

        // A hut with 20 huts scattered around it: a plan of many spots.
        private ThemeDef Village()
        {
            ThemeDef theme = _content.Theme("Village", PlanContent.Slot("Hut"), PlanContent.Slot("Hut", PlanContent.Scatter(20, 80), 20, 20));
            theme.Owner = "SPRT";
            return theme;
        }

        // The ground point of the village's first candidate with seed 5.
        private static Vector3D VillageSite()
        {
            var tests = new PlacementJobTests();
            tests.Village();
            FakeCheck check = tests.Check("players");
            tests.Job().Step(1);
            return check.Asked[0].Centre;
        }

        [Fact]
        public void APlanJobThatThrowsKeepsTheSamplesOfTheSpotsItFinished()
        {
            ThemeDef village = Village();
            FakeCheck check = Check("players");
            _terrain = new TrickTerrain(new SphereTerrain(Centre, Radius)) { ThrowsAt = 209 };
            PlacementJob job = Job();

            int work = job.Step(500);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal(1, Errors());

            // The same plan, outside the job, a spot at a time: the plan's call 208 is the one
            // that throws (the job's call 1 was the ground point), so the spots that ended
            // within its first 207 calls are counted, as samples and as work.
            var plan = new PlanJob(ClusterRoll.Roll(_content.Registry, village, PlanContent.EarthLike, 5), new SphereTerrain(Centre, Radius), check.Asked[0].Centre);
            int finished = 0, finishedCost = 0;
            while (plan.Step(1) == PlanState.Running && plan.Samples <= 207)
            {
                finished = plan.Samples;
                finishedCost = plan.Cost;
            }

            Assert.True(finished > 100);
            Assert.Equal(1 + finished, job.Samples);
            Assert.Equal(1 + finishedCost, work);
        }

        [Fact]
        public void ACancelFromWithinThePlannerStopsAfterThatSpot()
        {
            ThemeDef village = Village();
            FakeCheck check = Check("players");
            PlacementJob job = null;
            var terrain = new TrickTerrain(new SphereTerrain(Centre, Radius));
            terrain.NoNumber = call =>
            {
                if (call == 2)
                    job.Cancel("off");
                return false;
            };
            _terrain = terrain;
            job = Job();

            job.Step(10000);

            // The first spot of the plan, taken alone; the plan has many more.
            var plan = new PlanJob(ClusterRoll.Roll(_content.Registry, village, PlanContent.EarthLike, 5), new SphereTerrain(Centre, Radius), check.Asked[0].Centre);
            plan.Step(1);
            int first = plan.Samples;
            for (int i = 0; i < 10; i++)
                Assert.Equal(PlanState.Running, plan.Step(1));
            Assert.Equal(1 + first, terrain.Calls);
            Assert.Equal("off", job.Failure);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void ATerrainThatThrowsAfterACancelWithinThePlannerIsNotAskedAgain()
        {
            ThemeDef village = Village();
            FakeCheck check = Check("players");
            PlacementJob job = null;
            var plan = new PlanJob(ClusterRoll.Roll(_content.Registry, village, PlanContent.EarthLike, 5), new SphereTerrain(Centre, Radius), VillageSite());
            plan.Step(1);
            var terrain = new TrickTerrain(new SphereTerrain(Centre, Radius)) { ThrowsAt = 2 + plan.Samples };
            terrain.NoNumber = call =>
            {
                if (call == 2)
                    job.Cancel("off");
                return false;
            };
            _terrain = terrain;
            job = Job();

            job.Step(10000);

            Assert.Equal("off", job.Failure);
            Assert.Equal(0, Errors());
            Assert.Single(_log, line => line.StartsWith(Failed, StringComparison.Ordinal));
        }

        [Fact]
        public void AnErrorLogThatCancelsFindsTheJobFailedAlready()
        {
            Camp();
            Check("grids", c => { throw new InvalidOperationException("the check throws"); });
            PlacementJob job = null;
            _logTo = line =>
            {
                _log.Add(line);
                if (line.StartsWith("Scrapyard: error:", StringComparison.Ordinal))
                    job.Cancel("off");
            };
            job = Job();

            job.Step(10000);

            Assert.Equal("failed unexpectedly: InvalidOperationException: the check throws", job.Failure);
            Assert.Single(_log, line => line.StartsWith(Failed, StringComparison.Ordinal));
            Assert.Equal(1, Errors());

            // The job's end first, then the error line.
            Assert.StartsWith(Failed, _log[_log.Count - 2]);
            Assert.StartsWith("Scrapyard: error:", _log[_log.Count - 1]);
        }

        [Fact]
        public void ANameThatCancelsWhileTheSummaryIsWrittenKeepsTheCancel()
        {
            Camp();
            _settings.MaxCandidatesPerJob = 0;
            PlacementJob job = null;
            _checks.Add(new NamingCheck { Named = () => job.Cancel("off") });
            job = Job();

            job.Step(10000);

            Assert.Equal("off", job.Failure);
            Assert.Single(_log, line => line.StartsWith(Failed, StringComparison.Ordinal));
        }

        [Fact]
        public void AnErrorLogThatCallsTheSpawnsCallbackBackChangesNothing()
        {
            Camp();
            _spawn = (plan, owner, done) =>
            {
                Spawn(plan, owner, done);
                for (int i = 0; i < 100 && _spawnJob.State == SpawnState.Running; i++)
                {
                    _factory.Step++;
                    _spawnJob.Step(1000);
                }

                throw new InvalidOperationException("the spawn throws");
            };
            _logTo = line =>
            {
                _log.Add(line);
                if (line.StartsWith("Scrapyard: error:", StringComparison.Ordinal))
                    _done(_spawnJob);
            };
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(PieceOutcome.Added, _spawnJob.Outcomes[0]);
            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("failed unexpectedly: InvalidOperationException: the spawn throws", job.Failure);
            Assert.Single(_log, line => line.StartsWith(Failed, StringComparison.Ordinal));
            Assert.DoesNotContain(_log, line => line.Contains(": spawned as cluster"));
        }

        [Fact]
        public void AStepFromWithinAStepDoesNothing()
        {
            Camp();
            PlacementJob job = null;
            var inner = new List<string>();
            _logTo = line =>
            {
                _log.Add(line);
                if (line.Contains(": the theme '"))
                    inner.Add("theme " + job.Step(10000));
                if (line.Contains(": spawning the theme '"))
                    inner.Add("spawning " + job.Step(10000));
            };
            job = Job();

            ToSpawn(job);

            Assert.Equal(new[] { "theme 0", "spawning 0" }, inner);
            Assert.Single(_spawned);
            Assert.Equal(1, job.Candidates);
            Assert.True(job.Spawning);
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

        [Fact]
        public void AReasonWithLineBreaksIsOneLine()
        {
            Camp();
            PlacementJob job = Job();

            job.Cancel("one\r\ntwo\nthree\rfour");

            Assert.Equal("one two three four", job.Failure);
            Assert.Equal(Failed + "one two three four", _log.Single());
        }

        [Fact]
        public void ACheckReasonAndAnExceptionMessageWithLineBreaksAreOneLine()
        {
            Camp();
            Check("grids", c => c.Plan != null ? "a grid\ncame" : null);
            PlacementJob job = Job();
            ToSpawn(job);
            Assert.Equal("the site was no longer free before the spawn: grids: a grid came", job.Failure);

            _checks.Clear();
            Check("grids", c => { throw new InvalidOperationException("line one\r\nline two"); });
            job = Job(id: 3);
            job.Step(10000);
            Assert.Equal("failed unexpectedly: InvalidOperationException: line one line two", job.Failure);

            // The error line keeps the exception's whole text.
            Assert.Contains(_log, line => line.StartsWith("Scrapyard: error:", StringComparison.Ordinal) && line.Contains("line one\r\nline two"));
        }

        [Fact]
        public void TheSpawningLineGivesTheSiteNotTheCentre()
        {
            Camp();
            int seed = 0;
            for (int s = 1; s <= 40 && seed == 0; s++)
            {
                _spawned.Clear();
                PlacementJob probe = Job(seed: s);
                ToSpawn(probe);
                if (_spawned[0].Site != _spawned[0].Centre)
                    seed = s;
            }

            Assert.NotEqual(0, seed);
            _log.Clear();
            _spawned.Clear();
            PlacementJob job = Job(seed: seed);
            ToSpawn(job);

            ClusterPlan plan = _spawned.Single();
            Assert.NotEqual(G17(plan.Site), G17(plan.Centre));
            Assert.Contains(_log, line => line.EndsWith(" at " + G17(plan.Site), StringComparison.Ordinal));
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

        [Fact]
        public void ALateFirstDoneWithoutAJobUsesTheJobSpawnGave()
        {
            Camp();
            PlacementJob job = Job();
            ToSpawn(job);
            for (int i = 0; i < 100 && _spawnJob.State == SpawnState.Running; i++)
            {
                _factory.Step++;
                _spawnJob.Step(1000);
            }

            _done(null);

            Assert.Equal(PlacementState.Spawned, job.State);
            Assert.Same(_spawnJob, job.Job);
        }

        [Fact]
        public void FactionsThatCancel()
        {
            Camp();
            PlacementJob job = null;
            _factions.Asked = () => job.Cancel("off");
            job = Job();

            job.Step(10000);

            Assert.Equal("off", job.Failure);
            Assert.Single(_log, line => line.StartsWith(Failed, StringComparison.Ordinal));
            Assert.Equal(0, _terrain.Calls);
            Assert.Empty(_reservations.All);
        }

        // --- the work a step counts, and exceptions whose text calls back -----------------

        /// <summary>
        /// What the job's steps should give, worked out here from PlanJob stepped in one call
        /// with the rest of the budget, for a job without checks: per step, the work it
        /// returns, as PlanJob counts it, and the candidates drawn by its end. Stops when the plan is made or the
        /// candidates are used up.
        /// </summary>
        private List<string> Reference(ThemeDef theme, int seed, int budget, ITerrain terrain)
        {
            var random = new Random(Seeds.Mix(~seed));
            Assert.Same(theme, ThemePick.From(_content.Registry, PlanContent.EarthLike, random, new List<string>()));
            RolledCluster rolled = ClusterRoll.Roll(_content.Registry, theme, PlanContent.EarthLike, seed);
            var steps = new List<string>();
            int candidates = 0;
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
                    if (state == PlanState.Planned)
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

        /// <summary>An exception whose message or text calls the test back.</summary>
        private sealed class CallingException : Exception
        {
            public Action OnMessage;
            public Action OnText;

            public override string Message
            {
                get
                {
                    if (OnMessage != null)
                        OnMessage();
                    return "it calls back";
                }
            }

            public override string ToString()
            {
                if (OnText != null)
                    OnText();
                return "CallingException: it calls back";
            }
        }

        [Fact]
        public void AnExceptionWhoseMessageCancelsKeepsTheUnexpectedFailure()
        {
            Camp();
            PlacementJob job = null;
            Check("grids", c => { throw new CallingException { OnMessage = () => job.Cancel("off") }; });
            job = Job();

            job.Step(10000);

            Assert.Equal("failed unexpectedly: CallingException: it calls back", job.Failure);
            Assert.Single(_log, line => line.StartsWith(Failed, StringComparison.Ordinal));
            Assert.Single(_log, line => line == "Scrapyard: error: director: job 3 for player 7 failed unexpectedly: CallingException: it calls back");
            Assert.Empty(_reservations.All);
        }

        [Fact]
        public void AnExceptionWhoseTextCallsTheSpawnsCallbackKeepsTheUnexpectedFailure()
        {
            Camp();
            _spawn = (plan, owner, done) =>
            {
                Spawn(plan, owner, done);
                for (int i = 0; i < 100 && _spawnJob.State == SpawnState.Running; i++)
                {
                    _factory.Step++;
                    _spawnJob.Step(1000);
                }

                throw new CallingException { OnText = () => _done(_spawnJob) };
            };
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(PieceOutcome.Added, _spawnJob.Outcomes[0]);
            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("failed unexpectedly: CallingException: it calls back", job.Failure);
            Assert.DoesNotContain(_log, line => line.Contains(": spawned as cluster"));
            Assert.DoesNotContain(_log, line => line.Contains("after the job had ended"));
            Assert.Single(_log, line => line.StartsWith(Failed, StringComparison.Ordinal));
        }

        [Fact]
        public void AnExceptionWhoseMessageCallsTheSpawnsCallbackKeepsTheUnexpectedFailure()
        {
            Camp();
            _spawn = (plan, owner, done) =>
            {
                Spawn(plan, owner, done);
                for (int i = 0; i < 100 && _spawnJob.State == SpawnState.Running; i++)
                {
                    _factory.Step++;
                    _spawnJob.Step(1000);
                }

                throw new CallingException { OnMessage = () => _done(_spawnJob) };
            };
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(PieceOutcome.Added, _spawnJob.Outcomes[0]);
            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("failed unexpectedly: CallingException: it calls back", job.Failure);
            Assert.DoesNotContain(_log, line => line.Contains(": spawned as cluster"));
            Assert.DoesNotContain(_log, line => line.Contains("after the job had ended"));
            Assert.Single(_log, line => line.StartsWith(Failed, StringComparison.Ordinal));
        }
    }
}
