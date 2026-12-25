using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;
using VRageMath;
using Xunit;
using Dir = VRageMath.Base6Directions.Direction;

namespace Scrapyard.UnitTests.Prefabs
{
    public class PieceMeasurerTests
    {
        private readonly List<PieceProblem> _problems = new List<PieceProblem>();

        private PieceMeasure Measure(PrefabBuilder prefab, StructureDef structure = null)
        {
            return PieceMeasurer.Measure(prefab.Build(), structure ?? new StructureDef(), null, null, _problems);
        }

        private string Error
        {
            get { return _problems.Single(p => p.IsError).Text; }
        }

        private string Warning
        {
            get { return _problems.Single(p => !p.IsError).Text; }
        }

        private static void Same(Vector3D expected, Vector3D actual, double within = 1e-4)
        {
            Assert.True(Vector3D.Distance(expected, actual) < within, "expected " + expected + ", got " + actual);
        }

        private static void Box(BoundingBox box, double minX, double minY, double minZ, double maxX, double maxY, double maxZ)
        {
            Same(new Vector3D(minX, minY, minZ), box.Min);
            Same(new Vector3D(maxX, maxY, maxZ), box.Max);
        }

        // Large blocks at cells x 0..1, y 0, z 0..2: 5 m wide, 2.5 m high, 7.5 m deep.
        // In the grid's coordinates it reaches from (-1.25, -1.25, -1.25) to (3.75, 1.25, 6.25),
        // so the middle of its bottom is at (1.25, -1.25, 2.5).
        private static PrefabBuilder Slab(MatrixD? saved = null, bool isStatic = true)
        {
            PrefabBuilder prefab = new PrefabBuilder("Slab").Grid(isStatic: isStatic, saved: saved);
            for (int x = 0; x < 2; x++)
            {
                for (int z = 0; z < 3; z++)
                    prefab.Armor(x, 0, z);
            }

            return prefab;
        }

        [Fact]
        public void ATiltedGridIsMeasuredByItsBlocksNotByItsOwnBox()
        {
            // Two blocks corner to corner, on a grid turned an eighth about z, 20 m up: the
            // blocks then stand one above the other. The grid's own box is a square with two
            // empty corners, which turned would reach 3.54 m to each side; the blocks reach 1.77 m.
            MatrixD tilted = MatrixD.CreateRotationZ(Math.PI / 4) * MatrixD.CreateTranslation(0, 20, 0);

            PieceMeasure piece = Measure(new PrefabBuilder("P").Grid(isStatic: true).Armor(0, 0, 0).Grid(saved: tilted).Armor(0, 0, 0).Armor(1, 1, 0));

            double half = 2.5 / Math.Sqrt(2);
            Box(piece.MeasuredBox, -half, 0, -1.25, half, 1.25 + 20 + 3 * half, 1.25);
            Assert.Equal(1.25 + 20 - half, piece.Grids[1].Lowest, 4);
        }

        [Fact]
        public void EachGridHasTheBoxOfItsBlocksInThePieceFrame()
        {
            // The same two grids: a block on the ground, and two blocks one above the other
            // on a grid turned an eighth about z, 20 m up.
            MatrixD tilted = MatrixD.CreateRotationZ(Math.PI / 4) * MatrixD.CreateTranslation(0, 20, 0);

            PieceMeasure piece = Measure(new PrefabBuilder("P").Grid(isStatic: true).Armor(0, 0, 0).Grid(saved: tilted).Armor(0, 0, 0).Armor(1, 1, 0));

            double half = 2.5 / Math.Sqrt(2);
            Box(piece.Grids[0].Box.Value, -1.25, 0, -1.25, 1.25, 2.5, 1.25);
            Box(piece.Grids[1].Box.Value, -half, 1.25 + 20 - half, -1.25, half, 1.25 + 20 + 3 * half, 1.25);
            Assert.Equal(piece.Grids[1].Lowest, piece.Grids[1].Box.Value.Min.Y);
            Assert.Equal(piece.Grids[0].Lowest, piece.Grids[0].Box.Value.Min.Y);
        }

        [Fact]
        public void AGridsBoxIsMeasuredFromThePivotAndOnlyAroundTheBlocksLeft()
        {
            // The second grid stands 10 m to the right; its far block is removed. The pivot is
            // moved 1 m to the right as well.
            PrefabData prefab = new PrefabBuilder("P").Grid(isStatic: true).Armor(0, 0, 0)
                .Grid(saved: MatrixD.CreateTranslation(10, 0, 0)).Armor(0, 0, 0).Armor(1, 0, 0)
                .Build();
            var removed = new List<ICollection<int>> { new HashSet<int>(), new HashSet<int> { 1 } };

            PieceMeasure piece = PieceMeasurer.Measure(prefab, new StructureDef { Pivot = new Vector3(1, 0, 0) }, removed, null, _problems);

            // Measured: x from -1.25 to 11.25, so the computed pivot is at x = 5 and the moved one at 6.
            Box(piece.Grids[1].Box.Value, 10 - 1.25 - 6, 0, -1.25, 10 + 1.25 - 6, 2.5, 1.25);
            Box(piece.Grids[0].Box.Value, -1.25 - 6, 0, -1.25, 1.25 - 6, 2.5, 1.25);
        }

