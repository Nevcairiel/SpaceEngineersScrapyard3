using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Reports;
using Scrapyard.UnitTests.Content;
using Scrapyard.UnitTests.Directing;
using Xunit;

namespace Scrapyard.UnitTests.Spawning
{
    public class OwnerCheckTests : PipelineTestBase
    {
        private const string Pool = "<Pool Id=\"Sheds\"><Entry Prefab=\"Shed\" /></Pool>";

        private readonly FakeFactions _factions = new FakeFactions { Founders = { { "SCRAP", 77 } } };

        private static string Theme(string id, string owner)
        {
            return "<Theme Id=\"" + id + "\" Owner=\"" + owner + "\"><Anchor Ref=\"Sheds\" /></Theme>";
        }

        [Fact]
        public void AThemeWhoseOwnerExistsStays()
        {
            ContentRegistry registry = Load(Pool + Theme("Farm", "SCRAP"));

            OwnerCheck.Apply(registry, _factions);

            Assert.Empty(Log.Messages);
            Assert.Equal("A/Farm", registry.Themes.Keys.Single());
            Assert.Equal(0, registry.Disabled);
        }

        [Fact]
        public void TheRegistryKnowsWhetherItsOwnersWereChecked()
        {
            ContentRegistry registry = Load(Pool + Theme("Farm", "SCRAP"));
            Assert.False(registry.OwnersChecked);

            OwnerCheck.Apply(registry, _factions);

            Assert.True(registry.OwnersChecked);
        }

        [Fact]
        public void AThemeWhoseOwnerIsMissingIsDisabledWithAnError()
        {
            ContentRegistry registry = Load(Pool + Theme("Farm", "SCRAP") + Theme("Works", "NOPE"));

            OwnerCheck.Apply(registry, _factions);

            Assert.Equal("A/Farm", registry.Themes.Keys.Single());
            ContentMessage error = Log.Messages.Single();
            Assert.Equal(ContentSeverity.Error, error.Severity);
            Assert.Equal("Theme", error.Kind);
            Assert.Equal("Works", error.Id);
            Assert.Equal("A", error.Mod);
            Assert.Equal("its Owner faction 'NOPE' does not exist in this world. A content mod ships its faction as a faction definition with IsDefault (Data/Factions.sbc). The theme is disabled", error.Text);
            Assert.Equal(1, Log.ErrorCount);
            Assert.Equal(1, registry.Disabled);
            var inventory = ContentReports.Inventory(registry).Text;
            Assert.Contains("REJECTED  A/Works", inventory);
            Assert.DoesNotContain("REJECTED  A/Farm", inventory);
            var errors = ContentReports.Errors(Log, null, null).Text;
            Assert.Contains("[Owner] Theme Works", errors);
            Assert.Contains("Mod    A", errors);
            Assert.Contains("Owner = \"NOPE\"", errors);
        }

        [Fact]
        public void TwoThemesWithTheSameMissingOwnerGiveTwoErrors()
        {
            ContentRegistry registry = Load(Pool + Theme("Farm", "NOPE") + Theme("Works", "NOPE"));

            OwnerCheck.Apply(registry, _factions);

            Assert.Empty(registry.Themes);
            Assert.Equal(new[] { "Farm", "Works" }, Log.Messages.Select(m => m.Id).OrderBy(id => id));
            Assert.Equal(2, registry.Disabled);
        }

        [Fact]
        public void TheStructuresAndPoolsOfADisabledThemeStay()
        {
            ContentRegistry registry = Load(Pool + Theme("Farm", "NOPE"));

            OwnerCheck.Apply(registry, _factions);

            Assert.Equal("A/Shed", registry.Structures.Keys.Single());
            Assert.Equal("A/Sheds", registry.Pools.Keys.Single());
        }

        [Fact]
        public void ADisabledThemeGoesAsOneWithAnyOtherErrorDoes()
        {
            // The theme's anchor has its own entry, and mod B adds a slot to the theme.
            ContentRegistry registry = Load(
                Pool + "<Theme Id=\"Farm\" Owner=\"NOPE\"><Anchor><Entry Prefab=\"Barn\" /></Anchor></Theme>",
                "<Theme Id=\"A/Farm\" Mode=\"Extend\"><Slot Ref=\"A/Sheds\">" + Scatter + "</Slot></Theme>");
            Assert.Empty(Log.Messages);
            Assert.Equal(2, registry.Pools.Count);

            OwnerCheck.Apply(registry, _factions);

            Assert.Empty(registry.Themes);
            Assert.Equal("A/Sheds", registry.Pools.Keys.Single());
            ContentMessage warning = Warnings.Single();
            Assert.Equal("B", warning.Mod);
            Assert.Equal("this mod's extension is skipped: the theme of mod 'A' it adds to is not used (see its error)", warning.Text);
            Assert.Equal(2, registry.Disabled);
        }

        [Fact]
        public void AnExtensionAlreadyLeftOutIsNotToldOrCountedAgainWhenItsThemeGoes()
        {
            // Mod B's extension has a Required slot that can't be placed, so the loader leaves it out.
            ContentRegistry registry = Load(
                Pool + Theme("Farm", "NOPE"),
                "<Theme Id=\"A/Farm\" Mode=\"Extend\"><Slot Ref=\"Nope\" Required=\"true\">" + Scatter + "</Slot></Theme>");
            Assert.Equal("B", Errors.Single().Mod);
            Assert.Equal(1, registry.Disabled);

            OwnerCheck.Apply(registry, _factions);

            Assert.Empty(registry.Themes);
            Assert.Empty(Warnings);
            Assert.Equal(new[] { "B", "A" }, Errors.Select(m => m.Mod));
            Assert.StartsWith("its Owner faction 'NOPE' does not exist", Errors.Last().Text);
            Assert.Equal(2, registry.Disabled);
        }

        [Fact]
        public void AFactionWithoutAFounderDisablesItsThemes()
        {
            _factions.Founders["LOST"] = 0;
            ContentRegistry registry = Load(Pool + Theme("Farm", "LOST"));

            OwnerCheck.Apply(registry, _factions);

            Assert.Empty(registry.Themes);
            Assert.Equal("its Owner faction 'LOST' has no founder, so its grids would belong to nobody. The theme is disabled", Log.Messages.Single().Text);
        }

        [Fact]
        public void AFactionWithAPlayerAsFounderDisablesItsThemes()
        {
            _factions.Founders["MINE"] = 88;
            _factions.Players.Add(88);
            ContentRegistry registry = Load(Pool + Theme("Farm", "SCRAP") + Theme("Works", "MINE"));

            OwnerCheck.Apply(registry, _factions);

            Assert.Equal("A/Farm", registry.Themes.Keys.Single());
            ContentMessage error = Log.Messages.Single();
            Assert.Equal(ContentSeverity.Error, error.Severity);
            Assert.Equal("Works", error.Id);
            Assert.Equal("its Owner faction 'MINE' has a player as its founder, so its grids would belong to that player: a players' faction has the tag, or a player took the faction over. The theme is disabled", error.Text);
            Assert.Equal(1, registry.Disabled);
            Assert.Contains("[Owner] Theme Works", ContentReports.Errors(Log, null, null).Text);
        }
    }
}
