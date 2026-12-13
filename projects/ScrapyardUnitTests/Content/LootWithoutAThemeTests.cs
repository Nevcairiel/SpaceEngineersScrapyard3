using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    /// <summary>
    /// Which loot a piece gets in a cluster spawned without a theme (/sy structure): the
    /// Defaults of the anchor's mod stand where the theme would.
    /// </summary>
    public class LootWithoutAThemeTests : PipelineTestBase
    {
        private const string Sets = "<LootRules Id=\"Basic\" /><LootRules Id=\"Own\" /><LootRules Id=\"CarLoot\" />";

        private ContentRegistry _registry;

        private StructureDef S(string key)
        {
            return _registry.Structures[key];
        }

        // The loot of the structure spawned alone, for the anchor itself.
        private string Alone(string key)
        {
            return ValueResolver.LootFor(S(key), S(key), null);
        }

        // The loot of a piece in a cluster spawned alone with the given anchor.
        private string PieceOf(string anchor, string piece)
        {
            return ValueResolver.LootFor(S(piece), S(anchor), null);
        }

        [Fact]
        public void AloneTheOwnValueWins()
        {
            _registry = Load("<Defaults Loot=\"Basic\" /><StructureProfile Id=\"Vehicle\" Loot=\"CarLoot\" /><Structure Prefab=\"Safe\" Profile=\"Vehicle\" Loot=\"Own\" />" + Sets);

            Assert.Empty(Errors);
            Assert.Equal("A/Own", Alone("A/Safe"));
        }

        [Fact]
        public void AloneTheProfilesValueComesNext()
        {
            _registry = Load("<Defaults Loot=\"Basic\" /><StructureProfile Id=\"Vehicle\" Loot=\"CarLoot\" /><Structure Prefab=\"Car\" Profile=\"Vehicle\" />" + Sets);

            Assert.Empty(Errors);
            Assert.Equal("A/CarLoot", Alone("A/Car"));
        }

        [Fact]
        public void AloneTheDefaultsStandWhereTheThemeWould()
        {
            _registry = Load("<Defaults Loot=\"Basic\" /><StructureProfile Id=\"Building\" MaxSlope=\"8\" /><Structure Prefab=\"Plain\" /><Structure Prefab=\"Hut\" Profile=\"Building\" />" + Sets);

            Assert.Empty(Errors);
            Assert.Equal("A/Basic", S("A/Plain").DefaultLoot);
            Assert.Equal("A/Basic", Alone("A/Plain"));
            Assert.Equal("A/Basic", Alone("A/Hut"));
            // The structure's own resolved value still leaves the defaults out.
            Assert.Null(S("A/Plain").Loot);
        }

        [Fact]
        public void AloneADefaultWrittenAsModAndIdMeansThatModsSet()
        {
            _registry = Load("<Defaults Loot=\"B/Basic\" /><Structure Prefab=\"Plain\" />" + Sets, Sets);

            Assert.Empty(Errors);
            Assert.Equal("B/Basic", Alone("A/Plain"));
        }

        [Fact]
        public void AloneWithoutDefaultsThereIsNone()
        {
            _registry = Load("<Structure Prefab=\"Plain\" />" + Sets);

            Assert.Null(S("A/Plain").DefaultLoot);
            Assert.Null(Alone("A/Plain"));
        }

        [Fact]
        public void AloneAnExplicitEmptyLootOnTheStructureMeansNone()
        {
            _registry = Load("<Defaults Loot=\"Basic\" /><Structure Prefab=\"Rock\" Loot=\"\" />" + Sets);

            Assert.Empty(Errors);
            Assert.Null(Alone("A/Rock"));
        }

        [Fact]
        public void AloneAnExplicitEmptyLootOnTheProfileMeansNone()
        {
            _registry = Load("<Defaults Loot=\"Basic\" /><StructureProfile Id=\"Bare\" Loot=\"\" /><Structure Prefab=\"Rock\" Profile=\"Bare\" />" + Sets);

            Assert.Empty(Errors);
            Assert.Null(Alone("A/Rock"));
        }

        [Fact]
        public void AloneAnExplicitEmptyLootInTheDefaultsMeansNone()
        {
            _registry = Load("<Defaults Loot=\"\" /><Structure Prefab=\"Rock\" />" + Sets);

            Assert.Empty(Errors);
            Assert.Null(S("A/Rock").DefaultLoot);
            Assert.Null(Alone("A/Rock"));
        }

        [Fact]
        public void AloneADefaultThatNamesNoSetGivesNoneAndIsReportedAsBefore()
        {
            _registry = Load("<Defaults Loot=\"Nope\" /><Structure Prefab=\"Plain\" />" + Sets);

            // The one error where the name is written, as it was before structures took it alone.
            Assert.Equal(new[] { "Loot names 'Nope': no loot rule set has the id 'Nope'. What takes it from here gets no loot from it" },
                Errors.Select(m => m.Text));
            Assert.Equal("Defaults", Errors[0].Kind);
            Assert.Null(S("A/Plain").DefaultLoot);
            Assert.Null(Alone("A/Plain"));
        }

        [Fact]
        public void AloneADefaultOfAModThatIsNotLoadedGivesNone()
        {
            _registry = Load("<Defaults Loot=\"Gone/Basic\" /><Structure Prefab=\"Plain\" />" + Sets);

            Assert.Single(Errors);
            Assert.Null(Alone("A/Plain"));
        }

        [Fact]
        public void AloneAProfileOfAnotherModGivesItsLootButNotItsModsDefaults()
        {
            // The profile's set is its own mod's; what it leaves open comes from the defaults of the mod that uses it.
            _registry = Load("<Defaults Loot=\"Basic\" /><Structure Prefab=\"Car\" Profile=\"B/Vehicle\" /><Structure Prefab=\"Hut\" Profile=\"B/Building\" />" + Sets,
                "<Defaults Loot=\"Own\" /><StructureProfile Id=\"Vehicle\" Loot=\"CarLoot\" /><StructureProfile Id=\"Building\" MaxSlope=\"8\" />" + Sets);

            Assert.Empty(Errors);
            Assert.Equal("B/CarLoot", Alone("A/Car"));
            Assert.Equal("A/Basic", Alone("A/Hut"));
        }

        private void AnchorOfAWithPiecesOfB()
        {
            _registry = Load("<Defaults Loot=\"Basic\" /><Structure Prefab=\"Hall\"><Slot Ref=\"B/Shed\">" + Scatter + "</Slot><Slot Ref=\"B/Safe\">" + Scatter
                + "</Slot><Slot Ref=\"B/Rock\">" + Scatter + "</Slot></Structure>" + Sets,
                "<Defaults Loot=\"Own\" /><Structure Prefab=\"Shed\" /><Structure Prefab=\"Safe\" Loot=\"CarLoot\" /><Structure Prefab=\"Rock\" Loot=\"\" />" + Sets);
            Assert.Empty(Errors);
        }

        [Fact]
        public void APieceOfAnotherModWithoutLootGetsTheAnchorsDefault()
        {
            AnchorOfAWithPiecesOfB();

            Assert.Equal("A/Basic", PieceOf("A/Hall", "B/Shed"));
        }

        [Fact]
        public void APieceOfAnotherModWithItsOwnLootKeepsIt()
        {
            AnchorOfAWithPiecesOfB();

            Assert.Equal("B/CarLoot", PieceOf("A/Hall", "B/Safe"));
        }

        [Fact]
        public void APieceOfAnotherModWithEmptyLootGetsNone()
        {
            AnchorOfAWithPiecesOfB();

            Assert.Null(PieceOf("A/Hall", "B/Rock"));
        }

        [Fact]
        public void ThePiecesModsDefaultPlaysNoPart()
        {
            AnchorOfAWithPiecesOfB();

            // The shed's mod has a default of its own; only the anchor's counts.
            Assert.Equal("B/Own", S("B/Shed").DefaultLoot);
            Assert.Equal("A/Basic", PieceOf("A/Hall", "B/Shed"));
            // Spawned alone, the shed is the anchor, and its own mod's default is the one.
            Assert.Equal("B/Own", Alone("B/Shed"));
        }

        [Fact]
        public void APieceGetsTheAnchorsDefaultNotTheAnchorsOwnLoot()
        {
            _registry = Load("<Defaults Loot=\"Basic\" /><Structure Prefab=\"Hall\" Loot=\"Own\"><Slot Ref=\"B/Shed\">" + Scatter + "</Slot></Structure>" + Sets,
                "<Structure Prefab=\"Shed\" />");

            Assert.Empty(Errors);
            Assert.Equal("A/Own", Alone("A/Hall"));
            Assert.Equal("A/Basic", PieceOf("A/Hall", "B/Shed"));
        }

        [Fact]
        public void APieceGetsTheAnchorsDefaultAlsoWhenTheAnchorHasNoLoot()
        {
            _registry = Load("<Defaults Loot=\"Basic\" /><Structure Prefab=\"Hall\" Loot=\"\"><Slot Ref=\"B/Shed\">" + Scatter + "</Slot></Structure>" + Sets,
                "<Structure Prefab=\"Shed\" />");

            Assert.Empty(Errors);
            Assert.Null(Alone("A/Hall"));
            Assert.Equal("A/Basic", PieceOf("A/Hall", "B/Shed"));
        }

        [Fact]
        public void APieceGetsNoneWhenOnlyItsOwnModHasADefault()
        {
            _registry = Load("<Structure Prefab=\"Hall\"><Slot Ref=\"B/Shed\">" + Scatter + "</Slot></Structure>",
                "<Defaults Loot=\"Own\" /><Structure Prefab=\"Shed\" />" + Sets);

            Assert.Empty(Errors);
            Assert.Equal("B/Own", S("B/Shed").DefaultLoot);
            Assert.Null(PieceOf("A/Hall", "B/Shed"));
        }

        [Fact]
        public void WithAThemeTheAnchorsDefaultIsNotRead()
        {
            var anchor = new StructureDef { DefaultLoot = "AnchorDefault" };
            var theme = new ThemeDef { Loot = "ThemeLoot" };
            var bare = new ThemeDef();

            Assert.Equal("ThemeLoot", ValueResolver.LootFor(new StructureDef(), anchor, theme));
            Assert.Equal("ThemeLoot", ValueResolver.LootFor(anchor, anchor, theme));
            Assert.Null(ValueResolver.LootFor(new StructureDef(), anchor, bare));
            Assert.Equal("Own", ValueResolver.LootFor(new StructureDef { Loot = "Own" }, anchor, theme));
            Assert.Null(ValueResolver.LootFor(new StructureDef { Loot = "" }, anchor, theme));
        }

        [Fact]
        public void WithoutAThemeTheResolvedValuesGiveTheSame()
        {
            var anchor = new StructureDef { DefaultLoot = "AnchorDefault" };

            Assert.Equal("AnchorDefault", ValueResolver.LootFor(new StructureDef { DefaultLoot = "PieceDefault" }, anchor, null));
            Assert.Equal("Own", ValueResolver.LootFor(new StructureDef { Loot = "Own" }, anchor, null));
            Assert.Null(ValueResolver.LootFor(new StructureDef { Loot = "" }, anchor, null));
            Assert.Null(ValueResolver.LootFor(new StructureDef(), new StructureDef(), null));
        }
    }
}
