using System;
using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.UnitTests.Content;
using Scrapyard.UnitTests.Planning;
using Scrapyard.UnitTests.Prefabs;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public partial class SelectionTests
    {
        private static LiveGroup Vehicle(long id, PrefabData data, MatrixD chassis)
        {
            var group = new LiveGroup { Hit = id };
            var world = MatrixD.Invert(data.Grids[0].Saved) * chassis;
            foreach (var grid in data.Grids)
            {
                var member = new LiveGrid { Id = id++, Name = data.Name, World = grid.Saved * world };
                member.Data.Large = grid.Large;
                member.Data.Blocks.AddRange(grid.Blocks);
                foreach (var block in grid.Blocks)
                    if (block.Type == "Wheel") member.Wheels.Add(block.Min);
                group.Grids.Add(member);
            }
            return group;
        }

        private sealed class Layout : PipelineTestBase
        {
            public ClusterPlan Plan(PrefabData parent, PrefabData child, string xml, FakeTerrain terrain, string named = null)
            {
                Game = new FakeGameData().With(parent).With(child);
                const string frame = "<Footprint><Min x='-3' y='0.1' z='-2'/><Max x='5' y='5' z='2'/></Footprint>"
                    + "<Pivot x='0.3' y='0.2' z='-0.4'/>";
                var content = Load("<Structure Prefab='Base' MaxSlope='60'>" + (named == "Base" ? frame : "")
                    + "<Slot Ref='Car' Required='true'>" + xml + "</Slot></Structure>"
                    + "<Structure Prefab='Car' MaxSlope='60'>" + (named == "Car" ? frame : "") + "</Structure>"
                    + "<Theme Id='Test' Owner='A'><Anchor Ref='Base'/></Theme>");
                Assert.Empty(Errors);
                var roll = ClusterRoll.Roll(content, content.Themes["A/Test"], PlanContent.EarthLike, 15);
                var job = PlanRun.ToEnd(roll, terrain, new Vector3D(0, 300, 0));
                Assert.True(job.State == PlanState.Planned, job.Rejection);
                return job.Plan;
            }
        }

        private string AddWheelFrame(string name)
        {
            var def = PlanBuilder.Box(3, 5, 6).Build();
            def.Mod = "A";
            def.Id = name;
            def.Pivot = new Vector3(.3f, .2f, -.4f);
            def.Footprint = new BoxOverride { Min = new Vector3(-3, .1f, -2), Max = new Vector3(5, 5, 2) };
            _content.Structures.Add(def.Key, def);
            return def.Key;
        }

        private static MatrixD Chassis(PlannedPiece piece) => piece.Structure.Piece.Grids[0].ToPiece * piece.World;

        [Theory]
        [InlineData(0, 45, null)]
        [InlineData(45, 0, null)]
        [InlineData(20, 50, null)]
        [InlineData(20, -10, null)]
        [InlineData(45, 0, "Base")]
        [InlineData(0, 45, "Car")]
        public void WheelSpinOnEitherSidePreservesFixedLoad(double saved, double live, string named)
        {
            var parent = MatrixD.CreateFromYawPitchRoll(.6, -.2, .4) * MatrixD.CreateTranslation(10, 4, 17);
            var relative = MatrixD.CreateFromYawPitchRoll(-.1, .2, -.3) * MatrixD.CreateTranslation(1, 5, 2);
            if (named != null) AddWheelFrame(named);
            _world.Target = _world.Parent = Vehicle(10, WheelPivotTests.Rover(live), parent);
            Assert.Null(_service.From(_local, _ray, named == "Base" ? "A/Base" : null).Failure);
            _world.Target = Vehicle(20, WheelPivotTests.Rover(-live, false, 5, 5), relative * parent);
            var result = _service.Measure(_local, _ray, PinMode.Fixed, named == "Car" ? "A/Car" : null);
            Assert.Null(result.Failure);
            Assert.Equal(0, _world.Gravity);
            var plan = new Layout().Plan(WheelPivotTests.Rover(saved, name: "Base"),
                WheelPivotTests.Rover(-saved, false, 5, 5, name: "Car"), result.Pin.Xml, new FlatTerrain(), named);
            var expected = relative * Chassis(plan.Pieces[0]);
            var actual = Chassis(plan.Pieces[1]);
            double extent = PlanExtent.Of(plan);
            foreach (var piece in plan.Pieces)
            foreach (var corner in piece.Structure.Piece.MeasuredBox.GetCorners())
                Assert.True(Vector3D.Distance(Vector3D.Transform(corner, piece.World), plan.Centre) <= extent + 1e-6);
            foreach (var marker in new[] { Vector3D.Zero, Vector3D.Right, Vector3D.Forward, Vector3D.Up })
                Assert.True(Vector3D.Distance(Vector3D.Transform(marker, expected), Vector3D.Transform(marker, actual)) < .001);
        }

        [Theory]
        [InlineData(10, false)]
        [InlineData(25, false)]
        [InlineData(10, true)]
        [InlineData(25, true)]
        public void GroundReplaySeparatesMatchedRollFromMismatches(double slope, bool large)
        {
            var ground = new SlopeTerrain(slope, Vector3D.Right);
            var layout = new Layout();
            foreach (int side in new[] { 0, 1 })
            foreach (double saved in new[] { 0, 45 })
            {
                var a = WheelPivotTests.Rover(side == 0 ? saved : 0, large, name: "Base");
                var b = WheelPivotTests.Rover(side == 1 ? saved : 0, large, name: "Car");
                var original = layout.Plan(a, b, "<Pinned OnGround='true' Yaw='30'><Offset x='42' z='9'/></Pinned>", ground);
                var from = Chassis(original.Pieces[0]);
                var to = Chassis(original.Pieces[1]);
                foreach (double live in new[] { saved, 45 - saved })
                {
                    _world.Target = _world.Parent = Vehicle(10, WheelPivotTests.Rover(side == 0 ? live : 0, large), from);
                    Select();
                    _world.Target = Vehicle(20, WheelPivotTests.Rover(side == 1 ? live : 0, large), to);
                    var result = _service.Measure(_local, _ray, PinMode.Ground);
                    Assert.Null(result.Failure);
                    var replay = layout.Plan(a, b, result.Pin.Xml, ground);
                    var delta = Chassis(replay.Pieces[1]).Translation - to.Translation;
                    double angle = slope * Math.PI / 180;
                    var uphill = new Vector3D(-Math.Cos(angle), Math.Sin(angle), 0);
                    var shift = (large ? 3.75 : .75) * (Math.Sqrt(2) - 1) * Math.Tan(angle);
                    var expected = uphill * (side == 1 ? 1 : -1) * Math.Sign(live - saved) * shift;
                    Assert.True((expected - delta).Length() < .001, $"Expected {expected}, got {delta}");
                }
            }
        }

        [Fact]
        public void PreviewShowsTheRolledCellBottomAcrossTheWire()
        {
            _world.Target = _world.Parent = Vehicle(10, WheelPivotTests.Rover(45), MatrixD.Identity);
            StartDelivery();
            Deliver("measure from");
            var drawing = _client.From.Drawing;
            Assert.Equal(.75 - .75 * Math.Sqrt(2), drawing.MeasuredBox.Min.Y, 5);
            var view = new MeasureView(_client, Bind);
            view.Update(1);
            var canvas = new Canvas();
            canvas.Paint(view);
            var bottom = canvas.Lines.Where(x => x.Style == PreviewLine.Bottom).ToList();
            Assert.Equal(6, bottom.Count);
            foreach (var line in bottom)
            {
                Assert.Equal(-1 - .75 * Math.Sqrt(2), line.A.Y, 5);
                Assert.Equal(line.A.Y, line.B.Y, 5);
            }
        }

        [Theory]
        [InlineData(.5, true)]
        [InlineData(-.5, true)]
        [InlineData(.5, false)]
        [InlineData(-.5, false)]
        public void CurrentMapUsesSignedPivotEvenWithoutWheels(double offset, bool withFootprint)
        {
            var def = PlanBuilder.Box(3, 5, 6).Build();
            def.Mod = "A";
            def.Id = "Frame";
            def.Pivot = new Vector3(0, (float)offset, 0);
            if (withFootprint) def.Footprint = new BoxOverride { Min = new Vector3(-2, .1f, -2), Max = new Vector3(2, 5, 2) };
            _content.Structures.Add(def.Key, def);
            _world.Target.Grids[0].World = MatrixD.CreateRotationZ(.3);
            _world.Parent = _world.Target;
            Assert.Null(_service.From(_local, _ray, def.Key).Failure);
            _world.Target = SupportTests.Grid(2);
            _world.Target.Grids[0].World = MatrixD.CreateRotationX(.15) * MatrixD.CreateTranslation(25, 0, 0);
            var measured = _service.Measure(_local, _ray, PinMode.Ground, def.Key);
            Assert.Null(measured.Failure);
            Assert.True((_world.MapFrom - (measured.Parent.World.Translation - offset * measured.Parent.World.Up)).Length() < 1e-6);
            Assert.True((_world.MapTo - (measured.Child.World.Translation - offset * measured.Child.World.Up)).Length() < 1e-6);
            var map = GroundMap.Current(Vector3D.Zero, Vector3D.Up, null);
            Assert.Equal(measured.Pin.Xml, MeasuredPin.Ground(measured.Parent.Pose, measured.Child.Pose, map).Xml);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void GravityIncludesTheOldSidewaysShiftEvenWithOverrides(bool useFrame)
        {
            _world.Target.Grids[0].World = MatrixD.CreateTranslation(1e6 - 20, -5e5, 3e5);
            _world.Parent = _world.Target;
            Select();
            var data = WheelPivotTests.Rover(45);
            data.Grids[1].Saved.Translation += new Vector3D(0, 0, 3);
            var matrix = MatrixD.CreateFromYawPitchRoll(.23, .6, -.2) * MatrixD.CreateTranslation(1e6, -5e5, 3e5);
            _world.Target = Vehicle(20, data, matrix);
            var result = _service.Measure(_local, _ray, PinMode.Auto, useFrame ? AddWheelFrame("Frame") : null);
            Assert.Null(result.Failure);
            var shift = useFrame ? new Vector3D(1.3, .3, -.4) : Vector3D.Zero;
            Vector3D Centre(double r) => Vector3D.Transform(new Vector3D(.25, -1 - r, (3 + r - .25) / 2) + shift, matrix);
            Assert.True((_world.GravityPoint - Centre(.75 * Math.Sqrt(2))).Length() < 1e-6);
            Assert.True((result.Child.World.Translation - Centre(.75)).Length() < 1e-6);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(45)]
        public void SurveyKeepsItsGravityPointWhileMapUsesTheEffectiveBottom(double angle)
        {
            var rot = MatrixD.CreateFromYawPitchRoll(.13, .38, .2);
            rot.Translation = new Vector3D(2, 5, 7);
            _world.Centre = new Vector3D(0, -6000, 0);
            _world.SupportType = SurfaceKind.Terrain;
            _world.Target = _world.Parent = Vehicle(10, WheelPivotTests.Rover(45), rot);
            Select();
            var pose = rot * MatrixD.CreateTranslation(23, 0, 0);
            _world.Target = Vehicle(20, WheelPivotTests.Rover(angle), pose);
            var measured = _service.Measure(_local, _ray);
            Assert.Null(measured.Failure);
            Assert.Equal(PinMode.Ground, measured.Values.Mode);
            // The lone wheel extends one cell to the left. The cockpit and armour extend three to the right.
            Vector3D Bottom(MatrixD chassis, double reach) =>
                Vector3D.Transform(new Vector3D(.25, -1 - reach, 0), chassis);
            Assert.True((_world.MapFrom - Bottom(rot, .75 * Math.Sqrt(2))).Length() < 1e-6);
            Assert.True((_world.MapTo - Bottom(pose, angle == 0 ? .75 : .75 * Math.Sqrt(2))).Length() < 1e-6);
            Assert.True((_world.GravityPoint - _world.MapTo).Length() < 1e-6);
        }
    }
}