        [Fact]
        public void AGridLeftWithoutBlocksHasNoBox()
        {
            PrefabData prefab = new PrefabBuilder("P").Grid(isStatic: true).Armor(0, 0, 0)
                .Grid(saved: MatrixD.CreateTranslation(10, 0, 0)).Armor(0, 0, 0)
                .Build();
            var removed = new List<ICollection<int>> { new HashSet<int>(), new HashSet<int> { 0 } };

            PieceMeasure piece = PieceMeasurer.Measure(prefab, new StructureDef(), removed, null, _problems);

            Assert.Null(piece.Grids[1].Box);
            Assert.NotNull(piece.Grids[0].Box);
        }

        [Fact]
        public void TheLowestPointOfATiltedGridIsThatOfTheBlocksLeft()
        {
            // The second grid, turned an eighth about z and 20 m up, has two blocks that then
            // lie side by side, (0,0,0) and (1,-1,0). The corner of its own box between them
            // points straight down and is empty. Below hang a block the game doesn't know and
            // one that processing removes; neither counts.
            MatrixD tilted = MatrixD.CreateRotationZ(Math.PI / 4) * MatrixD.CreateTranslation(0, 20, 0);
            PrefabData prefab = new PrefabBuilder("P").Grid(isStatic: true).Armor(0, 0, 0)
                .Grid(saved: tilted).Armor(0, 0, 0).Armor(1, -1, 0).Block("Modded", "Thing", -1, -1, 0, b => b.Known = false).Armor(-2, -2, 0)
                .Build();
            var removed = new List<ICollection<int>> { new HashSet<int>(), new HashSet<int> { 3 } };

            PieceMeasure piece = PieceMeasurer.Measure(prefab, new StructureDef(), removed, null, _problems);

            double half = 2.5 / Math.Sqrt(2);
            Assert.Equal(1.25 + 20 - half, piece.Grids[1].Lowest, 4);
            Box(piece.MeasuredBox, -2 * half, 0, -1.25, 2 * half, 1.25 + 20 + half, 1.25);
            Assert.Equal(0, piece.Grids[0].Lowest, 4);
        }

        [Fact]
        public void TheGridTheOrientationIsTakenFromIsKept()
        {
            // The second grid is the main one each time: it is static, or it has more blocks.
            PieceMeasure overridden = Measure(new PrefabBuilder("P").Grid().Armor(0, 0, 0).Grid(isStatic: true).Armor(0, 0, 0),
                new StructureDef { Up = Vector3.Up, Forward = Vector3.Forward });
            Assert.Equal(OrientationSource.Override, overridden.Source);
            Assert.Equal(1, overridden.SourceGrid);

            PieceMeasure byGrid = Measure(new PrefabBuilder("P").Grid().Armor(0, 0, 0).Grid().Armor(0, 0, 0).Armor(1, 0, 0));
            Assert.Equal(OrientationSource.MainGrid, byGrid.Source);
            Assert.Equal(1, byGrid.SourceGrid);

            // The main grid has no block to ask, so the Remote Control of the other one is taken.
            PieceMeasure byBlock = Measure(new PrefabBuilder("P").Grid().Armor(0, 0, 0).Remote(1, 0, 0).Grid(isStatic: true).Armor(0, 0, 0));
            Assert.Equal(OrientationSource.Block, byBlock.Source);
            Assert.Equal(0, byBlock.SourceGrid);
        }

        [Fact]
        public void ThePivotIsTheMiddleOfTheBottomAndTheBoxIsMeasuredFromIt()
        {
            PieceMeasure piece = Measure(Slab());

            Assert.Empty(_problems);
            Assert.Equal(OrientationSource.MainGrid, piece.Source);
            Assert.Null(piece.SourceBlock);
            Box(piece.Box, -2.5, 0, -3.75, 2.5, 2.5, 3.75);
            Assert.Equal(piece.Box, piece.MeasuredBox);
            Assert.Equal(6, piece.Blocks);
            Assert.True(piece.HasStatic);
            Assert.Equal(new[] { "CubeBlock/LargeBlockArmorBlock" }, piece.BlockTypes);

            GridMeasure grid = Assert.Single(piece.Grids);
            Assert.True(grid.Large && grid.Static);
            Assert.Equal(-1, grid.Parent);
            Assert.Equal(6, grid.Blocks);
            Assert.False(grid.Ownable);
            Assert.Empty(grid.Removed);
            Assert.Equal(0, grid.Lowest, 4);
            Box(grid.LocalBox.Value, -1.25, -1.25, -1.25, 3.75, 1.25, 6.25);

            // The grid's origin lies that far from the pivot, and the grid is not turned.
            Same(new Vector3D(-1.25, 1.25, -2.5), grid.ToPiece.Translation);
            Same(Vector3D.Forward, grid.ToPiece.Forward);
            Same(Vector3D.Up, grid.ToPiece.Up);
        }

