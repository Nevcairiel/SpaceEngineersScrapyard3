using System;
using System.Collections.Generic;
using System.Linq;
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
    /// What the director's tests share: a director over two ball planets, the camp theme of
    /// one hut owned by the faction SPRT, spawns the test ends itself, and the means to put
    /// players into the world and let time pass.
    /// </summary>
    public abstract class DirectorTestBase
    {
        protected static readonly Vector3D CentreA = new Vector3D(100000, 200000, -300000);
        protected const double RadiusA = 60000;
        protected static readonly Vector3D CentreB = CentreA + new Vector3D(1000000, 0, 0);
        protected const double RadiusB = 30000;
        protected static readonly Vector3D Up = new Vector3D(0, 1, 0);
        protected static readonly Vector3D East = new Vector3D(1, 0, 0);
        protected const int Founder = 42;

        /// <summary>A ball whose ground under some points the test sets, or where it throws.</summary>
        protected sealed class BallTerrain : FakeTerrain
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
        protected sealed class Spawned
        {
            public ClusterPlan Plan;
            public long Owner;
            public Action<SpawnJob> Done;
            public SpawnJob Job;
        }

        protected readonly PlanContent _content = new PlanContent();

        /// <summary>
        /// Every value of the director, stated here as the tests count in it. They were the
        /// shipped defaults once. Those get tuned: a tuning fails only the tests that mean the
        /// shipped value, not the many that only count in it.
        /// </summary>
        protected readonly DirectorSettings _settings = new DirectorSettings
        {
            RunIntervalTicks = 60,
            PlayersPerRun = 4,
            EvaluationIntervalTicks = 900,
            TravelDistanceTrigger = 6000,
            SpawnChancePerTrigger = 0.6,
            RetryDelayTicks = 3600,
            SpawnCooldownTicks = 7200,
            MaxPlayerAltitude = 0,
            AreaRadius = 15000,
            MaxClustersPerArea = 10,
            MaxSpawnsInFlight = 1,
            MinSpawnDistance = 2500,
            MaxSpawnDistance = 10000,
            MinPlayerDistance = 2500,
            MinGridClearance = 300,
            MaxCandidatesPerJob = 24,
            CandidatesPerTick = 4,
            TravelSeen = 50,
            HeadingLifeTicks = 7200,
        };

        protected readonly ClusterTable _table = new ClusterTable();
        private protected readonly FakeWorld _world = new FakeWorld();
        private protected readonly FakeFactions _factions = new FakeFactions { Founders = { { "SPRT", Founder } } };
        protected readonly List<ISiteCheck> _gameChecks = new List<ISiteCheck>();
        protected readonly List<string> _log = new List<string>();
        protected readonly List<Spawned> _spawns = new List<Spawned>();
        protected readonly BallTerrain _terrainA = new BallTerrain(CentreA, RadiusA);
        protected readonly SphereTerrain _terrainB = new SphereTerrain(CentreB, RadiusB);
        protected readonly PlanetGround _a;
        protected readonly PlanetGround _b;
        protected readonly ThemeDef _camp;
        protected FakePieceFactory _factory = new FakePieceFactory();
        protected Random _master = new CountingRandom(1);
        private Director _director;

        /// <summary>Called with each line after it was logged. Null: none.</summary>
        protected Action<string> _onLine;

        /// <summary>The log the director is given: "working", "none" (null) or "throwing" (throws after keeping the line).</summary>
        protected string _logKind = "working";

        /// <summary>The director is given null for the game's checks.</summary>
        protected bool _noGameChecks;

        protected DirectorTestBase()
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
        protected Director D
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

        protected SpawnJob Spawn(ClusterPlan plan, long owner, Action<SpawnJob> done)
        {
            var spawned = new Spawned { Plan = plan, Owner = owner, Done = done, Job = new SpawnJob(plan, owner, _factory, _table.TakeId()) };
            _spawns.Add(spawned);
            return spawned.Job;
        }

        // --- places and players ------------------------------------------------------------

        /// <summary>A point 2 m over planet A, this far east of its top along the surface.</summary>
        protected static Vector3D OnA(double metres)
        {
            double angle = metres / RadiusA;
            return CentreA + (Up * Math.Cos(angle) + East * Math.Sin(angle)) * (RadiusA + 2);
        }

        protected static Vector3D OnB(double metres)
        {
            double angle = metres / RadiusB;
            return CentreB + (Up * Math.Cos(angle) + East * Math.Sin(angle)) * (RadiusB + 2);
        }

        protected static PlayerState Player(long id, Vector3D position, long planet = 1, bool alive = true, bool safe = false, string name = null)
        {
            return new PlayerState { Id = id, Name = name ?? "P" + id, Alive = alive, Position = position, InSafeZone = safe, Planet = planet };
        }

        /// <summary>Puts the player into the world, or replaces their state where they are in it.</summary>
        protected void Put(PlayerState state)
        {
            int index = _world.States.FindIndex(s => s.Id == state.Id);
            if (index >= 0)
                _world.States[index] = state;
            else
                _world.States.Add(state);
        }

        protected void Remove(long id)
        {
            _world.States.RemoveAll(s => s.Id == id);
        }

        protected PlayerTravel Rec(long id)
        {
            return D.Players.SingleOrDefault(r => r.Id == id);
        }

        /// <summary>
        /// Records for these players, made as the director makes them, in this order: at tick 0
        /// they are listed in one run, not alive, so each gets a record and none is noted, given
        /// a job or drawn for. Then they leave the world again, and the evaluation tick the run
        /// set is put back to 0. A test sets what else it needs on the records afterwards.
        /// </summary>
        protected void Meet(params long[] ids)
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
        protected string RecordsText()
        {
            var text = new System.Text.StringBuilder();
            foreach (PlayerTravel record in D.Players)
            {
                foreach (System.Reflection.FieldInfo field in typeof(PlayerTravel).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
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
        protected static void Known(PlayerTravel record, Vector3D point, long planet)
        {
            record.HasPoint = true;
            record.Point = point;
            record.Planet = planet;
            record.FirstUsed = true;
        }

        protected PlacementJob JobOf(long id)
        {
            return D.Jobs.SingleOrDefault(j => j.Player == id);
        }

        // --- time -------------------------------------------------------------------------

        /// <summary>One tick: the table's, then the director's update. Returns what the update did.</summary>
        protected int Tick(int budget = 10000)
        {
            _table.Tick();
            return D.Update(budget);
        }

        /// <summary>The ticks <see cref="TickUntil(Func{bool})"/> waits at most when the test gives no limit.</summary>
        protected virtual int MostTicks => 20000;

        /// <summary>The ticks <see cref="ToSpawning"/> waits at most for a job to spawn.</summary>
        protected virtual int MostTicksToSpawning => 2000;

        protected void TickUntil(Func<bool> done)
        {
            TickUntil(done, MostTicks);
        }

        protected void TickUntil(Func<bool> done, int most)
        {
            for (int i = 0; i < most && !done(); i++)
                Tick();
            Assert.True(done(), "it did not come to pass within " + most + " ticks");
        }

        /// <summary>Ticks until the player's job spawns. Returns the job.</summary>
        protected PlacementJob ToSpawning(long id)
        {
            TickUntil(() => JobOf(id) != null && JobOf(id).Spawning, MostTicksToSpawning);
            return JobOf(id);
        }

        protected Spawned SpawnOf(PlacementJob job)
        {
            return _spawns.Single(s => s.Job == job.Job);
        }

        /// <summary>Steps the job's spawn job to its end and calls back as the runner does.</summary>
        protected void EndSpawn(PlacementJob job)
        {
            Spawned spawned = SpawnOf(job);
            for (int i = 0; i < 100 && spawned.Job.State == SpawnState.Running; i++)
            {
                _factory.Step++;
                spawned.Job.Step(1000);
            }

            spawned.Done(spawned.Job);
        }

        /// <summary>Steps the job's spawn job until its anchor is in and its second piece is started.</summary>
        protected void AnchorIn(PlacementJob job)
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
    }
}
