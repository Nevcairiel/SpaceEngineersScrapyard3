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
        public void OneModsDefinitionsAreAllThereUnderTheirKeys()
        {
            ContentRegistry registry = Merge("<Structure Prefab=\"Hut\" /><Pool Id=\"Sheds\"><Entry Prefab=\"Shed\" /></Pool><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Sheds\" /></Theme>"
                + "<LootRules Id=\"Basic\" /><DatapadSet Id=\"Stories\" /><ProcessingRules Id=\"Strip\" />");

            Assert.Empty(_log.Messages);
            Assert.Equal(new[] { "A/Hut", "A/Shed" }, registry.Structures.Keys.OrderBy(k => k));
            Assert.Equal("A/Sheds", registry.Pools.Keys.Single());
            // The definition keeps the id as written; references are keys.
            Assert.Equal("Sheds", registry.Pools["A/Sheds"].Id);
            Assert.Equal("A/Sheds", registry.Themes["A/Farm"].Anchor.Ref);
            Assert.Equal("A/Shed", registry.Pools["A/Sheds"].Entries.Single().Ref);
            Assert.Equal("A/Basic", registry.LootRuleSets.Keys.Single());
            Assert.Equal("A/Stories", registry.DatapadSets.Keys.Single());
            Assert.Equal("A/Strip", registry.ProcessingRuleSets.Keys.Single());
            Assert.Same(_log, registry.Log);
        }

        [Theory]
        [InlineData("<Structure Prefab=\"X\" />")]
        [InlineData("<Pool Id=\"X\"><Entry Ref=\"Y\" /></Pool>")]
        [InlineData("<Theme Id=\"X\" Owner=\"SPRT\"><Anchor Ref=\"Y\" /></Theme>")]
        [InlineData("<LootRules Id=\"X\" />")]
        [InlineData("<DatapadSet Id=\"X\" />")]
        [InlineData("<ProcessingRules Id=\"X\" />")]
        public void TwoModsMayUseTheSameId(string xml)
        {
            // Ids are local to a mod: each has its own X.
            ContentRegistry registry = Merge(xml, xml);

            Assert.Empty(_log.Messages);
            var keys = registry.Structures.Keys.Concat(registry.Pools.Keys).Concat(registry.Themes.Keys)
                .Concat(registry.LootRuleSets.Keys).Concat(registry.DatapadSets.Keys).Concat(registry.ProcessingRuleSets.Keys);
            Assert.Equal(new[] { "A/X", "B/X" }, keys.OrderBy(k => k));
            Assert.Equal(0, registry.Disabled);
        }

        [Theory]
        [InlineData("<Structure Prefab=\"X\" />", "<Pool Id=\"X\"><Entry Ref=\"Y\" /></Pool>")]
        [InlineData("<Pool Id=\"X\"><Entry Ref=\"Y\" /></Pool>", "<Structure Prefab=\"X\" />")]
        public void AStructureAndAPoolOfTwoModsMayShareAnId(string first, string second)
        {
            ContentRegistry registry = Merge(first, second);

            Assert.Empty(_log.Messages);
            Assert.Single(registry.Structures);
            Assert.Single(registry.Pools);
        }

        [Fact]
        public void AReferenceWithoutAModIdMeansTheModsOwn()
        {
            ContentRegistry registry = Merge("<Structure Prefab=\"Shed\" MaxSlope=\"1\" />",
                "<Structure Prefab=\"Shed\" MaxSlope=\"2\" /><Pool Id=\"P\"><Entry Ref=\"Shed\" /><Entry Ref=\"A/Shed\" /><Entry Ref=\"B/Shed\" /></Pool>");

            Assert.Equal(new[] { "B/Shed", "A/Shed", "B/Shed" }, registry.Pools["B/P"].Entries.Select(e => e.Ref));
        }

        [Fact]
        public void ExtendAppendsEntriesToAPool()
        {
            ContentRegistry registry = Merge("<Pool Id=\"Sheds\" NothingWeight=\"2\"><Entry Prefab=\"Shed1\" /></Pool>",
                "<Pool Id=\"A/Sheds\" Mode=\"Extend\"><Entry Prefab=\"Shed2\" Weight=\"3\" /><Entry Ref=\"A/Shed1\" /></Pool>");

            Assert.Empty(_log.Messages);
            PoolDef pool = registry.Pools["A/Sheds"];
            Assert.Equal("A", pool.Mod);
            Assert.Equal(2f, pool.NothingWeight);
            Assert.Equal(new[] { "A/Shed1", "B/Shed2", "A/Shed1" }, pool.Entries.Select(e => e.Ref));
            Assert.Equal(3f, pool.Entries[1].Weight);
            Assert.Equal("B", registry.Structures["B/Shed2"].Mod);
            Assert.Single(registry.Pools);
        }

        [Fact]
        public void ExtendedEntriesBelongToTheExtendingMod()
        {
            ContentRegistry registry = Merge(
                "<StructureProfile Id=\"Building\" MaxSlope=\"8\" /><Pool Id=\"Sheds\" Profile=\"Building\"><Entry Prefab=\"Shed1\" /></Pool>",
                "<Defaults MaxSlope=\"25\" /><Pool Id=\"A/Sheds\" Mode=\"Extend\"><Entry Prefab=\"Shed2\" /></Pool>");

            Assert.Empty(_log.Messages);
            Assert.Equal(new[] { "A", "B" }, registry.Pools["A/Sheds"].Entries.Select(e => e.Mod));
            Assert.Equal(8f, registry.Structures["A/Shed1"].MaxSlope);
            // The extending mod's defaults apply, and the target pool's profile doesn't.
            Assert.Equal(25f, registry.Structures["B/Shed2"].MaxSlope);
        }

        [Fact]
        public void ExtendAppendsSlotsToATheme()
        {
            ContentRegistry registry = Merge("<Theme Id=\"Farm\" Owner=\"SCRAP\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Sheds\">" + Scatter + "</Slot></Theme>",
                "<Defaults Owner=\"OTHER\" Spacing=\"4\" /><Theme Id=\"A/Farm\" Mode=\"Extend\"><Slot Ref=\"Cars\">" + Scatter + "</Slot></Theme>");

            Assert.Empty(_log.Messages);
            ThemeDef farm = registry.Themes["A/Farm"];
            Assert.Equal("SCRAP", farm.Owner);
            // What the extension refers to is the extending mod's, unless it says otherwise.
            Assert.Equal(new[] { "A/Sheds", "B/Cars" }, farm.Slots.Select(s => s.Ref));
            Assert.Equal(new[] { "A", "B" }, farm.Slots.Select(s => s.Mod));
            Assert.Equal(4f, farm.Slots[1].Spacing);
        }

        [Fact]
        public void InlineEntriesInTwoModsSlotsOfOneThemeDontMeet()
        {
            ContentRegistry registry = Merge("<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /><Slot><Entry Prefab=\"Shed\" />" + Scatter + "</Slot></Theme>",
                "<Theme Id=\"A/Farm\" Mode=\"Extend\"><Slot><Entry Prefab=\"Car\" />" + Scatter + "</Slot></Theme>");

            Assert.Empty(_log.Messages);
            var slots = registry.Themes["A/Farm"].Slots;
            Assert.Equal("A/Farm/#theme-slot1", slots[0].Ref);
            Assert.Equal("B/A/Farm/#theme-extension1-slot1", slots[1].Ref);
            Assert.Equal("A/Shed", registry.Pools[slots[0].Ref].Entries.Single().Ref);
            Assert.Equal("B/Car", registry.Pools[slots[1].Ref].Entries.Single().Ref);
        }

        [Fact]
        public void AModMayExtendItsOwnPoolWithoutNamingItself()
        {
            ContentRegistry registry = Merge("<Pool Id=\"Sheds\"><Entry Ref=\"One\" /></Pool><Pool Id=\"Sheds\" Mode=\"Extend\"><Entry Ref=\"Two\" /></Pool>"
                + "<Pool Id=\"A/Sheds\" Mode=\"Extend\"><Entry Ref=\"Three\" /></Pool>");

            Assert.Empty(_log.Messages);
            Assert.Equal(new[] { "A/One", "A/Two", "A/Three" }, registry.Pools["A/Sheds"].Entries.Select(e => e.Ref));
        }

        [Fact]
        public void ExtendWithoutTargetIsSkippedWithAWarning()
        {
            ContentRegistry registry = Merge("<Structure Prefab=\"Hut\" /><Pool Id=\"Bad\" NothingWeight=\"x\"><Entry Ref=\"Hut\" /></Pool>",
                "<Pool Id=\"A/Sheds\" Mode=\"Extend\"><Entry Prefab=\"Shed\" /></Pool><Theme Id=\"Farm\" Mode=\"Extend\"><Slot Ref=\"Sheds\">" + Scatter + "</Slot></Theme>"
                + "<Pool Id=\"A/Hut\" Mode=\"Extend\"><Entry Ref=\"Shed\" /></Pool><Pool Id=\"Nope/Sheds\" Mode=\"Extend\"><Entry Ref=\"Shed\" /></Pool>"
                + "<Pool Id=\"A/Bad\" Mode=\"Extend\"><Entry Ref=\"Shed\" /></Pool>");

            Assert.Equal(1, _log.ErrorCount);
            var warnings = _log.Messages.Where(m => m.Severity == ContentSeverity.Warning).ToList();
            Assert.All(warnings, m => Assert.Equal("B", m.Mod));
            Assert.Equal(new[]
            {
                "mod 'A' has no pool 'Sheds', so there is nothing to extend. The extension is skipped",
                "'A/Hut' is a structure, not a pool, so there is nothing to extend. The extension is skipped",
                "no loaded mod has the id 'Nope', so there is nothing to extend. The extension is skipped",
                "the pool 'Bad' of mod 'A' has an error of its own and is not used, so there is nothing to extend. The extension is skipped",
                "this mod has no theme 'Farm', so there is nothing to extend. The extension is skipped",
            }, warnings.Select(m => m.Text));
            // The message names the target as the author wrote it.
            Assert.Equal(new[] { "A/Sheds", "A/Hut", "Nope/Sheds", "A/Bad", "Farm" }, warnings.Select(m => m.Id));
            Assert.Empty(registry.Pools);
            Assert.Empty(registry.Themes);
            // What the extending mod defined stays.
            Assert.True(registry.Structures.ContainsKey("B/Shed"));
        }

        [Fact]
        public void AnExtensionThatLeavesOutTheModIdIsToldWhichModHasThePool()
        {
            // Without a mod id the extension means this mod's own pool.
            ContentRegistry registry = Merge("<Pool Id=\"Sheds\"><Entry Ref=\"One\" /></Pool>", "<Pool Id=\"Sheds\" Mode=\"Extend\"><Entry Ref=\"Two\" /></Pool>");

            Assert.Equal("this mod has no pool 'Sheds' (mod 'A' has one of that id; to mean that one, write Id=\"A/Sheds\"), so there is nothing to extend. The extension is skipped",
                TestContent.OnlyWarning(_log).Text);
            Assert.Single(registry.Pools["A/Sheds"].Entries);
        }

        [Fact]
        public void AnExtensionLoadedBeforeItsTargetStillApplies()
        {
            ContentRegistry registry = Merge("<Pool Id=\"B/Sheds\" Mode=\"Extend\"><Entry Ref=\"Extra\" /></Pool>",
                "<Pool Id=\"Sheds\"><Entry Ref=\"New\" /></Pool>");

            Assert.Empty(_log.Messages);
            Assert.Equal(new[] { "B/New", "A/Extra" }, registry.Pools["B/Sheds"].Entries.Select(e => e.Ref));
        }

        [Fact]
        public void SlotPoolsOfAStructureThatIsNotUsedDontGetIn()
        {
            ContentRegistry registry = Merge(
                "<Structure Prefab=\"Hut\" MaxSlope=\"x\"><Slot><Entry Prefab=\"Barrel\" />" + Scatter + "</Slot></Structure>"
                + "<Theme Id=\"Farm\" Owner=\"SPRT\" Weight=\"x\"><Anchor><Entry Prefab=\"Silo\" /></Anchor></Theme>");

            Assert.Equal(2, _log.ErrorCount);
            Assert.Empty(registry.Pools);
            // Structures written in those slots are structures in their own right.
            Assert.Equal(new[] { "A/Barrel", "A/Silo" }, registry.Structures.Keys.OrderBy(k => k));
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
            Assert.Equal(1f, registry.Structures["Scrap/Hut"].MaxSlope);
            Assert.False(registry.Structures.ContainsKey("Scrap/Shed"));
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
                + "<Pool Id=\"Sheds\"><Entry Prefab=\"Shed\" /></Pool><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Sheds\" /></Theme>"
                + "<LootRules Id=\"Basic\" /><LootRules Id=\"Rich\" /><DatapadSet Id=\"Stories\" /><ProcessingRules Id=\"Strip\" />",
                "<Structure Prefab=\"Hut\" />");

            // The pool made for the slot's entries is not counted: no author wrote a pool there.
            Assert.Equal("Scrapyard content: 2 mods, 4 structures, 1 pool, 1 theme, 2 loot rule sets, 1 datapad set, 1 processing rule set; 1 error, 0 warnings, 1 disabled",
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
