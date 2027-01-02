using System;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public class WaterCheckTests
    {
        private const double Radius = 60000;

        private static readonly Vector3D Centre = new Vector3D(100000, 200000, -300000);
        private static readonly Vector3D Site = Centre + Vector3D.Up * Radius;

        private static PlanetGround Planet(ITerrain terrain)
        {
            return new PlanetGround { Id = 5, Centre = Centre, Radius = Radius, Terrain = terrain };
        }

        private static SphereTerrain Ball()
        {
            return new SphereTerrain(Centre, Radius);
        }

        // The ball with a pit of 20 m in it.
        private static BumpTerrain Pit(Vector3D at, double radius)
        {
            return new BumpTerrain(Ball(), Centre + Vector3D.Normalize(at - Centre) * Radius, radius, -20);
        }

        private static SiteCandidate Candidate(ITerrain terrain, ClusterPlan plan = null)
        {
            return new SiteCandidate { Job = 1, Player = 7, Planet = Planet(terrain), Centre = Site, Radius = 100, Plan = plan };
        }

        // One piece of 10 by 30 m, its pivot this far from the site.
        private static ClusterPlan Plan(Vector3D offset)
        {
            StructureDef structure = PlanBuilder.Box(10, 4, 30).Build();
            var plan = new ClusterPlan { Centre = Site, Radius = 100 };
            plan.Pieces.Add(new PlannedPiece { Structure = structure, World = MatrixD.CreateTranslation(Site + offset) });
            return plan;
        }

        private static WaterCheck Water(double above)
        {
            return new WaterCheck(planet => Radius + above);
        }

        [Fact]
        public void ItsNameIsWater()
        {
            Assert.Equal("water", Water(0).Name);
        }

        [Fact]
        public void TheWaterOfTheCandidatesPlanetIsAskedForAtEachCall()
        {
            SiteCandidate candidate = Candidate(Ball());
            double? water = null;
            var check = new WaterCheck(planet =>
            {
                Assert.Same(candidate.Planet, planet);
                return water;
            });

            Assert.Null(check.Refuse(candidate));
            water = Radius + 1;
            Assert.NotNull(check.Refuse(candidate));
            water = null;
            Assert.Null(check.Refuse(candidate));
        }

        [Fact]
        public void WithoutWaterTheTerrainIsNotSampled()
        {
            SphereTerrain terrain = Ball();
            var check = new WaterCheck(planet => null);

            Assert.Null(check.Refuse(Candidate(terrain)));
            Assert.Null(check.Refuse(Candidate(terrain, Plan(Vector3D.Zero))));
            Assert.Equal(0, terrain.Calls);
        }

        [Fact]
        public void GroundUnderWaterRefuses()
        {
            Assert.Equal("the ground at its centre is up to 12.5 m under water", Water(12.5).Refuse(Candidate(Ball())));
            Assert.Equal("the ground at its centre is up to 12.5 m under water", Water(12.5).Refuse(Candidate(Ball(), Plan(Vector3D.Zero))));
        }

        [Fact]
        public void GroundAboveTheWaterDoesNotRefuse()
        {
            Assert.Null(Water(-0.1).Refuse(Candidate(Ball())));
            Assert.Null(Water(-0.1).Refuse(Candidate(Ball(), Plan(Vector3D.Zero))));
        }

        [Fact]
        public void WaterAnywhereAtTheEdgeRefusesACandidate()
        {
            // The middle of the widest gap between two points is 38 m from both.
            for (int degrees = 0; degrees < 360; degrees += 15)
            {
                double angle = degrees * Math.PI / 180;
                Vector3D edge = Site + new Vector3D(Math.Cos(angle), 0, Math.Sin(angle)) * 100;
                Assert.Equal("the ground at its edge is up to 15.0 m under water", Water(-5).Refuse(Candidate(Pit(edge, 40))));
            }
        }

        [Fact]
        public void WaterOutsideTheCircleDoesNotRefuseACandidate()
        {
            Assert.Null(Water(-5).Refuse(Candidate(Pit(Site + Vector3D.Right * 150, 45))));
        }

        [Fact]
        public void WaterUnderAnyCornerOfAPieceRefusesAPlan()
        {
            Vector3D offset = Vector3D.Right * 50;
            ClusterPlan plan = Plan(offset);
            foreach (int x in new[] { -5, 5 })
            {
                foreach (int z in new[] { -15, 15 })
                {
                    BumpTerrain pit = Pit(Site + offset + new Vector3D(x, 0, z), 3);
                    Assert.Equal("the ground under " + plan.Pieces[0].Structure.PieceName + " is up to 15.0 m under water", Water(-5).Refuse(Candidate(pit, plan)));
                }
            }
        }

        [Fact]
        public void EveryPieceOfAPlanIsAsked()
        {
            ClusterPlan plan = Plan(Vector3D.Right * 50);
            plan.Pieces.Add(new PlannedPiece());
            plan.Pieces.AddRange(Plan(Vector3D.Left * 50).Pieces);

            Assert.NotNull(Water(-5).Refuse(Candidate(Pit(Site + Vector3D.Left * 50, 20), plan)));
        }

        [Fact]
        public void WaterBesideThePiecesDoesNotRefuseAPlan()
        {
            // At the edge of the circle, where it refuses a candidate without a plan.
            BumpTerrain pit = Pit(Site + Vector3D.Right * 100, 40);

            Assert.NotNull(Water(-5).Refuse(Candidate(pit)));
            Assert.Null(Water(-5).Refuse(Candidate(pit, Plan(Vector3D.Zero))));
        }

        [Fact]
        public void GroundThatCouldNotBeReadRefusesNothing()
        {
            var terrain = new SphereTerrain(Centre, double.NaN);

            Assert.Null(Water(10).Refuse(Candidate(terrain)));
            Assert.Null(Water(10).Refuse(Candidate(terrain, Plan(Vector3D.Zero))));
        }
    }
}
