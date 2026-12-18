using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Xunit;

namespace Scrapyard.UnitTests.Loot
{
    public partial class LootQueueTests
    {
        // --- which rule set -----------------------------------------------------------------

        private readonly StructureDef _anchorA = new StructureDef { Mod = "A", Id = "Anchor", DefaultLoot = "A/Default" };
        private readonly StructureDef _hutB = new StructureDef { Mod = "B", Id = "Hut", DefaultLoot = "B/Default" };
        private readonly StructureDef _ownB = new StructureDef { Mod = "B", Id = "Own", Loot = "Mod/Own", DefaultLoot = "B/Default" };
        private readonly StructureDef _bareB = new StructureDef { Mod = "B", Id = "Bare", Loot = "", DefaultLoot = "B/Default" };

        private void FourRuleSets()
        {
            Rules("Mod/ThemeLoot", Counted("T", 1, 1, Cargo));
            Rules("A/Default", Counted("D", 1, 1, Cargo));
            Rules("B/Default", Counted("X", 1, 1, Cargo));
            Rules("Mod/Own", Counted("O", 1, 1, Cargo));
        }

        [Fact]
        public void InAThemeAPieceTakesItsOwnLootOrTheThemes()
        {
            FourRuleSets();
            var theme = new ThemeDef { Mod = "Mod", Id = "Farm", Loot = "Mod/ThemeLoot" };
            ClusterPlan plan = Open(1, Plan(theme, _anchorA, _hutB, _ownB, _bareB));
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Grid(1, 11, 1, B(Cargo, 11, 0));
            Grid(1, 12, 2, B(Cargo, 12, 0));
            Grid(1, 13, 3, B(Cargo, 13, 0));
            Add(1, plan);

            Assert.Equal(new[] { "Blocks 10", "Fill 1000 T", "Blocks 11", "Fill 1100 T", "Blocks 12", "Fill 1200 O" }, RunOut());
        }

        [Fact]
        public void AloneEveryPieceWithoutLootOfItsOwnTakesTheAnchorsDefaultAlsoWhenTheAnchorIsGone()
        {
            _settings.ContainersPerTick = 2;
            FourRuleSets();
            ClusterPlan plan = Open(1, Plan(null, _anchorA, _hutB, _ownB, _bareB));
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Grid(1, 11, 1, B(Cargo, 11, 0));
            Grid(1, 12, 2, B(Cargo, 12, 0));
            Grid(1, 13, 3, B(Cargo, 13, 0));
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10", "Fill 1000 D" }, Tick());
            _table.Remove(10);
            Assert.Equal(new[] { "Blocks 11", "Fill 1100 D", "Blocks 12", "Fill 1200 O" }, RunOut());
        }
    }
}