        [Theory]
        [InlineData(0.0, 0.0, 0.0)]
        [InlineData(0.7, 0.0, 0.0)]
        [InlineData(1.1, -0.4, 2.3)]
        [InlineData(-2.0, 1.2, 0.5)]
        public void TheTiltAPrefabWasSavedWithNeverMatters(double yaw, double pitch, double roll)
        {
            MatrixD saved = MatrixD.CreateFromYawPitchRoll(yaw, pitch, roll) * MatrixD.CreateTranslation(100, -50, 30);

            // Once by the grid's own axes, once by a Remote Control that looks along the grid's right.
            PieceMeasure byGrid = Measure(Slab(saved));
            PieceMeasure byBlock = Measure(Slab(saved).Remote(0, 1, 0, b => b.Forward = Dir.Right));

            Assert.Empty(_problems);
            Box(byGrid.Box, -2.5, 0, -3.75, 2.5, 2.5, 3.75);
            Same(new Vector3D(-1.25, 1.25, -2.5), byGrid.Grids[0].ToPiece.Translation);
            Same(Vector3D.Up, byGrid.Grids[0].ToPiece.Up);

            // Forward is the grid's +x now, so its 7.5 m lie across and its 5 m along; one block higher.
            Assert.Equal("RemoteControl/LargeBlockRemoteControl", byBlock.SourceBlock);
            Assert.Equal(0, byBlock.SourceGrid);
            Box(byBlock.Box, -3.75, 0, -2.5, 3.75, 5, 2.5);
            Same(Vector3D.Up, byBlock.Grids[0].ToPiece.Up);
            Same(Vector3D.Left, byBlock.Grids[0].ToPiece.Forward);
            Same(new Vector3D(-2.5, 1.25, 1.25), byBlock.Grids[0].ToPiece.Translation);
        }

        [Theory]
        [InlineData(0.7, 0.0, 0.0)]
        [InlineData(1.1, -0.4, 2.3)]
        [InlineData(-2.0, 1.2, 0.5)]
        public void MovingAndTurningAWholePrefabOfSeveralGridsChangesNothing(double yaw, double pitch, double roll)
        {
            MatrixD moved = MatrixD.CreateFromYawPitchRoll(yaw, pitch, roll) * MatrixD.CreateTranslation(-400, 250, 90);
            MatrixD arm = MatrixD.CreateFromYawPitchRoll(0.4, 0.3, 0.2) * MatrixD.CreateTranslation(6, 3, -2);
            var structure = new StructureDef
            {
                Footprint = new BoxOverride { Min = new Vector3(-3, 0.5f, -2), Max = new Vector3(4, 3, 5) },
                Pivot = new Vector3(0.5f, 0, -1),
            };

            PieceMeasure before = Measure(Slab().Grid(large: false, saved: arm).Armor(0, 0, 0).Armor(3, 1, -2), structure);
            PieceMeasure after = Measure(Slab(moved).Grid(large: false, saved: arm * moved).Armor(0, 0, 0).Armor(3, 1, -2), structure);

            Assert.Empty(_problems);
            Same(before.Box.Min, after.Box.Min);
            Same(before.Box.Max, after.Box.Max);
            Same(before.MeasuredBox.Min, after.MeasuredBox.Min);
            Same(before.MeasuredBox.Max, after.MeasuredBox.Max);
            for (int g = 0; g < 2; g++)
            {
                Same(before.Grids[g].ToPiece.Translation, after.Grids[g].ToPiece.Translation);
                Same(before.Grids[g].ToPiece.Forward, after.Grids[g].ToPiece.Forward);
                Same(before.Grids[g].ToPiece.Up, after.Grids[g].ToPiece.Up);
                Assert.Equal(before.Grids[g].Lowest, after.Grids[g].Lowest, 3);
            }

            // The arm is pitched and rolled, so its lowest point is a corner and not a face.
            Assert.NotEqual(0, before.Grids[1].Lowest, 2);
        }

        [Fact]
        public void AGridSavedWithNoOrientationIsMeasuredUpright()
        {
            var broken = MatrixD.Identity;
            broken.Up = broken.Forward;
            broken.Translation = new Vector3D(20, 0, 0);

            PieceMeasure piece = Measure(new PrefabBuilder("P").Grid(isStatic: true).Armor(0, 0, 0).Grid(saved: broken).Armor(0, 0, 0));

            Assert.Empty(_problems);
            Box(piece.Box, -11.25, 0, -1.25, 11.25, 2.5, 1.25);
            Same(new Vector3D(10, 1.25, 0), piece.Grids[1].ToPiece.Translation);
            Assert.Equal(0, piece.Grids[1].Lowest, 4);
        }

        [Fact]
        public void AGridAtAnAngleWidensTheBoxToItsCorners()
        {
            // One block, turned 30 degrees about up, 20 m to the side of a one-block base.
            MatrixD turned = MatrixD.CreateRotationY(MathHelper.ToRadians(30)) * MatrixD.CreateTranslation(20, 0, 0);
            PieceMeasure piece = Measure(new PrefabBuilder("P")
                .Grid(isStatic: true).Armor(0, 0, 0)
                .Grid(saved: turned).Armor(0, 0, 0));

            // A square of 2.5 m turned by 30 degrees is 2.5 * (cos 30 + sin 30) wide.
            double half = 1.25 * (Math.Cos(Math.PI / 6) + Math.Sin(Math.PI / 6));
            double minX = -1.25, maxX = 20 + half, middle = (minX + maxX) / 2;
            Box(piece.Box, minX - middle, 0, -half, maxX - middle, 2.5, half);

            Assert.Equal(2, piece.Grids.Count);
            Assert.False(piece.Grids[1].Static);
            Same(new Vector3D(20 - middle, 1.25, 0), piece.Grids[1].ToPiece.Translation);
            Same(turned.Forward, piece.Grids[1].ToPiece.Forward);
            Assert.Equal(0, piece.Grids[1].Lowest, 4);
        }

