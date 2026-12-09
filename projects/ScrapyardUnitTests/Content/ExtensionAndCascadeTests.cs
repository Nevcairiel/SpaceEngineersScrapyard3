using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    /// <summary>Cases across several mods and several steps of the load.</summary>
    public class ExtensionAndCascadeTests : PipelineTestBase
    {
        private const string Silo = "<Structure Prefab=\"Silo\" />";
        private const string Farm = "<Theme Id=\"Farm\"><Anchor Ref=\"Silo\" /></Theme>";

        // --- extensions ---------------------------------------------------------------

        [Fact]
        public void AModMayExtendOnePoolFromSeveralPlaces()
        {
            var files = TestContent.Read(Log, "B", "", "<Pool Id=\"Sheds\" Mode=\"Extend\"><Entry Prefab=\"Shed2\" /></Pool>", "<Pool Id=\"Sheds\" Mode=\"Extend\"><Entry Prefab=\"Shed3\" /></Pool>");
            ModContent content = DefinitionBuilder.Build(files, Log);

            Assert.Empty(Log.Messages);
            Assert.Equal(2, content.Pools.Count);
            Assert.All(content.Pools, p => Assert.True(p.Extend));
        }

        [Fact]
        public void SeveralExtensionsOfOneModAllApply()
        {
            ContentRegistry registry = Load(
                Silo + "<Pool Id=\"Sheds\"><Entry Prefab=\"Shed1\" /></Pool><Theme Id=\"Farm\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Sheds\">" + Scatter + "</Slot></Theme>",
                "<Pool Id=\"Sheds\" Mode=\"Extend\"><Entry Prefab=\"Shed2\" /></Pool><Pool Id=\"Sheds\" Mode=\"Extend\"><Entry Prefab=\"Shed3\" /></Pool>"
                + "<Theme Id=\"Farm\" Mode=\"Extend\"><Slot><Entry Prefab=\"Car\" />" + Scatter + "</Slot></Theme>"
                + "<Theme Id=\"Farm\" Mode=\"Extend\"><Slot><Entry Prefab=\"Truck\" />" + Scatter + "</Slot></Theme>");

            Assert.Empty(Log.Messages);
            Assert.Equal(new[] { "Shed1", "Shed2", "Shed3" }, registry.Pools["Sheds"].Entries.Select(e => e.Ref));
            // The pools made for the two extensions' slots have ids of their own.
            Assert.Equal(new[] { "Sheds", "B/Farm#theme-extension1-slot1", "B/Farm#theme-extension2-slot1" }, registry.Themes["Farm"].Slots.Select(s => s.Ref));
            Assert.Equal("Car", registry.Pools["B/Farm#theme-extension1-slot1"].Entries.Single().Ref);
            Assert.Equal("Truck", registry.Pools["B/Farm#theme-extension2-slot1"].Entries.Single().Ref);
        }

        [Fact]
        public void AModMayExtendItsOwnPoolAndTheme()
        {
            ContentRegistry registry = Load(Silo + "<Pool Id=\"Sheds\"><Entry Prefab=\"Shed1\" /></Pool><Pool Id=\"Sheds\" Mode=\"Extend\"><Entry Prefab=\"Shed2\" /></Pool>"
                + Farm + "<Theme Id=\"Farm\" Mode=\"Extend\"><Slot Ref=\"Sheds\">" + Scatter + "</Slot></Theme>");

            Assert.Empty(Log.Messages);
            Assert.Equal(2, registry.Pools["Sheds"].Entries.Count);
            Assert.Single(registry.Themes["Farm"].Slots);
        }

        [Fact]
        public void TwoDefinitionsOfOnePoolAreStillAnErrorNextToAnExtension()
        {
            ModContent content = TestContent.Build(Log, "<Pool Id=\"P\"><Entry Ref=\"A\" /></Pool><Pool Id=\"P\"><Entry Ref=\"B\" /></Pool><Pool Id=\"P\" Mode=\"Extend\"><Entry Ref=\"C\" /></Pool>");

            Assert.Contains("defined 2 times", TestContent.OnlyError(Log).Text);
            Assert.True(content.Pools.Single().Extend);
        }

        [Fact]
        public void AWrongExtensionIsNotRememberedAsAWrongPool()
        {
            // B's extension has an error. C refers to a pool nobody defines; the message
            // must not say that the pool has an error of its own.
            ContentRegistry registry = Load(Silo + Farm,
                "<Pool Id=\"Sheds\" Mode=\"Extend\" NothingWeight=\"1\"><Entry Prefab=\"Shed\" /></Pool><Theme Id=\"Farm\" Mode=\"Extend\" Weight=\"2\"><Slot Ref=\"Shed\">" + Scatter + "</Slot></Theme>",
                "<Pool Id=\"Sheds\" Mode=\"Extend\"><Entry Prefab=\"Hut\" /></Pool><Theme Id=\"Camp\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Sheds\">" + Scatter + "</Slot></Theme>");

            Assert.Contains(Warnings, m => m.Mod == "C" && m.Text == "no mod defines a pool 'Sheds', so there is nothing to extend. The extension is skipped");
            Assert.Contains(Errors, m => m.Mod == "C" && m.Text == "the slot for 'Sheds' is dropped: no structure or pool has the id 'Sheds'");
            Assert.True(registry.Themes.ContainsKey("Farm"));
        }

        [Fact]
        public void AnExtensionsRequiredSlotThatLeadsNowhereCostsTheExtensionOnly()
        {
            ContentRegistry registry = Load(
                Silo + "<Structure Prefab=\"Shed\" /><Theme Id=\"Farm\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Shed\">" + Scatter + "</Slot></Theme>",
                "<Structure Prefab=\"Car\" /><Theme Id=\"Farm\" Mode=\"Extend\"><Slot Ref=\"Car\">" + Scatter + "</Slot><Slot Ref=\"Nope\" Required=\"true\">" + Scatter + "</Slot></Theme>"
                + "<Theme Id=\"Farm\" Mode=\"Extend\"><Slot Ref=\"Car\" Count=\"2\">" + Scatter + "</Slot></Theme>");

            ContentMessage message = Assert.Single(Errors);
            Assert.Equal("B", message.Mod);
            Assert.Equal("the Required slot for 'Nope' can't be placed: no structure or pool has the id 'Nope'. So this extension of the theme is not used; the theme itself stays",
                message.Text);
            ThemeDef farm = registry.Themes["Farm"];
            // The mod's other extension of the theme is not touched.
            Assert.Equal(new[] { "Shed", "Car" }, farm.Slots.Select(s => s.Ref));
            Assert.Equal(2, farm.Slots[1].Count.Max);
            Assert.Equal(0, registry.Disabled);
        }

        [Fact]
        public void AnExtensionThatClosesACycleCostsItsEntryOnly()
        {
            ContentRegistry registry = Load(
                "<Structure Prefab=\"Hangar\"><Slot Ref=\"Inside\">" + Scatter + "</Slot></Structure><Pool Id=\"Inside\"><Entry Prefab=\"Car\" /></Pool>"
                + "<Theme Id=\"Farm\"><Anchor Ref=\"Hangar\" /></Theme>",
                "<Pool Id=\"Inside\" Mode=\"Extend\"><Entry Ref=\"Hangar\" /><Entry Prefab=\"Truck\" /></Pool>");

            ContentMessage message = Assert.Single(Log.Messages);
            Assert.Equal(ContentSeverity.Error, message.Severity);
            Assert.Equal("B", message.Mod);
            Assert.Equal("Pool", message.Kind);
            Assert.Equal("Inside", message.Id);
            Assert.Contains("'Hangar' this extension adds is left out", message.Text);
            Assert.Equal(new[] { "Car", "Truck" }, registry.Pools["Inside"].Entries.Select(e => e.Ref));
            Assert.True(registry.Themes.ContainsKey("Farm"));
            Assert.Equal(0, registry.Disabled);
        }

        [Fact]
        public void AnExtensionOfAPoolByItselfCostsItsEntryOnly()
        {
            ContentRegistry registry = Load(Silo + "<Pool Id=\"Sheds\"><Entry Prefab=\"Shed\" /></Pool><Theme Id=\"Farm\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Sheds\" Required=\"true\">" + Scatter + "</Slot></Theme>",
                "<Pool Id=\"Sheds\" Mode=\"Extend\"><Entry Ref=\"Sheds\" /></Pool>");

            Assert.Equal("B", Assert.Single(Log.Messages).Mod);
            Assert.Equal("Shed", registry.Pools["Sheds"].Entries.Single().Ref);
            Assert.Single(registry.Themes["Farm"].Slots);
        }

        [Fact]
        public void ACycleOfTheDefinitionsThemselvesStillTakesThemOut()
        {
            ContentRegistry registry = Load("<Structure Prefab=\"Hangar\"><Slot Ref=\"Inside\">" + Scatter + "</Slot></Structure><Pool Id=\"Inside\"><Entry Ref=\"Hangar\" /></Pool>",
                "<Pool Id=\"Inside\" Mode=\"Extend\"><Entry Prefab=\"Truck\" /></Pool>");

            Assert.Equal(2, Errors.Count);
            Assert.All(Errors, m => Assert.Equal("A", m.Mod));
            Assert.Empty(registry.Pools);
        }

        [Fact]
        public void AnExtensionThatLeadsAnAnchorToNothingCostsItsEntryOnly()
        {
            ContentRegistry registry = Load(Silo + "<Pool Id=\"Anchors\"><Entry Ref=\"Silo\" /></Pool><Theme Id=\"Farm\"><Anchor Ref=\"Anchors\" /></Theme>",
                "<Pool Id=\"Maybe\" NothingWeight=\"1\"><Entry Prefab=\"Hut\" /></Pool><Pool Id=\"Anchors\" Mode=\"Extend\"><Entry Ref=\"Maybe\" /><Entry Prefab=\"Barn\" /></Pool>");

            ContentMessage message = Assert.Single(Errors);
            Assert.Equal("B", message.Mod);
            Assert.Equal("Anchors", message.Id);
            Assert.Equal("the entry 'Maybe' this extension adds is left out: the anchor of theme 'Farm' draws from this pool, and the entry leads to pool 'Maybe', "
                + "which has a NothingWeight. An anchor must always give a piece", message.Text);
            Assert.Equal(new[] { "Silo", "Barn" }, registry.Pools["Anchors"].Entries.Select(e => e.Ref));
            Assert.True(registry.Themes.ContainsKey("Farm"));
        }

        [Fact]
        public void AnEntryWithWeight0DoesNotLeadAnAnchorToNothing()
        {
            ContentRegistry registry = Load(Silo + "<Pool Id=\"N\" NothingWeight=\"1\"><Entry Ref=\"Silo\" /></Pool><Pool Id=\"P\"><Entry Ref=\"Silo\" /><Entry Ref=\"N\" Weight=\"0\" /></Pool>"
                + "<Theme Id=\"Farm\"><Anchor Ref=\"P\" /></Theme><Theme Id=\"Other\"><Anchor Ref=\"Silo\" /><Slot Ref=\"N\">" + Scatter + "</Slot></Theme>");

            Assert.Empty(Errors);
            Assert.True(registry.Themes.ContainsKey("Farm"));
        }

        [Fact]
        public void ARejectedReplacementSaysWhatStaysInUse()
        {
            ContentRegistry registry = Load(Silo + Farm, "<Structure Prefab=\"Silo\" MaxSlope=\"x\" /><Theme Id=\"Farm\" Weight=\"x\"><Anchor Ref=\"Silo\" /></Theme>");

            Assert.Equal(2, Errors.Count);
            Assert.Contains(Warnings, m => m.Mod == "B" && m.Kind == "Structure" && m.Id == "Silo"
                && m.Text == "this mod's structure has an error and is not used, so the structure of mod 'A' with the same id stays in use");
            Assert.Contains(Warnings, m => m.Mod == "B" && m.Kind == "Theme" && m.Id == "Farm");
            Assert.Equal("A", registry.Structures["Silo"].Mod);
        }

        // --- pools made from a slot's entries -----------------------------------------

        [Fact]
        public void TheyAreInTheRegistryOnlyWithTheirSlot()
        {
            ContentRegistry registry = Load(
                Silo + Farm
                + "<Structure Prefab=\"NoProfile\" Profile=\"Nope\"><Slot><Entry Prefab=\"Barrel\" />" + Scatter + "</Slot></Structure>"
                + "<Structure Prefab=\"BadSlot\"><Slot Chance=\"7\"><Entry Prefab=\"Crate\" />" + Scatter + "</Slot></Structure>"
                + "<Structure Prefab=\"Good\"><Slot><Entry Prefab=\"Drum\" />" + Scatter + "</Slot></Structure>"
                + "<Pool Id=\"All\"><Entry Ref=\"BadSlot\" /><Entry Ref=\"Good\" /></Pool><Theme Id=\"Yard\"><Anchor Ref=\"All\" /></Theme>");

            Assert.Equal(new[] { "A/Good#slot1", "All" }, registry.Pools.Keys.OrderBy(k => k));
            // The slots that named Barrel and Crate have errors; "nothing refers to this" would not be true.
            Assert.Empty(Warnings);
        }

        [Fact]
        public void TheyGoWhenValidationTakesTheirOwnerOrSlot()
        {
            ContentRegistry registry = Load(
                Silo + "<Structure Prefab=\"Yard\" Processing=\"Nope\"><Slot><Entry Prefab=\"Barrel\" />" + Scatter + "</Slot></Structure>"
                + "<Theme Id=\"Farm\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Yard\">" + Scatter + "</Slot><Slot><Entry Ref=\"Gone\" />" + Scatter + "</Slot></Theme>");

            Assert.Empty(registry.Pools);
            Assert.Empty(registry.Themes["Farm"].Slots);
        }

        [Fact]
        public void TwoStructuresWithOneIdGiveOneError()
        {
            // Not a second error about the pools made for their slots.
            string twice = "<Structure Prefab=\"Yard\"><Slot><Entry Prefab=\"Barrel\" />" + Scatter + "</Slot></Structure>";
            ModContent content = TestContent.Build(Log, twice + "<Structure Id=\"Yard\" Prefab=\"Other\"><Slot><Entry Prefab=\"Crate\" />" + Scatter + "</Slot></Structure>");

            ContentMessage message = TestContent.OnlyError(Log);
            Assert.Equal("Structure", message.Kind);
            Assert.Equal("Yard", message.Id);
            Assert.Equal(2, content.RejectedCount);
        }

        [Fact]
        public void StructuresWrittenInTheSlotsOfARejectedStructureStayDefined()
        {
            ModContent content = TestContent.Build(Log, "<Structure Prefab=\"Yard\" MaxSlope=\"x\"><Slot><Entry Prefab=\"Barrel\" />" + Scatter + "</Slot></Structure>");

            Assert.Equal(1, Log.ErrorCount);
            Assert.Equal("Barrel", content.Structures.Single().Id);
        }

        [Fact]
        public void EntriesListedTwiceInASlotAreAWarning()
        {
            TestContent.Build(Log, "<Structure Prefab=\"Yard\"><Slot><Entry Ref=\"A\" /><Entry Ref=\"A\" />" + Scatter + "</Slot></Structure>");

            Assert.Equal("slot 1: 'A' is listed more than once; use Weight to make an entry more likely", TestContent.OnlyWarning(Log).Text);
        }

        // --- the order of the checks --------------------------------------------------

        [Fact]
        public void APoolThatIsRemovedAnywayDoesNotCostTheThemeItsAnchor()
        {
            // Q has a NothingWeight but only leads nowhere, so it goes; P then always gives a Silo.
            ContentRegistry registry = Load(Silo + "<Pool Id=\"P\"><Entry Ref=\"Silo\" /><Entry Ref=\"Q\" /></Pool><Pool Id=\"Q\" NothingWeight=\"1\"><Entry Ref=\"Gone\" /></Pool>"
                + "<Theme Id=\"Farm\"><Anchor Ref=\"P\" /></Theme>");

            Assert.True(registry.Themes.ContainsKey("Farm"));
            Assert.Equal("Silo", registry.Pools["P"].Entries.Single().Ref);
            Assert.DoesNotContain(Errors, m => m.Kind == "Theme");
        }

        [Fact]
        public void WhatAThemeLeavesBehindIsStillCleanedUp()
        {
            // The theme goes for its anchor pool's NothingWeight; the pool made for its slot goes with it.
            ContentRegistry registry = Load(Silo + "<Pool Id=\"P\" NothingWeight=\"1\"><Entry Ref=\"Silo\" /></Pool>"
                + "<Theme Id=\"Farm\"><Anchor Ref=\"P\" /><Slot><Entry Ref=\"Silo\" />" + Scatter + "</Slot></Theme>");

            Assert.Empty(registry.Themes);
            Assert.Equal("P", registry.Pools.Keys.Single());
        }

        [Fact]
        public void AnEntryWithWeight0ClosesNoCycle()
        {
            ContentRegistry registry = Load("<Structure Prefab=\"Hangar\"><Slot Ref=\"Inside\">" + Scatter + "</Slot></Structure>"
                + "<Pool Id=\"Inside\"><Entry Ref=\"Hangar\" Weight=\"0\" /><Entry Prefab=\"Car\" /></Pool><Theme Id=\"Farm\"><Anchor Ref=\"Hangar\" /></Theme>");

            Assert.Empty(Log.Messages);
            Assert.True(registry.Themes.ContainsKey("Farm"));
        }

        // --- messages -----------------------------------------------------------------

        [Fact]
        public void ASlotForAStructureThatNamesAMissingSetSaysWhy()
        {
            Load(Silo + "<Structure Prefab=\"Shed\" Processing=\"Stirp\" /><Theme Id=\"Farm\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Shed\">" + Scatter + "</Slot></Theme>");

            Assert.Equal(2, Errors.Count);
            Assert.Equal("the slot for 'Shed' is dropped: 'Shed' is not used: it names the processing rule set 'Stirp', which can't be used", Errors[1].Text);
        }

        [Fact]
        public void AMissingLootSetCostsTheLootOnly()
        {
            // In the Defaults, in a profile, on a structure and on a theme: one error each, and everything stays in use.
            ContentRegistry registry = Load("<Defaults Loot=\"Gone\" /><StructureProfile Id=\"Building\" Loot=\"ProfileLoot\" />"
                + "<Structure Prefab=\"Silo\" /><Structure Prefab=\"Shed\" Profile=\"Building\" /><Structure Prefab=\"Hut\" Profile=\"Building\" /><Structure Prefab=\"Barn\" Loot=\"Own\" />"
                + "<Pool Id=\"All\"><Entry Ref=\"Silo\" /><Entry Ref=\"Shed\" /><Entry Ref=\"Hut\" /><Entry Ref=\"Barn\" /></Pool>"
                + "<Theme Id=\"Farm\"><Anchor Ref=\"All\" /></Theme><Theme Id=\"Camp\"><Anchor Ref=\"All\" /></Theme>");

            Assert.Equal(3, Errors.Count);
            Assert.Empty(Warnings);
            ContentMessage defaults = Errors.Single(m => m.Kind == "Defaults");
            Assert.StartsWith("Loot=\"Gone\": no loot rule set has the id 'Gone'. It is named in the mod's <Defaults>: theme '", defaults.Text);
            Assert.EndsWith(" take it from there and get no loot from it", defaults.Text);
            Assert.Contains(Errors, m => m.Id == "ProfileLoot"
                && m.Text == "no loot rule set has the id 'ProfileLoot'. It is named in the structure profile 'Building': structure 'Shed', structure 'Hut' take it from there and get no loot from it");
            Assert.Contains(Errors, m => m.Id == "Own" && m.Text == "no loot rule set has the id 'Own'. structure 'Barn' names it and gets no loot from it");

            Assert.Equal(4, registry.Structures.Count);
            Assert.Equal(2, registry.Themes.Count);
            Assert.Equal(0, registry.Disabled);
            Assert.Null(registry.Themes["Farm"].Loot);
            Assert.Equal("", registry.Structures["Shed"].Loot);
            Assert.Equal("", registry.Structures["Barn"].Loot);
            Assert.Null(registry.Structures["Silo"].Loot);
        }

        [Fact]
        public void DefinitionsWithoutAnIdCountAsDisabled()
        {
            ContentRegistry registry = Load("<Pool /><Structure /><Theme /><LootRules /><DatapadSet Id=\"a/b\" /><ProcessingRules /><StructureProfile /><SlotProfile />");

            Assert.Equal(8, Errors.Count);
            Assert.Equal(8, registry.Disabled);
        }

        [Fact]
        public void AProfileNamedOnlyByAPoolWithoutInlineEntriesIsNotReportedAsUnnamed()
        {
            Load(Silo + "<StructureProfile Id=\"Building\" MaxSlope=\"8\" /><Pool Id=\"P\" Profile=\"Building\"><Entry Ref=\"Silo\" /></Pool><Theme Id=\"Farm\"><Anchor Ref=\"P\" /></Theme>");

            Assert.Empty(Log.Messages);
        }

        // --- Required -----------------------------------------------------------------

        [Theory]
        [InlineData("Required=\"True\"")]
        [InlineData("Required=\"yes\"")]
        [InlineData("Required=\"\"")]
        public void ARequiredThatCantBeReadCountsAsRequired(string attribute)
        {
            ContentRegistry registry = Load(Silo + "<Theme Id=\"Farm\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Silo\" " + attribute + ">" + Scatter + "</Slot></Theme>");

            Assert.Equal(2, Errors.Count);
            Assert.Equal("slot 1 can't be used (see its error), and whether it is Required can't be told, so it is taken as Required and this theme is not used either", Errors[1].Text);
            Assert.Empty(registry.Themes);
        }

        [Fact]
        public void ARequiredFalseThatCanBeReadKeepsTheOwnerWhenTheProfileIsUnknown()
        {
            ContentRegistry registry = Load(Silo + "<Theme Id=\"Farm\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Silo\" Profile=\"Nope\" Required=\"false\">" + Scatter + "</Slot></Theme>");

            Assert.Single(Errors);
            Assert.Empty(registry.Themes["Farm"].Slots);
        }

        // --- anchors ------------------------------------------------------------------

        [Theory]
        [InlineData("<Anchor Ref=\"Silo\" Count=\"0\" />")]
        [InlineData("<Anchor Ref=\"Silo\" Count=\"0-1\" />")]
        [InlineData("<Anchor Ref=\"Silo\" Count=\"0-5\"><Line /></Anchor>")]
        public void AnAnchorsCountCantStartAt0(string anchor)
        {
            ContentRegistry registry = Load(Silo + "<Theme Id=\"Farm\">" + anchor + "</Theme>");

            Assert.Equal("anchor: an anchor is always placed, so its Count can't start at 0", Assert.Single(Errors).Text);
            Assert.Empty(registry.Themes);
        }

        // --- values without effect ----------------------------------------------------

        [Theory]
        [InlineData("<Anchor Ref=\"Silo\" />", "<Slot Ref=\"Silo\" Count=\"0\">", "slot 1: its Count is 0, so this slot never places anything")]
        [InlineData("<Anchor Ref=\"Silo\" />", "<Slot Ref=\"Silo\" Count=\"0\" Required=\"true\">", "slot 1: its Count is 0, so this slot never places anything")]
        [InlineData("<Anchor Ref=\"Silo\" />", "<Slot Ref=\"Silo\" Chance=\"0\">", "slot 1: its Chance is 0, so this slot never places anything")]
        [InlineData("<Anchor Ref=\"Silo\" Required=\"false\" />", "<Slot Ref=\"Silo\">", "anchor: Required has no effect on an anchor: a theme is never placed without its anchor")]
        [InlineData("<Anchor Ref=\"Silo\" Required=\"true\" />", "<Slot Ref=\"Silo\">", "anchor: Required has no effect on an anchor: a theme is never placed without its anchor")]
        public void AValueWithoutEffectIsAWarningAndEverythingStaysInUse(string anchor, string slot, string expected)
        {
            ContentRegistry registry = Load(Silo + "<Theme Id=\"Farm\">" + anchor + slot + Scatter + "</Slot></Theme>");

            ContentMessage message = Assert.Single(Log.Messages);
            Assert.Equal(ContentSeverity.Warning, message.Severity);
            Assert.Equal("Theme", message.Kind);
            Assert.Equal(expected, message.Text);
            Assert.Single(registry.Themes["Farm"].Slots);
        }

        [Fact]
        public void ACountThatMayBe0IsFine()
        {
            Load(Silo + "<Theme Id=\"Farm\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Silo\" Count=\"0-2\" Chance=\"0.01\">" + Scatter + "</Slot></Theme>");

            Assert.Empty(Log.Messages);
        }

        // --- one id written twice -----------------------------------------------------

        [Theory]
        [InlineData("<Structure Prefab=\"Silo\" MaxSlope=\"abc\" /><Structure Prefab=\"Silo\" MaxSlope=\"20\" />", "Structure")]
        [InlineData("<Theme Id=\"Silo\" Weight=\"x\"><Anchor Ref=\"A\" /></Theme><Theme Id=\"Silo\"><Anchor Ref=\"A\" /></Theme>", "Theme")]
        [InlineData("<LootRules Id=\"Silo\" Colour=\"x\" /><LootRules Id=\"Silo\" />", "LootRules")]
        [InlineData("<Structure Prefab=\"Silo\" MaxSlope=\"x\" /><Pool Id=\"Silo\"><Entry Ref=\"A\" /></Pool>", "Pool")]
        public void ADuplicateIdIsNotHiddenByAnotherError(string xml, string kind)
        {
            // Without this the definition that happens to have no other error would be used.
            ModContent content = TestContent.Build(Log, xml);

            Assert.Equal(2, Log.ErrorCount);
            Assert.Contains(Log.Messages, m => m.Kind == kind && m.Id == "Silo" && (m.Text.StartsWith("defined 2 times in this mod") || m.Text.StartsWith("a structure has the same id")));
            Assert.Empty(content.Structures);
            Assert.Empty(content.Pools);
            Assert.Empty(content.Themes);
            Assert.Empty(content.LootRuleSets);
            Assert.Equal(2, content.RejectedCount);
        }

        [Fact]
        public void AnInlineEntryOfARejectedStructureIsLeftOut()
        {
            // The entry would otherwise reach the structure of the same id written elsewhere, at the default weight.
            ContentRegistry registry = Load(Silo + "<Structure Prefab=\"Shed\" /><Structure Prefab=\"Car\" />" + Farm,
                "<Pool Id=\"P\"><Entry Prefab=\"Silo\" Wieght=\"5\" /><Entry Prefab=\"Shed\" Weight=\"x\" /><Entry Prefab=\"Hut\" /></Pool>"
                + "<Theme Id=\"Camp\"><Anchor Ref=\"P\" /><Slot><Entry Prefab=\"Car\" Wieght=\"9\" /><Entry Prefab=\"Hut2\" />" + Scatter + "</Slot></Theme>");

            Assert.Equal(3, Errors.Count);
            Assert.Equal("Hut", registry.Pools["P"].Entries.Single().Ref);
            Assert.Equal("Hut2", registry.Pools["B/Camp#theme-slot1"].Entries.Single().Ref);
            // An inline entry with a wrong Weight still defines its structure: B's Shed replaces A's.
            Assert.Equal("B", registry.Structures["Shed"].Mod);
            Assert.Equal("A", registry.Structures["Silo"].Mod);
        }

        [Theory]
        [InlineData("<Theme Id=\"Farm\" Mode=\"extend\"><Slot Ref=\"Silo\">" + Scatter + "</Slot></Theme>")]
        [InlineData("<Theme Id=\"Farm\" Mode=\"Add\" Weight=\"2\"><Anchor Ref=\"Silo\" /></Theme>")]
        [InlineData("<Pool Id=\"P\" Mode=\"extend\" NothingWeight=\"1\"><Entry Ref=\"Silo\" /></Pool>")]
        public void AnUnreadableModeGivesOneMessage(string xml)
        {
            ContentRegistry registry = Load(Silo + Farm + "<Pool Id=\"P\"><Entry Ref=\"Silo\" /></Pool><Theme Id=\"Other\"><Anchor Ref=\"P\" /></Theme>", xml);

            Assert.Contains("expected Replace or Extend", Assert.Single(Log.Messages).Text);
            Assert.Equal("A", registry.Themes["Farm"].Mod);
            Assert.Equal(1, registry.Disabled);
        }

        // --- entries written in a slot ------------------------------------------------

        [Theory]
        [InlineData("<Theme Id=\"Farm\"><Anchor><Entry Ref=\"Silo\" /><Entry Ref=\"Sillo\" Weight=\"5\" /></Anchor></Theme>", "Theme", "Farm", "anchor: entry 'Sillo' is dropped: no structure or pool has the id 'Sillo'")]
        [InlineData("<Theme Id=\"Farm\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Silo\"><Scatter Distance=\"5\" /></Slot><Slot><Entry Ref=\"Sillo\" /><Entry Ref=\"Silo\" /><Scatter Distance=\"5\" /></Slot></Theme>",
            "Theme", "Farm", "slot 2: entry 'Sillo' is dropped: no structure or pool has the id 'Sillo'")]
        [InlineData("<Structure Prefab=\"Yard\"><Slot><Entry Ref=\"Sillo\" /><Entry Ref=\"Silo\" /><Scatter Distance=\"5\" /></Slot></Structure><Theme Id=\"Farm\"><Anchor Ref=\"Yard\" /></Theme>",
            "Structure", "Yard", "slot 1: entry 'Sillo' is dropped: no structure or pool has the id 'Sillo'")]
        public void AWrongReferenceAmongASlotsEntriesIsAnError(string xml, string kind, string id, string expected)
        {
            ContentRegistry registry = Load(Silo + xml);

            ContentMessage message = Assert.Single(Log.Messages);
            Assert.Equal(ContentSeverity.Error, message.Severity);
            Assert.Equal(kind, message.Kind);
            Assert.Equal(id, message.Id);
            Assert.Equal(expected, message.Text);
            Assert.True(registry.Themes.ContainsKey("Farm"));
        }

        [Fact]
        public void MessagesAboutASlotsEntriesDontShowTheMadeUpPoolId()
        {
            Load(Silo + "<Theme Id=\"Farm\"><Anchor Ref=\"Silo\" /><Slot><Entry Ref=\"Silo\"><Conditions><Planet Allowed=\"Mars\" Blocked=\"Mars\" /></Conditions></Entry><Entry Ref=\"Gone\" />"
                + Scatter + "<Conditions><Planet Allowed=\"Pertam\" Blocked=\"Pertam\" /></Conditions></Slot></Theme>");

            Assert.NotEmpty(Log.Messages);
            Assert.All(Log.Messages, m => Assert.DoesNotContain("#", m.Text + m.Id));
        }

        // --- warnings that would not be true ------------------------------------------

        [Fact]
        public void NothingIsCalledUnreferencedInAModWithARejectedDefinition()
        {
            Load("<Defaults Loot=\"\" /><Structure Prefab=\"Silo\" Profile=\"Building\" MaxHeightVariation=\"x\" /><StructureProfile Id=\"Building\" Loot=\"Basic\" />"
                + "<Pool Id=\"P\"><Entry Prefab=\"Shed\" /></Pool><Theme Id=\"Farm\" Weight=\"x\" Loot=\"Other\"><Anchor Ref=\"P\" /></Theme>"
                + "<LootRules Id=\"Other\"><Rule Container=\"C\" Count=\"1\"><Block Type=\"X\" /><Datapads From=\"Stories\" Chanse=\"1\" /></Rule></LootRules>"
                + "<LootRules Id=\"Basic\"><Rule Container=\"C\" Count=\"1\"><Block Type=\"X\" /></Rule></LootRules>"
                + "<DatapadSet Id=\"Stories\"><Datapad Title=\"A\">Text</Datapad></DatapadSet>");

            Assert.Equal(3, Errors.Count);
            Assert.Empty(Warnings);
        }

        [Fact]
        public void AModWithoutErrorsStillHearsWhatNothingRefersTo()
        {
            Load(Silo + Farm + "<Pool Id=\"P\"><Entry Ref=\"Silo\" /></Pool>", "<Structure Prefab=\"Broken\" MaxSlope=\"x\" />");

            Assert.Equal("no pool, slot or anchor refers to this pool, so it is never used", Assert.Single(Warnings).Text);
        }
    }
}
