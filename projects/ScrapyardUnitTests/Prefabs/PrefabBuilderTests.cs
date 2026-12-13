using System.Linq;
using Scrapyard.Engine.Prefabs;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Prefabs
{
    public class PrefabBuilderTests
    {
        [Fact]
        public void TheBuilderMakesWhatItSays()
        {
            MatrixD tilted = MatrixD.CreateRotationY(0.5);
            PrefabData prefab = new PrefabBuilder("Shed")
                .Grid(large: true, isStatic: true).Armor(0, 0, 0).Remote(1, 0, 0, b => b.Main = true)
                .Grid(large: false, saved: tilted).Cockpit(0, 0, 0, b => b.ShipControl = false).Block("CargoContainer", "X", 2, 3, 4, b => b.Size = new Vector3I(1, 2, 3))
                .Build();

            Assert.Equal("Shed", prefab.Name);
            Assert.Equal(2, prefab.Grids.Count);

            GridData first = prefab.Grids[0];
            Assert.True(first.Large);
            Assert.True(first.Static);
            Assert.Equal(MatrixD.Identity, first.Saved);
            Assert.Equal(new[] { "CubeBlock/LargeBlockArmorBlock", "RemoteControl/LargeBlockRemoteControl" }, first.Blocks.Select(b => b.Type + "/" + b.Subtype));
            Assert.Equal(new[] { BlockRole.None, BlockRole.RemoteControl }, first.Blocks.Select(b => b.Role));
            Assert.True(first.Blocks[1].Main);
            Assert.All(first.Blocks, b => Assert.True(b.Known && b.Functional && b.Size == Vector3I.One));

            GridData second = prefab.Grids[1];
            Assert.False(second.Large);
            Assert.False(second.Static);
            Assert.Equal(tilted, second.Saved);
            Assert.Equal(BlockRole.Cockpit, second.Blocks[0].Role);
            Assert.False(second.Blocks[0].ShipControl);
            Assert.Equal("SmallBlockCockpit", second.Blocks[0].Subtype);
            Assert.Equal(new Vector3I(2, 3, 4), second.Blocks[1].Min);
            Assert.Equal(new Vector3I(1, 2, 3), second.Blocks[1].Size);

            // Armour has no id of its own; every other block has one.
            Assert.Equal(0, first.Blocks[0].EntityId);
            Assert.Equal(3, prefab.Grids.SelectMany(g => g.Blocks).Select(b => b.EntityId).Where(id => id != 0).Distinct().Count());
        }

        [Fact]
        public void ALinkJoinsABlockOfOneGridToABlockOfAnother()
        {
            PrefabData prefab = new PrefabBuilder("Crane")
                .Grid().Armor(0, 0, 0)
                .Grid().Armor(0, 0, 0)
                .Link(0, 1, new Vector3I(0, 1, 0), new Vector3I(0, -1, 0))
                .Build();

            BlockData holder = prefab.Grids[0].Blocks.Single(b => b.TopBlockId != null);
            BlockData top = prefab.Grids[1].Blocks.Single(b => b.EntityId == holder.TopBlockId);
            Assert.Equal(new Vector3I(0, 1, 0), holder.Min);
            Assert.Equal(new Vector3I(0, -1, 0), top.Min);
            Assert.Null(top.TopBlockId);
        }

        [Fact]
        public void TheFakeKnowsOnlyWhatItWasGiven()
        {
            PrefabData shed = new PrefabBuilder("Shed").Grid().Armor(0, 0, 0).Build();
            FakeGameData game = new FakeGameData().With(shed).WithUnreadable("Broken").WithContainer("Loot").WithEmptyContainer("Bare").WithBlock("MyObjectBuilder_CargoContainer", "Small");

            Assert.Same(shed, game.ReadPrefab("Shed"));
            Assert.Null(game.ReadPrefab("Nope"));
            Assert.Throws<PrefabUnreadable>(() => game.ReadPrefab("Broken"));
            Assert.Equal(new[] { "Shed", "Nope", "Broken" }, game.Read);

            game.FreePrefab("Shed");
            Assert.Equal(new[] { "Shed" }, game.Freed);

            Assert.Equal(ContainerTypeState.WithItems, game.ContainerType("Loot"));
            Assert.Equal(ContainerTypeState.WithoutItems, game.ContainerType("Bare"));
            Assert.Equal(ContainerTypeState.Missing, game.ContainerType("Nope"));

            Assert.True(game.HasBlockType("CargoContainer", "Small"));
            Assert.True(game.HasBlockType("MyObjectBuilder_CargoContainer", "Small"));
            Assert.True(game.HasBlockType("CargoContainer", null));
            Assert.True(game.HasBlockType(null, "Small"));
            Assert.False(game.HasBlockType("CargoContainer", "Large"));
            Assert.False(game.HasBlockType("CargoContaner", null));
            Assert.False(game.HasBlockType(null, "Large"));
        }

        [Fact]
        public void WithAnyPrefabEveryNameGivesADynamicGridAndEverythingExists()
        {
            var game = new FakeGameData { AnyPrefab = true };

            PrefabData prefab = game.ReadPrefab("Whatever");
            GridData grid = Assert.Single(prefab.Grids);
            Assert.Equal("Whatever", prefab.Name);
            Assert.True(grid.Large);
            Assert.False(grid.Static);
            Assert.Equal("LargeBlockArmorBlock", Assert.Single(grid.Blocks).Subtype);

            Assert.Equal(ContainerTypeState.WithItems, game.ContainerType("Anything"));
            Assert.Equal(ContainerTypeState.WithoutItems, game.WithEmptyContainer("Bare").ContainerType("Bare"));
            Assert.True(game.HasBlockType("Anything", "At all"));
        }

        [Fact]
        public void APrefabTheTestGaveWinsOverAnyPrefab()
        {
            PrefabData shed = new PrefabBuilder("Shed").Grid(isStatic: true).Armor(0, 0, 0).Build();

            Assert.Same(shed, new FakeGameData { AnyPrefab = true }.With(shed).ReadPrefab("Shed"));
        }

        [Fact]
        public void TheFakeForSomeContentHoldsTheBlocksItsLootRulesName()
        {
            FakeGameData game = FakeGameData.For(
                "<LootRules Id=\"L\"><Rule Container=\"C\" Count=\"1\"><Block Type=\"CargoContainer\" Subtype=\"Small\" /><Block Type=\"MyObjectBuilder_OxygenGenerator\"/></Rule></LootRules>",
                "<Rule><Block Subtype=\"Small\" Type=\"CargoContainer\" /><Blocks Type=\"Other\" /></Rule>");

            Assert.True(game.AnyPrefab);
            Assert.Equal(new[] { "CargoContainer/Small", "OxygenGenerator/" }, game.AnyPrefabBlocks);

            GridData grid = game.ReadPrefab("Whatever").Grids.Single();
            Assert.Equal(new[] { "CubeBlock/LargeBlockArmorBlock", "CargoContainer/Small", "OxygenGenerator/" }, grid.Blocks.Select(b => b.Type + "/" + b.Subtype));
            Assert.Equal(3, grid.Blocks.Select(b => b.Min).Distinct().Count());
        }
    }
}
