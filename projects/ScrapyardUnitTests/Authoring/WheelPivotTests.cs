using System;
using System.Collections.Generic;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.UnitTests.Prefabs;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public class WheelPivotTests
    {
        // Keep the hub at the origin while the wheel turns around its local Up.
        internal static PrefabData Rover(double roll, bool large = false, int x = 3, int z = 3,
            string type = "Wheel", string name = "Rover")
        {
            double cell = large ? 2.5 : .5;
            var centre = new Vector3D(x - 1, 0, z - 1) * (cell / 2);
            var wheel = MatrixD.CreateTranslation(-centre) * MatrixD.CreateRotationY(roll * Math.PI / 180)
                * MatrixD.CreateWorld(Vector3D.Zero, Vector3D.Forward, Vector3D.Right);
            return new PrefabBuilder(name).Grid(large, saved: MatrixD.CreateTranslation(0, cell * 2, 0))
                .Cockpit(0, 0, 0).Armor(1, 0, 0)
                .Grid(large, saved: wheel).Block(type, "CustomWheel", 0, 0, 0, b => b.Size = new Vector3I(x, 1, z))
                .Build();
        }

        private static StructureDef Load(PrefabData data, double pivot = 0, double? min = null)
        {
            var def = new StructureDef { MaxSlope = 60, MaxHeightVariation = 100 };
            if (pivot != 0) def.Pivot = new Vector3(.2f, (float)pivot, -.1f);
            if (min.HasValue)
                def.Footprint = new BoxOverride { Min = new Vector3(-3, (float)min, -2), Max = new Vector3(4, 4, 2) };
            def.Piece = PieceMeasurer.Measure(data, def, null, null, new List<PieceProblem>());
            Assert.NotNull(def.Piece);
            return def;
        }

        [Theory]
        [InlineData(false, 3, 311)]
        [InlineData(false, 5, 518)]
        [InlineData(true, 3, 1553)]
        public void RollMovesTheReservedCornersButNotTheChassis(bool large, int size, int oldError)
        {
            var a = Load(Rover(0, large, size, size)).Piece;
            var b = Load(Rover(45, large, size, size)).Piece;
            double radius = size * (large ? 1.25 : .25);
            double reach = radius * (Math.Sqrt(2) - 1);
            Assert.Equal(oldError, Math.Round(reach * 1000));
            Assert.Equal(reach, b.Grids[0].ToPiece.Translation.Y - a.Grids[0].ToPiece.Translation.Y
                + a.Box.Min.Y - b.Box.Min.Y, 5);
            Assert.Equal(a.Grids[0].ToPiece.Translation.Y, b.Grids[0].ToPiece.Translation.Y, 6);
            Assert.Equal(-reach, b.Box.Min.Y, 5);
            Assert.Equal(b.Box, b.MeasuredBox);
            Assert.Equal(b.Box.Min.Y, b.Grids[1].Box.Value.Min.Y);
            Assert.Equal(a.Grids[1].LocalBox, b.Grids[1].LocalBox);
        }

        [Theory]
        [InlineData("Wheel", .75)]
        [InlineData("MotorSuspension", 1.25)]
        [InlineData("MotorRotor", 1.25)]
        [InlineData("CubeBlock", 1.25)]
        public void TypeChoosesThePivotEvenOnARectangularTop(string type, double height)
        {
            var data = Rover(0, false, 5, 3, type);
            var m = Load(data).Piece;
            Assert.Equal(height, m.Grids[1].ToPiece.Translation.Y +
                Vector3D.TransformNormal(new Vector3D(1, 0, .5), m.Grids[1].ToPiece).Y, 6);
            Assert.Equal(1.25, height - m.MeasuredBox.Min.Y, 6);
        }

        [Fact]
        public void AWheelWhoseUpAndForwardShareAnAxisIsMeasuredByItsCells()
        {
            // A file can say so, and then no axle is known for the tyre to turn about.
            Func<string, PieceMeasure> measure = type =>
            {
                PrefabData data = Rover(0, false, 5, 3, type);
                data.Grids[1].Blocks[0].Forward = Base6Directions.Direction.Down;
                return Load(data).Piece;
            };

            Assert.Equal(measure("CubeBlock").MeasuredBox, measure("Wheel").MeasuredBox);
        }

        [Theory]
        [InlineData(3, 45, null, 1.06066017)]
        [InlineData(3, 45, 0.0, .75)]
        [InlineData(3, 45, .1, .65)]
        [InlineData(5, 0, null, 1.25)]
        [InlineData(5, 0, 0.0, .75)]
        [InlineData(5, 0, .1, .65)]
        public void FootprintControlsHubHeight(int x, double angle, double? min, double expected)
        {
            var terrain = new FlatTerrain();
            foreach (double offset in new[] { 0, .5, -.5 })
            {
                var d = Load(Rover(angle, false, x), offset, min);
                var stand = PieceStand.At(terrain, new MapFrame(terrain, Vector3D.Zero), d, Vector2D.Zero, 0, false);
                Assert.Null(stand.Failure);
                var wheel = d.Piece.Grids[1].ToPiece * stand.World;
                Assert.Equal(expected, Vector3D.Transform(new Vector3D((x - 1) * .25, 0, .5), wheel).Y, 5);
            }
        }

        [Fact]
        public void OtherCellsCanSetTheBottomAndRemovedWheelsDoNotContribute()
        {
            var data = Rover(45);
            var wheel = data.Grids[1].Blocks[0];
            var removed = new ICollection<int>[] { new int[0], new[] { 0 } };
            var bare = PieceMeasurer.Measure(data, new StructureDef(), removed, null, new List<PieceProblem>());
            Assert.Equal(.25, bare.Grids[0].ToPiece.Translation.Y, 6);
            wheel.Known = false;
            Assert.Equal(bare.Box, Load(data).Piece.Box);
            wheel.Known = true;

            // At -0.85 m the foot is below the cylinder but above the rolled corners.
            var foot = new PrefabBuilder("Foot").Grid(false, saved: MatrixD.CreateTranslation(0, -.6, 0))
                .Block("LandingGear", "Leg", 0, 0, 0).Build().Grids[0];
            data.Grids.Add(foot);
            var m = Load(data).Piece;
            Assert.Equal(1.85, m.Grids[0].ToPiece.Translation.Y, 6);
            Assert.Equal(.85 - .75 * Math.Sqrt(2), m.Box.Min.Y, 6);
        }

        [Fact]
        public void AirborneWheelStillSetsTheSideOfAStaticStructure()
        {
            var data = Rover(45);
            data.Grids[0].Static = data.Grids[0].Large = true;
            data.Grids[1].Saved.Translation += new Vector3D(0, 6, 8);
            var m = Load(data).Piece;
            Assert.Equal(0, LivePiece.MeasurementReference(m));
            Assert.Equal(-(8 + .75 - 1.25) / 2, m.Grids[0].ToPiece.Translation.Z, 6);
            Assert.Equal(0, m.Box.Min.Y, 6);
            Assert.True(m.Box.Max.Z > 5.25);
        }

        [Fact]
        public void StaticBurialStillChecksTheFullSmallWheelBox()
        {
            var data = Rover(45);
            data.Grids[0].Static = data.Grids[0].Large = true;
            var terrain = new FlatTerrain();
            var map = new MapFrame(terrain, Vector3D.Zero);
            var original = Load(data);
            var stand = PieceStand.At(terrain, map, original, Vector2D.Zero, 0, false);
            Assert.Contains("small grid", stand.Failure);
            Assert.Equal(-.5, stand.Bottom, 5);
            data.Grids[1].Saved.Translation += new Vector3D(0, 3, 0);
            Assert.Null(PieceStand.At(terrain, map, Load(data), Vector2D.Zero, 0, false).Failure);
        }

        [Fact]
        public void SpinAroundAnOffCentreDummyCanMoveTheHubByTwiceItsOffset()
        {
            var data = Rover(0);
            var grid = data.Grids[1];
            var initial = Load(data).Piece.Grids[0].ToPiece.Translation;
            var dummy = new Vector3D(0, .01, 0);
            grid.Saved *= MatrixD.CreateTranslation(-dummy) * MatrixD.CreateRotationX(Math.PI) * MatrixD.CreateTranslation(dummy);
            Assert.Equal(.02, (Load(data).Piece.Grids[0].ToPiece.Translation - initial).Length(), 6);
        }

        [Fact]
        public void TiltedAndInvertedAssembliesKeepTheirChassisAndRealCorners()
        {
            var random = new Random(11);
            MatrixD Turn() => MatrixD.CreateFromYawPitchRoll(random.NextDouble() * 6, random.NextDouble() * 6, random.NextDouble() * 6);
            for (int i = 0; i < 4000; i++)
            {
                var data = Rover(0, i % 2 == 0, random.Next(1, 6), random.Next(1, 6));
                var body = Turn();
                var axis = Turn();
                var grid = data.Grids[1];
                var top = grid.Blocks[0];
                top.Size.Y = random.Next(1, 4);
                top.Up = (Base6Directions.Direction)random.Next(6);
                do top.Forward = (Base6Directions.Direction)random.Next(6);
                while (Base6Directions.GetAxis(top.Up) == Base6Directions.GetAxis(top.Forward));
                var centre = (Vector3D)GridBoxes.OfBlock(grid, top).Center;
                var axle = (Vector3D)Base6Directions.GetIntVector(top.Up);
                data.Grids[0].Saved *= body;
                var side = Turn() * MatrixD.CreateTranslation(-1, 0, 1) * body;
                data.Grids.Add(new PrefabBuilder("Side").Grid(false, saved: side)
                    .Block("ShipConnector", "", 0, 0, 0, b => b.Size = new Vector3I(2, 3, 1)).Build().Grids[0]);
                PieceMeasure Spin(double radians)
                {
                    grid.Saved = MatrixD.CreateTranslation(-centre) * MatrixD.CreateFromAxisAngle(axle, radians) * axis * body;
                    var m = Load(data).Piece;
                    var expected = BoundingBoxD.CreateInvalid();
                    for (int j = 0; j < data.Grids.Count; j++)
                    {
                        var source = data.Grids[j];
                        var bounds = BoundingBoxD.CreateInvalid();
                        foreach (var b in source.Blocks)
                        foreach (var point in GridBoxes.OfBlock(source, b).GetCorners())
                            bounds.Include(Vector3D.Transform((Vector3D)point, m.Grids[j].ToPiece));
                        CheckBounds(bounds, m.Grids[j].Box.Value);
                        expected.Include(bounds);
                    }
                    CheckBounds(expected, m.MeasuredBox);
                    Assert.True(m.Box.Min.Y <= 1e-6);
                    return m;
                }
                var first = Spin(random.NextDouble() * 6);
                var second = Spin(random.NextDouble() * 6);
                Assert.True((first.Grids[0].ToPiece.Translation - second.Grids[0].ToPiece.Translation).Length() < 1e-5);
            }
        }

        private static void CheckBounds(BoundingBoxD expected, BoundingBox actual)
        {
            Assert.True((expected.Min - actual.Min).Length() < 1e-5);
            Assert.True((expected.Max - actual.Max).Length() < 1e-5);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(5)]
        [InlineData(10)]
        [InlineData(25)]
        public void CurrentGroundInvertsBothSignedLifts(double slope)
        {
            var t = new SlopeTerrain(slope, Vector3D.Right);
            var frame = new MapFrame(t, Vector3D.Zero);
            foreach (bool large in new[] { false, true })
            foreach (bool parent in new[] { false, true })
            foreach (double offset in new[] { 0, .5, -.5 })
            foreach (double? floor in new double?[] { null, .1 })
            {
                var changed = Load(Rover(45, large), offset, floor);
                var other = Load(Rover(0, large));
                var a = parent ? changed : other;
                var b = parent ? other : changed;
                var first = PieceStand.At(t, frame, a, Vector2D.Zero, 0, false);
                var last = PieceStand.At(t, frame, b, new Vector2D(24, 9), .7, false);
                Assert.Null(first.Failure);
                Assert.Null(last.Failure);
                var from = new PiecePose(a.Piece, 0, a.Piece.Grids[0].ToPiece * first.World);
                var to = new PiecePose(b.Piece, 0, b.Piece.Grids[0].ToPiece * last.World);
                var current = MeasuredPin.Ground(from, to, GroundMap.Current(Vector3D.Zero, Vector3D.Up, null));
                var known = MeasuredPin.Ground(from, to, GroundMap.Standing(Vector3D.Zero, Vector3D.Up, null,
                    first.Bottom - a.Piece.Box.Min.Y, last.Bottom - b.Piece.Box.Min.Y));
                Assert.Null(current.Failure);
                Assert.NotNull(current.Note);
                Assert.Null(known.Note);
                Assert.True((known.Placement.Offset - new Vector3(24, 0, 9)).Length() < .001);
                Assert.True((known.Placement.Offset - current.Placement.Offset).Length() < .001);
                Assert.Equal(known.Placement.Yaw, current.Placement.Yaw);
            }
        }
    }
}
