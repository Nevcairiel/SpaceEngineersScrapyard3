using System;
using System.Globalization;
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

        // Capture the same measurement through the exact service and the actual copy callback.
        private sealed class Clipboard : SelectionTestBase
        {
            public string Copy(MatrixD pose, out string exact, bool ground = false)
            {
                StartDelivery(true);
                _world.Target = _world.Parent = SupportTests.Grid(1, 1);
                Type("measure parent");
                _world.Target = SupportTests.Grid(2, 1);
                // A single small block's pivot is 25 cm below its grid origin.
                var grid = pose;
                grid.Translation += (pose.Up - Vector3D.Up) * 0.25;
                _world.Target.Grids[0].World = grid;
                var result = _service.Measure(_local, _ray, ground ? PinMode.Ground : PinMode.Fixed);
                Assert.Null(result.Failure);
                if (!ground) Assert.True((result.Values.OffsetMetres - pose.Translation).Length() < 1e-9);
                exact = result.Pin.Xml;
                Type(ground ? "measure ground" : "measure fixed");
                return Assert.Single(_copies);
            }
        }

        [Fact]
        public void OriginalTruckStandsLevel() =>
            CheckHangarCopy(new Vector3D(-4.00100946, 2.50000644, 4.9995923),
                new Vector3D(-0.00005503451, -0.0000005294455, -1), new Vector3D(0.00000526974554, 1, -0.00000052973553),
                "<Pinned Yaw=\"0\">\n  <Offset x=\"-4.001\" y=\"2.5\" z=\"5\" />\n</Pinned>");

        [Fact]
        public void FloorWheelbarrowKeepsItsTilt() =>
            CheckHangarCopy(new Vector3D(0.0149609344, 2.385931, 4.99125),
                new Vector3D(0.999981642, 0.0000000862340244, 0.00605789153), new Vector3D(0.00113373913, 0.982328534, -0.187161312),
                "<Pinned>\n  <Offset x=\"0.015\" y=\"2.386\" z=\"4.991\" />\n  <Forward x=\"1\" y=\"0\" z=\"0.0061\" />\n" +
                "  <Up x=\"0.0011\" y=\"0.9823\" z=\"-0.1872\" />\n</Pinned>");

        [Theory]
        [InlineData(-3.085979, 2.50000882, 9.146442, 0.00000176425988, 0.0000186748548, 0.00000176427079, 0.000000586743965)]
        [InlineData(-3.08622241, 2.49999, 9.146258, 0.000000120112134, 0.00001935684, 0.0000001201221, 0.0000005141833)]
        public void MovedTruckAndReplayGiveTheSameShortPin(double x, double y, double z, double fy, double fz, double ux, double uz) =>
            CheckHangarCopy(new Vector3D(x, y, z), new Vector3D(-1, fy, fz), new Vector3D(ux, 1, uz),
                "<Pinned Yaw=\"270\">\n  <Offset x=\"-3.086\" y=\"2.5\" z=\"9.146\" />\n</Pinned>");

        private void CheckHangarCopy(Vector3D offset, Vector3D forward, Vector3D up, string expected)
        {
            var pose = MatrixD.CreateWorld(offset, forward, up);
            string xml = new Clipboard().Copy(pose, out string exact);
            Assert.Equal(expected, xml);
            Assert.True(xml.Length < exact.Length);
            var before = Plan(new FlatTerrain(), exact, Ground);
            var after = Plan(new FlatTerrain(), xml, Ground);
            var a = before.Pieces[1];
            var b = after.Pieces[1];
            Assert.True(Vector3D.Distance(a.World.Translation, b.World.Translation) < 0.001);
            double trace = Vector3D.Dot(a.World.Right, b.World.Right) + Vector3D.Dot(a.World.Up, b.World.Up)
                + Vector3D.Dot(a.World.Forward, b.World.Forward);
            Assert.True((trace - 1) / 2 >= Math.Cos(0.005 * Math.PI / 180));
            // The ground child's 29 m lever arm can add up to 2.54 mm to the pivot shift.
            Assert.True((after.Pieces[2].Spot - before.Pieces[2].Spot).Length() < 0.0036);
        }

        [Theory]
        [InlineData(0.99, 0, true)]
        [InlineData(0, -0.99, true)]
        [InlineData(0.6, 0.6, true)]
        [InlineData(1.01, 0, false)]
        [InlineData(0, -1.01, false)]
        [InlineData(0.8, 0.8, false)] // 1.13 degrees together.
        [InlineData(180, 0, false)]   // Upside down.
        public void UpToOneDegreeOfTiltTogetherIsLevelled(double pitch, double roll, bool levelled)
        {
            const double degree = Math.PI / 180;
            var pose = MatrixD.CreateRotationZ(roll * degree) * MatrixD.CreateRotationX(pitch * degree)
                * MatrixD.CreateRotationY(-37.126 * degree) * MatrixD.CreateTranslation(1.2344, 2, -3);
            string xml = new Clipboard().Copy(pose, out string exact);
            Assert.Contains("<Forward ", exact);
            if (!levelled)
            {
                Assert.StartsWith("<Pinned>\n  <Offset x=\"1.234\" y=\"2\" z=\"-3\" />\n  <Forward ", xml);
                return;
            }
            Assert.Equal("<Pinned Yaw=\"37.13\">\n  <Offset x=\"1.234\" y=\"2\" z=\"-3\" />\n</Pinned>", xml);

            var before = Plan(new FlatTerrain(), exact, Ground);
            var after = Plan(new FlatTerrain(), xml, Ground);
            var parent = after.Pieces[0].World;
            var child = after.Pieces[1].World;
            Assert.True((child.Up - parent.Up).Length() < 1e-6);
            Assert.True(Vector3D.Distance(child.Translation, before.Pieces[1].World.Translation) < 0.001);
            // The level heading of the exact pin and that of the copy, as the parent sees them.
            var seen = before.Pieces[1].World.Forward;
            seen = Vector3D.Normalize(seen - parent.Up * Vector3D.Dot(seen, parent.Up));
            Assert.InRange((child.Forward - seen).Length(), 0, 0.00501 * degree);
        }

        [Theory]
        [InlineData("de-DE", 359.998, "0")]
        [InlineData("fr-FR", 0.002, "0")]
        [InlineData("de-DE", 270.254, "270.25")]
        [InlineData("en-US", 12.5, "12.5")]
        public void LevelYawIsAlwaysWrittenWithUpToTwoDecimals(string culture, double degrees, string yaw)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                string xml = new Clipboard().Copy(MatrixD.CreateRotationY(-degrees * Math.PI / 180)
                    * MatrixD.CreateTranslation(0.5, 2, 3), out _);
                Assert.Equal("<Pinned Yaw=\"" + yaw + "\">\n  <Offset x=\"0.5\" y=\"2\" z=\"3\" />\n</Pinned>", xml);
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Fact]
        public void TotalRotationBoundsTheCopyEvenIfEachAxisAndHeadingPass()
        {
            var position = new Vector3D(1.234567, 5, 6);
            // Total change 0.00505 degrees, each axis under 0.005 degrees.
            var over = MatrixD.CreateWorld(position, new Vector3D(-0.9205299234, -0.1616535368, -0.3556582547),
                new Vector3D(0.2538676458, 0.4444459127, -0.8590803508));
            var copy = new Clipboard().Copy(over, out string exact);
            Assert.Equal(exact, copy);
            // Total change 0.00493 degrees.
            var under = MatrixD.CreateWorld(position, new Vector3D(0.4055494994, 0.8176318245, 0.4086658820),
                new Vector3D(-0.7749328991, 0.5446508406, -0.3206781311));
            Assert.Contains("x=\"1.235\"", new Clipboard().Copy(under, out _));
        }

        [Theory]
        [InlineData(0.04999998, 0, true)]  // Forward replaces Up, both project along X.
        [InlineData(0.04999998, 0, false)] // The same switch changes heading by 90 degrees.
        [InlineData(0.06, 0.00004, false)] // Same branch, but projection amplifies a small tilt.
        public void GuardBothHeadingAndVerticalBranch(double x, double z, bool sameHeading)
        {
            var forward = new Vector3D(x, Math.Sqrt(1 - x * x - z * z), z);
            var pose = MatrixD.CreateWorld(new Vector3D(1.234567, 2, 3), forward, sameHeading ? Vector3D.Right : Vector3D.Forward);
            string xml = new Clipboard().Copy(pose, out string exact);
            Assert.Equal(exact, xml);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void MillimetreRoundingCanCrossAFloatBoundary(bool ground)
        {
            // 16384.001 reads back as 16384.001953125, over 1 mm from the original.
            // Tiny Z keeps the proposed text shorter, so the precision check must reject it.
            var pose = MatrixD.CreateTranslation(16384.000501, 2, -1.23456789e-7);
            string xml = new Clipboard().Copy(pose, out string exact, ground);
            if (ground)
            {
                Assert.Equal(exact, xml);
                return;
            }
            // A level pin keeps its Yaw and takes the exact offset alone.
            string offset = exact.Split('\n')[1];
            Assert.Contains("x=\"16384", offset);
            Assert.Equal("<Pinned Yaw=\"0\">\n" + offset + "\n</Pinned>", xml);
        }

        [Fact]
        public void ATiltedPinThatMissesTheMillimetreIsCopiedExactly()
        {
            // The float boundary from above, with a tilt that keeps its axes when rounded to four decimals.
            var pose = MatrixD.CreateWorld(new Vector3D(16384.000501, 2, -1.23456789e-7), Vector3D.Forward, new Vector3D(0.6, 0.8, 0));
            string xml = new Clipboard().Copy(pose, out string exact);
            Assert.Contains("<Forward ", exact);
            Assert.Equal(exact, xml);
            pose.Translation = new Vector3D(1.000501, 2, -1.23456789e-7);
            Assert.StartsWith("<Pinned>\n  <Offset x=\"1.001\" y=\"2\" z=\"0\" />\n", new Clipboard().Copy(pose, out _));
        }

        [Fact]
        public void GroundClipboardReloadsWithWrappedYawAndNoHeight()
        {
            var pose = MatrixD.CreateRotationY(0.0000006) * MatrixD.CreateTranslation(23.00036, 4, -17.00022);
            string xml = new Clipboard().Copy(pose, out string exact, true);
            Assert.Equal("<Pinned OnGround=\"true\" Yaw=\"0\">\n  <Offset x=\"23\" z=\"-17\" />\n</Pinned>", xml);
            Compare(Plan(new FlatTerrain(), Turn, exact), Plan(new FlatTerrain(), Turn, xml));
        }

        [Fact]
        public void TinyComponentsAndHeadingAcrossZeroShortenWithoutNegativeZero()
        {
            var pose = MatrixD.CreateRotationY(0.00003) * MatrixD.CreateTranslation(-1e-7, 0, 3.125);
            string xml = new Clipboard().Copy(pose, out string exact);
            Assert.Contains("-0.0000001", exact);
            Assert.Equal("<Pinned Yaw=\"0\">\n  <Offset x=\"0\" y=\"0\" z=\"3.125\" />\n</Pinned>", xml);
        }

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
