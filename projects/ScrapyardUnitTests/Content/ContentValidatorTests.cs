using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    public class ContentValidatorTests : PipelineTestBase
    {
        private ContentMessage OnlyError()
        {
            return Assert.Single(Errors);
        }

        // A theme "Farm" whose anchor is the given pool or structure.
        private static string Farm(string anchorRef, string slots = "")
        {
            return "<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"" + anchorRef + "\" />" + slots + "</Theme>";
        }

        [Fact]
        public void GoodContentGivesNoMessages()
        {
            ContentRegistry registry = Load(
                "<Defaults Loot=\"Basic\" Processing=\"Strip\" /><StructureProfile Id=\"Building\" MaxSlope=\"8\" /><SlotProfile Id=\"Near\">" + Scatter + "</SlotProfile>"
                + "<Structure Prefab=\"Silo\" Profile=\"Building\"><Slot Ref=\"Cars\" Profile=\"Near\" /></Structure>"
                + "<Pool Id=\"Cars\" NothingWeight=\"1\"><Entry Prefab=\"Car\" /></Pool>"
                + Farm("Silo", "<Slot Required=\"true\"><Entry Prefab=\"Shed\" />" + Scatter + "</Slot>")
                + "<LootRules Id=\"Basic\"><Rule Container=\"C\" Count=\"1\"><Block Type=\"CargoContainer\" /><Datapads From=\"Stories\" /></Rule></LootRules>"
                + "<DatapadSet Id=\"Stories\"><Datapad Title=\"T\">Text</Datapad></DatapadSet><ProcessingRules Id=\"Strip\"><RemoveBlocks Type=\"Beacon\" /></ProcessingRules>");

            Assert.Empty(Log.Messages);
            Assert.Equal(0, registry.Disabled);
            Assert.Equal(3, registry.Structures.Count);
        }

        // --- references ---------------------------------------------------------------

        [Fact]
        public void MissingPoolOrStructureRefIsDroppedWithAnError()
        {
            ContentRegistry registry = Load("<Structure Prefab=\"Silo\"><Slot Ref=\"Gone1\">" + Scatter + "</Slot></Structure>"
                + "<Pool Id=\"Sheds\"><Entry Ref=\"Gone2\" /><Entry Ref=\"Silo\" /></Pool>" + Farm("Sheds", "<Slot Ref=\"Gone3\">" + Scatter + "</Slot>"));

            Assert.Equal(3, Errors.Count);
            Assert.Contains(Errors, m => m.Kind == "Structure" && m.Id == "Silo" && m.Text == "the slot for 'Gone1' is dropped: no structure or pool has the id 'Gone1'");
            Assert.Contains(Errors, m => m.Kind == "Pool" && m.Id == "Sheds" && m.Text == "entry 'Gone2' is dropped: no structure or pool has the id 'Gone2'");
            Assert.Contains(Errors, m => m.Kind == "Theme" && m.Id == "Farm" && m.Text == "the slot for 'Gone3' is dropped: no structure or pool has the id 'Gone3'");
            Assert.Empty(registry.Structures["A/Silo"].Slots);
            Assert.Equal("A/Silo", registry.Pools["A/Sheds"].Entries.Single().Ref);
            Assert.Empty(registry.Themes["A/Farm"].Slots);
            Assert.Equal(0, registry.Disabled);
        }

        [Fact]
        public void ARefToARejectedDefinitionSaysSo()
        {
            Load("<Structure Prefab=\"Bad\" MaxSlope=\"x\" /><Structure Prefab=\"Silo\" /><Pool Id=\"Sheds\"><Entry Ref=\"Bad\" /><Entry Ref=\"Silo\" /></Pool>" + Farm("Sheds"));

            Assert.Equal(2, Errors.Count);
            Assert.Equal("entry 'Bad' is dropped: 'Bad' has an error of its own and is not used", Errors[1].Text);
        }

        [Fact]
        public void ThemeWhoseAnchorIsGoneIsDisabled()
        {
            ContentRegistry registry = Load(Farm("Gone"));

            Assert.StartsWith("the anchor can't be placed: no structure or pool has the id 'Gone'. A theme can't do without its anchor", OnlyError().Text);
            Assert.Empty(registry.Themes);
            Assert.Equal(1, registry.Disabled);
        }

        [Fact]
        public void ThemeWhoseRequiredSlotIsGoneIsDisabled()
        {
            ContentRegistry registry = Load("<Structure Prefab=\"Silo\" />" + Farm("Silo", "<Slot Ref=\"Gone\" Required=\"true\">" + Scatter + "</Slot>")
                + "<Structure Prefab=\"Yard\"><Slot Ref=\"Gone\" Required=\"true\">" + Scatter + "</Slot></Structure><Theme Id=\"Yards\" Owner=\"SPRT\"><Anchor Ref=\"Yard\" /></Theme>");

            Assert.Contains(Errors, m => m.Id == "Farm" && m.Text.StartsWith("the Required slot for 'Gone' can't be placed") && m.Text.EndsWith("So this theme is not used either"));
            Assert.Contains(Errors, m => m.Id == "Yard" && m.Text.EndsWith("So this structure is not used either"));
            // The theme that needs the structure goes too.
            Assert.Contains(Errors, m => m.Id == "Yards" && m.Text.Contains("the anchor can't be placed: 'Yard' is not used (see its error)"));
            Assert.Empty(registry.Themes);
            Assert.False(registry.Structures.ContainsKey("A/Yard"));
            Assert.Equal(3, registry.Disabled);
        }

        [Fact]
        public void OptionalSlotWhoseRefIsGoneIsDroppedAndTheThemeStays()
        {
            ContentRegistry registry = Load("<Structure Prefab=\"Silo\" />" + Farm("Silo", "<Slot Ref=\"Gone\">" + Scatter + "</Slot><Slot Ref=\"Silo\">" + Scatter + "</Slot>"));

            OnlyError();
            Assert.Equal("A/Silo", registry.Themes["A/Farm"].Slots.Single().Ref);
        }

        [Fact]
        public void MissingLootProcessingOrDatapadSetIsAnError()
        {
            ContentRegistry registry = Load(
                "<Structure Prefab=\"Silo\" Loot=\"NoLoot\" /><Structure Prefab=\"Shed\" Processing=\"Strip, NoRules\" /><Structure Prefab=\"Hut\" />"
                + "<Pool Id=\"All\"><Entry Ref=\"Silo\" /><Entry Ref=\"Shed\" /><Entry Ref=\"Hut\" /></Pool>"
                + Farm("All") + "<Theme Id=\"Ruin\" Owner=\"SPRT\" Loot=\"NoThemeLoot\"><Anchor Ref=\"All\" /></Theme>"
                + "<ProcessingRules Id=\"Strip\"><RemoveBlocks Type=\"Beacon\" /></ProcessingRules>"
                + "<LootRules Id=\"Basic\"><Rule Container=\"C\" Count=\"1\"><Block Type=\"X\" /><Datapads From=\"NoStories\" /></Rule></LootRules>"
                + "<Theme Id=\"Looted\" Owner=\"SPRT\" Loot=\"Basic\"><Anchor Ref=\"All\" /></Theme>");

            // Each at the item that writes the name.
            Assert.Contains(Errors, m => m.Kind == "Structure" && m.Id == "Silo" && m.Text == "Loot names 'NoLoot': no loot rule set has the id 'NoLoot'. It gets no loot from it");
            Assert.Contains(Errors, m => m.Kind == "Structure" && m.Id == "Shed" && m.Text.StartsWith("Processing names 'NoRules': no processing rule set has the id 'NoRules'. Without it"));
            Assert.Contains(Errors, m => m.Kind == "Theme" && m.Id == "Ruin" && m.Text == "Loot names 'NoThemeLoot': no loot rule set has the id 'NoThemeLoot'. It gets no loot from it");
            Assert.Contains(Errors, m => m.Kind == "LootRules" && m.Id == "Basic"
                && m.Text == "rule 1: <Datapads> From=\"NoStories\": no datapad set has the id 'NoStories'. The rule drops no datapads");
            // Not one more for the pool entry of the structure that is not used.
            Assert.Equal(4, Errors.Count);

            // What names a missing loot set stays and has no loot; a missing processing set costs the structure.
            Assert.Equal(new[] { "A/Hut", "A/Silo" }, registry.Structures.Keys.OrderBy(k => k));
            Assert.Equal("", registry.Structures["A/Silo"].Loot);
            Assert.Equal(new[] { "A/Farm", "A/Looted", "A/Ruin" }, registry.Themes.Keys.OrderBy(k => k));
            Assert.Null(registry.Themes["A/Ruin"].Loot);
            Assert.Equal(new[] { "A/Silo", "A/Hut" }, registry.Pools["A/All"].Entries.Select(e => e.Ref));
            // The rule keeps its loot.
            LootRule rule = registry.LootRuleSets["A/Basic"].Rules.Single();
            Assert.Null(rule.Datapads);
            Assert.Equal("C", rule.Container);
            Assert.Equal(1, registry.Disabled);
        }

        [Fact]
        public void AWrongModDefaultIsReportedOnceAndNotPerStructure()
        {
            string structures = string.Concat(Enumerable.Range(1, 8).Select(i => "<Structure Prefab=\"S" + i + "\" />"));
            ContentRegistry registry = Load("<Defaults Processing=\"Stirp\" />" + structures + "<Structure Prefab=\"Own\" Processing=\"\" />"
                + "<Pool Id=\"P\"><Entry Ref=\"S1\" /><Entry Ref=\"S7\" /><Entry Ref=\"Own\" /></Pool>" + Farm("P"));

            // Said once, at the Defaults: not per structure and not per pool entry.
            var message = OnlyError();
            Assert.Equal("Defaults", message.Kind);
            Assert.Equal(ContentFileReader.ManifestPath, message.File);
            Assert.Equal("Processing names 'Stirp': no processing rule set has the id 'Stirp'. "
                + "structure 'S1', structure 'S2', structure 'S3', structure 'S4', structure 'S5' and 3 more take it from here and are not used, "
                + "and neither are the pool entries for them", message.Text);
            Assert.Equal("A/Own", registry.Structures.Keys.Single());
            Assert.Equal("A/Own", registry.Pools["A/P"].Entries.Single().Ref);
            Assert.Equal(8, registry.Disabled);
        }

        // --- cycles -------------------------------------------------------------------

        [Fact]
        public void ReferenceCycleIsAnError()
        {
            ContentRegistry registry = Load(
                "<Pool Id=\"P1\"><Entry Ref=\"P2\" /><Entry Prefab=\"Shed\" /></Pool><Pool Id=\"P2\"><Entry Ref=\"P1\" /></Pool>"
                + "<Structure Prefab=\"Hangar\"><Slot Ref=\"Inside\">" + Scatter + "</Slot></Structure><Pool Id=\"Inside\"><Entry Ref=\"Hangar\" /><Entry Ref=\"Shed\" /></Pool>"
                + "<Pool Id=\"Self\"><Entry Ref=\"Self\" /><Entry Ref=\"Shed\" /></Pool>"
                + "<Pool Id=\"Fine\"><Entry Ref=\"Shed\" /></Pool>" + Farm("Fine"));

            Assert.Equal(5, Errors.Count);
            Assert.Contains(Errors, m => m.Id == "P1" && m.Text.StartsWith("is part of a reference cycle ('P1', 'P2')"));
            Assert.Contains(Errors, m => m.Id == "P2" && m.Text.StartsWith("is part of a reference cycle ('P1', 'P2')"));
            Assert.Contains(Errors, m => m.Kind == "Structure" && m.Id == "Hangar" && m.Text.StartsWith("is part of a reference cycle ('Hangar', 'Inside')"));
            Assert.Contains(Errors, m => m.Kind == "Pool" && m.Id == "Inside");
            Assert.Contains(Errors, m => m.Id == "Self" && m.Text.StartsWith("is part of a reference cycle ('Self')"));
            Assert.Equal("A/Fine", registry.Pools.Keys.Single());
            Assert.Equal("A/Shed", registry.Structures.Keys.Single());
            Assert.Equal(5, registry.Disabled);
        }

        [Fact]
        public void CycleThroughASlotsOwnEntriesIsFound()
        {
            ContentRegistry registry = Load("<Structure Prefab=\"Hangar\"><Slot><Entry Ref=\"Hangar\" />" + Scatter + "</Slot></Structure>" + Farm("Hangar"));

            Assert.Equal(2, Errors.Count);
            Assert.StartsWith("is part of a reference cycle ('Hangar')", Errors[0].Text);
            Assert.Empty(registry.Structures);
            Assert.Empty(registry.Pools);
            Assert.Empty(registry.Themes);
        }

        [Fact]
        public void SharedPiecesAreNotACycle()
        {
            Load("<Structure Prefab=\"Car\" /><Pool Id=\"Cars\"><Entry Ref=\"Car\" /></Pool>"
                + "<Structure Prefab=\"Shed\"><Slot Ref=\"Cars\">" + Scatter + "</Slot></Structure><Structure Prefab=\"Silo\"><Slot Ref=\"Cars\">" + Scatter + "</Slot><Slot Ref=\"Shed\">" + Scatter + "</Slot></Structure>"
                + Farm("Silo", "<Slot Ref=\"Cars\">" + Scatter + "</Slot>"));

            Assert.Empty(Log.Messages);
        }

        // --- pools --------------------------------------------------------------------

        [Theory]
        [InlineData("<Pool Id=\"P\"><Entry Ref=\"Shed\" Weight=\"0\" /></Pool>", "has no entry with a Weight above 0")]
        [InlineData("<Pool Id=\"P\" NothingWeight=\"5\"><Entry Ref=\"Shed\" Weight=\"0\" /></Pool>", "has no entry with a Weight above 0")]
        [InlineData("<Pool Id=\"P\" />", "has no entries")]
        public void PoolWithNoEntryAboveZeroWeightIsDisabled(string pool, string expected)
        {
            ContentRegistry registry = Load("<Structure Prefab=\"Shed\" /><Structure Prefab=\"Silo\" />" + pool + Farm("Silo", "<Slot Ref=\"P\">" + Scatter + "</Slot><Slot Ref=\"Shed\">" + Scatter + "</Slot>"));

            Assert.Equal(2, Errors.Count);
            Assert.Equal(expected + ", so it can never give a piece. It is not used", Errors[0].Text);
            Assert.Equal("the slot for 'P' is dropped: 'P' is not used (see its error)", Errors[1].Text);
            Assert.Empty(registry.Pools);
            Assert.Single(registry.Themes);
        }

        [Fact]
        public void PoolLeftEmptyIsDisabled()
        {
            ContentRegistry registry = Load("<Pool Id=\"P\"><Entry Ref=\"Gone\" /></Pool>" + Farm("P"));

            Assert.Equal(3, Errors.Count);
            Assert.Contains(Errors, m => m.Id == "P" && m.Text.StartsWith("none of its entries can be used"));
            Assert.Empty(registry.Pools);
            Assert.Empty(registry.Themes);
        }

        [Fact]
        public void APoolHasToWorkWithoutWhatOtherModsAddToIt()
        {
            // Whether A's content works must not depend on which other mods are loaded.
            ContentRegistry registry = Load("<Pool Id=\"Sheds\" />" + Farm("Sheds"), "<Pool Id=\"A/Sheds\" Mode=\"Extend\"><Entry Prefab=\"Shed\" /></Pool>");

            Assert.Contains(Errors, m => m.Mod == "A" && m.Id == "Sheds"
                && m.Text == "has no entries, so it can never give a piece. It is not used; what other mods add to it doesn't count, a pool has to work on its own");
            Assert.Contains(Warnings, m => m.Mod == "B" && m.Text == "this mod's extension is skipped: the pool of mod 'A' it adds to is not used (see its error)");
            Assert.False(registry.Pools.ContainsKey("A/Sheds"));
            Assert.Empty(registry.Themes);
        }

        [Fact]
        public void WhatAModAddsToItsOwnPoolCountsAsWrittenInIt()
        {
            ContentRegistry registry = Load("<Pool Id=\"Sheds\" /><Pool Id=\"Sheds\" Mode=\"Extend\"><Entry Prefab=\"Shed\" /></Pool>" + Farm("Sheds"));

            Assert.Empty(Log.Messages);
            Assert.Single(registry.Pools["A/Sheds"].Entries);
        }

        [Fact]
        public void ASlotWhoseOwnEntriesAreAllGoneIsDropped()
        {
            ContentRegistry registry = Load("<Structure Prefab=\"Silo\" />" + Farm("Silo", "<Slot><Entry Ref=\"Gone\" />" + Scatter + "</Slot>"));

            // Said at the slot's owner; the pool made for the slot is not named.
            Assert.Equal(2, Errors.Count);
            Assert.All(Errors, m => Assert.Equal("Farm", m.Id));
            Assert.Equal("slot 1: entry 'Gone' is dropped: no structure or pool has the id 'Gone'", Errors[0].Text);
            Assert.Equal("the slot for its own entries (slot 1) is dropped: none of its entries can be used", Errors[1].Text);
            Assert.Empty(registry.Themes["A/Farm"].Slots);
            Assert.Empty(registry.Pools);
            Assert.Equal(0, registry.Disabled);
        }

        [Fact]
        public void DisablingCascadesToADependentTheme()
        {
            ContentRegistry registry = Load("<Pool Id=\"Anchors\"><Entry Prefab=\"Silo\" Processing=\"NoRules\" /></Pool>" + Farm("Anchors"));

            Assert.Equal(3, Errors.Count);
            Assert.Equal("Structure", Errors[0].Kind);
            Assert.Equal("Processing names 'NoRules': no processing rule set has the id 'NoRules'. Without it the piece would keep blocks or items it is meant to lose, so the structure is not used, and neither is a pool entry for it",
                Errors[0].Text);
            Assert.StartsWith("none of its entries can be used, so it can never give a piece", Errors[1].Text);
            Assert.StartsWith("the anchor can't be placed: 'Anchors' is not used (see its error)", Errors[2].Text);
            Assert.Empty(registry.Structures);
            Assert.Empty(registry.Pools);
            Assert.Empty(registry.Themes);
        }

        // --- anchors ------------------------------------------------------------------

        [Fact]
        public void NothingWeightOnAnAnchorsPoolIsAnError()
        {
            ContentRegistry registry = Load("<Pool Id=\"Anchors\" NothingWeight=\"1\"><Entry Prefab=\"Silo\" /></Pool>" + Farm("Anchors")
                + "<Pool Id=\"Outer\"><Entry Ref=\"Anchors\" /></Pool><Theme Id=\"Nested\" Owner=\"SPRT\"><Anchor Ref=\"Outer\" /></Theme>");

            Assert.Equal(2, Errors.Count);
            Assert.All(Errors, m => Assert.StartsWith("the anchor draws from pool 'Anchors', which has a NothingWeight", m.Text));
            Assert.Empty(registry.Themes);
            Assert.Equal(2, registry.Pools.Count);
        }

        [Fact]
        public void NothingWeightOnAnAnchorLinesPoolIsFine()
        {
            ContentRegistry registry = Load("<Pool Id=\"Tracks\" NothingWeight=\"1\"><Entry Prefab=\"Track\" /></Pool>"
                + "<Theme Id=\"Rail\" Owner=\"SPRT\"><Anchor Ref=\"Tracks\" Count=\"5-10\"><Line /></Anchor></Theme>");

            Assert.Empty(Log.Messages);
            Assert.Single(registry.Themes);
        }

        [Fact]
        public void NothingWeightOnAnOrdinarySlotsPoolIsFine()
        {
            Load("<Structure Prefab=\"Silo\" /><Pool Id=\"Sheds\" NothingWeight=\"10\"><Entry Prefab=\"Shed\" /></Pool>" + Farm("Silo", "<Slot Ref=\"Sheds\">" + Scatter + "</Slot>"));

            Assert.Empty(Log.Messages);
        }

        // --- conditions ---------------------------------------------------------------

        [Fact]
        public void EntryConditionsThatCanNeverHoldAreAWarning()
        {
            ContentRegistry registry = Load(
                "<Pool Id=\"Plants\">"
                + "<Entry Prefab=\"Cactus\"><Conditions><Planets Allowed=\"Mars\" /></Conditions></Entry>"
                + "<Entry Prefab=\"Fern\"><Conditions><Planets Blocked=\"EarthLike\" /></Conditions></Entry>"
                + "<Entry Prefab=\"Lichen\"><Conditions><Atmosphere>Forbidden</Atmosphere></Conditions></Entry>"
                + "<Entry Prefab=\"Tree\"><Conditions><Planets Allowed=\"EarthLike, Alien\" /></Conditions></Entry>"
                + "<Entry Prefab=\"Rock\" /></Pool>"
                + "<Structure Prefab=\"Silo\"><Slot Ref=\"Plants\">" + Scatter + "</Slot></Structure>"
                + "<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /><Conditions><Atmosphere>Required</Atmosphere><Planets Allowed=\"EarthLike\" /></Conditions></Theme>");

            Assert.Empty(Errors);
            Assert.Equal(3, Warnings.Count);
            Assert.All(Warnings, m => Assert.Equal("Plants", m.Id));
            Assert.Contains(Warnings, m => m.Text == "entry 'Cactus': its conditions can't hold together with those of any theme that uses this pool (Farm), so it is never picked");
            Assert.Contains(Warnings, m => m.Text.StartsWith("entry 'Fern'"));
            Assert.Contains(Warnings, m => m.Text.StartsWith("entry 'Lichen'"));
            // Warnings never take anything out.
            Assert.Equal(5, registry.Pools["A/Plants"].Entries.Count);
        }

        [Fact]
        public void AnEntryOneOfItsThemesCanUseIsFine()
        {
            Load("<Pool Id=\"Plants\"><Entry Prefab=\"Cactus\"><Conditions><Planets Allowed=\"Mars\" /></Conditions></Entry><Entry Prefab=\"Rock\" /></Pool>"
                + "<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Rock\" /><Slot Ref=\"Plants\">" + Scatter + "</Slot><Conditions><Planets Allowed=\"EarthLike\" /></Conditions></Theme>"
                + "<Theme Id=\"Camp\" Owner=\"SPRT\"><Anchor Ref=\"Rock\" /><Slot Ref=\"Plants\">" + Scatter + "</Slot><Conditions><Planets Blocked=\"Pertam\" /></Conditions></Theme>");

            Assert.Empty(Log.Messages);
        }

        [Fact]
        public void ConditionsThatBlockEveryPlanetTheyAllowAreAWarning()
        {
            ContentRegistry registry = Load("<Structure Prefab=\"Silo\" />"
                + "<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Silo\">" + Scatter + "<Conditions><Planets Allowed=\"Mars\" Blocked=\"Mars\" /></Conditions></Slot>"
                + "<Conditions><Planets Allowed=\"A, B\" Blocked=\"B, A\" /></Conditions></Theme>");

            Assert.Empty(Errors);
            // The builder already warns about each planet that is both allowed and blocked.
            Assert.Contains(Warnings, m => m.Text == "every planet it allows is also blocked (A, B), so the theme never appears");
            Assert.Contains(Warnings, m => m.Text == "the slot for 'Silo': every planet it allows is also blocked (Mars), so it is never used");
            Assert.Single(registry.Themes);
        }

        [Fact]
        public void AnAnchorThatBlocksEveryPlanetItAllowsIsAWarningAboutTheTheme()
        {
            Load("<Structure Prefab=\"Silo\" />"
                + "<Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"Silo\"><Conditions><Planets Allowed=\"A\" Blocked=\"A\" /></Conditions></Anchor></Theme>");

            Assert.Empty(Errors);
            Assert.Contains(Warnings, m => m.Text == "the anchor, 'Silo': every planet it allows is also blocked (A), so the theme never appears");
            Assert.DoesNotContain(Warnings, m => m.Text.Contains("slot"));
        }

        [Fact]
        public void AnAnchorWhoseConditionsCantHoldWithTheThemesIsAWarning()
        {
            Load("<Structure Prefab=\"Silo\" />"
                + "<Theme Id=\"T\" Owner=\"SPRT\"><Conditions><Atmosphere>Required</Atmosphere></Conditions>"
                + "<Anchor Ref=\"Silo\"><Conditions><Atmosphere>Forbidden</Atmosphere></Conditions></Anchor></Theme>");

            Assert.Equal("the anchor, 'Silo': its conditions can't hold together with the theme's, so the theme never appears",
                Assert.Single(Log.Messages).Text);
        }

        // --- content nothing refers to ------------------------------------------------

        [Fact]
        public void UnreferencedPoolStructureProfileLootOrDatapadSetIsAWarning()
        {
            ContentRegistry registry = Load(
                "<Structure Prefab=\"Lonely\" /><Pool Id=\"Unused\"><Entry Prefab=\"InUnused\" /></Pool>"
                + "<StructureProfile Id=\"NoStructure\" /><SlotProfile Id=\"NoSlot\" />"
                + "<LootRules Id=\"NoTaker\" /><DatapadSet Id=\"NoReader\" /><ProcessingRules Id=\"NotReported\" />");

            Assert.Empty(Errors);
            Assert.Equal(new[] { "DatapadSet 'NoReader'", "LootRules 'NoTaker'", "Pool 'Unused'", "SlotProfile 'NoSlot'", "Structure 'Lonely'", "StructureProfile 'NoStructure'" },
                Warnings.Select(m => m.Kind + " '" + m.Id + "'").OrderBy(s => s));
            // The structure in the unused pool is reported through the pool only.
            Assert.DoesNotContain(Warnings, m => m.Id == "InUnused");
            Assert.Equal(2, registry.Structures.Count);
            Assert.Equal(0, registry.Disabled);
        }

        [Fact]
        public void ALootSetNamedOnlyByDefaultsOrAProfileIsNotReported()
        {
            const string Rule = "<Rule Container=\"C\" Count=\"1\"><Block Type=\"CargoContainer\" /></Rule>";
            Load("<Defaults Loot=\"Basic\" /><StructureProfile Id=\"Vehicle\" Loot=\"CarLoot\" /><LootRules Id=\"Basic\">" + Rule + "</LootRules><LootRules Id=\"CarLoot\">" + Rule + "</LootRules>");

            // Only the unused profile is.
            Assert.Equal("Vehicle", TestContent.OnlyWarning(Log).Id);
        }

        [Fact]
        public void WarningsNeverDisable()
        {
            ContentRegistry registry = Load("<Structure Prefab=\"Hut\" />", "<LootRules Id=\"NoTaker\" />");

            Assert.Empty(Errors);
            Assert.Equal(2, Warnings.Count);
            Assert.Single(registry.Structures);
            Assert.Single(registry.LootRuleSets);
            Assert.Equal(0, registry.Disabled);
        }

        // --- extensions ---------------------------------------------------------------

        [Fact]
        public void ExtensionOfADisabledTargetIsSkipped()
        {
            ContentRegistry registry = Load(
                "<Pool Id=\"Loop\"><Entry Ref=\"Loop\" /></Pool>" + Farm("Gone"),
                "<Pool Id=\"A/Loop\" Mode=\"Extend\"><Entry Prefab=\"Shed\" /></Pool><Theme Id=\"A/Farm\" Mode=\"Extend\"><Slot Ref=\"Shed\">" + Scatter + "</Slot></Theme>");

            Assert.Contains(Warnings, m => m.Mod == "B" && m.Kind == "Pool" && m.Id == "A/Loop"
                && m.Text == "this mod's extension is skipped: the pool of mod 'A' it adds to is not used (see its error)");
            Assert.Contains(Warnings, m => m.Mod == "B" && m.Kind == "Theme" && m.Id == "A/Farm"
                && m.Text == "this mod's extension is skipped: the theme of mod 'A' it adds to is not used (see its error)");
            Assert.Empty(registry.Pools);
            Assert.Empty(registry.Themes);
            // What the extending mod defined stays.
            Assert.Equal("B", registry.Structures["B/Shed"].Mod);
        }

        [Fact]
        public void ExtensionOfATargetWithAnErrorOfItsOwnSaysSo()
        {
            Load("<Pool Id=\"Sheds\" NothingWeight=\"x\"><Entry Prefab=\"Shed1\" /></Pool>", "<Pool Id=\"A/Sheds\" Mode=\"Extend\"><Entry Prefab=\"Shed2\" /></Pool>");

            Assert.Contains(Warnings, m => m.Mod == "B" && m.Text == "the pool 'A/Sheds' has an error of its own and is not used, so there is nothing to extend. The extension is skipped");
        }

        // --- summary ------------------------------------------------------------------

        [Fact]
        public void SummaryCountsDisabledDefinitions()
        {
            ContentRegistry registry = Load("<Structure Prefab=\"Bad\" MaxSlope=\"x\" /><Structure Prefab=\"Silo\" />" + Farm("Gone") + "<Theme Id=\"Yard\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /></Theme>");

            Assert.Equal("Scrapyard content: 1 mod, 1 structure, 0 pools, 1 theme, 0 loot rule sets, 0 datapad sets, 0 processing rule sets; 2 errors, 0 warnings, 2 disabled",
                registry.Summary);
        }
    }
}