        [Fact]
        public void UpAndForwardOnTheStructureOverrideABlock()
        {
            // The grid stands on its side in the file; the override is written in its own axes.
            MatrixD saved = MatrixD.CreateRotationZ(1.2) * MatrixD.CreateTranslation(3, 4, 5);
            var structure = new StructureDef { Forward = new Vector3(1, 0, 0), Up = new Vector3(0, 1, 0) };

            PieceMeasure piece = Measure(Slab(saved).Remote(0, 1, 0, b => b.Forward = Dir.Backward), structure);

            Assert.Empty(_problems);
            Assert.Equal(OrientationSource.Override, piece.Source);
            Assert.Null(piece.SourceBlock);
            Box(piece.Box, -3.75, 0, -2.5, 3.75, 5, 2.5);
            Same(Vector3D.Left, piece.Grids[0].ToPiece.Forward);
        }

        [Fact]
        public void UpAndForwardAreWrittenInTheMainGridsAxes()
        {
            // The first grid lies on its back in the file, three blocks long; the static one is the main grid.
            PieceMeasure piece = Measure(new PrefabBuilder("P")
                .Grid(saved: MatrixD.CreateRotationX(MathHelper.PiOver2)).Armor(0, 0, 0).Armor(0, 0, 1).Armor(0, 0, 2)
                .Grid(isStatic: true).Armor(0, 0, 0),
                new StructureDef { Forward = new Vector3(0, 0, -1), Up = new Vector3(0, 1, 0) });

            // In the main grid's axes the first grid stands on end.
            Assert.Equal(7.5f, piece.Box.Max.Y - piece.Box.Min.Y, 4);
        }

        [Fact]
        public void WhereUpAndForwardAreNotQuiteSquareUpIsKept()
        {
            var forward = Vector3.Normalize(new Vector3(0, 0.02f, -1));

            PieceMeasure piece = Measure(Slab(), new StructureDef { Forward = forward, Up = new Vector3(0, 1, 0) });

            Box(piece.Box, -2.5, 0, -3.75, 2.5, 2.5, 3.75);
        }

        [Fact]
        public void AnOverrideThatTipsThePieceOverMakesAnotherSideTheBottom()
        {
            // Up is the grid's +z: the slab stands on its end, 7.5 m high.
            var structure = new StructureDef { Forward = new Vector3(0, 1, 0), Up = new Vector3(0, 0, 1) };

            PieceMeasure piece = Measure(Slab(), structure);

            Box(piece.Box, -2.5, 0, -1.25, 2.5, 7.5, 1.25);
        }

        [Fact]
        public void AFootprintIsReadFromTheDefaultPivotAndMovesThePivotToItsOwnBottom()
        {
            var structure = new StructureDef { Footprint = new BoxOverride { Min = new Vector3(-1, 0.5f, -1), Max = new Vector3(1, 2, 3) } };

            PieceMeasure piece = Measure(Slab(), structure);

            Assert.Empty(_problems);

            // Its bottom centre is 1 m behind and 0.5 m above the default pivot.
            Box(piece.Box, -1, 0, -2, 1, 1.5, 2);
            Box(piece.MeasuredBox, -2.5, -0.5, -4.75, 2.5, 2, 2.75);
            Same(new Vector3D(-1.25, 0.75, -3.5), piece.Grids[0].ToPiece.Translation);
            Assert.Equal(-0.5f, piece.Grids[0].Lowest, 4);
        }

        [Fact]
        public void APivotMovesThePointThePieceIsPlacedBy()
        {
            var structure = new StructureDef { Pivot = new Vector3(0, 0, -1.25f) };

            PieceMeasure piece = Measure(Slab(), structure);

            Assert.Empty(_problems);
            Box(piece.Box, -2.5, 0, -2.5, 2.5, 2.5, 5);
            Assert.Equal(piece.Box, piece.MeasuredBox);
            Same(new Vector3D(-1.25, 1.25, -1.25), piece.Grids[0].ToPiece.Translation);
        }

        [Fact]
        public void APivotIsAddedAfterAFootprint()
        {
            var structure = new StructureDef
            {
                Footprint = new BoxOverride { Min = new Vector3(-1, 0, -1), Max = new Vector3(1, 2, 3) },
                Pivot = new Vector3(0.5f, 0, 0),
            };

            PieceMeasure piece = Measure(Slab(), structure);

            Assert.Empty(_problems);
            Box(piece.Box, -1.5, 0, -2, 0.5, 2, 2);
            Box(piece.MeasuredBox, -3, 0, -4.75, 2, 2.5, 2.75);
        }

