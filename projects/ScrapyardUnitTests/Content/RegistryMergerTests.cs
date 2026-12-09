using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    public class RegistryMergerTests
    {
        private const string Scatter = "<Scatter Distance=\"5\" />";

        private readonly ContentLog _log = new ContentLog();

        // Mods "A", "B", "C" in load order, each with the given manifest content.
        private ContentRegistry Merge(params string[] modXmls)
        {
            return MergeNamed(modXmls.Select((xml, i) => new KeyValuePair<string, string>(((char)('A' + i)).ToString(), xml)).ToArray());
        }

        private ContentRegistry MergeNamed(params KeyValuePair<string, string>[] mods)
        {
            var built = new List<ModContent>();
            var byId = new Dictionary<string, ModContent>();
            foreach (var mod in mods)
            {
                ModContent content = DefinitionBuilder.Build(TestContent.Read(_log, mod.Key, mod.Value), _log);
                built.Add(content);
                if (!byId.ContainsKey(content.Id))
                    byId[content.Id] = content;
            }

            foreach (ModContent content in built)
                ValueResolver.Resolve(content, byId, _log);

            return RegistryMerger.Merge(built, _log);
        }

        [Fact]
        public void OneModsDefinitionsAreAllThere()
        {
            ContentRegistry registry = Merge("<Structure Prefab=\"Hut\" /><Pool Id=\"Sheds\"><Entry Prefab=\"Shed\" /></Pool><Theme Id=\"Farm\"><Anchor Ref=\"Sheds\" /></Theme>"
                + "<LootRules Id=\"Basic\" /><DatapadSet Id=\"Stories\" /><ProcessingRules Id=\"Strip\" />");

            Assert.Empty(_log.Messages);
            Assert.Equal(new[] { "Hut", "Shed" }, registry.Structures.Keys.OrderBy(k => k));
            Assert.Equal("Sheds", registry.Pools.Keys.Single());
            Assert.Equal("Sheds", registry.Themes["Farm"].Anchor.Ref);
            Assert.Single(registry.LootRuleSets);
            Assert.Single(registry.DatapadSets);
            Assert.Single(registry.ProcessingRuleSets);
            Assert.Same(_log, registry.Log);
        }

        [Theory]
        [InlineData("<Structure Prefab=\"X\" />", "Structure", "structure")]
        [InlineData("<Pool Id=\"X\"><Entry Ref=\"Y\" /></Pool>", "Pool", "pool")]
        [InlineData("<Theme Id=\"X\"><Anchor Ref=\"Y\" /></Theme>", "Theme", "theme")]
        [InlineData("<LootRules Id=\"X\" />", "LootRules", "loot rule set")]
        [InlineData("<DatapadSet Id=\"X\" />", "DatapadSet", "datapad set")]
        [InlineData("<ProcessingRules Id=\"X\" />", "ProcessingRules", "processing rule set")]
        public void LaterModReplacesWithAWarningNamingBothMods(string xml, string kind, string word)
        {
            ContentRegistry registry = Merge(xml, xml);

            var message = TestContent.OnlyWarning(_log);
            Assert.Equal("B", message.Mod);
            Assert.Equal(kind, message.Kind);
            Assert.Equal("X", message.Id);
            Assert.Equal("replaces the " + word + " of the same id from mod 'A' (Scrapyard/Manifest.xml)", message.Text);

            string mod = registry.Structures.Values.Select(d => d.Mod)
                .Concat(registry.Pools.Values.Select(d => d.Mod))
                .Concat(registry.Themes.Values.Select(d => d.Mod))
                .Concat(registry.LootRuleSets.Values.Select(d => d.Mod))
                .Concat(registry.DatapadSets.Values.Select(d => d.Mod))
                .Concat(registry.ProcessingRuleSets.Values.Select(d => d.Mod))
                .Single();
            Assert.Equal("B", mod);
        }

        [Fact]
        public void ReplacingStructureKeepsItsOwnModsValues()
        {
            ContentRegistry registry = Merge("<Defaults MaxSlope=\"20\" Processing=\"Strip\" /><Structure Prefab=\"Hut\" GroundOffset=\"-1\" />",
                "<Defaults MaxSlope=\"5\" /><Structure Prefab=\"Hut\" />");

            StructureDef hut = registry.Structures["Hut"];
            Assert.Equal("B", hut.Mod);
            Assert.Equal(5f, hut.MaxSlope);
            Assert.Equal(0f, hut.GroundOffset);
            Assert.Empty(hut.Processing);
        }

        [Fact]
        public void ExtendAppendsEntriesToAPool()
        {
            ContentRegistry registry = Merge("<Pool Id=\"Sheds\" NothingWeight=\"2\"><Entry Prefab=\"Shed1\" /></Pool>",
                "<Pool Id=\"Sheds\" Mode=\"Extend\"><Entry Prefab=\"Shed2\" Weight=\"3\" /><Entry Ref=\"Shed1\" /></Pool>");

            Assert.Empty(_log.Messages);
            PoolDef pool = registry.Pools["Sheds"];
            Assert.Equal("A", pool.Mod);
            Assert.Equal(2f, pool.NothingWeight);
            Assert.Equal(new[] { "Shed1", "Shed2", "Shed1" }, pool.Entries.Select(e => e.Ref));
            Assert.Equal(3f, pool.Entries[1].Weight);
            Assert.Equal("B", registry.Structures["Shed2"].Mod);
        }

        [Fact]
        public void ExtendedEntriesBelongToTheExtendingMod()
        {
            ContentRegistry registry = Merge(
                "<StructureProfile Id=\"Building\" MaxSlope=\"8\" /><Pool Id=\"Sheds\" Profile=\"Building\"><Entry Prefab=\"Shed1\" /></Pool>",
                "<Defaults MaxSlope=\"25\" /><Pool Id=\"Sheds\" Mode=\"Extend\"><Entry Prefab=\"Shed2\" /></Pool>");

            Assert.Empty(_log.Messages);
            Assert.Equal(new[] { "A", "B" }, registry.Pools["Sheds"].Entries.Select(e => e.Mod));
            Assert.Equal(8f, registry.Structures["Shed1"].MaxSlope);
            // The extending mod's defaults apply, and the target pool's profile doesn't.
            Assert.Equal(25f, registry.Structures["Shed2"].MaxSlope);
        }

        [Fact]
        public void ExtendAppendsSlotsToATheme()
        {
            ContentRegistry registry = Merge("<Theme Id=\"Farm\" Owner=\"SCRAP\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Sheds\">" + Scatter + "</Slot></Theme>",
                "<Defaults Owner=\"OTHER\" Spacing=\"4\" /><Theme Id=\"Farm\" Mode=\"Extend\"><Slot Ref=\"Cars\">" + Scatter + "</Slot></Theme>");

            Assert.Empty(_log.Messages);
            ThemeDef farm = registry.Themes["Farm"];
            Assert.Equal("SCRAP", farm.Owner);
            Assert.Equal(new[] { "Sheds", "Cars" }, farm.Slots.Select(s => s.Ref));
            Assert.Equal(new[] { "A", "B" }, farm.Slots.Select(s => s.Mod));
            Assert.Equal(4f, farm.Slots[1].Spacing);
        }

        [Fact]
        public void InlineEntriesInTwoModsSlotsOfOneThemeDontMeet()
        {
            ContentRegistry registry = Merge("<Theme Id=\"Farm\"><Anchor Ref=\"Silo\" /><Slot><Entry Prefab=\"Shed\" />" + Scatter + "</Slot></Theme>",
                "<Theme Id=\"Farm\" Mode=\"Extend\"><Slot><Entry Prefab=\"Car\" />" + Scatter + "</Slot></Theme>");

            Assert.Empty(_log.Messages);
            var slots = registry.Themes["Farm"].Slots;
            Assert.Equal("A/Farm#theme-slot1", slots[0].Ref);
            Assert.Equal("B/Farm#theme-extension1-slot1", slots[1].Ref);
            Assert.Equal("Shed", registry.Pools[slots[0].Ref].Entries.Single().Ref);
            Assert.Equal("Car", registry.Pools[slots[1].Ref].Entries.Single().Ref);
        }

        [Fact]
        public void ExtendWithoutTargetIsSkippedWithAWarning()
        {
            ContentRegistry registry = Merge("<Structure Prefab=\"Hut\" />",
                "<Pool Id=\"Sheds\" Mode=\"Extend\"><Entry Prefab=\"Shed\" /></Pool><Theme Id=\"Farm\" Mode=\"Extend\"><Slot Ref=\"Sheds\">" + Scatter + "</Slot></Theme>"
                + "<Pool Id=\"Hut\" Mode=\"Extend\"><Entry Ref=\"Shed\" /></Pool>");

            Assert.Equal(0, _log.ErrorCount);
            Assert.Equal(3, _log.WarningCount);
            Assert.Contains("no mod defines a pool 'Sheds', so there is nothing to extend. The extension is skipped", _log.Messages.Select(m => m.Text));
            Assert.Contains("no mod defines a theme 'Farm', so there is nothing to extend. The extension is skipped", _log.Messages.Select(m => m.Text));
            Assert.Contains("'Hut' is a structure, not a pool, so there is nothing to extend. The extension is skipped", _log.Messages.Select(m => m.Text));
            Assert.Empty(registry.Pools);
            Assert.Empty(registry.Themes);
            // What the extending mod defined stays.
            Assert.True(registry.Structures.ContainsKey("Shed"));
        }

        [Fact]
        public void ExtendAppliesToTheReplacedDefinition()
        {
            // The extension is loaded before the replacement and still adds to it.
            ContentRegistry registry = Merge("<Pool Id=\"Sheds\"><Entry Ref=\"Old\" /></Pool>",
                "<Pool Id=\"Sheds\" Mode=\"Extend\"><Entry Ref=\"Extra\" /></Pool>",
                "<Pool Id=\"Sheds\"><Entry Ref=\"New\" /></Pool>");

            Assert.Equal("C", TestContent.OnlyWarning(_log).Mod);
            Assert.Equal("C", registry.Pools["Sheds"].Mod);
            Assert.Equal(new[] { "New", "Extra" }, registry.Pools["Sheds"].Entries.Select(e => e.Ref));
        }

        [Fact]
        public void InlineStructureSurvivesWhenItsPoolIsReplaced()
        {
            ContentRegistry registry = Merge("<Pool Id=\"Sheds\"><Entry Prefab=\"Shed1\" /></Pool>", "<Pool Id=\"Sheds\"><Entry Prefab=\"Shed2\" /></Pool>");

            Assert.Equal(new[] { "Shed1", "Shed2" }, registry.Structures.Keys.OrderBy(k => k));
            Assert.Equal("Shed2", registry.Pools["Sheds"].Entries.Single().Ref);
        }

        [Fact]
        public void PoolsOfAReplacedStructuresSlotsGoWithIt()
        {
            ContentRegistry registry = Merge(
                "<Structure Prefab=\"Hut\"><Slot><Entry Prefab=\"Barrel\" />" + Scatter + "</Slot></Structure>"
                + "<Theme Id=\"Farm\"><Anchor><Entry Prefab=\"Silo\" /></Anchor></Theme>",
                "<Structure Prefab=\"Hut\" /><Theme Id=\"Farm\"><Anchor Ref=\"Hut\" /></Theme>");

            Assert.Equal(2, _log.WarningCount);
            Assert.Empty(registry.Pools);
            Assert.Empty(registry.Structures["Hut"].Slots);
            // Structures written in those slots are structures in their own right.
            Assert.True(registry.Structures.ContainsKey("Barrel"));
            Assert.True(registry.Structures.ContainsKey("Silo"));
        }

        [Theory]
        [InlineData("<Structure Prefab=\"X\" />", "<Pool Id=\"X\"><Entry Ref=\"Y\" /></Pool>", "Pool", "mod 'A' has a structure of the same id")]
        [InlineData("<Pool Id=\"X\"><Entry Ref=\"Y\" /></Pool>", "<Structure Prefab=\"X\" />", "Structure", "mod 'A' has a pool of the same id")]
        public void StructureAndPoolWithTheSameIdAcrossModsIsAnError(string first, string second, string kind, string expected)
        {
            ContentRegistry registry = Merge(first, second);

            var message = TestContent.OnlyError(_log);
            Assert.Equal("B", message.Mod);
            Assert.Equal(kind, message.Kind);
            Assert.StartsWith(expected, message.Text);
            // The earlier mod's definition stays.
            Assert.Equal(kind == "Pool" ? 1 : 0, registry.Structures.Count);
            Assert.Equal(kind == "Pool" ? 0 : 1, registry.Pools.Count);
            Assert.Equal(1, registry.Disabled);
        }

        [Fact]
        public void AThemeMayShareAnIdWithAnotherModsPool()
        {
            ContentRegistry registry = Merge("<Pool Id=\"Farm\"><Entry Ref=\"Y\" /></Pool>", "<Theme Id=\"Farm\"><Anchor Ref=\"Farm\" /></Theme>");

            Assert.Empty(_log.Messages);
            Assert.Single(registry.Pools);
            Assert.Single(registry.Themes);
        }

        [Fact]
        public void TwoModsWithTheSameIdSecondIsSkipped()
        {
            ContentRegistry registry = MergeNamed(
                new KeyValuePair<string, string>("Scrap", "<Structure Prefab=\"Hut\" MaxSlope=\"1\" />"),
                new KeyValuePair<string, string>("Scrap", "<Structure Prefab=\"Hut\" MaxSlope=\"2\" /><Structure Prefab=\"Shed\" />"));

            var message = TestContent.OnlyError(_log);
            Assert.Equal("Mod", message.Kind);
            Assert.Equal("Scrap", message.Id);
            Assert.Contains("has the same manifest Id as the mod 'Scrap folder'", message.Text);
            Assert.Single(registry.Mods);
            Assert.Equal(1f, registry.Structures["Hut"].MaxSlope);
            Assert.False(registry.Structures.ContainsKey("Shed"));
        }

        [Fact]
        public void ExtendOfALootRuleSetIsNotPossible()
        {
            Merge("<LootRules Id=\"Basic\" />", "<LootRules Id=\"Basic\" Mode=\"Extend\" />");

            Assert.Equal(1, _log.ErrorCount);
            Assert.Contains(_log.Messages, m => m.Mod == "B" && m.Text == "unknown attribute 'Mode'" + UnknownNameScan.NotUsed);
        }

        [Fact]
        public void SummaryCountsWhatLoaded()
        {
            ContentRegistry registry = Merge(
                "<Structure Prefab=\"Hut\"><Slot><Entry Prefab=\"Barrel\" />" + Scatter + "</Slot></Structure><Structure Prefab=\"Bad\" MaxSlope=\"x\" />"
                + "<Pool Id=\"Sheds\"><Entry Prefab=\"Shed\" /></Pool><Theme Id=\"Farm\"><Anchor Ref=\"Sheds\" /></Theme>"
                + "<LootRules Id=\"Basic\" /><LootRules Id=\"Rich\" /><DatapadSet Id=\"Stories\" /><ProcessingRules Id=\"Strip\" />",
                "<Structure Prefab=\"Hut\" />");

            // The pool made for the slot's entries is not counted: no author wrote a pool there.
            Assert.Equal("Scrapyard content: 2 mods, 3 structures, 1 pool, 1 theme, 2 loot rule sets, 1 datapad set, 1 processing rule set; 1 error, 1 warning, 1 disabled",
                registry.Summary);
        }

        [Fact]
        public void EmptySummary()
        {
            Assert.Equal("Scrapyard content: 0 mods, 0 structures, 0 pools, 0 themes, 0 loot rule sets, 0 datapad sets, 0 processing rule sets; 0 errors, 0 warnings, 0 disabled",
                RegistryMerger.Merge(new List<ModContent>(), _log).Summary);
        }
    }
}
