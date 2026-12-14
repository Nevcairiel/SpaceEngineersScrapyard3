using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Settings;
using Scrapyard.UnitTests.Content;
using Scrapyard.Engine.Tracking;
using Scrapyard.UnitTests.Planning;
using Scrapyard.UnitTests.Spawning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public class DirectorTests
    {
        private static readonly Vector3D CentreA = new Vector3D(100000, 200000, -300000);
        private const double RadiusA = 60000;
        private static readonly Vector3D CentreB = CentreA + new Vector3D(1000000, 0, 0);
        private const double RadiusB = 30000;
        private static readonly Vector3D Up = new Vector3D(0, 1, 0);
        private static readonly Vector3D East = new Vector3D(1, 0, 0);
        private const int Founder = 42;
        private const string Camp = "T/Camp";

        /// <summary>
        /// The players and planets the test gives. Players are appended in the order of
        /// <see cref="States"/>; an exception to throw is thrown after they were appended, so a
        /// director that used what it got would be seen to.
        /// </summary>
        internal sealed class FakeWorld : IDirectorWorld
        {
            public readonly List<PlayerState> States = new List<PlayerState>();
            public readonly Dictionary<long, PlanetGround> Planets = new Dictionary<long, PlanetGround>();

            /// <summary>Every id Planet was asked for, in order.</summary>
            public readonly List<long> PlanetsAsked = new List<long>();

            public Exception PlayersThrow;
            public Exception PlanetThrows;

            /// <summary>Called when the players are asked for, after they were appended. Null: none.</summary>
            public Action OnPlayers;

            public void Players(List<PlayerState> into)
            {
                into.AddRange(States);
                if (OnPlayers != null)
                    OnPlayers();
                if (PlayersThrow != null)
                    throw PlayersThrow;
            }

            /// <summary>Called when a planet is asked for, before it is given. Null: none.</summary>
            public Action OnPlanet;

            public PlanetGround Planet(long id)
            {
                PlanetsAsked.Add(id);
                if (OnPlanet != null)
                    OnPlanet();
                if (PlanetThrows != null)
                    throw PlanetThrows;
                PlanetGround planet;
                return Planets.TryGetValue(id, out planet) ? planet : null;
            }
        }

        /// <summary>A generator that counts what is drawn from it.</summary>
        internal sealed class CountingRandom : Random
        {
            public int Draws;

            /// <summary>Called at each draw of a double, before it is drawn. Null: none.</summary>
            public Action OnDouble;

            public CountingRandom(int seed)
                : base(seed)
            {
            }

            public override int Next()
            {
                Draws++;
                return base.Next();
            }

            public override int Next(int maxValue)
            {
                Draws++;
                return base.Next(maxValue);
            }

            public override int Next(int minValue, int maxValue)
            {
                Draws++;
                return base.Next(minValue, maxValue);
            }

            public override double NextDouble()
            {
                if (OnDouble != null)
                    OnDouble();
                Draws++;
                return base.NextDouble();
            }

            public override void NextBytes(byte[] buffer)
            {
                Draws++;
                base.NextBytes(buffer);
            }
        }

        /// <summary>
        /// A generator whose doubles the test gives, one each, and whose ints count up from
        /// 1000; it counts what is drawn. The director draws nothing else of it.
        /// </summary>
        internal sealed class ScriptedRandom : Random
        {
            public readonly Queue<double> Doubles = new Queue<double>();
            public int Draws;
            public int NextInt = 1000;

            public override int Next()
            {
                Draws++;
                return NextInt++;
            }

            public override int Next(int maxValue)
            {
                throw new InvalidOperationException("not drawn by the director");
            }

            public override int Next(int minValue, int maxValue)
            {
                throw new InvalidOperationException("not drawn by the director");
            }

            public override double NextDouble()
            {
                Draws++;
                return Doubles.Dequeue();
            }

            public override void NextBytes(byte[] buffer)
            {
                throw new InvalidOperationException("not drawn by the director");
            }
        }

        /// <summary>A ball whose ground under some points the test sets, or where it throws.</summary>
        private sealed class BallTerrain : FakeTerrain
        {
            private readonly Vector3D _centre;
            private readonly double _radius;
            private readonly List<KeyValuePair<Vector3D, Vector3D>> _fixed = new List<KeyValuePair<Vector3D, Vector3D>>();

            /// <summary>Asking for the ground under this point throws. Null: none.</summary>
            public Vector3D? ThrowsUnder;

            /// <summary>Called with each point the ground is asked under, before it is given. Null: none.</summary>
            public Action<Vector3D> OnSurface;

            public BallTerrain(Vector3D centre, double radius)
            {
                _centre = centre;
                _radius = radius;
                Asked = new List<Vector3D>();
            }

            /// <summary>The ground under this point is that one.</summary>
            public void Fix(Vector3D point, Vector3D ground)
            {
                _fixed.Add(new KeyValuePair<Vector3D, Vector3D>(point, ground));
            }

            public override Vector3D UpAt(Vector3D point)
            {
                return Vector3D.Normalize(point - _centre);
            }

            protected override Vector3D Surface(Vector3D point)
            {
                if (OnSurface != null)
                    OnSurface(point);
                if (ThrowsUnder.HasValue && ThrowsUnder.Value == point)
                    throw new InvalidOperationException("the terrain throws");
                foreach (KeyValuePair<Vector3D, Vector3D> pair in _fixed)
                {
                    if (pair.Key == point)
                        return pair.Value;
                }

                return _centre + Vector3D.Normalize(point - _centre) * _radius;
            }
        }

        /// <summary>What the fake spawn was given, and the spawn job it gave back.</summary>
        private sealed class Spawned
        {
            public ClusterPlan Plan;
            public long Owner;
            public Action<SpawnJob> Done;
            public SpawnJob Job;
        }

        private readonly PlanContent _content = new PlanContent();
        private readonly DirectorSettings _settings = new DirectorSettings();
        private readonly ClusterTable _table = new ClusterTable();
        private readonly FakeWorld _world = new FakeWorld();
        private readonly PlacementJobTests.FakeFactions _factions = new PlacementJobTests.FakeFactions { Founders = { { "SPRT", Founder } } };
        private readonly List<ISiteCheck> _gameChecks = new List<ISiteCheck>();
        private readonly List<string> _log = new List<string>();
        private readonly List<Spawned> _spawns = new List<Spawned>();
        private readonly BallTerrain _terrainA = new BallTerrain(CentreA, RadiusA);
        private readonly SphereTerrain _terrainB = new SphereTerrain(CentreB, RadiusB);
        private readonly PlanetGround _a;
        private readonly PlanetGround _b;
        private readonly ThemeDef _camp;
        private FakePieceFactory _factory = new FakePieceFactory();
        private Random _master = new CountingRandom(1);
        private Director _director;

        /// <summary>Called with each line after it was logged. Null: none.</summary>
        private Action<string> _onLine;

        /// <summary>The log the director is given: "working", "none" (null) or "throwing" (throws after keeping the line).</summary>
        private string _logKind = "working";

        /// <summary>The director is given null for the game's checks.</summary>
        private bool _noGameChecks;

        public DirectorTests()
        {
            _content.Structure("Hut", PlanBuilder.Box(10, 4, 10).Static().Limits(20, 0.5f));
            _camp = _content.Theme("Camp", PlanContent.Slot("Hut"));
            _camp.Weight = 1;
            _camp.Owner = "SPRT";

            _a = new PlanetGround { Id = 1, Centre = CentreA, Radius = RadiusA, Info = PlanContent.EarthLike, Terrain = _terrainA };
            _b = new PlanetGround { Id = 2, Centre = CentreB, Radius = RadiusB, Info = PlanContent.EarthLike, Terrain = _terrainB };
            _world.Planets[1] = _a;
            _world.Planets[2] = _b;
        }

        /// <summary>The director, made at its first use with what the test has set by then.</summary>
        private Director D
        {
            get
            {
                if (_director == null)
                {
                    Action<string> log;
                    if (_logKind == "none")
                    {
                        log = null;
                    }
                    else if (_logKind == "throwing")
                    {
                        log = line =>
                        {
                            _log.Add(line);
                            throw new InvalidOperationException("the log throws");
                        };
                    }
                    else
                    {
                        log = line =>
                        {
                            _log.Add(line);
                            if (_onLine != null)
                                _onLine(line);
                        };
                    }

                    _director = new Director(_content.Registry, _table, _world, _factions, _noGameChecks ? null : _gameChecks, Spawn, _settings, _master, log);
                }

                return _director;
            }
        }

        private SpawnJob Spawn(ClusterPlan plan, long owner, Action<SpawnJob> done)
        {
            var spawned = new Spawned { Plan = plan, Owner = owner, Done = done, Job = new SpawnJob(plan, owner, _factory, _table.TakeId()) };
            _spawns.Add(spawned);
            return spawned.Job;
        }

        // --- places and players ------------------------------------------------------------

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

        private static PlayerState Player(long id, Vector3D position, long planet = 1, bool alive = true, bool safe = false)
        {
            return new PlayerState { Id = id, Name = "P" + id, Alive = alive, Position = position, InSafeZone = safe, Planet = planet };
        }

        /// <summary>Puts the player into the world, or replaces their state where they are in it.</summary>
        private void Put(PlayerState state)
        {
            int index = _world.States.FindIndex(s => s.Id == state.Id);
            if (index >= 0)
                _world.States[index] = state;
            else
                _world.States.Add(state);
        }

        private void Remove(long id)
        {
            _world.States.RemoveAll(s => s.Id == id);
        }

        private PlayerTravel Rec(long id)
        {
            return D.Players.SingleOrDefault(r => r.Id == id);
        }

        /// <summary>
        /// Records for these players, made as the director makes them, in this order: at tick 0
        /// they are listed in one run, not alive, so each gets a record and none is noted, given
        /// a job or drawn for. Then they leave the world again, and the evaluation tick the run
        /// set is put back to 0. A test sets what else it needs on the records afterwards.
        /// </summary>
        private void Meet(params long[] ids)
        {
            Assert.Equal(0, _table.Now);
            foreach (long id in ids)
                Put(Player(id, Vector3D.Zero, alive: false));
            D.Update(10000);
            foreach (long id in ids)
            {
                Remove(id);
                Rec(id).EvaluateAt = 0;
            }
        }

        /// <summary>
        /// Every field of every record, as text: by reflection over the fields of
        /// <see cref="PlayerTravel"/>, so that a field added later is in it.
        /// </summary>
        private string RecordsText()
        {
            var text = new System.Text.StringBuilder();
            foreach (PlayerTravel record in D.Players)
            {
                foreach (System.Reflection.FieldInfo field in typeof(PlayerTravel).GetFields())
                {
                    object value = field.GetValue(record);
                    if (value is Vector3D)
                    {
                        var v = (Vector3D)value;
                        value = v.X.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + " " + v.Y.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                            + " " + v.Z.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                    }

                    text.Append(field.Name).Append('=').Append(value).Append(' ');
                }

                text.Append('\n');
            }

            return text.ToString();
        }

        /// <summary>The record has a travel point there, on that planet, and its first attempt used.</summary>
        private static void Known(PlayerTravel record, Vector3D point, long planet)
        {
            record.HasPoint = true;
            record.Point = point;
            record.Planet = planet;
            record.FirstUsed = true;
        }

        /// <summary>A job of the player's is in flight.</summary>
        private bool HasJob(long id)
        {
            return D.Jobs.Any(j => j.Player == id);
        }

        private PlacementJob JobOf(long id)
        {
            return D.Jobs.SingleOrDefault(j => j.Player == id);
        }

        // --- time -------------------------------------------------------------------------

        /// <summary>One tick: the table's, then the director's update. Returns what the update did.</summary>
        private int Tick(int budget = 10000)
        {
            _table.Tick();
            return D.Update(budget);
        }

        private void To(long now, int budget = 10000)
        {
            while (_table.Now < now)
                Tick(budget);
        }

        private void TickUntil(Func<bool> done, int most = 20000)
        {
            for (int i = 0; i < most && !done(); i++)
                Tick();
            Assert.True(done(), "it did not come to pass within " + most + " ticks");
        }

        /// <summary>Ticks until the player's job spawns. Returns the job.</summary>
        private PlacementJob ToSpawning(long id)
        {
            TickUntil(() => JobOf(id) != null && JobOf(id).Spawning, 2000);
            return JobOf(id);
        }

        private Spawned SpawnOf(PlacementJob job)
        {
            return _spawns.Single(s => s.Job == job.Job);
        }

        /// <summary>Steps the job's spawn job to its end and calls back as the runner does.</summary>
        private void EndSpawn(PlacementJob job)
        {
            Spawned spawned = SpawnOf(job);
            for (int i = 0; i < 100 && spawned.Job.State == SpawnState.Running; i++)
            {
                _factory.Step++;
                spawned.Job.Step(1000);
            }

            spawned.Done(spawned.Job);
        }

        /// <summary>A new player at a place gets their first cluster, and its outcome is applied.</summary>
        private PlayerTravel FirstCluster(long id, Vector3D at)
        {
            Put(Player(id, at));
            TickUntil(() => JobOf(id) != null);
            PlacementJob job = ToSpawning(id);
            EndSpawn(job);
            Tick();
            Assert.Null(JobOf(id));
            Assert.True(Rec(id).FirstUsed);
            return Rec(id);
        }

        private static ClusterPlan PlanAt(Vector3D centre)
        {
            var plan = new ClusterPlan
            {
                Theme = new ThemeDef { Mod = "A", Id = "Farm" },
                Seed = 42,
                Site = centre,
                Centre = centre,
                Radius = 60,
            };
            plan.Pieces.Add(new PlannedPiece { Structure = new StructureDef { Mod = "A", Id = "Barn" } });
            return plan;
        }

        private ClusterRecord OpenRecord(Vector3D centre)
        {
            return _table.Open(_table.TakeId(), PlanAt(centre));
        }

        /// <summary>The ground of planet A under its top, and under <see cref="OnA"/>(0).</summary>
        private static readonly Vector3D Top = CentreA + Up * RadiusA;

        /// <summary>The camp gets a second hut scattered around the first: a spawn with pieces after the anchor.</summary>
        private void TwoHuts()
        {
            _camp.Slots.Add(PlanContent.Slot("Hut", PlanContent.Scatter(20, 30)));
        }

        /// <summary>Steps the job's spawn job until its anchor is in and its second piece is started.</summary>
        private void AnchorIn(PlacementJob job)
        {
            Spawned spawned = SpawnOf(job);
            Assert.Equal(2, spawned.Plan.Pieces.Count);
            for (int i = 0; i < 2; i++)
            {
                _factory.Step++;
                spawned.Job.Step(1000);
            }

            Assert.Equal(PieceOutcome.Added, spawned.Job.Outcomes[0]);
            Assert.Equal(PieceOutcome.Started, spawned.Job.Outcomes[1]);
        }

        private int Errors()
        {
            return _log.Count(line => line.StartsWith("Scrapyard: error:", StringComparison.Ordinal));
        }

        // --- the first attempt and travel --------------------------------------------------

        [Fact]
        public void ADirectorMadeAnewOverATableWithClustersGivesAPlayerAnAttemptAtTheFirstEvaluationWithoutTheChance()
        {
            // As after a restart: the table comes back with its clusters, one of them in the
            // player's area, and the director knows no one. The chance would say no to any roll.
            _settings.SpawnChancePerTrigger = 0;
            var master = new CountingRandom(5);
            _master = master;
            OpenRecord(OnA(5000));
            OpenRecord(OnA(40000));
            Put(Player(7, OnA(0)));

            To(60);

            Assert.Equal(2, _table.Live.Count);
            PlacementJob job = D.Jobs.Single();
            Assert.Equal(7, job.Player);
            Assert.True(Rec(7).Open);
            Assert.False(Rec(7).FirstUsed);

            // The job's seed is the only draw: no roll.
            Assert.Equal(1, master.Draws);
            Assert.Equal(new Random(5).Next(), job.Seed);
        }

        [Fact]
        public void ANewPlayerOnAPlanetGetsAJobAtTheirFirstEvaluationWithoutARoll()
        {
            _settings.SpawnChancePerTrigger = 0;
            var master = new CountingRandom(5);
            _master = master;
            Put(Player(7, OnA(0)));

            To(59);
            Assert.Empty(D.Jobs);
            Assert.Empty(D.Players);

            Tick();

            PlacementJob job = D.Jobs.Single();
            Assert.Equal(7, job.Player);
            Assert.Equal(1, job.Id);
            Assert.Same(_a, job.Planet);
            Assert.Equal(new Random(5).Next(), job.Seed);
            Assert.Equal(1, master.Draws);

            // It is stepped from the next update on.
            Assert.Null(job.Theme);

            PlayerTravel record = Rec(7);
            Assert.True(record.Open);
            Assert.True(HasJob(record.Id));
            Assert.False(record.FirstUsed);
            Assert.Equal(60 + 900, record.EvaluateAt);
            Assert.Equal(OnA(0), record.From);
            Assert.Equal(60, record.NotedAt);

            Tick();
            Assert.NotNull(job.Theme);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void ASecondJobComesOnlyAfterTheTriggerDistance()
        {
            // About what follows a landing, not the cooldown it begins.
            _settings.SpawnCooldownTicks = 0;
            _settings.SpawnChancePerTrigger = 1;
            PlayerTravel record = FirstCluster(7, OnA(0));
            Assert.Single(_spawns);

            Put(Player(7, OnA(5900)));
            To(_table.Now + 2000);
            Assert.Empty(D.Jobs);

            Put(Player(7, OnA(6100)));
            To(_table.Now + 900);
            Assert.Equal(7, D.Jobs.Single().Player);
            Assert.Equal(2, D.Jobs.Single().Id);
            Assert.True(record.Open);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void APlayerWhoStaysGetsNoSecondJob()
        {
            _settings.SpawnChancePerTrigger = 1;
            FirstCluster(7, OnA(0));

            To(_table.Now + 10000);

            Assert.Empty(D.Jobs);
            Assert.Single(_spawns);
        }

        [Fact]
        public void WithAChanceOf0ThePointMovesAndTheNextTriggerDistanceIsNeededAgain()
        {
            // About what follows a landing, not the cooldown it begins.
            _settings.SpawnCooldownTicks = 0;
            _settings.SpawnChancePerTrigger = 1;
            PlayerTravel record = FirstCluster(7, OnA(0));
            _settings.SpawnChancePerTrigger = 0;

            Put(Player(7, OnA(6500)));
            TickUntil(() => record.Outcome == "the chance said no", 900);

            Assert.Empty(D.Jobs);
            Assert.Equal(OnA(6500), record.Point);
            Assert.True(record.HasPoint);
            Assert.Equal(1, record.Planet);
            Assert.False(record.Open);
            Assert.Equal(0, record.RetryAt);

            _settings.SpawnChancePerTrigger = 1;
            Put(Player(7, OnA(12000)));
            To(_table.Now + 1800);
            Assert.Empty(D.Jobs);

            Put(Player(7, OnA(12600)));
            To(_table.Now + 900);
            Assert.Single(D.Jobs);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void WithAChanceOf1AJobComes()
        {
            // About what follows a landing, not the cooldown it begins.
            _settings.SpawnCooldownTicks = 0;
            _settings.SpawnChancePerTrigger = 1;
            PlayerTravel record = FirstCluster(7, OnA(0));

            Put(Player(7, OnA(6500)));
            To(_table.Now + 900);

            Assert.Equal(7, D.Jobs.Single().Player);
            Assert.True(record.Open);
            Assert.True(HasJob(record.Id));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AFailedJobWaitsTheRetryDelayThenTriesAgainWithoutARollWhetherThePlayerStaysOrGoesBackToThePoint(bool back)
        {
            // About what follows a landing, not the cooldown it begins.
            _settings.SpawnCooldownTicks = 0;
            _settings.SpawnChancePerTrigger = 1;
            PlayerTravel record = FirstCluster(7, OnA(0));
            Put(Player(7, OnA(6500)));
            TickUntil(() => JobOf(7) != null, 900);
            long evaluated = _table.Now;
            _settings.SpawnChancePerTrigger = 0;

            _factory.Fails("Hut", "it broke");
            PlacementJob job = ToSpawning(7);
            EndSpawn(job);
            Tick();

            Assert.Empty(D.Jobs);
            Assert.Equal(_table.Now + 3600, record.RetryAt);
            Assert.Contains("it broke", record.Outcome);
            Assert.Equal(job.Failure, record.Outcome);
            Assert.True(record.Open);
            Assert.False(HasJob(record.Id));
            Assert.Equal(OnA(0), record.Point);

            // Where the attempt failed, or back at the travel point, which counts for nothing
            // while the attempt is open. The retry comes at the first evaluation at or after its
            // tick: every 900 ticks from the one that made the job.
            _factory = new FakePieceFactory();
            if (back)
                Put(Player(7, OnA(0)));
            long expected = evaluated;
            while (expected < record.RetryAt)
                expected += 900;
            while (_table.Now < record.RetryAt)
            {
                Tick();
                Assert.Empty(D.Jobs);
            }

            TickUntil(() => D.Jobs.Count > 0, 900);
            Assert.Equal(expected, _table.Now);
            Assert.Equal(7, D.Jobs.Single().Player);
            Assert.NotEqual("the chance said no", record.Outcome);
            Assert.Equal(OnA(0), record.Point);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void AFirstAttemptThatFailsIsFreeAgain()
        {
            _settings.SpawnChancePerTrigger = 0;
            var master = new CountingRandom(5);
            _master = master;
            var fresh = new Random(5);
            _factory.Fails("Hut", "it broke");
            Put(Player(7, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(7);
            Assert.Equal(fresh.Next(), job.Seed);
            EndSpawn(job);
            Tick();

            PlayerTravel record = Rec(7);
            Assert.False(record.FirstUsed);
            Assert.True(record.Open);
            Assert.False(record.HasPoint);
            Assert.Equal(_table.Now + 3600, record.RetryAt);
            Assert.Equal(1, master.Draws);

            // The second attempt, at the first evaluation at or after the retry's tick, is free
            // too: its seed is the only draw, no roll before it.
            _factory = new FakePieceFactory();
            long expected = 60;
            while (expected < record.RetryAt)
                expected += 900;
            TickUntil(() => JobOf(7) != null, 5000);
            Assert.Equal(expected, _table.Now);
            Assert.Equal(2, master.Draws);
            Assert.Equal(fresh.Next(), JobOf(7).Seed);
            EndSpawn(ToSpawning(7));
            Tick();
            Assert.True(record.FirstUsed);
            Assert.False(record.Open);
            Assert.Equal(2, master.Draws);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void WhenTheClusterSpawnedThePointMovesToWhereThePlayerIsThen()
        {
            _settings.SpawnChancePerTrigger = 1;
            Put(Player(7, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(7);

            // Moved since the last evaluation, which comes again at 960 only.
            Put(Player(7, OnA(1234)));
            EndSpawn(job);
            Tick();
            Assert.True(_table.Now < 960);

            PlayerTravel record = Rec(7);
            Assert.Equal(OnA(1234), record.Point);
            Assert.Equal(60, record.NotedAt);
            Assert.True(record.HasPoint);
            Assert.Equal(1, record.Planet);
            Assert.True(record.FirstUsed);
            Assert.False(record.Open);
            Assert.False(HasJob(record.Id));
            Assert.Equal("spawned the theme 'T/Camp' as cluster " + job.Job.Cluster, record.Outcome);
            Assert.Equal(1, D.Themes[Camp].Attempts);
            Assert.Equal(1, D.Themes[Camp].Spawned);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void AnotherPlanetCountsAsFarEnoughAndRolls()
        {
            // About what follows a landing, not the cooldown it begins.
            _settings.SpawnCooldownTicks = 0;
            _settings.SpawnChancePerTrigger = 1;
            var master = new CountingRandom(3);
            _master = master;
            PlayerTravel record = FirstCluster(7, OnA(0));
            int draws = master.Draws;
            _settings.SpawnChancePerTrigger = 0;

            Put(Player(7, OnB(0), planet: 2));
            TickUntil(() => record.Outcome == "the chance said no", 900);

            Assert.Equal(draws + 1, master.Draws);
            Assert.Equal(2, record.Planet);
            Assert.Equal(OnB(0), record.Point);
            Assert.Empty(D.Jobs);
        }

        [Theory]
        [InlineData("dead")]
        [InlineData("safe zone")]
        [InlineData("no gravity")]
        [InlineData("unknown planet")]
        [InlineData("at the centre")]
        [InlineData("no number")]
        public void APlayerWhoCantBeEvaluatedIsNotNotedAndWaitsNoDelay(string how)
        {
            _settings.SpawnChancePerTrigger = 0;
            PlayerState state = Player(7, OnA(0));
            switch (how)
            {
                case "dead":
                    state.Alive = false;
                    break;
                case "safe zone":
                    state.InSafeZone = true;
                    break;
                case "no gravity":
                    state.Planet = 0;
                    break;
                case "unknown planet":
                    state.Planet = 77;
                    break;
                case "at the centre":
                    state.Position = CentreA;
                    break;
                case "no number":
                    state.Position = new Vector3D(double.NaN, 0, 0);
                    break;
            }

            Put(state);
            To(60);

            PlayerTravel record = Rec(7);
            Assert.NotNull(record);
            Assert.Equal(960, record.EvaluateAt);
            Assert.False(record.Seen);
            Assert.Null(record.Outcome);
            Assert.Equal(0, record.RetryAt);
            Assert.False(record.Open);
            Assert.Empty(D.Jobs);

            Put(Player(7, OnA(0)));
            To(959);
            Assert.Empty(D.Jobs);
            Tick();
            Assert.Single(D.Jobs);
            Assert.Equal(0, Errors());
        }

        // --- the area -----------------------------------------------------------------------

        [Fact]
        public void TheAreaCountsTheLiveClustersWithinItsRadius()
        {
            // Measured from the ground under the player, 2 m below them.
            _settings.MaxClustersPerArea = 1;
            OpenRecord(Top + East * 5000);
            OpenRecord(Top - East * 14900);
            OpenRecord(Top + Up * 15000);
            OpenRecord(Top + East * 15100);
            Put(Player(7, OnA(0)));

            To(60);

            PlayerTravel record = Rec(7);
            Assert.Equal("the area is full (3 of 1)", record.Outcome);
            Assert.Equal(60 + 3600, record.RetryAt);
            Assert.Empty(D.Jobs);
            Assert.False(record.Open);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void TheAreaCountsTheEndedClustersWithinItsRadius()
        {
            _settings.MaxClustersPerArea = 1;
            Vector3D at = OnA(0);
            _table.Placed(OpenRecord(at + East * 5000).Id);
            _table.Placed(OpenRecord(at + East * 20000).Id);
            Assert.Equal(2, _table.Ended.Count);
            Put(Player(7, at));

            To(60);

            Assert.Equal("the area is full (1 of 1)", Rec(7).Outcome);
            Assert.Empty(D.Jobs);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void AJobWithoutASiteCountsInTheAreaByTheGroundWhereItWasStarted()
        {
            _settings.MaxClustersPerArea = 1;
            _settings.MaxSpawnsInFlight = 5;
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(10)));
            Put(Player(3, OnA(Math.PI * RadiusA)));

            // All in one run: the first one's job has no site yet when the others are evaluated.
            // The second is next to it, the third on the other side of the planet.
            To(60);

            Assert.Equal(new long[] { 1, 3 }, D.Jobs.Select(j => j.Player));
            Assert.Equal("the area is full (1 of 1)", Rec(2).Outcome);
            Assert.Equal(60 + 3600, Rec(2).RetryAt);
            Assert.False(HasJob(2));
            Assert.Null(Rec(3).Outcome);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void APlayerHighOverAFullAreaIsCountedAtTheGroundUnderThem()
        {
            _settings.MaxClustersPerArea = 1;
            OpenRecord(Top);
            Put(Player(7, Top + Up * 20000));

            To(60);

            Assert.Equal("the area is full (1 of 1)", Rec(7).Outcome);
            Assert.Empty(D.Jobs);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void GroundThatIsNoNumberCountsTheAreaAroundThePlayer()
        {
            // Two clusters on the ground 20 km under the player, which do not count, and one
            // next to them up there, which does: counted on the ground at the average radius
            // the area would hold two.
            _settings.MaxClustersPerArea = 1;
            Vector3D at = Top + Up * 20000;
            OpenRecord(Top);
            OpenRecord(Top + East * 100);
            OpenRecord(at + East * 100);
            _terrainA.Fix(at, new Vector3D(double.NaN, 0, 0));
            Put(Player(7, at));

            To(60);

            Assert.Equal("the area is full (1 of 1)", Rec(7).Outcome);
            Assert.Empty(D.Jobs);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void AJobWithoutASiteCountsByTheGroundOfItsEvaluationNotThePlayersPlace()
        {
            // Player 1 flies 20 km over the top; player 2 flies over ground exactly the area's
            // radius from the top, and 25 km from player 1.
            _settings.MaxClustersPerArea = 1;
            _settings.MaxSpawnsInFlight = 5;
            Vector3D high = Top + Up * 20000;
            _terrainA.Fix(high, Top);
            Vector3D ground = Top + East * 15000;
            Vector3D at = ground + Up * 3000;
            _terrainA.Fix(at, ground);
            _settings.AreaRadius = ground.X - Top.X;
            Put(Player(1, high));
            Put(Player(2, at));

            To(60);

            Assert.Equal(1, D.Jobs.Single().Player);
            Assert.Null(D.Jobs.Single().Job);
            Assert.Equal("the area is full (1 of 1)", Rec(2).Outcome);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void TheGroundIsAskedOncePerEvaluationThatReachesTheArea()
        {
            _settings.MaxClustersPerArea = 0;
            Put(Player(7, OnA(0)));
            Put(Player(8, OnA(500), alive: false));

            To(60);
            Assert.StartsWith("the area is full", Rec(7).Outcome);
            Assert.Equal(1, _terrainA.Asked.Count(p => p == OnA(0)));
            Assert.DoesNotContain(OnA(500), _terrainA.Asked);

            // Waiting for the retry: the evaluation ends before the area.
            To(960);
            Assert.Equal(1, _terrainA.Asked.Count(p => p == OnA(0)));
            Assert.Equal(1, _terrainA.Calls);
        }

        [Fact]
        public void ATerrainThatThrowsAtTheAreaFailsTheEvaluation()
        {
            _terrainA.ThrowsUnder = OnA(0);
            Put(Player(7, OnA(0)));

            To(60);

            Assert.Empty(D.Jobs);
            Assert.Equal(960, Rec(7).EvaluateAt);
            Assert.Null(Rec(7).Outcome);
            Assert.Single(_log, line => line.StartsWith("Scrapyard: error: director: evaluating player 7 failed: ", StringComparison.Ordinal) && line.Contains("the terrain throws"));
        }

        [Fact]
        public void AJobWithASiteNearCountsInTheArea()
        {
            _settings.MaxClustersPerArea = 1;
            _settings.MaxSpawnsInFlight = 5;
            Put(Player(1, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(1);
            Vector3D centre = SpawnOf(job).Plan.Centre;

            // Flying over ground exactly at the area's radius from the site, which counts as within it.
            Vector3D ground = centre + East * 15000;
            Vector3D at = ground + Up * 3000;
            _terrainA.Fix(at, ground);
            _settings.AreaRadius = ground.X - centre.X;
            Put(Player(2, at));
            To(120);

            Assert.Equal("the area is full (1 of 1)", Rec(2).Outcome);
            Assert.Single(D.Jobs);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void AJobWithASiteFarDoesNotCountInTheArea()
        {
            _settings.MaxClustersPerArea = 1;
            _settings.MaxSpawnsInFlight = 5;
            Put(Player(1, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(1);
            Vector3D centre = SpawnOf(job).Plan.Centre;

            Vector3D ground = centre + East * 15000;
            Vector3D at = ground + Up * 3000;
            _terrainA.Fix(at, ground);
            _settings.AreaRadius = ground.X - centre.X - 0.01;
            Put(Player(2, at));
            To(120);

            Assert.Null(Rec(2).Outcome);
            Assert.NotNull(JobOf(2));
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void AJobWhoseClusterIsLiveAlreadyIsCountedOnce()
        {
            _settings.MaxClustersPerArea = 1;
            _settings.MaxSpawnsInFlight = 5;
            Put(Player(1, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(1);

            // The anchor has arrived: the tracker opened its record.
            Spawned spawned = SpawnOf(job);
            _table.Open(spawned.Job.Cluster, spawned.Plan);
            Put(Player(2, OnA(0)));
            To(120);

            Assert.Equal("the area is full (1 of 1)", Rec(2).Outcome);
            Assert.Equal(0, Errors());
        }

        // --- jobs in flight (Review Focus 3) -------------------------------------------------

        [Fact]
        public void TwoPlayersSideBySideWithOneJobAllowed()
        {
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(10)));

            To(60);

            Assert.Equal(1, D.Jobs.Single().Player);
            PlayerTravel second = Rec(2);
            Assert.Equal("another placement is in flight", second.Outcome);
            Assert.Equal(0, second.RetryAt);
            Assert.False(HasJob(second.Id));
            Assert.False(second.Open);
            Assert.False(second.FirstUsed);
            Assert.Equal(0, Errors());

            // The first one's job ends; the second, who waits, gets theirs at the first run
            // that begins with the slot free, before their evaluation tick.
            Assert.Equal(60, second.WaitingSince);
            EndSpawn(ToSpawning(1));
            Tick();
            To((_table.Now / 60 + 1) * 60 - 1);
            Assert.Empty(D.Jobs);
            Tick();
            Assert.Equal(2, D.Jobs.Single().Player);
            Assert.True(_table.Now < 960);
        }

        [Fact]
        public void APlayerBehindOneWhoseJobsAlwaysFailIsNotBlocked()
        {
            // Player 1, seen first, is on a planet no theme is for: every job of theirs fails
            // in its first step. Player 2, who waits for the slot, gets it at the next run,
            // when player 1 waits for their retry. A retry delay for the busy slot would keep
            // player 2 out of that run, and their evaluations and retries would then come at
            // the same ticks as player 1's (3651 and 3650 both wait for 4050), so for good.
            _camp.Conditions = PlanContent.Only("EarthLike");
            _b.Info = PlanContent.Moon;
            _settings.PlayersPerRun = 2;
            _settings.RunIntervalTicks = 50;
            _settings.EvaluationIntervalTicks = 1000;
            Put(Player(1, OnB(0), planet: 2));
            Put(Player(2, OnA(0)));

            To(50);
            Assert.Equal(1, D.Jobs.Single().Player);
            Assert.Equal("another placement is in flight", Rec(2).Outcome);
            Tick();
            Assert.StartsWith("no theme for this planet", Rec(1).Outcome);

            TickUntil(() => JobOf(2) != null, 20000);
            Assert.Equal(100, _table.Now);
            EndSpawn(ToSpawning(2));
            Tick();
            Assert.True(Rec(2).FirstUsed);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void APlayerRefusedForABusySlotRollsAtTheFirstRunWithTheSlotFree()
        {
            _settings.SpawnChancePerTrigger = 1;
            var master = new CountingRandom(11);
            _master = master;
            var fresh = new Random(11);
            Meet(1, 2);
            Known(Rec(2), OnA(-40000), 1);
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));

            To(60);
            Assert.Equal(fresh.Next(), JobOf(1).Seed);
            Assert.Equal(1, master.Draws);
            PlayerTravel second = Rec(2);
            Assert.Equal("another placement is in flight", second.Outcome);
            Assert.Equal(0, second.RetryAt);
            Assert.False(second.Open);

            EndSpawn(ToSpawning(1));
            Tick();
            To((_table.Now / 60 + 1) * 60 - 1);
            Assert.Null(JobOf(2));
            Assert.Equal(1, master.Draws);

            Tick();
            Assert.True(_table.Now < 960);
            fresh.NextDouble();
            Assert.Equal(fresh.Next(), JobOf(2).Seed);
            Assert.Equal(3, master.Draws);
            Assert.True(second.Open);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void ALongRunWithTheSlotAlwaysBusyStartsNoJobAndWritesNoLine()
        {
            Put(Player(1, OnA(0)));
            To(60);
            ToSpawning(1);
            Put(Player(2, OnA(-30000)));
            int lines = _log.Count;

            To(100000);

            Assert.Equal(1, D.Jobs.Single().Player);
            PlayerTravel second = Rec(2);
            Assert.Equal("another placement is in flight", second.Outcome);
            Assert.Equal(0, second.RetryAt);
            Assert.False(second.Open);
            Assert.Equal(lines, _log.Count);
        }

        [Fact]
        public void TwoPlayersSideBySideWithTwoJobsAllowedGetSitesThatDoNotOverlap()
        {
            // Every candidate within a metre of the ground under its player, and no player
            // refuses one: each of the second job's overlaps the first one's site.
            _settings.MaxSpawnsInFlight = 2;
            _settings.MinPlayerDistance = -1e9;
            _settings.MinSpawnDistance = -1e6;
            _settings.MaxSpawnDistance = 1;
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(0)));

            To(60);
            Assert.Equal(2, D.Jobs.Count);
            TickUntil(() => JobOf(2) == null, 100);

            Assert.Equal("no site in 24 candidates: players 0, clusters 24, the ground 0", Rec(2).Outcome);
            Assert.True(JobOf(1).Spawning);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void APlayerWithAJobInFlightGetsNoSecondOneWhileASlotIsFree()
        {
            _settings.MaxSpawnsInFlight = 2;
            Put(Player(7, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(7);

            To(960);

            Assert.Equal(new[] { job }, D.Jobs);
            Assert.True(Rec(7).Open);
            Assert.Equal(0, Rec(7).RetryAt);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void AFullAreaWhileTheSlotIsBusyIsAFailedAttempt()
        {
            _settings.MaxClustersPerArea = 1;
            Put(Player(1, OnA(0)));
            To(60);
            Put(Player(2, OnA(10)));

            To(120);

            Assert.Equal(1, D.Jobs.Single().Player);
            Assert.Equal("the area is full (1 of 1)", Rec(2).Outcome);
            Assert.Equal(120 + 3600, Rec(2).RetryAt);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void AFullAreaWaitsTheRetryDelayThatIsSet()
        {
            _settings.RetryDelayTicks = 1234;
            _settings.MaxClustersPerArea = 0;
            Put(Player(7, OnA(0)));

            To(60);

            Assert.Equal(60 + 1234, Rec(7).RetryAt);
            Assert.Equal("the area is full (0 of 0)", Rec(7).Outcome);
        }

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

        // --- the master generator -----------------------------------------------------------

        [Fact]
        public void TheChanceIsDrawnOnlyWhereItDecidesAndEachSeedFollowsIt()
        {
            // About what follows a landing, not the cooldown it begins.
            _settings.SpawnCooldownTicks = 0;
            _settings.SpawnChancePerTrigger = 1;
            _master = new Random(1234);
            var fresh = new Random(1234);

            // The first attempt: a seed, no roll.
            Put(Player(7, OnA(0)));
            To(60);
            Assert.Equal(fresh.Next(), D.Jobs.Single().Seed);
            EndSpawn(ToSpawning(7));
            Tick();

            // Not far enough, and dead: nothing drawn.
            To(1860);
            Put(Player(7, OnA(6500), alive: false));
            To(2760);

            // Far enough, but the area is full: a failed attempt, nothing drawn.
            _settings.MaxClustersPerArea = 0;
            Put(Player(7, OnA(6500)));
            To(3660);
            PlayerTravel record = Rec(7);
            Assert.StartsWith("the area is full", record.Outcome);
            Assert.Equal(3660 + 3600, record.RetryAt);

            // After the delay: a roll, then a seed.
            _settings.MaxClustersPerArea = 10;
            To(7259);
            Assert.Empty(D.Jobs);
            Tick();
            fresh.NextDouble();
            Assert.Equal(fresh.Next(), D.Jobs.Single().Seed);
            Assert.Equal(fresh.Next(), _master.Next());
            Assert.Equal(0, Errors());
        }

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
            Assert.Equal(new[] { "Scrapyard: director: job 2 for player 2: failed: the director was switched off" }, _log.Skip(lines));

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
        public void TemporaryDirectorSwitchLeavesTheSavedStartupChoiceAndWarningAlone()
        {
            const string xml = "<ScrapyardSettings Version='1'><Director><Enabled>false</Enabled>" +
                "<AreaRadius>111</AreaRadius></Director></ScrapyardSettings>";
            for (int load = 0; load < 2; load++)
            {
                var result = WorldSettingsReader.Read(xml, FakeContentFiles.Deserialize<SettingsRoot>);
                var director = new Director(_content.Registry, _table, _world, _factions, _gameChecks, Spawn,
                    result.Values.Director, _master, _log.Add) { Enabled = result.Values.DirectorEnabled };
                Assert.False(director.Enabled);
                director.Enabled = true;
                Assert.True(director.Enabled);
                Assert.False(result.Values.DirectorEnabled);
                Assert.Contains("AreaRadius", Assert.Single(result.Log.Messages).Text);
                director.Unload();
            }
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

        // --- the player of a running job (Review Focus 1) -----------------------------------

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

        // --- a record on a planet that is gone (Review Focus 2) -----------------------------

        [Theory]
        [InlineData(1.0)]
        [InlineData(0.0)]
        public void ARecordOnAPlanetTheWorldNoLongerHasIsFarEnoughAndRolls(double chance)
        {
            _settings.SpawnChancePerTrigger = chance;
            var master = new CountingRandom(9);
            _master = master;
            Meet(7);
            Known(Rec(7), OnA(10), 99);
            Put(Player(7, OnA(0)));

            To(60);

            PlayerTravel record = Rec(7);
            Assert.DoesNotContain(99L, _world.PlanetsAsked);
            if (chance > 0)
            {
                Assert.Equal(7, D.Jobs.Single().Player);
                Assert.Equal(2, master.Draws);
                Assert.Equal(99, record.Planet);
            }
            else
            {
                Assert.Empty(D.Jobs);
                Assert.Equal(1, master.Draws);
                Assert.Equal("the chance said no", record.Outcome);
                Assert.Equal(1, record.Planet);
                Assert.Equal(OnA(0), record.Point);
            }

            Assert.Equal(0, Errors());
        }

        // --- what throws ----------------------------------------------------------------------

        [Fact]
        public void AWorldWhosePlayersThrowsEvaluatesNoOneInThatRunAfterTheJobsWereLookedAt()
        {
            Put(Player(1, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(1);
            To(119);
            EndSpawn(job);

            Put(Player(2, OnA(30000)));
            _world.PlayersThrow = new InvalidOperationException("the world throws");
            Tick();

            Assert.Empty(D.Jobs);
            PlayerTravel record = Rec(1);
            Assert.False(HasJob(record.Id));
            Assert.True(record.FirstUsed);
            Assert.False(record.Open);
            Assert.Equal(OnA(0), record.Point);
            Assert.Null(Rec(2));
            Assert.Equal(1, Errors());
            Assert.Contains(_log, line => line.StartsWith("Scrapyard: error: director: ", StringComparison.Ordinal) && line.Contains("the world throws"));

            _world.PlayersThrow = null;
            To(180);
            Assert.NotNull(Rec(2));
            Assert.Equal(1, Errors());
        }

        [Fact]
        public void APlayerWhoCannotBeFoundAtTheLandingHasTheAttemptConsumedAndTheJobTakenOut()
        {
            // About what follows a landing, not the cooldown it begins.
            _settings.SpawnCooldownTicks = 0;
            _settings.SpawnChancePerTrigger = 1;
            Put(Player(1, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(1);
            EndSpawn(job);

            // Asked only by the landing: no run comes in this tick.
            Assert.NotEqual(0, (_table.Now + 1) % 60);
            _world.PlayersThrow = new InvalidOperationException("the world throws at the landing");
            Tick();

            // The attempt is consumed all the same, at the place kept for the job.
            Assert.Empty(D.Jobs);
            PlayerTravel record = Rec(1);
            Assert.False(HasJob(record.Id));
            Assert.True(record.FirstUsed);
            Assert.False(record.Open);
            Assert.Equal(OnA(0), record.Point);
            Assert.Equal(0, record.RetryAt);
            Assert.Equal(1, Errors());
            Assert.Single(_log, line => line.StartsWith("Scrapyard: error: director: finding player 1 for the landing of job 1 failed: ", StringComparison.Ordinal)
                && line.Contains("the world throws at the landing"));

            _world.PlayersThrow = null;
            Put(Player(1, OnA(6500)));
            To(960);
            Assert.Equal(1, D.Jobs.Single().Player);
            Assert.Equal(1, Errors());
        }

        [Fact]
        public void TwoThingsThatThrowInOneUpdateGiveOneErrorLine()
        {
            _world.PlanetThrows = new InvalidOperationException("the planet throws");
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(30000)));

            To(60);
            Assert.Equal(960, Rec(1).EvaluateAt);
            Assert.Equal(960, Rec(2).EvaluateAt);
            Assert.Equal(1, Errors());
            Assert.Contains(_log, line => line.StartsWith("Scrapyard: error: director: ", StringComparison.Ordinal) && line.Contains("the planet throws"));

            // The same kind again within the minute (ErrorRepeatTicks, 3600 ticks): held back.
            To(960);
            Assert.Equal(1, Errors());
            Assert.Empty(D.Jobs);

            // The line a minute on counts player 2's at 60, which the cap dropped, and the
            // three pairs held back at 960, 1860 and 2760.
            To(3660);
            Assert.Equal(2, Errors());
            Assert.StartsWith("Scrapyard: error: director: evaluating player 1 failed (7 more of this kind held back since its last line): ", _log.Last());
        }

        [Fact]
        public void AfterUnloadALateCallbackAnUpdateAndSwitchingOffChangeNothing()
        {
            _settings.MaxSpawnsInFlight = 2;
            Put(Player(1, OnA(0)));
            To(60);
            PlacementJob spawning = ToSpawning(1);
            Put(Player(2, OnA(-30000)));
            To(120);
            PlacementJob waiting = JobOf(2);
            Assert.NotNull(waiting);
            int lines = _log.Count;

            string records = RecordsText();
            D.Unload();

            Assert.Empty(D.Jobs);
            Assert.False(HasJob(1));
            Assert.False(HasJob(2));
            Assert.Equal(lines, _log.Count);

            EndSpawn(spawning);
            Assert.Equal(PlacementState.Running, spawning.State);
            Assert.True(spawning.Spawning);

            Put(Player(3, OnA(30000)));
            for (int i = 0; i < 200; i++)
                Assert.Equal(0, Tick());
            Assert.Null(Rec(3));
            Assert.Equal(0, waiting.Candidates);

            D.Enabled = false;
            Assert.True(D.Enabled);
            Assert.Equal(PlacementState.Running, waiting.State);
            Assert.False(Rec(1).FirstUsed);
            Assert.True(Rec(1).Open);
            Assert.Equal(lines, _log.Count);
            Assert.Equal(records, RecordsText());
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
            ThemeDef junk = PlacementJobTests.Junk(_content);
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

        // --- a heading does not outlive the travel it came from ----------------------------

        /// <summary>The first candidate a job draws, from where and with what heading it was given.</summary>
        private Vector3D FirstCandidate(PlacementJob job, Vector3D from, Vector3D heading, Vector3D centre, double radius)
        {
            var random = new Random(Seeds.Mix(~job.Seed));
            ThemeDef theme = ThemePick.From(_content.Registry, PlanContent.EarthLike, random, null);
            double bound = ClusterRoll.Roll(_content.Registry, theme, PlanContent.EarthLike, job.Seed).RadiusBound;
            return CandidateRing.Centre(from, centre, radius, heading, _settings.MinSpawnDistance + bound, _settings.MaxSpawnDistance, random);
        }

        /// <summary>Steps a job that was just made once; returns the first point it asked its terrain for.</summary>
        private static Vector3D FirstAsked(FakeTerrain terrain, Action step)
        {
            int at = terrain.Asked.Count;
            step();
            return terrain.Asked[at];
        }

        [Fact]
        public void AnOpenAttemptRetriedAfterTheHeadingsLifeHasNoHeading()
        {
            _gameChecks.Add(new PlacementJobTests.FakeCheck("grids", c => "a grid"));
            Put(Player(7, OnA(0)));
            To(60);
            PlacementJob first = JobOf(7);
            TickUntil(() => D.Jobs.Count == 0, 100);

            // Walked a hundred metres east, then stopped.
            Put(Player(7, OnA(100)));
            To(960);
            PlayerTravel record = Rec(7);
            Assert.NotEqual(Vector3D.Zero, record.Heading);
            Assert.Equal(960, record.HeadingSetAt);

            // The retry within the heading's life gets the heading.
            TickUntil(() => JobOf(7) != null, 5000);
            PlacementJob second = JobOf(7);
            Assert.NotSame(first, second);
            Assert.True(_table.Now - 960 < _settings.HeadingLifeTicks);
            Vector3D heading = record.Heading;
            Assert.NotEqual(Vector3D.Zero, heading);
            Vector3D asked = FirstAsked(_terrainA, () => Tick());
            Assert.InRange((asked - FirstCandidate(second, OnA(100), heading, CentreA, RadiusA)).Length(), 0, 1e-6);
            Assert.True((asked - FirstCandidate(second, OnA(100), Vector3D.Zero, CentreA, RadiusA)).Length() > 1);

            // The one after it, past the life, gets none.
            TickUntil(() => D.Jobs.Count == 0, 100);
            TickUntil(() => JobOf(7) != null, 6000);
            PlacementJob third = JobOf(7);
            Assert.True(_table.Now - 960 >= _settings.HeadingLifeTicks);
            Assert.Equal(Vector3D.Zero, record.Heading);
            asked = FirstAsked(_terrainA, () => Tick());
            Assert.InRange((asked - FirstCandidate(third, OnA(100), Vector3D.Zero, CentreA, RadiusA)).Length(), 0, 1e-6);
            Assert.True((asked - FirstCandidate(third, OnA(100), heading, CentreA, RadiusA)).Length() > 1);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void APlayerWhoChangesPlanetGetsAJobThereWithoutTheOldHeading()
        {
            // About what follows a landing, not the cooldown it begins.
            _settings.SpawnCooldownTicks = 0;
            _settings.SpawnChancePerTrigger = 1;
            _terrainB.Asked = new List<Vector3D>();
            FirstCluster(7, OnA(0));
            Put(Player(7, OnA(100)));
            To(960);
            Vector3D heading = Rec(7).Heading;
            Assert.NotEqual(Vector3D.Zero, heading);

            Put(Player(7, OnB(0), planet: 2));
            TickUntil(() => JobOf(7) != null, 900);

            PlacementJob job = JobOf(7);
            Assert.Same(_b, job.Planet);
            Assert.Equal(Vector3D.Zero, Rec(7).Heading);
            Assert.Equal(OnB(0), Rec(7).From);
            Assert.Equal(2, Rec(7).NotedPlanet);
            Vector3D asked = FirstAsked(_terrainB, () => Tick());
            Assert.InRange((asked - FirstCandidate(job, OnB(0), Vector3D.Zero, CentreB, RadiusB)).Length(), 0, 1e-6);
            Assert.Equal(0, Errors());
        }

        // --- error lines held back by kind ----------------------------------------------------

        /// <summary>Ticks to the tick given, setting before each tick what throws in it.</summary>
        private void ToThrowing(long now, Action<long> before)
        {
            while (_table.Now < now)
            {
                before(_table.Now + 1);
                Tick();
            }
        }

        private int Lines(string start)
        {
            return _log.Count(line => line.StartsWith("Scrapyard: error: director: " + start, StringComparison.Ordinal));
        }

        [Fact]
        public void AWorldThatThrowsInEveryRunWritesALineAMinute()
        {
            _world.PlayersThrow = new InvalidOperationException("the world throws");

            To(10000);

            Assert.Equal(3, Errors());
            Assert.StartsWith("Scrapyard: error: director: reading the players failed: ", _log[0]);
            Assert.StartsWith("Scrapyard: error: director: reading the players failed (59 more of this kind held back since its last line): ", _log[1]);
            Assert.StartsWith("Scrapyard: error: director: reading the players failed (59 more of this kind held back since its last line): ", _log[2]);
        }

        [Fact]
        public void TwoPlayersWhoseEvaluationsThrowInEveryRunWriteALineAMinute()
        {
            _settings.EvaluationIntervalTicks = 60;
            _world.PlanetThrows = new InvalidOperationException("the planet throws");
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(30000)));

            To(10000);

            Assert.Equal(3, Errors());
            Assert.Equal(3, Lines("evaluating player "));
        }

        [Fact]
        public void TwoKindsInAlternateRunsAreEachWrittenOnceAMinute()
        {
            _settings.EvaluationIntervalTicks = 60;
            Put(Player(1, OnA(0)));
            var players = new InvalidOperationException("the world throws");
            var planet = new InvalidOperationException("the planet throws");

            ToThrowing(10000, now =>
            {
                bool odd = now / 60 % 2 == 1;
                _world.PlayersThrow = odd ? players : null;
                _world.PlanetThrows = odd ? null : planet;
            });

            Assert.Equal(3, Lines("reading the players failed"));
            Assert.Equal(3, Lines("evaluating player 1 failed"));
            Assert.Equal(6, Errors());
        }

        [Fact]
        public void TheHeldBackCountOfAKindIsItsOwn()
        {
            _settings.EvaluationIntervalTicks = 60;
            Put(Player(1, OnA(0)));
            var players = new InvalidOperationException("the world throws");
            var planet = new InvalidOperationException("the planet throws");

            // The players at 60, the planet from 120 to 240, the players from 300 to 3660,
            // the planet again at 3720.
            ToThrowing(3720, now =>
            {
                bool planetThrows = now > 60 && now <= 240 || now > 3660;
                _world.PlayersThrow = planetThrows ? null : players;
                _world.PlanetThrows = planetThrows ? planet : null;
            });

            Assert.Equal(new[]
            {
                "reading the players failed: ",
                "evaluating player 1 failed: ",
                "reading the players failed (56 more of this kind held back since its last line): ",
                "evaluating player 1 failed (2 more of this kind held back since its last line): ",
            }, _log.Select(line => line.Substring("Scrapyard: error: director: ".Length, line.IndexOf(": System.", StringComparison.Ordinal) + 2 - "Scrapyard: error: director: ".Length)));
        }

        [Fact]
        public void TheSameErrorIsWrittenAgainAMinuteAfterItsLastLine()
        {
            _world.PlayersThrow = new InvalidOperationException("the world throws");
            To(60);
            Assert.Equal(1, Errors());

            _world.PlayersThrow = null;
            To(3599);
            _world.PlayersThrow = new InvalidOperationException("the world throws");
            Tick();
            Assert.Equal(1, Errors());

            To(3660);
            Assert.Equal(2, Errors());
            Assert.StartsWith("Scrapyard: error: director: reading the players failed (1 more of this kind held back since its last line): ", _log.Last());
        }

        // --- a note after a long gap -----------------------------------------------------------

        [Fact]
        public void APlayerDeadForLongerThanTheHeadingsLifeWhoRespawnsFarAwayGetsAJobWithoutAHeading()
        {
            _settings.SpawnChancePerTrigger = 1;
            FirstCluster(7, OnA(0));
            Put(Player(7, OnA(100)));
            To(960);
            Assert.NotEqual(Vector3D.Zero, Rec(7).Heading);
            Assert.Equal(960, Rec(7).NotedAt);

            Put(Player(7, Vector3D.Zero, alive: false));
            To(9000);
            Assert.Equal(960, Rec(7).NotedAt);

            // Twenty kilometres west of where they were noted last.
            Put(Player(7, OnA(-20000)));
            TickUntil(() => JobOf(7) != null, 900);

            PlacementJob job = JobOf(7);
            Assert.Equal(Vector3D.Zero, Rec(7).Heading);
            Assert.Equal(OnA(-20000), Rec(7).From);
            Vector3D asked = FirstAsked(_terrainA, () => Tick());
            Assert.InRange((asked - FirstCandidate(job, OnA(-20000), Vector3D.Zero, CentreA, RadiusA)).Length(), 0, 1e-6);
            Assert.True((asked - FirstCandidate(job, OnA(-20000), -East, CentreA, RadiusA)).Length() > 1);
            Assert.Equal(0, Errors());
        }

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
            _gameChecks.Add(new PlacementJobTests.FakeCheck("grids", c => c.Player == 1 ? "a grid" : null));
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

        // --- the director's own checks ------------------------------------------------------------

        [Fact]
        public void ThePlayersCheckComesFirstThenTheClustersThenTheGames()
        {
            // The player who triggered the job is nearer than 20 km to every candidate.
            _settings.MinPlayerDistance = 20000;
            _gameChecks.Add(new PlacementJobTests.FakeCheck("grids"));
            Put(Player(7, OnA(0)));
            To(60);

            TickUntil(() => D.Jobs.Count == 0, 100);

            Assert.Equal("no site in 24 candidates: players 24, clusters 0, grids 0, the ground 0", Rec(7).Outcome);
        }

        [Fact]
        public void TheClustersCheckKeepsTheClearanceOffALiveCluster()
        {
            // A live cluster under the player, with a clearance wider than the ring.
            _settings.MinPlayerDistance = -1e9;
            _settings.MinGridClearance = 20000;
            OpenRecord(Top);
            _gameChecks.Add(new PlacementJobTests.FakeCheck("grids"));
            Put(Player(7, OnA(0)));
            To(60);

            TickUntil(() => D.Jobs.Count == 0, 100);

            Assert.Equal("no site in 24 candidates: players 0, clusters 24, grids 0, the ground 0", Rec(7).Outcome);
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

        // --- the records -------------------------------------------------------------------------

        [Fact]
        public void APlayerWhoLeavesAndComesBackKeepsTheirPointFirstAttemptHeadingAndCooldown()
        {
            _settings.SpawnChancePerTrigger = 1;
            PlayerTravel record = FirstCluster(7, OnA(0));
            Put(Player(7, OnA(300)));
            TickUntil(() => record.Heading != Vector3D.Zero, 2000);
            Vector3D point = record.Point, heading = record.Heading;
            long until = record.CooldownUntil, noted = record.NotedAt;
            Assert.True(until > _table.Now + 3000);

            // Gone for 30 runs, as at a relog.
            Remove(7);
            To(_table.Now + 1800);
            Assert.Same(record, Rec(7));
            Assert.True(record.HasPoint);
            Assert.Equal(point, record.Point);
            Assert.True(record.FirstUsed);
            Assert.Equal(until, record.CooldownUntil);

            // Back where they left, within the heading's life.
            Put(Player(7, OnA(300)));
            TickUntil(() => record.NotedAt > noted, 2000);
            Assert.True(record.NotedAt - noted < _settings.HeadingLifeTicks);
            Assert.Equal(point, record.Point);
            Assert.Equal(1, record.Planet);
            Assert.True(record.FirstUsed);
            Assert.Equal(until, record.CooldownUntil);
            Assert.InRange((record.Heading - heading).Length(), 0, 1e-9);
            Assert.Null(JobOf(7));
        }

        [Fact]
        public void AnOpenAttemptThatFailedStaysOpenOverALeaveAndAnotherPlanetAndComesWhenItsRetryIsDue()
        {
            _settings.SpawnChancePerTrigger = 1;
            _settings.SpawnCooldownTicks = 0;
            var master = new CountingRandom(3);
            _master = master;
            bool refusing = false;
            _gameChecks.Add(new PlacementJobTests.FakeCheck("grids", c => refusing ? "a grid" : null));
            PlayerTravel record = FirstCluster(7, OnA(0));

            // An attempt earned by travel, whose job finds no site.
            refusing = true;
            Put(Player(7, OnA(7000)));
            TickUntil(() => JobOf(7) != null, 2000);
            TickUntil(() => JobOf(7) == null, 2000);
            Assert.True(record.Open);
            long retry = record.RetryAt;
            Assert.True(retry > _table.Now);
            int draws = master.Draws;
            refusing = false;
            _settings.SpawnChancePerTrigger = 0;

            // Gone for a while, then back on planet B.
            Remove(7);
            To(_table.Now + 600);
            Put(Player(7, OnB(0), planet: 2));
            TickUntil(() => record.NotedPlanet == 2, 2000);
            Assert.True(_table.Now < retry);
            Assert.True(record.Open);
            Assert.Equal(retry, record.RetryAt);
            Assert.Null(JobOf(7));
            Assert.Equal(draws, master.Draws);

            // At the first evaluation from the retry tick on, without a roll: the seed is the only draw.
            TickUntil(() => JobOf(7) != null, 5000);
            Assert.True(_table.Now >= retry);
            Assert.Same(_b, JobOf(7).Planet);
            Assert.Equal(draws + 1, master.Draws);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ADirectorMadeAnewOverARestoredTableGivesAFreshPlayerAnAttemptOnlyWithRoomInTheArea(bool full)
        {
            _settings.SpawnChancePerTrigger = 0;
            _settings.MaxClustersPerArea = 2;

            // Two clusters with an ownable grid each, placed, as a session saves them: in the
            // player's area, or far from it.
            var before = new ClusterTable();
            Vector3D centre = full ? OnA(3000) : OnA(40000);
            for (int i = 0; i < 2; i++)
            {
                long id = before.TakeId();
                before.Open(id, PlanAt(centre + East * (100 * i)));
                before.Add(id, new TrackedGrid { EntityId = 100 + i, Piece = 0, Grid = 0, Structure = "A/Barn", Ownable = true });
                before.Placed(id);
            }
            for (int i = 0; i < 100; i++)
                before.Tick();

            // Read and matched to the world, as the tracker's load does it.
            string error;
            ClusterTable restored = TableText.Read(TableText.Write(before), out error);
            Assert.Null(error);
            restored.Loaded(id => true, id => false);
            Assert.Equal(2, restored.Live.Count);
            Assert.All(restored.Live, r => Assert.False(r.Placing));

            var master = new CountingRandom(5);
            var director = new Director(_content.Registry, restored, _world, _factions, _gameChecks, Spawn, _settings, master, line => _log.Add(line));
            Put(Player(7, OnA(0)));
            for (int i = 0; i < 60 && director.Players.Count == 0; i++)
            {
                restored.Tick();
                director.Update(10000);
            }

            PlayerTravel record = director.Players.Single();
            if (full)
            {
                Assert.Empty(director.Jobs);
                Assert.Equal("the area is full (2 of 2)", record.Outcome);
                Assert.Equal(0, master.Draws);
            }
            else
            {
                Assert.Equal(7, director.Jobs.Single().Player);
                Assert.True(record.Open);
                Assert.Equal(1, master.Draws);
            }

            Assert.False(record.FirstUsed);
        }

        // --- a log that is missing or throws ------------------------------------------------------

        /// <summary>
        /// A minute (3600 ticks) of ordinary work with a director made once with the log given: player 1
        /// walks across planet A and gets clusters, player 2's jobs on planet B fail; a planet
        /// throws at 960, the players at 1860 and at the tick after each spawn's callback.
        /// Returns the records, the jobs and the themes, as text.
        /// </summary>
        private static string AMinute(string logKind, bool noGameChecks, List<string> lines)
        {
            var t = new DirectorTests();
            t._logKind = logKind;
            t._noGameChecks = noGameChecks;
            t._camp.Conditions = PlanContent.Only("EarthLike");
            t._b.Info = PlanContent.Moon;
            t._settings.MaxSpawnsInFlight = 2;
            t._settings.SpawnChancePerTrigger = 0.5;
            t.Put(Player(1, OnA(0)));
            t.Put(Player(2, OnB(0), planet: 2));

            bool called = false;
            for (int i = 1; i <= 3600; i++)
            {
                t._world.PlanetThrows = i == 960 ? new InvalidOperationException("the planet throws") : null;
                t._world.PlayersThrow = i == 1860 || called ? new InvalidOperationException("the world throws") : null;
                t.Put(Player(1, OnA(7 * i)));
                t.Tick();

                called = false;
                PlacementJob job = t.JobOf(1);
                if (job != null && job.Spawning && job.State == PlacementState.Running)
                {
                    t.EndSpawn(job);
                    called = true;
                }
            }

            lines.AddRange(t._log);
            var text = new System.Text.StringBuilder();
            foreach (PlayerTravel r in t.D.Players)
            {
                text.Append(r.Id).Append(' ').Append(r.HasPoint).Append(' ').Append(r.Point).Append(' ').Append(r.Planet).Append(' ').Append(r.FirstUsed)
                    .Append(' ').Append(r.Open).Append(' ').Append(r.EvaluateAt).Append(' ').Append(r.RetryAt).Append(' ')
                    .Append(r.Heading).Append(' ').Append(r.Outcome).Append('\n');
            }
            foreach (PlacementJob job in t.D.Jobs)
                text.Append("job ").Append(job.Id).Append(' ').Append(job.Player).Append('\n');
            foreach (KeyValuePair<string, ThemeCount> theme in t.D.Themes)
                text.Append(theme.Key).Append(' ').Append(theme.Value.Attempts).Append(' ').Append(theme.Value.Spawned).Append('\n');
            return text.ToString();
        }

        [Fact]
        public void AMinuteWithALogThatIsMissingOrThrowsKeepsTheSameRecords()
        {
            var lines = new List<string>();
            string working = AMinute("working", false, lines);

            // It was a minute with spawns, failures and every error the collaborators can provoke.
            Assert.Contains(lines, line => line.Contains(": spawned as cluster "));
            Assert.Contains(lines, line => line.Contains(": failed: no theme"));
            foreach (string what in new[]
            {
                "evaluating player ",
                "reading the players failed",
                "finding player 1 for the landing of job ",
            })
                Assert.Contains(lines, line => line.StartsWith("Scrapyard: error: director: " + what, StringComparison.Ordinal));

            Assert.Equal(working, AMinute("none", false, new List<string>()));
            Assert.Equal(working, AMinute("throwing", false, new List<string>()));
            Assert.Equal(working, AMinute("working", true, new List<string>()));
        }

        // --- rules held since the re-read ---------------------------------------------------------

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

        [Fact]
        public void TheHeadingsLifeIsTheOneSet()
        {
            // A life of 1000: kept at the next evaluation, 900 later; gone at the one after.
            _settings.HeadingLifeTicks = 1000;
            FirstCluster(7, OnA(0));
            Put(Player(7, OnA(100)));
            To(960);
            Vector3D heading = Rec(7).Heading;
            Assert.NotEqual(Vector3D.Zero, heading);

            To(1860);
            Assert.NotEqual(Vector3D.Zero, Rec(7).Heading);
            To(2760);
            Assert.Equal(Vector3D.Zero, Rec(7).Heading);
        }

        [Fact]
        public void AJobThatFailsWaitsTheRetryDelayThatIsSet()
        {
            _settings.RetryDelayTicks = 1234;
            _gameChecks.Add(new PlacementJobTests.FakeCheck("grids", c => "a grid"));
            Put(Player(7, OnA(0)));
            To(60);

            TickUntil(() => D.Jobs.Count == 0, 100);

            Assert.StartsWith("no site in 24 candidates", Rec(7).Outcome);
            Assert.Equal(_table.Now + 1234, Rec(7).RetryAt);
        }

        [Fact]
        public void AJobStartsFromThePlayersPlaceNotTheGroundOfTheArea()
        {
            // The ground the area is counted at lies 5 km east of the point under the player.
            Vector3D at = Top + Up * 3000;
            Vector3D ground = OnA(5000);
            _terrainA.Fix(at, ground);
            Put(Player(7, at));
            To(60);
            PlacementJob job = JobOf(7);

            Vector3D asked = FirstAsked(_terrainA, () => Tick());

            Assert.InRange((asked - FirstCandidate(job, at, Vector3D.Zero, CentreA, RadiusA)).Length(), 0, 1e-6);
            Assert.True((asked - FirstCandidate(job, ground, Vector3D.Zero, CentreA, RadiusA)).Length() > 1);
        }

        [Fact]
        public void AnOutermostCallAfterAnUpdateWritesItsOwnErrorLine()
        {
            TwoHuts();
            Put(Player(1, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(1);

            // An update whose run writes a line.
            To((_table.Now / 60 + 1) * 60 - 1);
            _world.PlayersThrow = new InvalidOperationException("the world throws");
            Tick();
            Assert.Equal(1, Errors());

            // A call of its own, with an error of another kind.
            AnchorIn(job);
            D.Enabled = false;

            Assert.Equal(2, Errors());
        }

        // --- waiting for the slot -------------------------------------------------------------------

        [Fact]
        public void SixteenPlayersGetTheSlotInTurn()
        {
            // One slot, each spawn ended by the test 300 ticks after it began, the chance 1 and
            // every player always far enough. They get the slot in the order they began to
            // wait, so after any time the counts differ by at most one.
            _settings.SpawnChancePerTrigger = 1;
            _settings.TravelDistanceTrigger = 0;
            _settings.SpawnCooldownTicks = 0;
            const int count = 16;
            for (int i = 1; i <= count; i++)
                Put(Player(i, OnA(20000 * i)));
            var began = new Dictionary<PlacementJob, long>();
            var jobs = new int[count + 1];

            for (int t = 0; t < 30000; t++)
            {
                Tick();
                foreach (PlacementJob job in D.Jobs.ToList())
                {
                    long at;
                    if (!began.ContainsKey(job))
                    {
                        jobs[job.Player]++;
                        began[job] = long.MaxValue;
                    }

                    if (!job.Spawning || job.State != PlacementState.Running)
                        continue;
                    at = began[job];
                    if (at == long.MaxValue)
                        began[job] = _table.Now;
                    else if (_table.Now - at >= 300)
                        EndSpawn(job);
                }
            }

            int[] counts = jobs.Skip(1).ToArray();
            Assert.True(counts.Max() - counts.Min() <= 1, string.Join(" ", counts));
            Assert.True(counts.Min() >= 4, string.Join(" ", counts));
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void TheOneWhoWaitsLongestGetsTheFreeSlotWhateverTheirEvaluationTick()
        {
            // Seen in the order 1, 3, 2. Player 2 waits from 120, player 3 from 180 but is due
            // by their evaluation tick first.
            _settings.PlayersPerRun = 1;
            Meet(1, 3, 2);
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            To(120);
            Assert.Equal(120, Rec(2).WaitingSince);
            Assert.Equal(1020, Rec(2).EvaluateAt);

            _settings.EvaluationIntervalTicks = 60;
            Put(Player(3, OnA(30000)));
            To(180);
            _settings.EvaluationIntervalTicks = 900;
            Assert.Equal(180, Rec(3).WaitingSince);
            Assert.Equal(240, Rec(3).EvaluateAt);
            Assert.Equal("another placement is in flight", Rec(3).Outcome);

            PlacementJob job = JobOf(1);
            Assert.True(job.Spawning);
            EndSpawn(job);
            To(240);

            Assert.NotNull(JobOf(2));
            Assert.Equal(0, Rec(2).WaitingSince);
            Assert.Equal(1140, Rec(2).EvaluateAt);
            Assert.Equal(180, Rec(3).WaitingSince);
            Assert.Equal(240, Rec(3).EvaluateAt);
        }

        [Fact]
        public void OfThoseWhoWaitEquallyLongTheOneSeenFirstGetsTheFreeSlot()
        {
            Meet(1, 3, 2);
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            Put(Player(3, OnA(30000)));
            To(60);
            Assert.Equal(60, Rec(2).WaitingSince);
            Assert.Equal(60, Rec(3).WaitingSince);
            PlacementJob job = ToSpawning(1);

            // One a run, with player 3, seen first, made due later than player 2. They wait on
            // from 60.
            _settings.PlayersPerRun = 1;
            To(960);
            _settings.EvaluationIntervalTicks = 2000;
            To(1020);
            _settings.EvaluationIntervalTicks = 900;
            To(1080);
            Assert.Equal(3020, Rec(3).EvaluateAt);
            Assert.Equal(1980, Rec(2).EvaluateAt);
            Assert.Equal(60, Rec(2).WaitingSince);
            Assert.Equal(60, Rec(3).WaitingSince);

            EndSpawn(job);
            To(1140);

            Assert.NotNull(JobOf(3));
            Assert.Equal(60, Rec(2).WaitingSince);
        }

        [Fact]
        public void AWaitingPlayerIsEvaluatedWhenASlotIsFreeAndNotWhenNoneIs()
        {
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            To(60);
            PlacementJob job = ToSpawning(1);

            // Busy until 590: player 2 is due at 960 only.
            To(589);
            Assert.Equal(960, Rec(2).EvaluateAt);
            Assert.Equal(60, Rec(2).WaitingSince);
            EndSpawn(job);
            To(599);
            Assert.Null(JobOf(2));

            Tick();
            Assert.NotNull(JobOf(2));
            Assert.Equal(1500, Rec(2).EvaluateAt);
            Assert.Equal(0, Rec(2).WaitingSince);
        }

        [Fact]
        public void TheWaitingPlayersCountInThePlayersPerRun()
        {
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            Put(Player(3, OnA(30000)));
            Put(Player(4, OnA(60000)));
            To(60);
            Put(Player(5, OnA(-60000)));
            _settings.PlayersPerRun = 2;

            EndSpawn(ToSpawning(1));
            To(120);

            // Player 2 got the slot. With none free, the run went on with the new player 5,
            // due by their evaluation tick; players 3 and 4 wait on, not looked at.
            Assert.NotNull(JobOf(2));
            Assert.True(Rec(5).Seen);
            Assert.Equal(1020, Rec(5).EvaluateAt);
            Assert.Equal(60, Rec(3).WaitingSince);
            Assert.Equal(960, Rec(3).EvaluateAt);
            Assert.Equal(960, Rec(4).EvaluateAt);
        }

        [Fact]
        public void APlayerWhoLeavesAndComesBackWaitsAnew()
        {
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            Put(Player(3, OnA(30000)));
            To(60);
            PlacementJob job = ToSpawning(1);
            Assert.Equal(60, Rec(2).WaitingSince);

            Remove(2);
            To(120);
            Assert.Equal(0, Rec(2).WaitingSince);

            Put(Player(2, OnA(-30000)));
            To(960);
            Assert.Equal(960, Rec(2).WaitingSince);
            Assert.Equal(60, Rec(3).WaitingSince);

            EndSpawn(job);
            To(1020);
            Assert.NotNull(JobOf(3));
            Assert.Equal(960, Rec(2).WaitingSince);
        }

        [Theory]
        [InlineData("dead")]
        [InlineData("in a safe zone")]
        [InlineData("the planet throws")]
        [InlineData("the chance says no")]
        public void AnEvaluationThatEndsElsewhereEndsTheWait(string how)
        {
            if (how == "the chance says no")
            {
                _settings.SpawnChancePerTrigger = 0;
                Meet(1, 2);
                Known(Rec(2), OnA(-40000), 1);
            }

            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            To(60);
            PlacementJob job = ToSpawning(1);
            Assert.Equal(60, Rec(2).WaitingSince);

            switch (how)
            {
                case "dead":
                    Put(Player(2, Vector3D.Zero, alive: false));
                    break;
                case "in a safe zone":
                    Put(Player(2, OnA(-30000), safe: true));
                    break;
                case "the planet throws":
                    _world.PlanetThrows = new InvalidOperationException("the planet throws");
                    break;
                default:
                    // At the first run with the slot free, long before the evaluation tick.
                    EndSpawn(job);
                    To((_table.Now / 60 + 1) * 60);
                    Assert.True(_table.Now < 960);
                    Assert.Equal("the chance said no", Rec(2).Outcome);
                    Assert.Equal(0, Rec(2).WaitingSince);
                    break;
            }

            To(960);

            Assert.Equal(0, Rec(2).WaitingSince);
            Assert.Null(JobOf(2));
        }

        [Theory]
        [InlineData("back within the trigger")]
        [InlineData("a full area")]
        [InlineData("an unknown planet")]
        [InlineData("no up")]
        public void AWaitEndsAtAnyStepThatDoesNotHold(string how)
        {
            // Player 2 has used their first attempt and is far enough from their point at 60.
            Meet(1, 2);
            Known(Rec(2), OnA(-30000), 1);
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-23000)));
            To(60);
            ToSpawning(1);
            Assert.Equal(60, Rec(2).WaitingSince);

            switch (how)
            {
                case "back within the trigger":
                    Put(Player(2, OnA(-30000)));
                    break;
                case "a full area":
                    _settings.MaxClustersPerArea = 0;
                    break;
                case "an unknown planet":
                    Put(Player(2, OnA(-23000), planet: 99));
                    break;
                default:
                    Put(Player(2, CentreA));
                    break;
            }

            To(960);

            Assert.Equal(0, Rec(2).WaitingSince);
            Assert.NotNull(JobOf(1));
        }

        [Fact]
        public void TheWaitOfAPlayerNotListedEndsInARunWithASlotFree()
        {
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            To(60);
            EndSpawn(ToSpawning(1));
            Remove(2);

            To(120);

            Assert.Empty(D.Jobs);
            Assert.Equal(0, Rec(2).WaitingSince);
        }

        [Fact]
        public void ARunAtTick0StillMarksAWait()
        {
            _settings.MaxSpawnsInFlight = 0;
            Put(Player(7, OnA(0)));

            D.Update(10000);

            Assert.Equal(0, _table.Now);
            Assert.Equal("another placement is in flight", Rec(7).Outcome);
            Assert.Equal(1, Rec(7).WaitingSince);
        }

        [Theory]
        [InlineData("switch off and on")]
        [InlineData("unload")]
        public void SwitchingOffOrUnloadingEndsTheWait(string how)
        {
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            To(60);
            ToSpawning(1);
            Assert.Equal(60, Rec(2).WaitingSince);

            if (how == "unload")
            {
                D.Unload();
            }
            else
            {
                D.Enabled = false;
                D.Enabled = true;
            }

            Assert.Equal(0, Rec(2).WaitingSince);
        }

        [Fact]
        public void WithTwoSlotsTheWaitingTakeEachFreedSlotInTurn()
        {
            _settings.MaxSpawnsInFlight = 2;
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            Put(Player(3, OnA(30000)));
            Put(Player(4, OnA(60000)));
            To(60);
            PlacementJob first = JobOf(1), second = JobOf(2);
            Assert.Equal(60, Rec(3).WaitingSince);
            Assert.Equal(60, Rec(4).WaitingSince);

            EndSpawn(ToSpawning(1));
            To(120);
            Assert.NotNull(JobOf(3));
            Assert.Null(JobOf(4));
            Assert.Equal(60, Rec(4).WaitingSince);

            EndSpawn(ToSpawning(2));
            To(180);
            Assert.NotNull(JobOf(4));
            Assert.Equal(0, Rec(4).WaitingSince);
        }

        [Fact]
        public void TheSlotIsAskedForBeforeEachEvaluationOfARun()
        {
            // Players 2 and 3 wait from 60; player 4 comes later, due by their evaluation tick.
            _settings.MaxSpawnsInFlight = 0;
            _settings.PlayersPerRun = 2;
            Put(Player(2, OnA(-30000)));
            Put(Player(3, OnA(30000)));
            To(60);
            Assert.Equal(60, Rec(2).WaitingSince);
            Assert.Equal(60, Rec(3).WaitingSince);

            // Two slots free: both waiters go before player 4 in the one run.
            _settings.MaxSpawnsInFlight = 2;
            Put(Player(4, OnA(60000)));
            To(120);

            Assert.NotNull(JobOf(2));
            Assert.NotNull(JobOf(3));
            Assert.Null(JobOf(4));
            Assert.Equal(0, Rec(4).EvaluateAt);
        }

        [Fact]
        public void TheLongerWaitGoesBeforeTheEarlierLastJob()
        {
            // Player 2 waits from 60, player 3 from 120; player 2's last job is the later one.
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            To(60);
            Put(Player(3, OnA(30000)));
            To(120);
            Assert.Equal(60, Rec(2).WaitingSince);
            Assert.Equal(120, Rec(3).WaitingSince);
            Rec(2).LastJob = 9;
            Assert.Equal(0, Rec(3).LastJob);

            EndSpawn(ToSpawning(1));
            To(180);

            Assert.NotNull(JobOf(2));
            Assert.Null(JobOf(3));
            Assert.Equal(120, Rec(3).WaitingSince);
        }

        [Fact]
        public void APlayerIsEvaluatedOnceARunAtMostWhateverTheEvaluationInterval()
        {
            // An interval below 0 leaves player 1 due before player 2 after their evaluation.
            _settings.EvaluationIntervalTicks = -100;
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));

            To(60);

            Assert.Equal(2, _world.PlanetsAsked.Count);
            Assert.Equal(-40, Rec(1).EvaluateAt);
            Assert.Equal(-40, Rec(2).EvaluateAt);
            Assert.NotNull(JobOf(1));
            Assert.Equal("another placement is in flight", Rec(2).Outcome);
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
                    _gameChecks.Add(new PlacementJobTests.FakeCheck("grids", c => "a grid"));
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

        // --- the waiting rule, refined ---------------------------------------------------------------

        [Fact]
        public void FortyPlayersWithFastSpawnsAreEachEvaluatedAboutEveryInterval()
        {
            // One slot, every spawn ended 5 ticks after it began, everybody always qualifying.
            _settings.SpawnChancePerTrigger = 1;
            _settings.TravelDistanceTrigger = 0;
            _settings.SpawnCooldownTicks = 0;
            _settings.MinPlayerDistance = -1e9;
            const int count = 40;
            for (int i = 1; i <= count; i++)
                Put(Player(i, OnA(9000 * i)));
            var began = new Dictionary<PlacementJob, long>();
            var evaluatedAt = new long[count + 1];
            var nextAt = new long[count + 1];
            var evaluations = new int[count + 1];
            long gap = 0;
            int jobs = 0;

            for (int t = 0; t < 20000; t++)
            {
                Tick();
                foreach (PlacementJob job in D.Jobs.ToList())
                {
                    long at;
                    if (!began.TryGetValue(job, out at))
                    {
                        jobs++;
                        began[job] = at = long.MaxValue;
                    }

                    if (!job.Spawning || job.State != PlacementState.Running)
                        continue;
                    if (at == long.MaxValue)
                        began[job] = _table.Now;
                    else if (_table.Now - at >= 5)
                        EndSpawn(job);
                }

                foreach (PlayerTravel record in D.Players)
                {
                    int id = (int)record.Id;
                    if (record.EvaluateAt == nextAt[id])
                        continue;
                    if (evaluatedAt[id] > 0)
                        gap = Math.Max(gap, _table.Now - evaluatedAt[id]);
                    evaluatedAt[id] = _table.Now;
                    nextAt[id] = record.EvaluateAt;
                    evaluations[id]++;
                }
            }

            // Before the refinement: 2220. Now one interval and two runs.
            Assert.True(jobs > 100, jobs.ToString());
            Assert.True(gap <= 900 + 2 * 60, "the longest gap was " + gap);

            // Every one of the forty, about every interval up to the end of the run: a player
            // left out makes no gap of their own.
            Assert.Equal(Enumerable.Range(1, count).Select(i => (long)i), D.Players.Select(r => r.Id).OrderBy(i => i));
            for (int id = 1; id <= count; id++)
            {
                Assert.True(evaluations[id] >= 20000 / (900 + 2 * 60) - 1, "player " + id + " was evaluated " + evaluations[id] + " times");
                Assert.True(_table.Now - evaluatedAt[id] <= 900 + 2 * 60, "player " + id + " was last evaluated at " + evaluatedAt[id]);
            }
        }

        [Fact]
        public void SixteenPlayersAndThreeSlotsGetTheSlotsInTurn()
        {
            _settings.MaxSpawnsInFlight = 3;
            _settings.SpawnChancePerTrigger = 1;
            _settings.TravelDistanceTrigger = 0;
            _settings.SpawnCooldownTicks = 0;
            const int count = 16;
            for (int i = 1; i <= count; i++)
                Put(Player(i, OnA(20000 * i)));
            var began = new Dictionary<PlacementJob, long>();
            var jobs = new int[count + 1];

            for (int t = 0; t < 40000; t++)
            {
                Tick();
                foreach (PlacementJob job in D.Jobs.ToList())
                {
                    long at;
                    if (!began.TryGetValue(job, out at))
                    {
                        jobs[job.Player]++;
                        began[job] = at = long.MaxValue;
                    }

                    if (!job.Spawning || job.State != PlacementState.Running)
                        continue;
                    if (at == long.MaxValue)
                        began[job] = _table.Now;
                    else if (_table.Now - at >= 300)
                        EndSpawn(job);
                }
            }

            int[] counts = jobs.Skip(1).ToArray();
            Assert.True(counts.Max() - counts.Min() <= 1, string.Join(" ", counts));

            // And served: three slots of about 300 ticks each over 40000 ticks, shared by 16,
            // give each well over 10.
            Assert.True(counts.Min() >= 10, string.Join(" ", counts));
            Assert.Equal(0, Errors());
        }

        [Theory]
        [InlineData(7, 2)]
        [InlineData(0, 3)]
        [InlineData(5, 3)]
        public void OfEqualWaitsTheOneWhoseLastJobIsTheEarlierGoesFirst(long third, long winner)
        {
            // Players 3 and 2, seen in that order, wait from 60; player 2's last job was job 5.
            // Jobs of one run begin at one tick, so it is their number that says which came
            // first; none yet goes before all.
            Meet(1, 3, 2);
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(-30000)));
            Put(Player(3, OnA(30000)));
            To(60);
            Assert.Equal(60, Rec(2).WaitingSince);
            Assert.Equal(60, Rec(3).WaitingSince);
            Assert.Equal(1, Rec(1).LastJob);
            Assert.Equal(0, Rec(2).LastJob);
            Rec(2).LastJob = 5;
            Rec(3).LastJob = third;

            EndSpawn(ToSpawning(1));
            To(120);

            Assert.Equal(winner, D.Jobs.Single().Player);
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

        // --- nothing can be placed for a long time (Review Focus 5) -------------------------

        [Theory]
        [InlineData("no site")]
        [InlineData("no theme")]
        [InlineData("no founder")]
        [InlineData("the area is full")]
        public void ALongRunInWhichNothingCanBePlacedMakesOneAttemptPerRetryDelay(string why)
        {
            switch (why)
            {
                case "no site":
                    _gameChecks.Add(new PlacementJobTests.FakeCheck("grids", c => "a grid"));
                    break;
                case "no theme":
                    _camp.Conditions = PlanContent.Only("Moon");
                    break;
                case "no founder":
                    _factions.Founders.Clear();
                    break;
                case "the area is full":
                    _settings.MaxClustersPerArea = 0;
                    break;
            }

            string reason = why == "no site" ? "no site in 24 candidates"
                : why == "no theme" ? "no theme for this planet (EarthLike)"
                : why == "no founder" ? "the faction 'SPRT' that would own it does not exist in this world"
                : "the area is full (0 of 0)";

            Meet(7);
            Known(Rec(7), OnA(0), 1);
            Rec(7).Open = true;
            Put(Player(7, OnA(0)));

            // Each retry is set the delay after the failure, and the next attempt comes at the
            // first evaluation at or after it: the evaluations are at 60 and every 900 ticks.
            var jobs = new HashSet<long>();
            var retries = new HashSet<long>();
            long retryAt = 0;
            while (_table.Now < 100000)
            {
                Tick();
                foreach (PlacementJob job in D.Jobs)
                {
                    if (jobs.Add(job.Id))
                        Assert.Equal(FirstEvaluationFrom(retryAt), _table.Now);
                }

                if (Rec(7).RetryAt != retryAt)
                {
                    if (why == "the area is full")
                        Assert.Equal(FirstEvaluationFrom(retryAt), _table.Now);
                    Assert.Equal(_table.Now + 3600, Rec(7).RetryAt);
                    Assert.StartsWith(reason, Rec(7).Outcome);
                    retryAt = Rec(7).RetryAt;
                }

                retries.Add(Rec(7).RetryAt);
            }

            retries.Remove(0);
            int attempts = why == "the area is full" ? retries.Count : jobs.Count;
            Assert.InRange(attempts, 20, 100000 / 3600 + 1);
            Assert.Equal(why == "the area is full" ? 0 : attempts, jobs.Count);
            Assert.Equal(attempts, retries.Count);

            PlayerTravel record = Rec(7);
            Assert.True(record.HasPoint);
            Assert.Equal(OnA(0), record.Point);
            Assert.True(record.Open);
            Assert.True(record.FirstUsed);
            Assert.NotNull(record.Outcome);
            Assert.Empty(_spawns);
            Assert.Equal(0, Errors());
        }

        // The first tick of the evaluations at 60, 960, 1860 … at or after this one.
        private static long FirstEvaluationFrom(long tick)
        {
            long at = 60;
            while (at < tick)
                at += 900;
            return at;
        }

        // --- found in the review of phase 8 ---------------------------------------------------

        [Theory]
        [InlineData(0.59, true)]
        [InlineData(0.6, false)]
        [InlineData(0.61, false)]
        public void TheShippedChanceGivesAJobForARollBelowItAndNoneForOneAtOrAboveIt(double roll, bool job)
        {
            // About what follows a landing, not the cooldown it begins.
            _settings.SpawnCooldownTicks = 0;
            Assert.Equal(0.6, _settings.SpawnChancePerTrigger);
            var master = new ScriptedRandom();
            master.Doubles.Enqueue(roll);
            _master = master;
            PlayerTravel record = FirstCluster(7, OnA(0));
            Assert.Equal(1, master.Draws);

            Put(Player(7, OnA(6500)));
            TickUntil(() => master.Draws > 1, 900);

            if (job)
            {
                PlacementJob made = D.Jobs.Single();
                Assert.Equal(7, made.Player);
                Assert.Equal(1001, made.Seed);
                Assert.Equal(3, master.Draws);
                Assert.True(record.Open);
                Assert.Equal(OnA(0), record.Point);
                Assert.Equal(1002, master.Next());
            }
            else
            {
                Assert.Empty(D.Jobs);
                Assert.Equal(2, master.Draws);
                Assert.False(record.Open);
                Assert.Equal(OnA(6500), record.Point);
                Assert.Equal("the chance said no", record.Outcome);
                Assert.Equal(1001, master.Next());
            }

            Assert.Empty(master.Doubles);
            Assert.Equal(0, Errors());
        }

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
            ThemeDef junk = PlacementJobTests.Junk(_content);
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

        [Fact]
        public void AJobThatThrowsFailsWithTheRetryDelayAndOneErrorLineAndTheOtherJobAndTheRunGoOn()
        {
            // Every candidate within a metre of the ground under its player, and no player
            // refuses one. The game's check throws at player 1's plan, after its site was
            // reserved; player 2's candidates all overlap that site. The jobs get no budget until
            // the update of the next run, in which player 3 is due.
            _settings.MaxSpawnsInFlight = 2;
            _settings.MinPlayerDistance = -1e9;
            _settings.MinSpawnDistance = -1e6;
            _settings.MaxSpawnDistance = 1;
            _gameChecks.Add(new PlacementJobTests.FakeCheck("grids", c =>
            {
                if (c.Player == 1 && c.Plan != null)
                    throw new InvalidOperationException("the check throws");
                return null;
            }));
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(0)));
            To(60);
            PlacementJob first = JobOf(1), second = JobOf(2);
            To(119, 0);
            Put(Player(3, OnA(-30000)));
            Assert.Null(first.Theme);
            Assert.Null(second.Theme);

            Tick();

            Assert.Equal(120, _table.Now);
            Assert.Equal(PlacementState.Failed, first.State);
            Assert.Equal("failed unexpectedly: InvalidOperationException: the check throws", first.Failure);
            Assert.DoesNotContain(first, D.Jobs);
            PlayerTravel record = Rec(1);
            Assert.Equal(120 + 3600, record.RetryAt);
            Assert.Equal(first.Failure, record.Outcome);
            Assert.True(record.Open);
            Assert.False(record.FirstUsed);
            Assert.False(record.HasPoint);
            Assert.Equal(OnA(0), record.From);
            Assert.Single(_log, line => line.StartsWith("Scrapyard: error: director: job 1 for player 1 failed unexpectedly: ", StringComparison.Ordinal)
                && line.Contains("the check throws"));
            Assert.Equal(1, Errors());

            // The other job went on in the same update, on a site the failed one had reserved.
            Assert.True(second.Spawning);

            // And the run of that update evaluated player 3.
            Assert.Equal(120 + 900, Rec(3).EvaluateAt);
            Assert.NotNull(JobOf(3));
        }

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

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TwoReservedSitesAreEachCountedAtTheirOwnPlace(bool nearTheFirst)
        {
            // Two jobs on opposite sides of the planet hold their sites; a third player stands
            // on one of them. The area is made too small to take in either job's evaluation
            // point, so only the reservation found for each job at its own site can fill it.
            _settings.MaxClustersPerArea = 1;
            _settings.MaxSpawnsInFlight = 3;
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(Math.PI * RadiusA)));
            To(60);
            PlacementJob first = ToSpawning(1);
            PlacementJob second = ToSpawning(2);
            Vector3D site = SpawnOf(nearTheFirst ? first : second).Plan.Centre;
            Assert.True((SpawnOf(first).Plan.Centre - SpawnOf(second).Plan.Centre).Length() > 100000);
            _settings.AreaRadius = 100;
            Assert.True((site - OnA(0)).Length() > 1000);
            Assert.True((site - OnA(Math.PI * RadiusA)).Length() > 1000);

            Put(Player(3, site));
            To(120);

            Assert.Equal("the area is full (1 of 1)", Rec(3).Outcome);
            Assert.Null(JobOf(3));
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void TheTravelSeenIsTheOneSetNow()
        {
            Assert.NotNull(D);
            _settings.TravelSeen = 80;
            Put(Player(7, OnA(0)));
            To(60);

            // 60 m: less than the 80 set now.
            Put(Player(7, OnA(60)));
            To(960);
            Assert.Equal(Vector3D.Zero, Rec(7).Heading);
            Assert.Equal(OnA(0), Rec(7).From);

            // Another 30 m adds up to 90.
            Put(Player(7, OnA(90)));
            To(1860);
            Assert.NotEqual(Vector3D.Zero, Rec(7).Heading);
            Assert.Equal(1860, Rec(7).HeadingSetAt);
            Assert.Equal(OnA(90), Rec(7).From);
        }
    }
}