        [Fact]
        public void FootprintAndPivotAreReadInThePiecesAxesNotTheFiles()
        {
            // The grid lies on its side in the file, and forward is the grid's right.
            MatrixD saved = MatrixD.CreateRotationZ(1.2) * MatrixD.CreateTranslation(3, 4, 5);
            var structure = new StructureDef
            {
                Footprint = new BoxOverride { Min = new Vector3(-1, 0.5f, -1), Max = new Vector3(1, 2, 3) },
                Pivot = new Vector3(0.5f, 0, 0),
            };

            PieceMeasure piece = Measure(Slab(saved).Remote(0, 1, 0, b => b.Forward = Dir.Right), structure);

            Assert.Empty(_problems);
            Box(piece.Box, -1.5, 0, -2, 0.5, 1.5, 2);
            Box(piece.MeasuredBox, -4.25, -0.5, -3.5, 3.25, 4.5, 1.5);
        }

        [Theory]
        [InlineData(0, -1, 0)]
        [InlineData(3, 0, 0)]
        [InlineData(0, 0, 4)]
        public void APivotOutsideTheFootprintIsAWarning(float x, float y, float z)
        {
            PieceMeasure piece = Measure(Slab(), new StructureDef { Pivot = new Vector3(x, y, z) });

            Assert.NotNull(piece);
            Assert.Equal("Pivot: the pivot lies outside the footprint box. Check the signs and axes of Pivot: y is up and -z is forward", Warning);
        }

        [Fact]
        public void ThePivotIsHeldAgainstTheFootprintNotAgainstWhatWasMeasured()
        {
            // Inside the slab, outside the narrower footprint.
            Measure(Slab(), new StructureDef { Footprint = new BoxOverride { Min = new Vector3(-1, 0, -1), Max = new Vector3(1, 2, 1) }, Pivot = new Vector3(2, 0, 0) });
            Assert.Equal("Pivot: the pivot lies outside the footprint box. Check the signs and axes of Pivot and Footprint: y is up and -z is forward", Warning);

            // Outside the slab, inside the wider footprint.
            _problems.Clear();
            Measure(Slab(), new StructureDef { Footprint = new BoxOverride { Min = new Vector3(-5, 0, -5), Max = new Vector3(5, 2, 5) }, Pivot = new Vector3(4, 0, 0) });
            Assert.Empty(_problems);
        }

        [Fact]
        public void APivotOnTheEdgeOfTheFootprintIsFine()
        {
            Measure(Slab(), new StructureDef { Pivot = new Vector3(2.5f, 2.5f, -3.75f) });

            Assert.Empty(_problems);
        }

        // ---- Several grids ----

        [Fact]
        public void EachGridKnowsItsParentItsBoxAndItsLowestPoint()
        {
            // A small grid hangs 2 m below the base's origin, which puts it below the base's bottom.
            PieceMeasure piece = Measure(new PrefabBuilder("P")
                .Grid(isStatic: true).Armor(0, 0, 0).Remote(1, 0, 0)
                .Grid(large: false, saved: MatrixD.CreateTranslation(0, -2, 0)).Armor(0, 0, 0).Armor(0, 1, 0)
                .Link(0, 1, new Vector3I(0, 1, 0), new Vector3I(0, 2, 0)));

            Assert.Empty(_problems);
            Assert.Equal(new[] { -1, 0 }, piece.Grids.Select(g => g.Parent));
            Assert.Equal(new[] { true, false }, piece.Grids.Select(g => g.Large));
            Assert.Equal(new[] { true, false }, piece.Grids.Select(g => g.Ownable));
            Assert.Equal(new[] { 3, 3 }, piece.Grids.Select(g => g.Blocks));
            Assert.Equal(6, piece.Blocks);

            // The small grid's lowest point, 2.25 m below the file's origin, is the bottom of it all.
            Box(piece.Grids[1].LocalBox.Value, -0.25, -0.25, -0.25, 0.25, 1.25, 0.25);
            Assert.Equal(0, piece.Grids[1].Lowest, 4);
            Assert.Equal(1, piece.Grids[0].Lowest, 4);
            Assert.Equal(0, piece.Box.Min.Y, 4);
            Assert.Equal(new[] { "CubeBlock/LargeBlockArmorBlock", "CubeBlock/SmallBlockArmorBlock", "MotorRotor/LargeRotor", "MotorStator/LargeStator", "RemoteControl/LargeBlockRemoteControl" },
                piece.BlockTypes);
        }

        [Fact]
        public void ForceStaticMakesTheBaseGridStatic()
        {
            PieceMeasure piece = Measure(new PrefabBuilder("P")
                .Grid().Armor(0, 0, 0)
                .Grid().Armor(0, 0, 0)
                .Link(1, 0), new StructureDef { ForceStatic = true });

            Assert.Empty(_problems);
            Assert.Equal(new[] { false, true }, piece.Grids.Select(g => g.Static));
            Assert.True(piece.HasStatic);
        }

        [Fact]
        public void ForceStaticLeavesAGridThatIsStaticAlreadyAsItIs()
        {
            PieceMeasure piece = Measure(new PrefabBuilder("P")
                .Grid().Armor(0, 0, 0)
                .Grid(isStatic: true).Armor(0, 0, 0)
                .Link(0, 1), new StructureDef { ForceStatic = true });

            Assert.Empty(_problems);
            Assert.Equal(new[] { true, true }, piece.Grids.Select(g => g.Static));
        }

        [Fact]
        public void WithoutForceStaticAPrefabOfDynamicGridsHasNoStaticGrid()
        {
            Assert.False(Measure(Slab(isStatic: false)).HasStatic);
        }

