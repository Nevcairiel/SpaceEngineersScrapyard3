using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
    /// <summary>
    /// A placement job's rules, in a file for each subject. This file holds the fixture: a
    /// ball planet, a hut and themes made of it, the checks and factions, and a spawn the
    /// test ends itself.
    /// </summary>
    public partial class PlacementJobTests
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
        // The tests count in 24 candidates, whatever the shipped default is.
        private readonly DirectorSettings _settings = new DirectorSettings { MaxCandidatesPerJob = 24 };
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

        // A hut with 20 huts scattered around it: a plan of many spots.
        private ThemeDef Village()
        {
            ThemeDef theme = _content.Theme("Village", PlanContent.Slot("Hut"), PlanContent.Slot("Hut", PlanContent.Scatter(20, 80), 20, 20));
            theme.Owner = "SPRT";
            return theme;
        }
    }
}
