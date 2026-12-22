using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Tracking;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    /// <summary>The director decides the same far from the world's origin (see <see cref="FarRun"/>).</summary>
    public class FarFromOriginTests
    {
        private static readonly Vector3D Centre = new Vector3D(-20000, -50000, 26000);
        private static readonly Vector3D Player = Centre + new Vector3D(36000, 48000, 5000);

        // 2500 m long, and along it a rounded position moves by half a metre.
        private static readonly Vector3D Away = new Vector3D(1500, 2000, 0);

        [Fact]
        public void TheCandidatesAroundAPlayer()
        {
            FarRun.Check(run =>
            {
                var random = new Random(5);
                for (int i = 0; i < 20; i++)
                    run.Place("candidate " + i, CandidateRing.Centre(run.At("player", Player), run.At("planet", Centre), 60000, new Vector3D(1, 0, 0), 2500, 10000, random));
            });
        }

        [Fact]
        public void TheWayTravelled()
        {
            FarRun.Check(run =>
            {
                Vector3D from = run.At("from", Player), to = run.At("to", Player + Away), centre = run.At("planet", Centre);
                run.Distance("along the surface", Travel.AlongSurface(from, to, centre, 60000));

                var record = new PlayerTravel();
                Travel.Note(record, 1, from, Vector3D.Normalize(from - centre), 0, 50, 7200);
                Travel.Note(record, 1, to, Vector3D.Normalize(to - centre), 60, 50, 7200);
                run.Direction("heading", record.Heading);
                run.Place("noted", record.From);
            });
        }

        [Fact]
        public void WhetherAPlayerTravelledFarEnough()
        {
            double way = Travel.AlongSurface(Player, Player + Away, Centre, 60000);
            FarRun.Check(run =>
            {
                var record = new PlayerTravel { HasPoint = true, Planet = 1, Point = run.At("from", Player) };
                var state = new PlayerState { Id = 7, Alive = true, Planet = 1, Position = run.At("to", Player + Away) };
                var planet = new PlanetGround { Id = 1, Centre = run.At("planet", Centre), Radius = 60000 };

                // The planet's centre changes the way by far less than the limits are apart.
                run.Distance("way", Travel.AlongSurface(record.Point, state.Position, planet.Centre, planet.Radius));
                run.Exact("0.1 m less", Travel.FarEnough(record, state, planet, way - 0.1));
                run.Exact("0.1 m more", Travel.FarEnough(record, state, planet, way + 0.1));
            });
        }

        [Fact]
        public void HowFarAPlanReaches()
        {
            FarRun.Check(run =>
            {
                var plan = new ClusterPlan { Centre = run.At("centre", Player), Radius = 1 };
                plan.Pieces.Add(new PlannedPiece
                {
                    Structure = PlanBuilder.Box(10, 40, 10).Build(),
                    World = run.At("piece", MatrixD.CreateRotationZ(0.3) * MatrixD.CreateTranslation(Player + new Vector3D(20, 0, 7)))
                });
                run.Distance("extent", PlanExtent.Of(plan));
            });
        }

        [Fact]
        public void WhetherAPlayerIsTooNearToASite()
        {
            FarRun.Check(run => run.AtTheLimit("refused", (side, more) =>
            {
                var world = new FakeWorld();
                world.States.Add(new PlayerState { Id = 7, Alive = true, Planet = 1, Position = run.At("player", Player + Away * side) });
                return new PlayersCheck(world, 2400 + more).Refuse(Candidate(run)) != null;
            }));
        }

        [Theory]
        [InlineData("live")]
        [InlineData("ended")]
        [InlineData("reserved")]
        public void WhetherAClusterIsTooNearToASite(string kind)
        {
            FarRun.Check(run => run.AtTheLimit("refused", (side, more) =>
            {
                var table = new ClusterTable();
                var reservations = new Reservations();
                Vector3D centre = run.At("other", Player + Away * side);
                double radius = 2400 + more;
                if (kind == "reserved")
                {
                    reservations.Reserve(2, centre, radius);
                }
                else
                {
                    ClusterRecord record = Open(table, centre, radius);
                    if (kind == "ended")
                        table.Placed(record.Id);
                    Assert.Equal(kind == "ended" ? 1 : 0, table.Ended.Count);
                }

                return new ClustersCheck(table, reservations, 0).Refuse(Candidate(run)) != null;
            }));
        }

        private static ClusterRecord Open(ClusterTable table, Vector3D centre, double radius)
        {
            var plan = new ClusterPlan { Theme = new ThemeDef { Mod = "A", Id = "Farm" }, Site = centre, Centre = centre, Radius = radius };
            plan.Pieces.Add(new PlannedPiece { Structure = new StructureDef { Mod = "A", Id = "Barn" } });
            return table.Open(table.TakeId(), plan);
        }

        private static SiteCandidate Candidate(FarRun run)
        {
            return new SiteCandidate { Job = 1, Player = 7, Centre = run.At("site", Player), Radius = 100 };
        }

        [Fact]
        public void FromTheFirstEvaluationToTheLanding()
        {
            FarRun.Check(run => new Flight(run, run.At("planet", Flight.Planet)).Fly());
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void WhetherTheAreaIsFull(bool byAJob)
        {
            // Where the planet's centre is changes nothing here, so it is no input.
            FarRun.Check(run => run.AtTheLimit("full", (side, more) => new Flight(run, Flight.Planet + run.By).AreaIsFull(byAJob, side, more)));
        }

        // A director over planet A alone, moved with the run.
        private sealed class Flight : DirectorTestBase
        {
            private readonly FarRun _run;

            public static Vector3D Planet => CentreA;

            public Flight(FarRun run, Vector3D centre)
            {
                _run = run;
                _camp.Slots.Add(PlanContent.Slot("Hut", PlanContent.Scatter(20, 30)));
                _world.Planets.Clear();
                _world.Planets[1] = new PlanetGround
                {
                    Id = 1,
                    Centre = centre,
                    Radius = RadiusA,
                    Info = PlanContent.EarthLike,
                    Terrain = new MovedTerrain(_terrainA, run.By) { Given = point => run.At("ground", point) }
                };
            }

            public void Fly()
            {
                Put(Player(7, _run.At("player", CentreA + new Vector3D(0, RadiusA + 2, 0))));
                TickUntil(() => JobOf(7) != null && JobOf(7).Spawning);
                PlacementJob job = JobOf(7);
                _run.Exact("tick", _table.Now);
                _run.Exact("seed", job.Seed);
                _run.Exact("candidates", job.Candidates);
                _run.Exact("samples", job.Samples);
                ClusterPlan plan = SpawnOf(job).Plan;
                _run.Place("site", plan.Site);
                foreach (PlannedPiece piece in plan.Pieces)
                    _run.Placed("piece", piece.World);

                AnchorIn(job);
                Put(Player(7, _run.At("player at the landing", CentreA + new Vector3D(100, RadiusA + 2, 0))));
                Tick();
                PlayerTravel record = Rec(7);
                _run.Exact("outcome", record.Outcome);
                _run.Exact("first used", record.FirstUsed);
                _run.Place("travel point", record.Point);
            }

            // The other cluster, or the job of the other player, is 0.1 m within the area's
            // radius of the ground under the player or 0.1 m outside.
            public bool AreaIsFull(bool byAJob, int side, double more)
            {
                _settings.MaxClustersPerArea = 1;
                _settings.MaxSpawnsInFlight = 5;
                Vector3D here = Ground(0), there = Ground(3000 * side);
                _settings.AreaRadius = Vector3D.Distance(here, there) + more;
                if (byAJob)
                    Put(Player(1, _run.At("other player", there)));
                else
                    Open(_table, _run.At("cluster", there), 60);
                Put(Player(2, _run.At("player", here)));
                TickUntil(() => Rec(2) != null && (Rec(2).Outcome != null || JobOf(2) != null));
                return Rec(2).Outcome == "the area is full (1 of 1)";
            }

            private static Vector3D Ground(double metres)
            {
                return CentreA + Vector3D.Normalize(OnA(metres) - CentreA) * RadiusA;
            }
        }
    }
}