        // ---- What can't be measured ----

        [Fact]
        public void APrefabWithoutGridsIsAnError()
        {
            Assert.Null(PieceMeasurer.Measure(new PrefabData { Name = "P" }, new StructureDef(), null, null, _problems));
            Assert.Equal("the prefab has no grid", Error);
        }

        [Fact]
        public void APrefabWithNoBlockTheGameKnowsIsAnError()
        {
            Assert.Null(Measure(new PrefabBuilder("P").Grid().Block("Modded", "Thing", 0, 0, 0, b => b.Known = false)));
            Assert.Equal("the prefab has no block the game knows (the first is 'Modded/Thing'). A block mod may be missing", Error);
        }

        [Fact]
        public void APrefabWithoutBlocksIsAnError()
        {
            Assert.Null(Measure(new PrefabBuilder("P").Grid()));
            Assert.Equal("the prefab has no blocks", Error);
        }

        [Fact]
        public void RulesThatRemoveEveryBlockAreAnError()
        {
            var all = new List<ICollection<int>> { new[] { 0 } };

            Assert.Null(PieceMeasurer.Measure(new PrefabBuilder("P").Grid().Armor(0, 0, 0).Build(), new StructureDef(), all, null, _problems));
            Assert.Equal("its processing rules remove every block of the prefab", Error);

            _problems.Clear();
            PrefabData withUnknown = new PrefabBuilder("P").Grid().Armor(0, 0, 0).Block("Modded", "Thing", 1, 0, 0, b => b.Known = false).Build();
            Assert.Null(PieceMeasurer.Measure(withUnknown, new StructureDef(), all, null, _problems));
            Assert.Equal("its processing rules remove every block of the prefab that the game knows; it holds 1 more that the game doesn't know (the first is 'Modded/Thing')", Error);
        }

        [Fact]
        public void AStaticSmallGridIsAnError()
        {
            Assert.Null(Measure(new PrefabBuilder("P").Grid(isStatic: true).Armor(0, 0, 0).Grid(large: false, isStatic: true).Armor(0, 0, 0)));
            Assert.Equal("grid 2 of the prefab is a small grid that is set static, and a small grid can't be static", Error);
        }

        [Fact]
        public void ForceStaticOnAPrefabWhoseBaseCantBeToldIsAnError()
        {
            Assert.Null(Measure(new PrefabBuilder("P").Grid().Armor(0, 0, 0).Grid().Armor(0, 0, 0).Grid().Armor(0, 0, 0).Link(0, 1),
                new StructureDef { ForceStatic = true }));
            Assert.Equal("ForceStatic: the prefab has 2 grids that no other grid holds, so it is not clear which one is the base. Make the base grid a station in the prefab itself", Error);
        }

        [Fact]
        public void ForceStaticOnASmallBaseIsAnError()
        {
            Assert.Null(Measure(new PrefabBuilder("P").Grid(large: false).Armor(0, 0, 0), new StructureDef { ForceStatic = true }));
            Assert.Equal("ForceStatic: the prefab's base grid is a small grid, and a small grid can't be static", Error);
        }

        // ---- What is only reported ----

        [Fact]
        public void BlocksTheGameDoesNotKnowAreLeftOutWithAWarning()
        {
            PieceMeasure piece = Measure(Slab()
                .Block("Modded", "Thing", 9, 9, 9, b => b.Known = false)
                .Block("Modded", "Other", -9, 0, 0, b => b.Known = false));

            Assert.Equal("the prefab holds 2 blocks the game doesn't know (the first is 'Modded/Thing'); they are left out. A block mod may be missing", Warning);
            Box(piece.Box, -2.5, 0, -3.75, 2.5, 2.5, 3.75);
            Assert.Equal(6, piece.Blocks);
            Assert.Equal(new[] { "CubeBlock/LargeBlockArmorBlock" }, piece.BlockTypes);
        }

        [Fact]
        public void OneUnknownBlockIsSaidInTheSingular()
        {
            Measure(Slab().Block("Modded", "Thing", 9, 9, 9, b => b.Known = false));

            Assert.StartsWith("the prefab holds 1 block the game doesn't know", Warning);
        }

        [Fact]
        public void SeveralEquallyGoodBlocksAreAWarningThatNamesTheOneUsed()
        {
            PieceMeasure piece = Measure(Slab().Remote(0, 1, 0, b => b.Name = "Front").Remote(1, 1, 0, b => b.Forward = Dir.Left));

            Assert.Equal("RemoteControl/LargeBlockRemoteControl 'Front'", piece.SourceBlock);
            Assert.Equal("the prefab has several blocks that are equally good to take its orientation from, and they face different ways. The first is used "
                + "(RemoteControl/LargeBlockRemoteControl 'Front'). Set Up and Forward on the structure to choose", Warning);
        }

        [Fact]
        public void WithUpAndForwardSetSeveralBlocksAreNoMatter()
        {
            Measure(Slab().Remote(0, 1, 0).Remote(1, 1, 0, b => b.Forward = Dir.Left),
                new StructureDef { Forward = new Vector3(0, 0, -1), Up = new Vector3(0, 1, 0) });

            Assert.Empty(_problems);
        }

