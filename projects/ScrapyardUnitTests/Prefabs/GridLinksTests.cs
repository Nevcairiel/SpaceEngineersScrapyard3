using Scrapyard.Engine.Prefabs;
using Xunit;

namespace Scrapyard.UnitTests.Prefabs
{
    public class GridLinksTests
    {
        private static PrefabBuilder Grids(int count)
        {
            var prefab = new PrefabBuilder("P");
            for (int i = 0; i < count; i++)
                prefab.Grid().Armor(0, 0, 0);
            return prefab;
        }

        [Fact]
        public void OneGridIsItsOwnBase()
        {
            PrefabData prefab = Grids(1).Build();

            Assert.Equal(new[] { -1 }, GridLinks.Parents(prefab));
            Assert.Equal(0, GridLinks.Base(prefab));
        }

        [Fact]
        public void AChainHangsFromItsFirstGrid()
        {
            PrefabData prefab = Grids(3).Link(1, 2).Link(0, 1).Build();

            Assert.Equal(new[] { -1, 0, 1 }, GridLinks.Parents(prefab));
            Assert.Equal(0, GridLinks.Base(prefab));
        }

        [Fact]
        public void TheBaseNeedNotBeTheFirstGrid()
        {
            PrefabData prefab = Grids(3).Link(2, 0).Link(2, 1).Build();

            Assert.Equal(new[] { 2, 2, -1 }, GridLinks.Parents(prefab));
            Assert.Equal(2, GridLinks.Base(prefab));
        }

        [Fact]
        public void GridsThatAreNotJoinedHaveNoBase()
        {
            PrefabData prefab = Grids(3).Link(0, 1).Build();

            Assert.Equal(new[] { -1, 0, -1 }, GridLinks.Parents(prefab));
            Assert.Equal(-1, GridLinks.Base(prefab));
        }

        [Fact]
        public void ALinkToABlockThatIsNotInThePrefabIsIgnored()
        {
            PrefabData prefab = Grids(2).Build();
            prefab.Grids[0].Blocks.Add(new BlockData { Type = "MotorStator", EntityId = 1, TopBlockId = 424242 });

            Assert.Equal(new[] { -1, -1 }, GridLinks.Parents(prefab));
            Assert.Equal(-1, GridLinks.Base(prefab));
        }

        [Fact]
        public void ALinkOfZeroIsNoLink()
        {
            // The armour blocks of both grids have the id 0.
            PrefabData prefab = Grids(2).Build();
            prefab.Grids[0].Blocks.Add(new BlockData { Type = "MotorStator", EntityId = 1, TopBlockId = 0 });

            Assert.Equal(new[] { -1, -1 }, GridLinks.Parents(prefab));
        }

        [Fact]
        public void OfTwoBlocksWithOneIdTheFirstInTheFileIsMeant()
        {
            PrefabData prefab = Grids(3).Build();
            prefab.Grids[0].Blocks.Add(new BlockData { Type = "MotorStator", EntityId = 1, TopBlockId = 7 });
            prefab.Grids[1].Blocks.Add(new BlockData { Type = "MotorRotor", EntityId = 7 });
            prefab.Grids[2].Blocks.Add(new BlockData { Type = "MotorRotor", EntityId = 7 });

            Assert.Equal(new[] { -1, 0, -1 }, GridLinks.Parents(prefab));
        }

        [Fact]
        public void ALinkFromOrToABlockTheGameDoesNotKnowIsIgnored()
        {
            PrefabData from = Grids(2).Build();
            from.Grids[0].Blocks.Add(new BlockData { Type = "Modded", EntityId = 1, TopBlockId = 7, Known = false });
            from.Grids[1].Blocks.Add(new BlockData { Type = "MotorRotor", EntityId = 7 });
            Assert.Equal(new[] { -1, -1 }, GridLinks.Parents(from));

            PrefabData to = Grids(2).Build();
            to.Grids[0].Blocks.Add(new BlockData { Type = "MotorStator", EntityId = 1, TopBlockId = 7 });
            to.Grids[1].Blocks.Add(new BlockData { Type = "Modded", EntityId = 7, Known = false });
            Assert.Equal(new[] { -1, -1 }, GridLinks.Parents(to));
        }

        [Fact]
        public void ALinkWithinOneGridIsIgnored()
        {
            PrefabData prefab = Grids(2).Link(0, 0).Link(0, 1).Build();

            Assert.Equal(new[] { -1, 0 }, GridLinks.Parents(prefab));
        }

        [Fact]
        public void AGridHeldByTwoOthersHangsFromTheFirstInTheFile()
        {
            PrefabData prefab = Grids(3).Link(1, 2).Link(0, 2).Build();

            // Grid 0 comes first in the file, whichever link was added first.
            Assert.Equal(new[] { -1, -1, 0 }, GridLinks.Parents(prefab));
            Assert.Equal(-1, GridLinks.Base(prefab));
        }

        [Fact]
        public void ARingOfGridsIsCutWhereItCloses()
        {
            PrefabData prefab = Grids(3).Link(0, 1).Link(1, 2).Link(2, 0).Build();

            Assert.Equal(new[] { -1, 0, 1 }, GridLinks.Parents(prefab));
            Assert.Equal(0, GridLinks.Base(prefab));
        }

        [Fact]
        public void TwoGridsThatHoldEachOtherAreCutToo()
        {
            PrefabData prefab = Grids(2).Link(1, 0).Link(0, 1).Build();

            Assert.Equal(new[] { -1, 0 }, GridLinks.Parents(prefab));
            Assert.Equal(0, GridLinks.Base(prefab));
        }
    }
}
