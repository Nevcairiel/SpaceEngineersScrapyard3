using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.UnitTests.Planning;
using Scrapyard.UnitTests.Spawning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    /// <summary>
    /// The lines of /sy director, each written out here. A setup of its own, smaller than
    /// <see cref="DirectorTests"/>'s: a director over two ball planets, the camp theme of one
    /// hut, and spawns the test ends itself.
    /// </summary>
    public class DirectorStatusTests
    {
        private static readonly Vector3D CentreA = new Vector3D(100000, 200000, -300000);
        private const double RadiusA = 60000;
        private static readonly Vector3D CentreB = CentreA + new Vector3D(1000000, 0, 0);
        private const double RadiusB = 30000;
        private static readonly Vector3D Up = new Vector3D(0, 1, 0);
        private static readonly Vector3D East = new Vector3D(1, 0, 0);

        private const string On0 = "Director on, 0 in flight";
        private const string On1 = "Director on, 1 in flight";
        private const string NoThemes = "No themes tried";
        private const string NewFacts = "new to the director, first attempt free";
        private const string New = ": " + NewFacts;

        /// <summary>The first seed the master generator of the tests draws, new Random(1).Next().</summary>
        private const int Seed = 534011718;

        /// <summary>The second, for a second job made without a chance roll in between.</summary>
        private const int Seed2 = 237820880;

        private sealed class Spawned
        {
            public Action<SpawnJob> Done;
            public SpawnJob Job;
            public ClusterPlan Plan;
        }

        private readonly PlanContent _content = new PlanContent();
        private readonly DirectorSettings _settings = new DirectorSettings();
        private readonly ClusterTable _table = new ClusterTable();
        private readonly FakeWorld _world = new FakeWorld();
        private readonly List<ISiteCheck> _gameChecks = new List<ISiteCheck>();
        private readonly List<string> _log = new List<string>();
        private readonly List<Spawned> _spawns = new List<Spawned>();
        private readonly FakePieceFactory _factory = new FakePieceFactory();
        private readonly CountingRandom _master = new CountingRandom(1);
        private readonly ThemeDef _camp;
        private Director _director;

        public DirectorStatusTests()
        {
            _content.Structure("Hut", PlanBuilder.Box(10, 4, 10).Static().Limits(20, 0.5f));
            _camp = _content.Theme("Camp", PlanContent.Slot("Hut"));
            _camp.Weight = 1;
            _camp.Owner = "SPRT";

            _world.Planets[1] = new PlanetGround { Id = 1, Centre = CentreA, Radius = RadiusA, Info = PlanContent.EarthLike, Terrain = new SphereTerrain(CentreA, RadiusA) };
            _world.Planets[2] = new PlanetGround { Id = 2, Centre = CentreB, Radius = RadiusB, Info = PlanContent.EarthLike, Terrain = new SphereTerrain(CentreB, RadiusB) };
        }

        private Director D
        {
            get
            {
                if (_director == null)
                {
                    var factions = new FakeFactions { Founders = { { "SPRT", 42 } } };
                    _director = new Director(_content.Registry, _table, _world, factions, _gameChecks, Spawn, _settings, _master, _log.Add);
                }

                return _director;
            }
        }

        private SpawnJob Spawn(ClusterPlan plan, long owner, Action<SpawnJob> done)
        {
            var spawned = new Spawned { Plan = plan, Done = done, Job = new SpawnJob(plan, owner, _factory, _table.TakeId()) };
            _spawns.Add(spawned);
            return spawned.Job;
        }

        // --- the test's means ------------------------------------------------------------

        /// <summary>The status of the world's players now.</summary>
        private List<string> Status()
        {
            return DirectorStatus.Lines(D, _table, new List<PlayerState>(_world.States), _world.Planet);
        }

        /// <summary>A point 2 m over planet A, this far east of its top along the surface.</summary>
        private static Vector3D OnA(double metres)
        {
            double angle = metres / RadiusA;
            return CentreA + (Up * Math.Cos(angle) + East * Math.Sin(angle)) * (RadiusA + 2);
        }

        private static Vector3D OnB(double metres)
        {
            double angle = metres / RadiusB;
            return CentreB + (Up * Math.Cos(angle) + East * Math.Sin(angle)) * (RadiusB + 2);
        }

        private static PlayerState Player(long id, Vector3D position, long planet = 1, bool alive = true, bool safe = false, string name = null)
        {
            return new PlayerState { Id = id, Name = name ?? "P" + id, Alive = alive, Position = position, InSafeZone = safe, Planet = planet };
        }

        private void Put(PlayerState state)
        {
            int index = _world.States.FindIndex(s => s.Id == state.Id);
            if (index >= 0)
                _world.States[index] = state;
            else
                _world.States.Add(state);
        }

        private PlayerTravel Rec(long id)
        {
            return D.Players.SingleOrDefault(r => r.Id == id);
        }

        /// <summary>
        /// Records for these players, made as the director makes them: listed at tick 0, not
        /// alive, so each gets a record and nothing else; then they leave the world again.
        /// </summary>
        private void Meet(params long[] ids)
        {
            Assert.Equal(0, _table.Now);
            foreach (long id in ids)
                Put(Player(id, Vector3D.Zero, alive: false));
            D.Update(10000);
            foreach (long id in ids)
            {
                _world.States.RemoveAll(s => s.Id == id);
                Rec(id).EvaluateAt = 0;
            }
        }

        /// <summary>The record has a travel point there, on that planet, and its first attempt used.</summary>
        private static void Known(PlayerTravel record, Vector3D point, long planet)
        {
            record.HasPoint = true;
            record.Point = point;
            record.Planet = planet;
            record.FirstUsed = true;
        }

        /// <summary>A record for the player, with a travel point at the top of planet A and the first attempt used, and the player not in the world.</summary>
        private PlayerTravel KnownOffline(long id)
        {
            Meet(id);
            PlayerTravel record = Rec(id);
            Known(record, OnA(0), 1);
            return record;
        }

        private PlacementJob JobOf(long id)
        {
            return D.Jobs.SingleOrDefault(j => j.Player == id);
        }

        private void Tick()
        {
            _table.Tick();
            D.Update(10000);
        }

        private void TickUntil(Func<bool> done, int most = 5000)
        {
            for (int i = 0; i < most && !done(); i++)
                Tick();
            Assert.True(done(), "it did not come to pass within " + most + " ticks");
        }

        /// <summary>The player, new, on planet A, gets a job at tick 0, which is not stepped yet.</summary>
        private PlacementJob QueuedJob(long id)
        {
            Assert.Equal(0, _table.Now);
            Put(Player(id, OnA(0)));
            D.Update(10000);
            Assert.NotNull(JobOf(id));
            return JobOf(id);
        }

        private PlacementJob ToSpawning(long id)
        {
            TickUntil(() => JobOf(id) != null && JobOf(id).Spawning);
            return JobOf(id);
        }

        /// <summary>Steps the job's spawn job to its end and calls back, as the runner does, between two updates of the director.</summary>
        private void EndSpawn(PlacementJob job)
        {
            Spawned spawned = _spawns.Single(s => s.Job == job.Job);
            for (int i = 0; i < 100 && spawned.Job.State == SpawnState.Running; i++)
            {
                _factory.Step++;
                spawned.Job.Step(1000);
            }

            spawned.Done(spawned.Job);
        }

        /// <summary>Steps the job's spawn job of two huts until the anchor is in and the second hut is started.</summary>
        private void AnchorIn(PlacementJob job)
        {
            Spawned spawned = _spawns.Single(s => s.Job == job.Job);
            Assert.Equal(2, spawned.Plan.Pieces.Count);
            for (int i = 0; i < 2; i++)
            {
                _factory.Step++;
                spawned.Job.Step(1000);
            }

            Assert.Equal(PieceOutcome.Added, spawned.Job.Outcomes[0]);
            Assert.Equal(PieceOutcome.Started, spawned.Job.Outcomes[1]);
        }

        /// <summary>Every field of every record, as text, by reflection: a field added later is in it.</summary>
        private string RecordsText()
        {
            var text = new StringBuilder();
            foreach (PlayerTravel record in D.Players)
            {
                foreach (System.Reflection.FieldInfo field in typeof(PlayerTravel).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                {
                    object value = field.GetValue(record);
                    if (value is Vector3D)
                    {
                        var v = (Vector3D)value;
                        value = v.X.ToString("R", CultureInfo.InvariantCulture) + " " + v.Y.ToString("R", CultureInfo.InvariantCulture) + " " + v.Z.ToString("R", CultureInfo.InvariantCulture);
                    }

                    text.Append(field.Name).Append('=').Append(value).Append(' ');
                }

                text.Append('\n');
            }

            return text.ToString();
        }

        /// <summary>The director's whole state as the test can see it, with the draws and the log.</summary>
        private string Everything()
        {
            var text = new StringBuilder(RecordsText());
            text.Append("enabled=").Append(D.Enabled).Append('\n');
            foreach (PlacementJob job in D.Jobs)
            {
                text.Append("job ").Append(job.Id).Append(' ').Append(job.Player).Append(' ').Append(job.Seed).Append(' ').Append(job.State).Append(' ').Append(job.Spawning)
                    .Append(' ').Append(job.Theme == null ? "-" : job.Theme.Key).Append(' ').Append(job.Candidates).Append(' ').Append(job.Samples).Append(' ').Append(job.Failure).Append('\n');
            }

            foreach (KeyValuePair<string, ThemeCount> pair in D.Themes.OrderBy(p => p.Key, StringComparer.Ordinal))
                text.Append("theme ").Append(pair.Key).Append(' ').Append(pair.Value.Spawned).Append(' ').Append(pair.Value.Attempts).Append('\n');
            text.Append("draws=").Append(_master.Draws).Append('\n');
            foreach (string line in _log)
                text.Append(line).Append('\n');
            return text.ToString();
        }

        private static int Bytes(string line)
        {
            return Encoding.UTF8.GetByteCount(line);
        }

        // --- the header --------------------------------------------------------------------

        [Fact]
        public void ADirectorWithNobodyAndNothing()
        {
            Assert.Equal(new[] { On0, "No players or theme attempts" }, Status());
        }

        [Fact]
        public void OffIsSaidInTheHeader()
        {
            Put(Player(7, OnA(0)));
            D.Enabled = false;

            Assert.Equal("Director off", DirectorStatus.Header(D));
            Assert.Equal(new[] { "Director off", "P7" + New, NoThemes }, Status());
        }

        [Fact]
        public void OffWithASpawnFinishingIsStillOff()
        {
            QueuedJob(7);
            ToSpawning(7);

            D.Enabled = false;

            Assert.Single(D.Jobs);
            Assert.Equal("Director off", DirectorStatus.Header(D));
            Assert.Equal(new[]
            {
                "Director off",
                "job 1 for P7, Camp (T), seed " + Seed + ", spawning",
                "P7: no travel point, first attempt free, attempt open, job 1 in flight",
                "Themes (spawns/attempts): Camp (T) 0 of 1",
            }, Status());
        }

        [Fact]
        public void TheHeaderCountsTheJobsInFlight()
        {
            QueuedJob(7);

            Assert.Equal(On1, DirectorStatus.Header(D));
            Assert.Equal(On1, Status()[0]);
        }

        // --- a player's line: each fact alone ----------------------------------------------

        [Fact]
        public void AConnectedPlayerWithoutARecordIsNewAndGetsNone()
        {
            Put(Player(7, OnA(0)));

            Assert.Equal(new[] { On0, "P7" + New, NoThemes }, Status());
            Assert.Empty(D.Players);
        }

        [Theory]
        [InlineData(true, 1L, true, "P7: in a safe zone, 0 of 6000 m from the travel point")]
        [InlineData(true, 0L, false, "P7: not on a planet")]
        [InlineData(true, 0L, true, "P7: not on a planet, in a safe zone")]
        [InlineData(false, 1L, false, "P7: dead")]
        [InlineData(false, 0L, false, "P7: dead")]
        public void WhereThePlayerIs(bool alive, long planet, bool safe, string expected)
        {
            Meet(7);
            Known(Rec(7), OnA(0), 1);
            Put(Player(7, OnA(0), planet, alive, safe));

            Assert.Equal(new[] { On0, expected, NoThemes }, Status());
        }

        [Fact]
        public void ANewPlayerWhoIsDeadOrOffAPlanet()
        {
            Put(Player(7, OnA(0), alive: false));
            Put(Player(8, OnA(0), planet: 0));
            Put(Player(9, OnA(0), safe: true));

            Assert.Equal(new[] { On0, "P7: dead, " + NewFacts, "P8: not on a planet, " + NewFacts, "P9: in a safe zone, " + NewFacts, NoThemes }, Status());
        }

        [Theory]
        [InlineData(4210.4, "P7: 4210 of 6000 m from the travel point")]
        [InlineData(5999.6, "P7: 5999 of 6000 m from the travel point")]
        [InlineData(6000.4, "P7: 6000 of 6000 m from the travel point")]
        [InlineData(0.0, "P7: 0 of 6000 m from the travel point")]
        [InlineData(-1000.5, "P7: 1000 of 6000 m from the travel point")]
        public void TheDistanceFromTheTravelPointRoundedDown(double metres, string expected)
        {
            Meet(7);
            Known(Rec(7), OnA(0), 1);
            Put(Player(7, OnA(metres)));

            Assert.Equal(new[] { On0, expected, NoThemes }, Status());
        }

        [Fact]
        public void TheDistanceIsFromWhereThePlayerIsNowAndFallsWhenTheyTurnBack()
        {
            Meet(7);
            Known(Rec(7), OnA(0), 1);
            Put(Player(7, OnA(4210.4)));
            Assert.Equal("P7: 4210 of 6000 m from the travel point", Status()[1]);

            Put(Player(7, OnA(1000.5)));
            Assert.Equal("P7: 1000 of 6000 m from the travel point", Status()[1]);
        }

        [Fact]
        public void TheTriggerIsTheLiveSettings()
        {
            Meet(7);
            Known(Rec(7), OnA(0), 1);
            Put(Player(7, OnA(4210.4)));
            _settings.TravelDistanceTrigger = 2500.25;

            Assert.Equal("P7: 4210 of 2500.25 m from the travel point", Status()[1]);
        }

        [Fact]
        public void NoTravelPoint()
        {
            Meet(7);
            Put(Player(7, OnA(0)));

            Assert.Equal(new[] { On0, "P7: no travel point, first attempt free", NoThemes }, Status());
        }

        [Fact]
        public void ATravelPointOnAnotherPlanet()
        {
            Meet(7);
            Known(Rec(7), OnB(0), 2);
            Put(Player(7, OnA(0)));

            Assert.Equal(new[] { On0, "P7: travel point on another planet", NoThemes }, Status());
        }

        [Fact]
        public void ADistanceNotKnownWhenThePlanetIsNotThere()
        {
            Meet(7);
            Known(Rec(7), OnA(0), 3);
            Put(Player(7, OnA(10), planet: 3));

            Assert.Equal(new[] { On0, "P7: distance not known", NoThemes }, Status());
        }

        [Fact]
        public void ADistanceNotKnownWhenThePointCanNotBeMeasuredFrom()
        {
            Meet(7, 8, 9);
            Known(Rec(7), CentreA, 1);
            Known(Rec(8), new Vector3D(double.NaN, 0, 0), 1);
            Known(Rec(9), OnA(0), 1);
            Put(Player(7, OnA(10)));
            Put(Player(8, OnA(10)));
            Put(Player(9, new Vector3D(double.PositiveInfinity, 0, 0)));

            Assert.Equal(new[] { On0, "P7: distance not known", "P8: distance not known", "P9: distance not known", NoThemes }, Status());
        }

        // Infinities placed so that the cross and dot products of the measure are infinite,
        // not NaN. On .NET Framework, which the game and these tests run on, Atan2 of two
        // infinities is NaN, so the measure's own NaN check would catch them too; on .NET
        // Core it is a quarter turn, a distance of a number. Either way: no distance.
        [Fact]
        public void ADistanceNotKnownForInfinitiesWhoseProductsAreInfinite()
        {
            Vector3D diagonal = Vector3D.Normalize(new Vector3D(1, 1, 1));
            Meet(7, 8);
            Known(Rec(7), CentreA + diagonal * RadiusA, 1);
            Known(Rec(8), CentreA + new Vector3D(double.PositiveInfinity, 0, 0), 1);
            Put(Player(7, CentreA + new Vector3D(double.PositiveInfinity, 100, 100)));
            Put(Player(8, CentreA + diagonal * (RadiusA + 2)));

            Assert.Equal(new[] { On0, "P7: distance not known", "P8: distance not known", NoThemes }, Status());
        }

        [Fact]
        public void ADistanceNotKnownOnAPlanetWhoseCentreIsNoNumber()
        {
            _world.Planets[3] = new PlanetGround { Id = 3, Centre = new Vector3D(double.NegativeInfinity, 0, 0), Radius = RadiusA, Info = PlanContent.EarthLike, Terrain = _world.Planets[1].Terrain };
            _world.Planets[4] = new PlanetGround { Id = 4, Centre = new Vector3D(double.NaN, 0, 0), Radius = RadiusA, Info = PlanContent.EarthLike, Terrain = _world.Planets[1].Terrain };
            Meet(7, 8);
            Known(Rec(7), new Vector3D(0, -100, -100), 3);
            Known(Rec(8), new Vector3D(0, -100, -100), 4);
            Put(Player(7, new Vector3D(0, 100, 100), planet: 3));
            Put(Player(8, new Vector3D(0, 100, 100), planet: 4));

            Assert.Equal(new[] { On0, "P7: distance not known", "P8: distance not known", NoThemes }, Status());
        }

        [Fact]
        public void ADistanceNotKnownOnAPlanetOfAnInfiniteRadius()
        {
            _world.Planets[3] = new PlanetGround { Id = 3, Centre = CentreB, Radius = double.PositiveInfinity, Info = PlanContent.EarthLike, Terrain = new SphereTerrain(CentreB, RadiusB) };
            Meet(7);
            Known(Rec(7), OnB(0), 3);
            Put(Player(7, OnB(10), planet: 3));

            Assert.Equal(new[] { On0, "P7: distance not known", NoThemes }, Status());
        }

        // Within a metre of the centre no distance; at a metre and beyond one, from the
        // centre a quarter turn to the travel point at the top: 60000 m times pi / 2. Along an
        // axis from the centre's whole numbers, so that the metre is exactly a metre.
        [Theory]
        [InlineData(0.5, "P7: distance not known")]
        [InlineData(1.0, "P7: 94247 of 6000 m from the travel point")]
        [InlineData(2.0, "P7: 94247 of 6000 m from the travel point")]
        public void ADistanceNotKnownOnlyWithinAMetreOfTheCentre(double metres, string expected)
        {
            Meet(7);
            Known(Rec(7), OnA(0), 1);
            Put(Player(7, CentreA + East * metres));

            Assert.Equal(new[] { On0, expected, NoThemes }, Status());
        }

        [Fact]
        public void ADistanceNotKnownWhenItIsNaNOnly()
        {
            // No angle at all, times an infinite radius: NaN, not an infinity.
            _world.Planets[3] = new PlanetGround { Id = 3, Centre = CentreB, Radius = double.PositiveInfinity, Info = PlanContent.EarthLike, Terrain = new SphereTerrain(CentreB, RadiusB) };
            Meet(7);
            Known(Rec(7), OnB(0), 3);
            Put(Player(7, OnB(0), planet: 3));

            Assert.Equal(new[] { On0, "P7: distance not known", NoThemes }, Status());
        }

        [Fact]
        public void ADistanceNotKnownForAPlayerAtThePlanetsCentre()
        {
            Meet(7);
            Known(Rec(7), OnA(0), 1);
            Put(Player(7, CentreA));

            Assert.Equal(new[] { On0, "P7: distance not known", NoThemes }, Status());
        }

        [Fact]
        public void ADistanceNotKnownOnAPlanetWithoutARadius()
        {
            _world.Planets[3] = new PlanetGround { Id = 3, Centre = CentreB, Radius = 0, Info = PlanContent.EarthLike, Terrain = new SphereTerrain(CentreB, RadiusB) };
            Meet(7);
            Known(Rec(7), OnB(0), 3);
            Put(Player(7, OnB(10), planet: 3));

            Assert.Equal(new[] { On0, "P7: distance not known", NoThemes }, Status());
        }

        [Fact]
        public void NoNumberFromADeadPlayersPositionAndNoPlanetAsked()
        {
            Meet(7);
            Known(Rec(7), OnA(0), 1);
            Put(Player(7, OnA(4210.4), alive: false));
            _world.PlanetsAsked.Clear();

            Assert.Equal(new[] { On0, "P7: dead", NoThemes }, Status());
            Assert.Empty(_world.PlanetsAsked);
        }

        [Fact]
        public void FirstAttemptFreeAndAttemptOpenAlone()
        {
            Meet(7, 8);
            Known(Rec(7), OnA(0), 1);
            Rec(7).FirstUsed = false;
            Known(Rec(8), OnA(0), 1);
            Rec(8).Open = true;

            Assert.Equal(new[] { On0, "7, offline: first attempt free", "8, offline: attempt open", NoThemes }, Status());
        }

        [Fact]
        public void AnOfflineRecordWithNothingToSayIsItsWhoAlone()
        {
            KnownOffline(7);

            Assert.Equal(new[] { On0, "7, offline", NoThemes }, Status());
        }

        [Fact]
        public void ALastOutcome()
        {
            KnownOffline(7).Outcome = "the area is full (10 of 10)";

            Assert.Equal(new[] { On0, "7, offline: last: the area is full (10 of 10)", NoThemes }, Status());
        }

        [Fact]
        public void AWaitForASlot()
        {
            KnownOffline(7).WaitingSince = 5;

            Assert.Equal(new[] { On0, "7, offline: waiting for a placement slot", NoThemes }, Status());
        }

        [Theory]
        [InlineData(1L, 0L, "7, offline: retry not before 1 s")]
        [InlineData(0L, 1L, "7, offline: cooldown 1 s")]
        [InlineData(0L, 0L, "7, offline")]
        [InlineData(-5L, -7200L, "7, offline")]
        [InlineData(60L, 61L, "7, offline: retry not before 1 s, cooldown 2 s")]
        [InlineData(2520L, 5161L, "7, offline: retry not before 42 s, cooldown 87 s")]
        public void TheSecondsLeftOfARetryAndACooldown(long retryLeft, long cooldownLeft, string expected)
        {
            PlayerTravel record = KnownOffline(7);
            for (int i = 0; i < 100; i++)
                _table.Tick();
            record.RetryAt = 100 + retryLeft;
            record.CooldownUntil = 100 + cooldownLeft;

            Assert.Equal(new[] { On0, expected, NoThemes }, Status());
        }

        // --- facts side by side -------------------------------------------------------------

        [Fact]
        public void FreeAndOpen()
        {
            Meet(7);
            Rec(7).Open = true;
            Put(Player(7, OnA(0)));

            Assert.Equal(new[] { On0, "P7: no travel point, first attempt free, attempt open", NoThemes }, Status());
        }

        [Fact]
        public void OpenBelowTheTrigger()
        {
            Meet(7);
            Known(Rec(7), OnA(0), 1);
            Rec(7).Open = true;
            Put(Player(7, OnA(100.5)));

            Assert.Equal(new[] { On0, "P7: 100 of 6000 m from the travel point, attempt open", NoThemes }, Status());
        }

        [Fact]
        public void AWaitBeforeAnAttemptIsOpen()
        {
            Meet(7);
            Known(Rec(7), OnA(0), 1);
            Rec(7).WaitingSince = 1;
            Put(Player(7, OnA(6500.5)));

            Assert.Equal(new[] { On0, "P7: 6500 of 6000 m from the travel point, waiting for a placement slot", NoThemes }, Status());
        }

        [Fact]
        public void AnOldOutcomeBesideARunningJob()
        {
            QueuedJob(7);
            Rec(7).Outcome = "the chance said no";

            Assert.Equal(new[]
            {
                On1,
                "job 1 for P7, seed " + Seed + ", queued",
                "P7: no travel point, first attempt free, attempt open, job 1 in flight, last: the chance said no",
                NoThemes,
            }, Status());
        }

        [Fact]
        public void EveryFactAtOnce()
        {
            Meet(7);
            PlayerTravel record = Rec(7);
            Known(record, OnA(0), 1);
            record.FirstUsed = false;
            record.Open = true;
            record.WaitingSince = 1;
            record.RetryAt = 60;
            record.CooldownUntil = 120;
            record.Outcome = "another placement is in flight";
            Put(Player(7, OnA(300.5), safe: true));

            Assert.Equal(new[]
            {
                On0,
                "P7: in a safe zone, 300 of 6000 m from the travel point, first attempt free, attempt open, waiting for a placement slot, retry not before 1 s, cooldown 2 s, last: another placement is in flight",
                NoThemes,
            }, Status());
        }

        // --- the jobs -------------------------------------------------------------------------

        [Fact]
        public void AJobThatHasNoThemeYetIsQueued()
        {
            QueuedJob(7);

            Assert.Equal("job 1 for P7, seed " + Seed + ", queued", Status()[1]);
        }

        [Fact]
        public void AJobTryingCandidatesOfTheLiveSettings()
        {
            _gameChecks.Add(new FakeCheck("grids", c => "a grid"));
            QueuedJob(7);
            Tick();

            Assert.Equal("job 1 for P7, Camp (T), seed " + Seed + ", 4 of 24 candidates tried", Status()[1]);
            _settings.MaxCandidatesPerJob = 30;
            Assert.Equal("job 1 for P7, Camp (T), seed " + Seed + ", 4 of 30 candidates tried", Status()[1]);
        }

        [Fact]
        public void AJobThatSpawns()
        {
            QueuedJob(7);
            ToSpawning(7);

            Assert.Equal("job 1 for P7, Camp (T), seed " + Seed + ", spawning", Status()[1]);
        }

        [Fact]
        public void AJobTheRunnerEndedIsFinishingUntilTheDirectorTakesItOut()
        {
            QueuedJob(7);
            EndSpawn(ToSpawning(7));

            Assert.Equal(new[]
            {
                On1,
                "job 1 for P7, Camp (T), seed " + Seed + ", spawned, finishing",
                "P7: no travel point, first attempt free, attempt open, job 1 in flight",
                "Themes (spawns/attempts): Camp (T) 1 of 1",
            }, Status());

            Tick();
            Assert.Equal(new[]
            {
                On0,
                "P7: 0 of 6000 m from the travel point, cooldown 120 s, last: spawned the theme 'T/Camp' as cluster 1",
                "Themes (spawns/attempts): Camp (T) 1 of 1",
            }, Status());
        }

        [Fact]
        public void AJobWhoseSpawnFailedIsFinishing()
        {
            _factory.Fails("Hut", "it broke");
            QueuedJob(7);
            PlacementJob job = ToSpawning(7);
            EndSpawn(job);

            // Picked counts it until the director takes it out, and the attempt then.
            Assert.Equal(new[]
            {
                On1,
                "job 1 for P7, Camp (T), seed " + Seed + ", failed, finishing",
                "P7: no travel point, first attempt free, attempt open, job 1 in flight",
                "Themes (spawns/attempts): Camp (T) 0 of 1",
            }, Status());

            Tick();
            Assert.Empty(D.Jobs);
            Assert.Equal(new[]
            {
                On0,
                "P7: no travel point, first attempt free, attempt open, retry not before 60 s, last: T/Hut: it broke",
                "Themes (spawns/attempts): Camp (T) 0 of 1",
            }, Status());
        }

        [Fact]
        public void AJobThatFailedUnexpectedlyShowsAFixedSentenceAndALaterOutcomeIsShownAsItIs()
        {
            // Exception details stay on the server.
            _gameChecks.Add(new FakeCheck("grids", c => { throw new InvalidOperationException("the check throws"); }));
            QueuedJob(7);
            TickUntil(() => JobOf(7) == null);

            Assert.Equal("failed unexpectedly: InvalidOperationException: the check throws", Rec(7).Outcome);
            Assert.Equal(new[]
            {
                On0,
                "P7: no travel point, first attempt free, attempt open, retry not before 60 s, last: Spawn failed. Check the server log.",
                "Themes (spawns/attempts): Camp (T) 0 of 1",
            }, Status());

            Rec(7).Outcome = "the area is full (10 of 10)";
            Assert.Equal("P7: no travel point, first attempt free, attempt open, retry not before 60 s, last: the area is full (10 of 10)", Status()[1]);
        }

        [Fact]
        public void AJobCancelledBeforeItHadAThemeIsFinishingWithoutOne()
        {
            QueuedJob(7).Cancel(null);

            Assert.Equal(new[] { On1, "job 1 for P7, seed " + Seed + ", failed, finishing", "P7: no travel point, first attempt free, attempt open, job 1 in flight", NoThemes }, Status());
        }

        [Fact]
        public void TheOwnerOfAJobWhoIsNotAmongTheEight()
        {
            QueuedJob(9);
            for (long id = 1; id <= 8; id++)
                Put(Player(id, OnA(0)));

            var expected = new List<string> { On1, "job 1 for P9, seed " + Seed + ", queued" };
            for (long id = 1; id <= 8; id++)
                expected.Add("P" + id + New);
            expected.Add("P9: no travel point, first attempt free, attempt open, job 1 in flight");
            expected.Add(NoThemes);
            Assert.Equal(expected, Status());

            // Not connected: by identity id.
            _world.States.RemoveAll(s => s.Id == 9);
            expected[10] = "9, offline: no travel point, first attempt free, attempt open, job 1 in flight";
            expected[1] = "job 1 for 9, seed " + Seed + ", queued";
            Assert.Equal(expected, Status());
        }

        // --- which players --------------------------------------------------------------------

        [Fact]
        public void ExactlyEightPlayersSayNoMore()
        {
            for (long id = 1; id <= 8; id++)
                Put(Player(id, OnA(0)));

            var expected = new List<string> { On0 };
            for (long id = 1; id <= 8; id++)
                expected.Add("P" + id + New);
            expected.Add(NoThemes);
            Assert.Equal(expected, Status());
        }

        [Fact]
        public void NineNewPlayersAreAllListedByIdAndGetNoRecord()
        {
            for (long id = 1; id <= 9; id++)
                Put(Player(id, OnA(0)));

            var expected = new List<string> { On0 };
            for (long id = 1; id <= 9; id++)
                expected.Add("P" + id + New);
            expected.Add(NoThemes);
            Assert.Equal(expected, Status());
            Assert.Empty(D.Players);
        }

        // One player with a job, the other waiting for the slot; then both with a job of the
        // same theme, and one of them finished.
        [Fact]
        public void TwoPlayersOneWithAJobTheOtherWaitingThenTwoJobsOfOneTheme()
        {
            Put(Player(7, OnA(0)));
            Put(Player(8, OnB(0), planet: 2));
            D.Update(10000);

            Assert.Equal(new[]
            {
                On1,
                "job 1 for P7, seed " + Seed + ", queued",
                "P7: no travel point, first attempt free, attempt open, job 1 in flight",
                "P8: no travel point, first attempt free, waiting for a placement slot, last: another placement is in flight",
                NoThemes,
            }, Status());

            _settings.MaxSpawnsInFlight = 2;
            TickUntil(() => JobOf(8) != null);
            TickUntil(() => JobOf(7).Spawning && JobOf(8).Spawning);
            Assert.Equal(new[]
            {
                "Director on, 2 in flight",
                "job 1 for P7, Camp (T), seed " + Seed + ", spawning",
                "job 2 for P8, Camp (T), seed " + Seed2 + ", spawning",
                "P7: no travel point, first attempt free, attempt open, job 1 in flight",
                "P8: no travel point, first attempt free, attempt open, job 2 in flight, last: another placement is in flight",
                "Themes (spawns/attempts): Camp (T) 0 of 2",
            }, Status());

            EndSpawn(JobOf(7));
            Tick();
            Assert.Equal(1, D.Themes["T/Camp"].Attempts);
            Assert.Equal("Themes (spawns/attempts): Camp (T) 1 of 2", Status().Last());
        }

        [Fact]
        public void ConnectedFirstThenRecordsNotConnectedEachByIdentityId()
        {
            Meet(4, 30, 2);
            Put(Player(20, OnA(0)));
            Put(Player(3, OnA(0)));
            Put(Player(4, OnA(0)));

            Assert.Equal(new[]
            {
                On0,
                "P3" + New,
                "P4: no travel point, first attempt free",
                "P20" + New,
                "2, offline: no travel point, first attempt free",
                "30, offline: no travel point, first attempt free",
                NoThemes,
            }, Status());
        }

        [Fact]
        public void TwoIdentitiesOfOneName()
        {
            Put(Player(1, OnA(0), name: "Sam"));
            Put(Player(2, OnA(0), name: "Sam", alive: false));

            Assert.Equal(new[] { On0, "Sam" + New, "Sam: dead, " + NewFacts, NoThemes }, Status());
        }

        [Fact]
        public void AnIdentityListedTwiceCountsByItsFirst()
        {
            Meet(7);
            Known(Rec(7), OnA(0), 1);
            _world.States.Add(Player(7, OnA(4210.4)));
            _world.States.Add(Player(7, OnA(0), alive: false, name: "Other"));

            Assert.Equal(new[] { On0, "P7: 4210 of 6000 m from the travel point", NoThemes }, Status());

            _world.States.Reverse();
            Assert.Equal(new[] { On0, "Other: dead", NoThemes }, Status());
        }

        [Fact]
        public void APlayerWithoutANameIsNamedByTheirIdentityId()
        {
            Put(Player(7, OnA(0), name: ""));

            Assert.Equal(new[] { On0, "7" + New, NoThemes }, Status());
        }

        // --- the themes -----------------------------------------------------------------------

        [Fact]
        public void TheThemesBeforeTheLandingAfterItAndAfterTheJobIsOut()
        {
            _camp.Slots.Add(PlanContent.Slot("Hut", PlanContent.Scatter(20, 30)));
            QueuedJob(7);
            Assert.Equal(NoThemes, Status().Last());

            PlacementJob job = ToSpawning(7);
            Assert.Equal("Themes (spawns/attempts): Camp (T) 0 of 1", Status().Last());

            // The landing is counted at the director's next update, the attempt not yet.
            AnchorIn(job);
            Tick();
            Assert.Equal(1, D.Themes["T/Camp"].Spawned);
            Assert.Equal(0, D.Themes["T/Camp"].Attempts);
            Assert.Equal(new[]
            {
                On1,
                "job 1 for P7, Camp (T), seed " + Seed + ", spawning",
                "P7: 0 of 6000 m from the travel point, job 1 in flight, cooldown 120 s, last: spawned the theme 'T/Camp' as cluster 1",
                "Themes (spawns/attempts): Camp (T) 1 of 1",
            }, Status());

            EndSpawn(job);
            Tick();
            Assert.Empty(D.Jobs);
            Assert.Equal("Themes (spawns/attempts): Camp (T) 1 of 1", Status().Last());
        }

        [Fact]
        public void AJobThatFoundNoThemeTriesNone()
        {
            QueuedJob(7);
            _content.Registry.Themes.Clear();
            Tick();

            Assert.Empty(D.Jobs);
            Assert.Equal(new[] { On0, "P7: no travel point, first attempt free, attempt open, retry not before 60 s, last: no theme for this planet (EarthLike)", NoThemes }, Status());
        }

        [Fact]
        public void TheThemesByKeyInOrdinalOrder()
        {
            D.Themes["T/b"] = new ThemeCount { Attempts = 2, Spawned = 1 };
            D.Themes["T/B"] = new ThemeCount { Attempts = 3 };
            D.Themes["S/a"] = new ThemeCount { Attempts = 1, Spawned = 1 };
            D.Themes["T/a"] = new ThemeCount();

            Assert.Equal("Themes (spawns/attempts): a (S) 1 of 1, B (T) 0 of 3, a (T) 0 of 0, b (T) 1 of 2", Status().Last());
        }

        // Themes of mod M, each 101 bytes in the status ("k000xx…x (M) 1 of 2"), landed once
        // of two picked. Returns them as the status is to show them.
        private List<string> ManyThemes(int count)
        {
            var items = new List<string>();
            for (int i = 0; i < count; i++)
            {
                string id = "k" + i.ToString("000", CultureInfo.InvariantCulture) + new string('x', 86);
                D.Themes["M/" + id] = new ThemeCount { Attempts = 2, Spawned = 1 };
                items.Add(id + " (M) 1 of 2");
            }

            return items;
        }

        [Fact]
        public void TheThemesGoOverAsManyLinesAsTheyNeedBrokenBetweenTwo()
        {
            List<string> items = ManyThemes(37);

            // 26 bytes before the first, 2 between two: 18 of 101 bytes are 1878, 19 would be 1981.
            List<string> lines = Status();
            Assert.Equal(new[]
            {
                On0,
                "No players",
                "Themes (spawns/attempts): " + string.Join(", ", items.GetRange(0, 18)),
                "Themes (spawns/attempts): " + string.Join(", ", items.GetRange(18, 18)),
                "Themes (spawns/attempts): " + items[36],
            }, lines);
            Assert.Equal(1878, Bytes(lines[2]));
        }

        [Fact]
        public void IncludeThemesBeyondTwentyLines()
        {
            List<string> items = ManyThemes(365);

            List<string> lines = Status();
            Assert.Equal(2 + 20 + 1, lines.Count);
            Assert.Equal("Themes (spawns/attempts): " + string.Join(", ", items.GetRange(342, 18)), lines[21]);
            Assert.Equal("Themes (spawns/attempts): " + string.Join(", ", items.GetRange(360, 5)), lines[22]);
            Assert.True(lines.All(line => Bytes(line) <= 1900));
        }

        [Fact]
        public void ExactlyTwentyLinesOfThemesSayNoMore()
        {
            List<string> items = ManyThemes(360);

            List<string> lines = Status();
            Assert.Equal(2 + 20, lines.Count);
            Assert.Equal("Themes (spawns/attempts): " + string.Join(", ", items.GetRange(342, 18)), lines[21]);
        }

        // Two themes of these many bytes each in the status ("a…x (M) 0 of 1"), picked once.
        private void TwoThemes(int first, int second)
        {
            D.Themes["M/a" + new string('x', first - 12)] = new ThemeCount { Attempts = 1 };
            D.Themes["M/b" + new string('x', second - 12)] = new ThemeCount { Attempts = 1 };
        }

        [Fact]
        public void TwoThemesThatMakeALineOfExactlyTheMostBytesStayOnIt()
        {
            // The heading's 26 bytes, 936, the separator's 2 and 936 again are 1900.
            TwoThemes(936, 936);

            List<string> lines = Status();
            Assert.Equal(new[] { On0, "No players", "Themes (spawns/attempts): a" + new string('x', 924) + " (M) 0 of 1, b" + new string('x', 924) + " (M) 0 of 1" }, lines);
            Assert.Equal(1900, Bytes(lines[2]));
        }

        [Fact]
        public void ThemesAreCountedInBytesNotCharacters()
        {
            // The second has one "é", two bytes: 936 and 937 bytes are one over, though 936
            // and 936 characters would fit.
            D.Themes["M/a" + new string('x', 924)] = new ThemeCount { Attempts = 1 };
            D.Themes["M/b\u00e9" + new string('x', 923)] = new ThemeCount { Attempts = 1 };

            Assert.Equal(new[]
            {
                On0,
                "No players",
                "Themes (spawns/attempts): a" + new string('x', 924) + " (M) 0 of 1",
                "Themes (spawns/attempts): b\u00e9" + new string('x', 923) + " (M) 0 of 1",
            }, Status());
        }

        [Fact]
        public void TheSeparatorsBeforeCountForTheNextTheme()
        {
            // 26, 600, 2, 600, 2 and 671 bytes are 1901: the third goes on a line of its own.
            D.Themes["M/a" + new string('x', 588)] = new ThemeCount { Attempts = 1 };
            D.Themes["M/b" + new string('x', 588)] = new ThemeCount { Attempts = 1 };
            D.Themes["M/c" + new string('x', 659)] = new ThemeCount { Attempts = 1 };

            Assert.Equal(new[]
            {
                On0,
                "No players",
                "Themes (spawns/attempts): a" + new string('x', 588) + " (M) 0 of 1, b" + new string('x', 588) + " (M) 0 of 1",
                "Themes (spawns/attempts): c" + new string('x', 659) + " (M) 0 of 1",
            }, Status());
        }

        [Fact]
        public void TwoThemesOneByteOverTheMostGoOnTwoLines()
        {
            TwoThemes(936, 937);

            Assert.Equal(new[]
            {
                On0,
                "No players",
                "Themes (spawns/attempts): a" + new string('x', 924) + " (M) 0 of 1",
                "Themes (spawns/attempts): b" + new string('x', 925) + " (M) 0 of 1",
            }, Status());
        }

        [Fact]
        public void KeepLongThemeBeforeAnotherTheme()
        {
            D.Themes["M/" + new string('y', 2000)] = new ThemeCount { Attempts = 1 };
            D.Themes["N/z"] = new ThemeCount { Attempts = 1 };

            Assert.Equal(new[] { On0, "No players", "Themes (spawns/attempts): " + new string('y', 2000) + " (M) 0 of 1", "Themes (spawns/attempts): z (N) 0 of 1" }, Status());
        }

        [Fact]
        public void LongNamesInJobsAreKept()
        {
            QueuedJob(7);
            Put(Player(7, OnA(0), name: new string('a', 2000)));

            List<string> lines = Status();
            Assert.StartsWith("job 1 for " + new string('a', 2000), lines[1]);
            Assert.StartsWith(new string('a', 2000), lines[2]);
        }

        [Fact]
        public void ControlCharactersInAThemesNameBecomeSpacesInTheJobAndTheThemes()
        {
            _camp.Id = "Ca\tm\np";
            QueuedJob(7);
            ToSpawning(7);

            List<string> lines = Status();
            Assert.Equal("job 1 for P7, Ca m p (T), seed " + Seed + ", spawning", lines[1]);
            Assert.Equal("Themes (spawns/attempts): Ca m p (T) 0 of 1", lines.Last());
        }

        [Fact]
        public void KeepEntireLongTheme()
        {
            string id = new string('y', 2000);
            D.Themes["M/" + id] = new ThemeCount { Attempts = 1 };

            string line = Status().Last();
            Assert.Equal("Themes (spawns/attempts): " + id + " (M) 0 of 1", line);
        }

        // --- the size of a line, and what a name holds ---------------------------------------

        [Fact]
        public void ALineOfExactlyTheMostBytesIsKept()
        {
            string name = new string('a', 1900 - New.Length);
            Put(Player(7, OnA(0), name: name));

            Assert.Equal(name + New, Status()[1]);
            Assert.Equal(1900, Bytes(Status()[1]));
        }

        [Fact]
        public void ACharacterOfTwoUnitsInALineOfExactlyTheMostBytesIsKept()
        {
            // The emoji is two UTF-16 units and four bytes.
            string name = new string('a', 1896 - New.Length) + "\U0001F600";
            Put(Player(7, OnA(0), name: name));

            Assert.Equal(name + New, Status()[1]);
            Assert.Equal(1900, Bytes(Status()[1]));
        }

        [Theory]
        [InlineData(6000.003, 6000.004, "6000/6000.004 m")]
        [InlineData(6000.004, 6000.004, "6000.004/6000.004 m")]
        [InlineData(6000.005, 6000.004, "6000.004/6000.004 m")]
        [InlineData(0.1, 0.2, "0/0.2 m")]
        [InlineData(0.2, 0.2, "0.2/0.2 m")]
        public void NeverShowEarlyArrival(double distance, double trigger, string expected)
        {
            Assert.Equal(expected, DirectorStatus.Progress(distance, trigger, true));
        }

        [Fact]
        public void StatusOnlyShowsTheRequester()
        {
            QueuedJob(7);
            Put(Player(8, OnA(0), name: "Other"));
            string Ask(long id) => DirectorStatus.Summary(D, _table.Now, _world.States, _world.Planet, id);
            Assert.Equal("Director on, 1 active job", Ask(0));
            Assert.Equal(Ask(0), Ask(9));
            Assert.Contains("placing", Ask(7));
            Assert.DoesNotContain("placing", Ask(8));
            Assert.DoesNotContain("Other", Ask(7));
            Assert.Equal(2, Ask(8).Split('\n').Length);
        }

        // --- the chat form ----------------------------------------------------------------------

        /// <summary>What /sy director tells the player who asks.</summary>
        private string Brief(long requester)
        {
            return DirectorStatus.Summary(D, _table.Now, _world.States, _world.Planet, requester);
        }

        [Fact]
        public void TheBriefHeaderSaysOnOrOffAndCountsTheJobs()
        {
            Assert.Equal("Director on, 0 active jobs", Brief(0));

            QueuedJob(7);
            Assert.Equal("Director on, 1 active job", Brief(0));

            D.Enabled = false;
            Assert.Equal("Director off, 0 active jobs", Brief(0));
        }

        [Theory]
        [InlineData(true, 1L, true, "You: in a safe zone, 0/6000 m")]
        [InlineData(true, 0L, false, "You: not on a planet")]
        [InlineData(false, 1L, false, "You: dead")]
        public void TheBriefLineSaysWhereThePlayerIs(bool alive, long planet, bool safe, string expected)
        {
            Meet(7);
            Known(Rec(7), OnA(0), 1);
            Put(Player(7, OnA(0), planet, alive, safe));

            Assert.Equal("Director on, 0 active jobs\n" + expected, Brief(7));
        }

        [Fact]
        public void TheBriefLineSaysWhetherTheJobPlacesOrSpawns()
        {
            QueuedJob(7);
            Assert.Equal("Director on, 1 active job\nYou: no travel point, first attempt free, attempt open, placing", Brief(7));

            ToSpawning(7);
            Assert.Equal("Director on, 1 active job\nYou: no travel point, first attempt free, attempt open, spawning", Brief(7));
        }

        [Fact]
        public void TheBriefLineHasEveryWaitButNoOutcome()
        {
            Meet(7);
            PlayerTravel record = Rec(7);
            Known(record, OnA(0), 1);
            record.WaitingSince = 1;
            record.RetryAt = 60;
            record.CooldownUntil = 120;
            record.Outcome = "another placement is in flight";
            Put(Player(7, OnA(300.5)));

            Assert.Equal("Director on, 0 active jobs\nYou: 300/6000 m, waiting for a placement slot, retry not before 1 s, cooldown 2 s", Brief(7));
        }

        [Fact]
        public void LineBreaksAndControlCharactersInANameBecomeSpaces()
        {
            QueuedJob(7);
            Put(Player(7, OnA(0), name: "Sa\nm\r\nX\tY\u0085Z\u2028W\u2029V"));
            Rec(7).Outcome = "two\nlines";

            Assert.Equal(new[]
            {
                On1,
                "job 1 for Sa m  X Y Z W V, seed " + Seed + ", queued",
                "Sa m  X Y Z W V: no travel point, first attempt free, attempt open, job 1 in flight, last: two lines",
                NoThemes,
            }, Status());
        }

        // --- reading changes nothing -----------------------------------------------------------

        [Fact]
        public void AStatusChangesNothing()
        {
            _camp.Slots.Add(PlanContent.Slot("Hut", PlanContent.Scatter(20, 30)));
            Meet(5);
            QueuedJob(7);
            PlacementJob job = ToSpawning(7);
            AnchorIn(job);
            Tick();

            // Connected, without a record.
            Put(Player(8, OnA(3000.5)));
            Put(Player(9, OnA(0), alive: false));

            string before = Everything();
            int records = D.Players.Count;
            Assert.Equal(2, records);
            Status();
            DirectorStatus.Header(D);

            Assert.Equal(before, Everything());
            Assert.Equal(records, D.Players.Count);
            Assert.Null(Rec(8));
            Assert.Null(Rec(9));
        }

        // The same history, with the status asked at every tick or never: what the director
        // did, its log and its draws.
        private static string Story(bool asked)
        {
            var t = new DirectorStatusTests();
            t._settings.SpawnCooldownTicks = 600;
            t._settings.SpawnChancePerTrigger = 0.5;
            t.Put(Player(7, OnA(0)));
            t.Put(Player(8, OnA(2000.5), alive: false));
            for (int tick = 0; tick < 6000; tick++)
            {
                if (tick == 1500)
                    t.Put(Player(7, OnA(7000.5)));
                if (tick == 2500)
                    t.Put(Player(8, OnA(2000.5)));
                if (tick == 4000)
                    t.Put(Player(7, OnA(14000.5)));
                if (tick > 0)
                    t._table.Tick();
                if (asked)
                    t.Status();
                t.D.Update(10000);
                if (asked)
                    t.Status();
                foreach (PlacementJob job in t.D.Jobs.ToList())
                {
                    if (job.Spawning && job.Job != null && job.Job.State == SpawnState.Running)
                        t.EndSpawn(job);
                }
            }

            return t.Everything();
        }

        [Fact]
        public void ADirectorThatWasAskedGoesOnAsOneThatWasNot()
        {
            string asked = Story(true);

            Assert.Equal(Story(false), asked);
            Assert.Contains("spawned as cluster", asked);
        }
    }
}