        // ---- Poses: the blocks turn in the frame, which stays level ----

        private static readonly Vector3D Right = new Vector3D(1, 0, 0), Up = new Vector3D(0, 1, 0), Front = new Vector3D(0, 0, -1);

        // Exactly equal, and without a minus zero, which would be written out as "-0".
        private static void Exactly(Vector3D expected, Vector3D actual)
        {
            Assert.Equal(expected, actual);
            foreach (double value in new[] { actual.X, actual.Y, actual.Z })
                Assert.False(value == 0 && double.IsNegativeInfinity(1 / value), "a minus zero in " + actual);
        }

        // Where the right side, the top and the front of the piece as built end up, as x, y, z.
        [Theory]
        [InlineData(90, 0, 0, "0 -1 0", "1 0 0", "0 0 -1")]
        [InlineData(-90, 0, 0, "0 1 0", "-1 0 0", "0 0 -1")]
        [InlineData(270, 0, 0, "0 1 0", "-1 0 0", "0 0 -1")]
        [InlineData(180, 0, 0, "-1 0 0", "0 -1 0", "0 0 -1")]
        [InlineData(0, 90, 0, "1 0 0", "0 0 1", "0 1 0")]
        [InlineData(0, -90, 0, "1 0 0", "0 0 -1", "0 -1 0")]
        [InlineData(0, 0, 90, "0 0 1", "0 1 0", "1 0 0")]
        [InlineData(0, 0, -90, "0 0 -1", "0 1 0", "-1 0 0")]
        [InlineData(0, 0, 360, "1 0 0", "0 1 0", "0 0 -1")]
        // Roll: right side down, top right. Pitch, about the axis to the right: the front goes
        // up, the right side, which is down, to the front, and the top stays right. Yaw: what is
        // in front goes right, what is right goes back, and the front stays up.
        [InlineData(90, 90, 90, "1 0 0", "0 0 1", "0 1 0")]
        public void APoseTurnsTheBlocks(float roll, float pitch, float yaw, string right, string top, string front)
        {
            MatrixD turn = PieceMeasurer.PoseTurn(new PoseDef { Roll = roll, Pitch = pitch, Yaw = yaw });

            Exactly(Direction(right), Vector3D.TransformNormal(Right, turn));
            Exactly(Direction(top), Vector3D.TransformNormal(Up, turn));
            Assert.Equal(Direction(front), Vector3D.TransformNormal(Front, turn));
            Exactly(-Direction(front) + Vector3D.Zero, turn.Backward);
        }

        private static Vector3D Direction(string text)
        {
            double[] parts = text.Split(' ').Select(double.Parse).ToArray();
            return new Vector3D(parts[0], parts[1], parts[2]);
        }

        [Fact]
        public void AnglesApplyRollThenPitchThenYaw()
        {
            MatrixD turn = PieceMeasurer.PoseTurn(new PoseDef { Roll = 30, Pitch = 20, Yaw = 10 });
            MatrixD oneByOne = PieceMeasurer.PoseTurn(new PoseDef { Roll = 30 }) * PieceMeasurer.PoseTurn(new PoseDef { Pitch = 20 })
                * PieceMeasurer.PoseTurn(new PoseDef { Yaw = 10 });

            Same(oneByOne.Right, turn.Right, 1e-12);
            Same(oneByOne.Up, turn.Up, 1e-12);
            Same(oneByOne.Forward, turn.Forward, 1e-12);
            // The front is where the pitch and then the yaw take it: 20° up, 10° to the right.
            double pitch = 20 * Math.PI / 180, yaw = 10 * Math.PI / 180;
            Same(new Vector3D(Math.Cos(pitch) * Math.Sin(yaw), Math.Sin(pitch), -Math.Cos(pitch) * Math.Cos(yaw)), Vector3D.TransformNormal(Front, turn), 1e-12);
        }

        private static StructureDef Posed(StructureDef structure, float roll = 0, float pitch = 0, float yaw = 0)
        {
            structure.Pose = new PoseDef { Roll = roll, Pitch = pitch, Yaw = yaw };
            return structure;
        }

        [Fact]
        public void APoseKeepsTheFrameLevel()
        {
            // 5 m wide, 2.5 m high and 7.5 m deep: on its side, the height is the width.
            PieceMeasure piece = Measure(Slab(), Posed(new StructureDef(), roll: 90));

            Assert.Empty(_problems);
            Box(piece.Box, -1.25, 0, -3.75, 1.25, 5, 3.75);
            // The grid's top points right in the frame, and its right side down.
            Same(Right, piece.Grids[0].ToPiece.Up);
            Same(-Up, piece.Grids[0].ToPiece.Right);

            // On its tail the depth is the height, and what was the bottom looks forward.
            piece = Measure(Slab(), Posed(new StructureDef(), pitch: 90));
            Box(piece.Box, -2.5, 0, -1.25, 2.5, 7.5, 1.25);
            Same(Up, piece.Grids[0].ToPiece.Forward);
            Same(-Front, piece.Grids[0].ToPiece.Up);
        }

