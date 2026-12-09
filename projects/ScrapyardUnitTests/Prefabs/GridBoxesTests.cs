using Scrapyard.Engine.Prefabs;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Prefabs
{
    public class GridBoxesTests
    {
        private static BoundingBox Box(PrefabBuilder prefab, params int[] removed)
        {
            return GridBoxes.Of(prefab.Build().Grids[0], removed.Length == 0 ? null : removed).Value;
        }

        private static void Same(Vector3 expected, Vector3 actual)
        {
            Assert.True(Vector3.Distance(expected, actual) < 1e-4f, "expected " + expected + ", got " + actual);
        }

        [Fact]
        public void OneLargeBlockIsACellAroundTheOrigin()
        {
            BoundingBox box = Box(new PrefabBuilder("P").Grid().Armor(0, 0, 0));

            Same(new Vector3(-1.25f), box.Min);
            Same(new Vector3(1.25f), box.Max);
        }

        [Fact]
        public void OneSmallBlockIsASmallCellAroundTheOrigin()
        {
            BoundingBox box = Box(new PrefabBuilder("P").Grid(large: false).Armor(0, 0, 0));

            Same(new Vector3(-0.25f), box.Min);
            Same(new Vector3(0.25f), box.Max);
        }

        [Fact]
        public void TheBoxHoldsEveryBlockAlsoAtNegativeCells()
        {
            BoundingBox box = Box(new PrefabBuilder("P").Grid().Armor(-2, 0, 1).Armor(3, -1, 0));

            // Cells -2..3, -1..0 and 0..1, each 2.5 m, the first centred on its cell.
            Same(new Vector3(-6.25f, -3.75f, -1.25f), box.Min);
            Same(new Vector3(8.75f, 1.25f, 3.75f), box.Max);
        }

        [Fact]
        public void ALargerBlockReachesFromItsLowestCell()
        {
            BoundingBox box = Box(new PrefabBuilder("P").Grid().Block("X", "Y", 1, 0, 0, b => b.Size = new Vector3I(1, 2, 3)));

            Same(new Vector3(1.25f, -1.25f, -1.25f), box.Min);
            Same(new Vector3(3.75f, 3.75f, 6.25f), box.Max);
        }

        [Theory]
        // Not turned: 1 wide, 2 high, 3 deep.
        [InlineData(Base6Directions.Direction.Forward, Base6Directions.Direction.Up, 1, 2, 3)]
        [InlineData(Base6Directions.Direction.Backward, Base6Directions.Direction.Down, 1, 2, 3)]
        // Its depth along x, standing as before.
        [InlineData(Base6Directions.Direction.Right, Base6Directions.Direction.Up, 3, 2, 1)]
        [InlineData(Base6Directions.Direction.Left, Base6Directions.Direction.Up, 3, 2, 1)]
        // Lying on its back: its height along z, its depth along y.
        [InlineData(Base6Directions.Direction.Up, Base6Directions.Direction.Backward, 1, 3, 2)]
        // Its height along x, its depth along y.
        [InlineData(Base6Directions.Direction.Down, Base6Directions.Direction.Left, 2, 3, 1)]
        // Up and forward along one axis, as only a broken file has it: taken as not turned.
        [InlineData(Base6Directions.Direction.Up, Base6Directions.Direction.Down, 1, 2, 3)]
        public void ATurnedBlockSwapsItsSides(Base6Directions.Direction forward, Base6Directions.Direction up, int x, int y, int z)
        {
            var block = new BlockData { Size = new Vector3I(1, 2, 3), Forward = forward, Up = up };

            Assert.Equal(new Vector3I(x, y, z), GridBoxes.CellsAsTurned(block));
        }

        [Fact]
        public void ATurnedBlocksBoxStillStartsAtItsLowestCell()
        {
            BoundingBox box = Box(new PrefabBuilder("P").Grid().Block("X", "Y", 0, 0, 0, b =>
            {
                b.Size = new Vector3I(1, 2, 3);
                b.Forward = Base6Directions.Direction.Right;
            }));

            Same(new Vector3(-1.25f), box.Min);
            Same(new Vector3(6.25f, 3.75f, 1.25f), box.Max);
        }

        [Fact]
        public void AnUnknownBlockAndARemovedBlockDontCount()
        {
            PrefabBuilder prefab = new PrefabBuilder("P").Grid()
                .Armor(0, 0, 0)
                .Block("Modded", "Thing", 5, 0, 0, b => b.Known = false)
                .Armor(0, 5, 0);

            BoundingBox box = Box(prefab, 2);

            Same(new Vector3(-1.25f), box.Min);
            Same(new Vector3(1.25f), box.Max);
        }

        [Fact]
        public void AGridWithNoBlockLeftHasNoBox()
        {
            GridData grid = new PrefabBuilder("P").Grid().Armor(0, 0, 0).Block("Modded", "Thing", 1, 0, 0, b => b.Known = false).Build().Grids[0];

            Assert.Null(GridBoxes.Of(grid, new[] { 0 }));
            Assert.Null(GridBoxes.Of(new GridData(), null));
        }
    }
}
