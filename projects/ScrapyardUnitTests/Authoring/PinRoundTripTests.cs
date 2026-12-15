using System;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Tracking;
using Scrapyard.UnitTests.Prefabs;
using Scrapyard.Engine.Planning;
using Scrapyard.UnitTests.Content;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public class PinRoundTripTests : PipelineTestBase
    {
        private const string Turn = "<Pinned Yaw='90'><Offset x='2' y='6' z='-1'/></Pinned>";
        private const string Axes = "<Pinned><Offset x='2' y='6' z='-1'/><Forward x='1' y='0' z='0'/><Up x='0' y='1' z='0'/></Pinned>";
        private const string Vertical = "<Pinned><Offset x='2' y='6' z='-1'/><Forward x='0' y='1' z='0'/><Up x='1' y='0' z='0'/></Pinned>";
        private const string Ground = "<Pinned OnGround='true' Yaw='-35.5'><Offset x='23' z='-17'/></Pinned>";

        private ClusterPlan Plan(FakeTerrain terrain, string pin, string beside)
        {
            var registry = Load("<Structure Prefab='Base' MaxSlope='60' GroundOffset='2'><Slot Ref='Car' Required='true'>" + pin
                + "</Slot></Structure><Structure Prefab='Car'><Slot Ref='Drum' Required='true'>" + beside
                + "</Slot></Structure><Structure Prefab='Drum' MaxSlope='60' GroundOffset='5'/>"
                + "<Theme Id='Test' Owner='A'><Anchor Ref='Base'/></Theme>");
            Assert.Empty(Errors);
            var rolled = ClusterRoll.Roll(registry, registry.Themes["A/Test"], PlanContent.EarthLike, 15);
            PlanJob job = PlanRun.ToEnd(rolled, terrain, new Vector3D(0, 300, 0));
            Assert.True(job.State == PlanState.Planned, job.Rejection);
            Assert.Equal(3, job.Plan.Pieces.Count);
            return job.Plan;
        }

        private static PiecePose Pose(PlannedPiece p)
        {
            var m = p.Structure.Piece;
            return new PiecePose(m, 0, m.Grids[0].ToPiece * p.World);
        }

        private static double Lift(PlannedPiece p) => p.Bottom - p.Structure.Piece.Box.Min.Y;

        private static void Compare(ClusterPlan before, ClusterPlan after)
        {
            for (int j = 0; j < before.Pieces.Count; j++)
            {
                var a = before.Pieces[j];
                var b = after.Pieces[j];
                Assert.Equal(a.Structure.Key, b.Structure.Key);
                Assert.Equal(a.Parent, b.Parent);
                Assert.Equal(a.Kind, b.Kind);
                Assert.True((a.World.Translation - b.World.Translation).Length() <= 0.001);
                Assert.True((a.World.Forward - b.World.Forward).Length() <= 1e-5);
                Assert.True((a.World.Up - b.World.Up).Length() <= 1e-5);
                Assert.True((a.Spot - b.Spot).Length() <= 0.001);
                Assert.True((Headings.Direction(a.Heading) - Headings.Direction(b.Heading)).Length() <= 1e-5);
            }
        }

        [Theory]
        [InlineData(0, false)]
        [InlineData(1, false)]
        [InlineData(2, false)]
        [InlineData(1, true)]
        [InlineData(2, true)]
        public void ExportReloadAndPlanThroughAFixedParent(int kind, bool vertical)
        {
            Vector3D? centre = kind == 2 ? new Vector3D(0, -6000, 0) : (Vector3D?)null;
            FakeTerrain terrain = kind == 2 ? new SphereTerrain(centre.Value, 6000)
                : kind == 1 ? new SlopeTerrain(12, Vector3D.Right) : new FlatTerrain();
            var plan = Plan(terrain, vertical ? Vertical : Turn, Ground);
            if (!vertical) Compare(plan, Plan(terrain, Axes, Ground));
            var root = Pose(plan.Pieces[0]);
            var parent = Pose(plan.Pieces[1]);
            var child = Pose(plan.Pieces[2]);
            var fixedPin = MeasuredPin.Fixed(root, parent, root);
            Assert.Null(fixedPin.Failure);
            var map = GroundMap.Standing(plan.Centre, plan.Up, centre, Lift(plan.Pieces[0]), Lift(plan.Pieces[2]), root);
            var pin = MeasuredPin.Ground(parent, child, map);
            Assert.Null(pin.Failure);
            Assert.Null(pin.Note);
            Assert.Equal(new Vector3(23, 0, -17), pin.Placement.Offset);
            Assert.Equal(324.5f, pin.Placement.Yaw);
            Compare(plan, Plan(terrain, fixedPin.Xml, pin.Xml));
            if (kind == 1 && !vertical)
            {
                var current = MeasuredPin.Ground(root, child, GroundMap.Current(plan.Centre, plan.Up, null));
                Assert.NotNull(current.Note);
                var known = MeasuredPin.Ground(root, child, GroundMap.Standing(plan.Centre, plan.Up, null, Lift(plan.Pieces[0]), Lift(plan.Pieces[2])));
                Assert.True((known.Placement.Offset - current.Placement.Offset).Length() > 0.5);
            }
        }

        [Fact]
        public void StaticBridgeRoundTripsThroughANewSiteRegardlessOfCartPosition()
        {
            // Nine original indices. The largest builder is the independent cart at 8.
            var prefab = new PrefabBuilder("Bridge").Grid(isStatic: true).Armor(0, 0, 0);
            for (int j = 1; j < 8; j++)
                prefab.Grid(saved: MatrixD.CreateTranslation(j * 3, 0, 0)).Armor(0, 0, 0);
            var cart = MatrixD.CreateRotationY(0.7) * MatrixD.CreateTranslation(-5, 3, 1);
            Game = new FakeGameData { AnyPrefab = true }.With(prefab.Grid(saved: cart).Armor(0, 0, 0).Armor(1, 0, 0).Build());

            ContentRegistry LoadPins(string ground, string fixedPin) => Load(
                "<Structure Prefab='Base'><Slot Ref='Bridge' Required='true'>" + ground +
                "</Slot></Structure><Structure Prefab='Bridge'><Pivot x='1' y='0' z='-0.5'/>" +
                "<Slot Ref='Car' Required='true'>" + fixedPin + "</Slot></Structure>" +
                "<Structure Prefab='Car'/><Theme Id='Test' Owner='A'><Anchor Ref='Base'/></Theme>");
            ClusterPlan Layout(ContentRegistry registry, Vector3D site)
            {
                Assert.Empty(Errors);
                var roll = ClusterRoll.Roll(registry, registry.Themes["A/Test"], PlanContent.EarthLike, 15);
                var job = PlanRun.ToEnd(roll, new FlatTerrain(), site);
                Assert.True(job.State == PlanState.Planned, job.Rejection);
                return job.Plan;
            }

            var registry = LoadPins(Ground, Turn);
            var first = Layout(registry, Vector3D.Zero);
            var bridge = first.Pieces[1];
            var m = bridge.Structure.Piece;
            Assert.Equal(8, LivePiece.SpawnReference(m));
            var record = new ClusterRecord { Id = 1 };
            for (int j = 0; j < 9; j++)
                record.Grids.Add(new TrackedGrid { EntityId = j + 1, Structure = bridge.Structure.Key, Grid = j });
            var table = new ClusterTable(0, 2, new[] { record }, new EndedCluster[0]);
            var group = SupportTests.Grid(1);
            group.Grids[0].Data.Static = group.Grids[0].Data.Large = true;
            group.Grids[0].World = m.Grids[0].ToPiece * bridge.World;
            Assert.Null(LivePiece.Resolve(group, null, registry, table, out var selected));
            Assert.Equal(0, selected.Pose.Reference);
            var groundPin = MeasuredPin.Ground(Pose(first.Pieces[0]), selected.Pose,
                GroundMap.Current(first.Centre, first.Up, null));
            var fixedPin = MeasuredPin.Fixed(selected.Pose, Pose(first.Pieces[2]));
            Assert.Null(groundPin.Failure);
            Assert.Null(fixedPin.Failure);
            Assert.Equal(new Vector3(23, 0, -17), groundPin.Placement.Offset);
            Assert.Equal(324.5f, groundPin.Placement.Yaw);
            Assert.Equal(new Vector3(2, 6, -1), fixedPin.Placement.Offset);

            var site = new Vector3D(2300, 0, -760);
            var after = Layout(LoadPins(groundPin.Xml, fixedPin.Xml), site);
            var expected = Layout(LoadPins(Ground, Turn), site);
            Compare(expected, after);
            var placed = after.Pieces[1];
            var grid8 = placed.Structure.Piece.Grids[8].ToPiece * placed.World;
            var grid0 = m.Grids[0].ToPiece * expected.Pieces[1].World;
            var predicted = cart * grid0;
            Assert.True((grid8.Translation - predicted.Translation).Length() < 0.001);
            Assert.True((grid8.Forward - predicted.Forward).Length() < 1e-5);
            Assert.True((after.Pieces[2].World.Translation - first.Pieces[2].World.Translation - site).Length() < 0.001);
        }

        [Fact]
        public void ANewSlopeCanChangeHeightAndTilt()
        {
            var level = Plan(new FlatTerrain(), Turn, Ground);
            var slope = Plan(new SlopeTerrain(15, Vector3D.Right), Turn, Ground);
            Assert.True((level.Pieces[2].World.Up - slope.Pieces[2].World.Up).Length() > 0.1);
            Assert.True(Math.Abs(level.Pieces[2].World.Translation.Y - slope.Pieces[2].World.Translation.Y) > 0.1);
        }

        [Fact]
        public void TerrainCanStillRejectTheRequiredPlacement()
        {
            var terrain = new SlopeTerrain(75, Vector3D.Right);
            var registry = Load("<Structure Prefab='P' MaxSlope='85'><Slot Ref='C' Required='true'>" + Ground
                + "</Slot></Structure><Structure Prefab='C' MaxSlope='1'/><Theme Id='Test' Owner='A'><Anchor Ref='P'/></Theme>");
            Assert.Empty(Errors);
            var rolled = ClusterRoll.Roll(registry, registry.Themes["A/Test"], PlanContent.EarthLike, 15);
            var job = PlanRun.ToEnd(rolled, terrain, Vector3D.Zero);
            Assert.Equal(PlanState.Rejected, job.State);
            Assert.Contains("MaxSlope", job.Rejection);
        }
    }
}