        private void CountsFrom(PrefabBuilder prefab, Func<StructureDef> structure)
        {
            PieceMeasure asBuilt = Measure(prefab, structure());
            StructureDef posed = Posed(structure(), 90, 20, 10);
            PieceMeasure piece = Measure(prefab, posed);

            Assert.Empty(_problems);
            MatrixD expected = asBuilt.Grids[0].ToPiece * PieceMeasurer.PoseTurn(posed.Pose);
            Same(expected.Right, piece.Grids[0].ToPiece.Right);
            Same(expected.Up, piece.Grids[0].ToPiece.Up);
            Same(expected.Forward, piece.Grids[0].ToPiece.Forward);
            Assert.Equal(0, piece.Box.Min.Y, 4);
        }

        [Fact]
        public void APoseCountsFromTheYawOfTheStructure()
        {
            CountsFrom(Slab().Remote(0, 1, 0, b => b.Forward = Dir.Right), () => Yaw(35));
        }

        [Fact]
        public void APoseCountsFromUpAndForward()
        {
            CountsFrom(Slab(), () => new StructureDef { Up = new Vector3(0, 0, 1), Forward = new Vector3(1, 0, 0) });
        }

        [Fact]
        public void APosesYawIsOppositeToTheStructuresYaw()
        {
            SamePose(Measure(Slab(), Yaw(-90)), Measure(Slab(), Posed(new StructureDef(), yaw: 90)));
        }

        // ---- Yaw: a turn from the facing the prefab gives ----

        private static void SamePose(PieceMeasure expected, PieceMeasure actual)
        {
            Assert.Equal(expected.Grids.Count, actual.Grids.Count);
            for (int g = 0; g < expected.Grids.Count; g++)
            {
                Same(expected.Grids[g].ToPiece.Forward, actual.Grids[g].ToPiece.Forward);
                Same(expected.Grids[g].ToPiece.Up, actual.Grids[g].ToPiece.Up);
                Same(expected.Grids[g].ToPiece.Translation, actual.Grids[g].ToPiece.Translation);
            }

            Same(expected.Box.Min, actual.Box.Min);
            Same(expected.Box.Max, actual.Box.Max);
        }

        private static StructureDef Yaw(float yaw) => new StructureDef { Yaw = yaw };

        [Fact]
        public void AYawTurnsFromTheControl()
        {
            PieceMeasure piece = Measure(Slab().Remote(0, 1, 0, b => b.Forward = Dir.Right), Yaw(90));

            Assert.Empty(_problems);
            Assert.Equal(OrientationSource.Block, piece.Source);
            Assert.Equal("RemoteControl/LargeBlockRemoteControl", piece.SourceBlock);
            SamePose(Measure(Slab().Remote(0, 1, 0, b => b.Forward = Dir.Backward)), piece);
        }

        [Fact]
        public void AYawOfZeroIsTheSameAsNone()
        {
            PrefabBuilder prefab = Slab().Remote(0, 1, 0, b => b.Forward = Dir.Right);

            SamePose(Measure(prefab), Measure(prefab, Yaw(0)));
        }

        [Fact]
        public void AYawTurnsAboutTheControlsUp()
        {
            PieceMeasure piece = Measure(Slab(MatrixD.CreateFromYawPitchRoll(.7, -1.1, .4))
                .Remote(0, 1, 0, b => { b.Forward = Dir.Down; b.Up = Dir.Left; }), Yaw(90));

            // The piece's axes as the grid has them: the control's right is the new forward.
            MatrixD onGrid = MatrixD.Transpose(piece.Grids[0].ToPiece.GetOrientation());
            Same(Vector3D.Left, onGrid.Up);
            Same(Vector3D.Cross(Vector3D.Down, Vector3D.Left), onGrid.Forward);
        }

        [Fact]
        public void AYawTurnsFromAControlOnASubgrid()
        {
            PrefabBuilder prefab = Slab().Grid(saved: MatrixD.CreateRotationY(.5) * MatrixD.CreateTranslation(0, 5, 0)).Remote(0, 0, 0);
            PieceMeasure plain = Measure(prefab), piece = Measure(prefab, Yaw(90));

            Assert.Equal(1, piece.SourceGrid);
            for (int g = 0; g < 2; g++)
            {
                // What looked ahead now looks to the left of the piece.
                Vector3D ahead = plain.Grids[g].ToPiece.Forward;
                Same(new Vector3D(ahead.Z, ahead.Y, -ahead.X), piece.Grids[g].ToPiece.Forward);
                Same(plain.Grids[g].ToPiece.Up, piece.Grids[g].ToPiece.Up);
            }
        }

        [Fact]
        public void AYawWithoutAControlTurnsFromTheMainGrid()
        {
            PrefabBuilder prefab = Slab(MatrixD.CreateRotationZ(1.2));
            PieceMeasure piece = Measure(prefab, Yaw(90));

            Assert.Equal(OrientationSource.MainGrid, piece.Source);
            SamePose(Measure(prefab, new StructureDef { Up = new Vector3(0, 1, 0), Forward = new Vector3(1, 0, 0) }), piece);
        }

        [Fact]
        public void AYawDoesNotSettleControlsThatDisagree()
        {
            Measure(Slab().Remote(0, 1, 0, b => b.Name = "Front").Remote(1, 1, 0, b => b.Forward = Dir.Left), Yaw(0));

            Assert.StartsWith("the prefab has several blocks that are equally good to take its orientation from", Warning);
        }
    }
}
