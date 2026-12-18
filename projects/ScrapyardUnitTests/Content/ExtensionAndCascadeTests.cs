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
        private const string Farm = "<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /></Theme>";

        // --- extensions ---------------------------------------------------------------

        [Fact]
        public void AModMayExtendOnePoolFromSeveralPlaces()
        {
            var files = TestContent.Read(Log, "B", "", "<Pool Id=\"A/Sheds\" Mode=\"Extend\"><Entry Prefab=\"Shed2\" /></Pool>", "<Pool Id=\"A/Sheds\" Mode=\"Extend\"><Entry Prefab=\"Shed3\" /></Pool>");
            ModContent content = DefinitionBuilder.Build(files, Log);

            Assert.Empty(Log.Messages);
            Assert.Equal(2, content.Pools.Count);
            Assert.All(content.Pools, p => Assert.True(p.Extend));
        }

        [Fact]
        public void SeveralExtensionsOfOneModAllApply()
        {
            ContentRegistry registry = Load(
                Silo + "<Pool Id=\"Sheds\"><Entry Prefab=\"Shed1\" /></Pool><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Sheds\">" + Scatter + "</Slot></Theme>",
                "<Pool Id=\"A/Sheds\" Mode=\"Extend\"><Entry Prefab=\"Shed2\" /></Pool><Pool Id=\"A/Sheds\" Mode=\"Extend\"><Entry Prefab=\"Shed3\" /></Pool>"
                + "<Theme Id=\"A/Farm\" Mode=\"Extend\"><Slot><Entry Prefab=\"Car\" />" + Scatter + "</Slot></Theme>"
                + "<Theme Id=\"A/Farm\" Mode=\"Extend\"><Slot><Entry Prefab=\"Truck\" />" + Scatter + "</Slot></Theme>");

            Assert.Empty(Log.Messages);
            Assert.Equal(new[] { "A/Shed1", "B/Shed2", "B/Shed3" }, registry.Pools["A/Sheds"].Entries.Select(e => e.Ref));
            // The pools made for the two extensions' slots have ids of their own.
            Assert.Equal(new[] { "A/Sheds", "B/A/Farm/#theme-extension1-slot1", "B/A/Farm/#theme-extension2-slot1" }, registry.Themes["A/Farm"].Slots.Select(s => s.Ref));
            Assert.Equal("B/Car", registry.Pools["B/A/Farm/#theme-extension1-slot1"].Entries.Single().Ref);
            Assert.Equal("B/Truck", registry.Pools["B/A/Farm/#theme-extension2-slot1"].Entries.Single().Ref);
        }

        [Fact]
        public void AModMayExtendItsOwnPoolAndTheme()
        {
            ContentRegistry registry = Load(Silo + "<Pool Id=\"Sheds\"><Entry Prefab=\"Shed1\" /></Pool><Pool Id=\"A/Sheds\" Mode=\"Extend\"><Entry Prefab=\"Shed2\" /></Pool>"
                + Farm + "<Theme Id=\"A/Farm\" Mode=\"Extend\"><Slot Ref=\"Sheds\">" + Scatter + "</Slot></Theme>");

            Assert.Empty(Log.Messages);
            Assert.Equal(2, registry.Pools["A/Sheds"].Entries.Count);
            Assert.Single(registry.Themes["A/Farm"].Slots);
        }

        [Fact]
        public void TwoDefinitionsOfOnePoolAreStillAnErrorNextToAnExtension()
        {
            ModContent content = TestContent.Build(Log, "<Pool Id=\"P\"><Entry Ref=\"A\" /></Pool><Pool Id=\"P\"><Entry Ref=\"B\" /></Pool><Pool Id=\"A/P\" Mode=\"Extend\"><Entry Ref=\"C\" /></Pool>");

            Assert.Contains("defined 2 times", TestContent.OnlyError(Log).Text);
            Assert.True(content.Pools.Single().Extend);
        }

        [Fact]
        public void AWrongExtensionIsNotRememberedAsAWrongPool()
        {
            // B's extension has an error. C refers to a pool nobody defines; the message
            // must not say that the pool has an error of its own.
            ContentRegistry registry = Load(Silo + Farm,
                "<Pool Id=\"A/Sheds\" Mode=\"Extend\" NothingWeight=\"1\"><Entry Prefab=\"Shed\" /></Pool><Theme Id=\"A/Farm\" Mode=\"Extend\" Weight=\"2\"><Slot Ref=\"Shed\">" + Scatter + "</Slot></Theme>",
                "<Pool Id=\"A/Sheds\" Mode=\"Extend\"><Entry Prefab=\"Hut\" /></Pool><Theme Id=\"Camp\" Owner=\"SPRT\"><Anchor Ref=\"A/Silo\" /><Slot Ref=\"A/Sheds\">" + Scatter + "</Slot></Theme>");

            Assert.Contains(Warnings, m => m.Mod == "C" && m.Text == "mod 'A' has no pool with the id 'Sheds', so there is nothing to extend. The extension is skipped");
            Assert.Contains(Errors, m => m.Mod == "C" && m.Text == "the slot for 'A/Sheds' is dropped: mod 'A' has no structure or pool with the id 'Sheds'");
            Assert.True(registry.Themes.ContainsKey("A/Farm"));
        }

        [Fact]
        public void AnExtensionsRequiredSlotThatLeadsNowhereCostsTheExtensionOnly()
        {
            ContentRegistry registry = Load(
                Silo + "<Structure Prefab=\"Shed\" /><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Shed\">" + Scatter + "</Slot></Theme>",
                "<Structure Prefab=\"Car\" /><Theme Id=\"A/Farm\" Mode=\"Extend\"><Slot Ref=\"Car\">" + Scatter + "</Slot><Slot Ref=\"Nope\" Required=\"true\">" + Scatter + "</Slot></Theme>"
                + "<Theme Id=\"A/Farm\" Mode=\"Extend\"><Slot Ref=\"Car\" Count=\"2\">" + Scatter + "</Slot></Theme>");

            ContentMessage message = Assert.Single(Errors);
            Assert.Equal("B", message.Mod);
            Assert.Equal("the Required slot for 'Nope' can't be placed: no structure or pool has the id 'Nope'. So this extension of the theme is not used; the theme itself stays",
                message.Text);
            ThemeDef farm = registry.Themes["A/Farm"];
            // The mod's other extension of the theme is not touched.
            Assert.Equal(new[] { "A/Shed", "B/Car" }, farm.Slots.Select(s => s.Ref));
            Assert.Equal(2, farm.Slots[1].Count.Max);
            Assert.Equal(1, registry.Disabled);
        }

        [Fact]
        public void AnExtensionThatClosesACycleCostsItsEntryOnly()
        {
            ContentRegistry registry = Load(
                "<Structure Prefab=\"Hangar\"><Slot Ref=\"Inside\">" + Scatter + "</Slot></Structure><Pool Id=\"Inside\"><Entry Prefab=\"Car\" /></Pool>"
                + "<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Hangar\" /></Theme>",
                "<Pool Id=\"A/Inside\" Mode=\"Extend\"><Entry Ref=\"A/Hangar\" /><Entry Prefab=\"Truck\" /></Pool>");

            ContentMessage message = Assert.Single(Log.Messages);
            Assert.Equal(ContentSeverity.Error, message.Severity);
            Assert.Equal("B", message.Mod);
            Assert.Equal("Pool", message.Kind);
            Assert.Equal("A/Inside", message.Id);
            Assert.Contains("'A/Hangar' this extension adds is left out", message.Text);
            Assert.Equal(new[] { "A/Car", "B/Truck" }, registry.Pools["A/Inside"].Entries.Select(e => e.Ref));
            Assert.True(registry.Themes.ContainsKey("A/Farm"));
            Assert.Equal(0, registry.Disabled);
        }

        [Fact]
        public void AnExtensionOfAPoolByItselfCostsItsEntryOnly()
        {
            ContentRegistry registry = Load(Silo + "<Pool Id=\"Sheds\"><Entry Prefab=\"Shed\" /></Pool><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Sheds\" Required=\"true\">" + Scatter + "</Slot></Theme>",
                "<Pool Id=\"A/Sheds\" Mode=\"Extend\"><Entry Ref=\"A/Sheds\" /></Pool>");

            Assert.Equal("B", Assert.Single(Log.Messages).Mod);
            Assert.Equal("A/Shed", registry.Pools["A/Sheds"].Entries.Single().Ref);
            Assert.Single(registry.Themes["A/Farm"].Slots);
        }

        [Fact]
        public void ACycleOfTheDefinitionsThemselvesStillTakesThemOut()
        {
            ContentRegistry registry = Load("<Structure Prefab=\"Hangar\"><Slot Ref=\"Inside\">" + Scatter + "</Slot></Structure><Pool Id=\"Inside\"><Entry Ref=\"Hangar\" /></Pool>",
                "<Pool Id=\"A/Inside\" Mode=\"Extend\"><Entry Prefab=\"Truck\" /></Pool>");

            Assert.Equal(2, Errors.Count);
            Assert.All(Errors, m => Assert.Equal("A", m.Mod));
            Assert.Empty(registry.Pools);
        }

        [Fact]
        public void AnExtensionThatLeadsAnAnchorToNothingCostsItsEntryOnly()
        {
            ContentRegistry registry = Load(Silo + "<Pool Id=\"Anchors\"><Entry Ref=\"Silo\" /></Pool><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Anchors\" /></Theme>",
                "<Pool Id=\"Maybe\" NothingWeight=\"1\"><Entry Prefab=\"Hut\" /></Pool><Pool Id=\"A/Anchors\" Mode=\"Extend\"><Entry Ref=\"Maybe\" /><Entry Prefab=\"Barn\" /></Pool>");

            ContentMessage message = Assert.Single(Errors);
            Assert.Equal("B", message.Mod);
            Assert.Equal("A/Anchors", message.Id);
            Assert.Equal("the entry 'Maybe' this extension adds is left out: the anchor of theme 'A/Farm' draws from this pool, and the entry leads to pool 'Maybe', "
                + "which has a NothingWeight. An anchor must always give a piece, and any theme may use a pool for its anchor: what is added to another mod's pool must always give one", message.Text);
            Assert.Equal(new[] { "A/Silo", "B/Barn" }, registry.Pools["A/Anchors"].Entries.Select(e => e.Ref));
            Assert.True(registry.Themes.ContainsKey("A/Farm"));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AnEntryLeftOutOnlyOnTheWayThroughAnotherThatIsLeftOutStays(bool xFirst)
        {
            // B's M leads the anchor to B's own Z; C's N in B/X does too, but only through M.
            string x = "<Entry Ref=\"X\" />", y = "<Entry Ref=\"Y\" />";
            ContentRegistry registry = Load("<Pool Id=\"Anchors\"><Entry Prefab=\"Shed\" /></Pool><Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"Anchors\" /></Theme>",
                "<Pool Id=\"A/Anchors\" Mode=\"Extend\"><Entry Ref=\"M\" /></Pool><Pool Id=\"M\">" + (xFirst ? x + y : y + x) + "</Pool>"
                    + "<Pool Id=\"X\"><Entry Prefab=\"Hut\" /></Pool><Pool Id=\"Y\"><Entry Ref=\"Z\" /></Pool><Pool Id=\"Z\" NothingWeight=\"1\"><Entry Prefab=\"Barn\" /></Pool>",
                "<Pool Id=\"B/X\" Mode=\"Extend\"><Entry Ref=\"N\" /></Pool><Pool Id=\"N\" NothingWeight=\"1\"><Entry Prefab=\"Tank\" /></Pool>");

            Assert.DoesNotContain(Log.Messages, m => m.Mod == "C");
            ContentMessage message = Assert.Single(Errors);
            Assert.Equal("B", message.Mod);
            Assert.Equal("A/Anchors", message.Id);
            Assert.StartsWith("the entry 'M' this extension adds is left out: the anchor of theme 'A/T' draws from this pool, and the entry leads to pool 'Z', ", message.Text);
            Assert.Equal(new[] { "A/Shed" }, registry.Pools["A/Anchors"].Entries.Select(e => e.Ref));
            Assert.Equal(new[] { "B/Hut", "C/N" }, registry.Pools["B/X"].Entries.Select(e => e.Ref));
        }

        // The R01 mods: B's M leads A's anchor to B's own Z; C's N in B/X does too, through M.
        private ContentRegistry LoadCutThroughM(string anchors, string cExtension)
        {
            return Load("<Pool Id=\"Anchors\"><Entry Prefab=\"Shed\" />" + anchors + "</Pool><Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"Anchors\" /></Theme>",
                "<Pool Id=\"A/Anchors\" Mode=\"Extend\"><Entry Ref=\"M\" /></Pool><Pool Id=\"M\"><Entry Ref=\"X\" /><Entry Ref=\"Y\" /></Pool>"
                    + "<Pool Id=\"X\"><Entry Prefab=\"Hut\" /></Pool><Pool Id=\"Y\"><Entry Ref=\"Z\" /></Pool><Pool Id=\"Z\" NothingWeight=\"1\"><Entry Prefab=\"Barn\" /></Pool>",
                "<Pool Id=\"B/X\" Mode=\"Extend\">" + cExtension + "</Pool><Pool Id=\"N\" NothingWeight=\"1\"><Entry Prefab=\"Tank\" /></Pool>");
        }

        [Fact]
        public void AnEntryPutBackKeepsItsPlaceInItsPool()
        {
            // N is cut first and put back once M is gone; the entry after it stayed all along.
            ContentRegistry registry = LoadCutThroughM("", "<Entry Ref=\"N\" /><Entry Prefab=\"Trough\" />");

            Assert.DoesNotContain(Log.Messages, m => m.Mod == "C");
            Assert.Equal(new[] { "B/Hut", "C/N", "C/Trough" }, registry.Pools["B/X"].Entries.Select(e => e.Ref));
        }

        [Fact]
        public void AnEntryWithWeight0DoesNotKeepACutEntryReached()
        {
            // A's own entry for B/X is never picked, so once M is gone the anchor no longer
            // draws from B/X, and C's N goes back without a word.
            ContentRegistry registry = LoadCutThroughM("<Entry Ref=\"B/X\" Weight=\"0\" />", "<Entry Ref=\"N\" />");

            Assert.DoesNotContain(Log.Messages, m => m.Mod == "C");
            Assert.Equal("B", Assert.Single(Errors).Mod);
            Assert.Equal(new[] { "B/Hut", "C/N" }, registry.Pools["B/X"].Entries.Select(e => e.Ref));
        }

        [Fact]
        public void AnEntryWithWeight0DoesNotLeadAnAnchorToNothing()
        {
            ContentRegistry registry = Load(Silo + "<Pool Id=\"N\" NothingWeight=\"1\"><Entry Ref=\"Silo\" /></Pool><Pool Id=\"P\"><Entry Ref=\"Silo\" /><Entry Ref=\"N\" Weight=\"0\" /></Pool>"
                + "<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"P\" /></Theme><Theme Id=\"Other\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /><Slot Ref=\"N\">" + Scatter + "</Slot></Theme>");

            Assert.Empty(Errors);
            Assert.True(registry.Themes.ContainsKey("A/Farm"));
        }

        [Fact]
        public void AWrongDefinitionWithAnotherModsIdCostsOnlyItself()
        {
            ContentRegistry registry = Load(Silo + Farm, "<Structure Prefab=\"Silo\" MaxSlope=\"x\" /><Theme Id=\"Farm\" Owner=\"SPRT\" Weight=\"x\"><Anchor Ref=\"Silo\" /></Theme>");

            Assert.Equal(2, Errors.Count);
            Assert.Empty(Warnings);
            Assert.Equal("A", registry.Structures["A/Silo"].Mod);
            Assert.Equal("A", registry.Themes["A/Farm"].Mod);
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
                + "<Pool Id=\"All\"><Entry Ref=\"BadSlot\" /><Entry Ref=\"Good\" /></Pool><Theme Id=\"Yard\" Owner=\"SPRT\"><Anchor Ref=\"All\" /></Theme>");

            Assert.Equal(new[] { "A/All", "A/Good/#slot1" }, registry.Pools.Keys.OrderBy(k => k));
            // The mod has errors, and what they took out named Barrel and Crate; "nothing refers to this" would not be true.
            Assert.Empty(Warnings);
        }

        [Fact]
        public void TheyGoWhenValidationTakesTheirOwnerOrSlot()
        {
            ContentRegistry registry = Load(
                Silo + "<Structure Prefab=\"Yard\" Processing=\"Nope\"><Slot><Entry Prefab=\"Barrel\" />" + Scatter + "</Slot></Structure>"
                + "<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Yard\">" + Scatter + "</Slot><Slot><Entry Ref=\"Gone\" />" + Scatter + "</Slot></Theme>");

            Assert.Empty(registry.Pools);
            Assert.Empty(registry.Themes["A/Farm"].Slots);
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
                + "<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"P\" /></Theme>");

            Assert.True(registry.Themes.ContainsKey("A/Farm"));
            Assert.Equal("A/Silo", registry.Pools["A/P"].Entries.Single().Ref);
            Assert.DoesNotContain(Errors, m => m.Kind == "Theme");
        }

        [Fact]
        public void WhatAThemeLeavesBehindIsStillCleanedUp()
        {
            // The theme goes for its anchor pool's NothingWeight; the pool made for its slot goes with it.
            ContentRegistry registry = Load(Silo + "<Pool Id=\"P\" NothingWeight=\"1\"><Entry Ref=\"Silo\" /></Pool>"
                + "<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"P\" /><Slot><Entry Ref=\"Silo\" />" + Scatter + "</Slot></Theme>");

            Assert.Empty(registry.Themes);
            Assert.Equal("A/P", registry.Pools.Keys.Single());
        }

        [Fact]
        public void AnEntryWithWeight0ClosesNoCycle()
        {
            ContentRegistry registry = Load("<Structure Prefab=\"Hangar\"><Slot Ref=\"Inside\">" + Scatter + "</Slot></Structure>"
                + "<Pool Id=\"Inside\"><Entry Ref=\"Hangar\" Weight=\"0\" /><Entry Prefab=\"Car\" /></Pool><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Hangar\" /></Theme>");

            Assert.Equal("entry 'Hangar': its Weight is 0, so it is never picked", Assert.Single(Log.Messages).Text);
            Assert.True(registry.Themes.ContainsKey("A/Farm"));
        }

        // --- messages -----------------------------------------------------------------

        [Fact]
        public void ASlotForAStructureThatNamesAMissingSetSaysWhy()
        {
            Load(Silo + "<Structure Prefab=\"Shed\" Processing=\"Stirp\" /><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Shed\">" + Scatter + "</Slot></Theme>");

            Assert.Equal(2, Errors.Count);
            Assert.Equal("the slot for 'Shed' is dropped: 'Shed' is not used (see its error)", Errors[1].Text);
        }

        [Fact]
        public void AMissingLootSetCostsTheLootOnly()
        {
            // In the Defaults, in a profile, on a structure and on a theme: one error each, and everything stays in use.
            ContentRegistry registry = Load("<Defaults Loot=\"Gone\" /><StructureProfile Id=\"Building\" Loot=\"ProfileLoot\" />"
                + "<Structure Prefab=\"Silo\" /><Structure Prefab=\"Shed\" Profile=\"Building\" /><Structure Prefab=\"Hut\" Profile=\"Building\" /><Structure Prefab=\"Barn\" Loot=\"Own\" />"
                + "<Pool Id=\"All\"><Entry Ref=\"Silo\" /><Entry Ref=\"Shed\" /><Entry Ref=\"Hut\" /><Entry Ref=\"Barn\" /></Pool>"
                + "<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"All\" /></Theme><Theme Id=\"Camp\" Owner=\"SPRT\"><Anchor Ref=\"All\" /></Theme>");

            Assert.Equal(3, Errors.Count);
            Assert.Empty(Warnings);
            ContentMessage defaults = Errors.Single(m => m.Kind == "Defaults");
            Assert.StartsWith("Loot names 'Gone': no loot rule set has the id 'Gone'. theme '", defaults.Text);
            Assert.EndsWith(" take it from here and get no loot from it", defaults.Text);
            Assert.Contains(Errors, m => m.Kind == "StructureProfile" && m.Id == "Building"
                && m.Text == "Loot names 'ProfileLoot': no loot rule set has the id 'ProfileLoot'. structure 'Shed', structure 'Hut' take it from here and get no loot from it");
            Assert.Contains(Errors, m => m.Kind == "Structure" && m.Id == "Barn" && m.Text == "Loot names 'Own': no loot rule set has the id 'Own'. It gets no loot from it");

            Assert.Equal(4, registry.Structures.Count);
            Assert.Equal(2, registry.Themes.Count);
            Assert.Equal(0, registry.Disabled);
            Assert.Null(registry.Themes["A/Farm"].Loot);
            Assert.Equal("", registry.Structures["A/Shed"].Loot);
            Assert.Equal("", registry.Structures["A/Barn"].Loot);
            Assert.Null(registry.Structures["A/Silo"].Loot);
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
            Load(Silo + "<StructureProfile Id=\"Building\" MaxSlope=\"8\" /><Pool Id=\"P\" Profile=\"Building\"><Entry Ref=\"Silo\" /></Pool><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"P\" /></Theme>");

            Assert.Empty(Log.Messages);
        }

        // --- Required -----------------------------------------------------------------

        [Theory]
        [InlineData("Required=\"True\"")]
        [InlineData("Required=\"yes\"")]
        [InlineData("Required=\"\"")]
        public void ARequiredThatCantBeReadCountsAsRequired(string attribute)
        {
            ContentRegistry registry = Load(Silo + "<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Silo\" " + attribute + ">" + Scatter + "</Slot></Theme>");

            Assert.Equal(2, Errors.Count);
            Assert.Equal("slot 1 can't be used (see its error), and whether it is Required can't be told, so it is taken as Required and this theme is not used either", Errors[1].Text);
            Assert.Empty(registry.Themes);
        }

        [Fact]
        public void ARequiredFalseThatCanBeReadKeepsTheOwnerWhenTheProfileIsUnknown()
        {
            ContentRegistry registry = Load(Silo + "<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Silo\" Profile=\"Nope\" Required=\"false\">" + Scatter + "</Slot></Theme>");

            Assert.Single(Errors);
            Assert.Empty(registry.Themes["A/Farm"].Slots);
        }

        // --- anchors ------------------------------------------------------------------

        [Theory]
        [InlineData("<Anchor Ref=\"Silo\" Count=\"0\" />")]
        [InlineData("<Anchor Ref=\"Silo\" Count=\"0-1\" />")]
        [InlineData("<Anchor Ref=\"Silo\" Count=\"0-5\"><Line /></Anchor>")]
        public void AnAnchorsCountCantStartAt0(string anchor)
        {
            ContentRegistry registry = Load(Silo + "<Theme Id=\"Farm\" Owner=\"SPRT\">" + anchor + "</Theme>");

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
            ContentRegistry registry = Load(Silo + "<Theme Id=\"Farm\" Owner=\"SPRT\">" + anchor + slot + Scatter + "</Slot></Theme>");

            ContentMessage message = Assert.Single(Log.Messages);
            Assert.Equal(ContentSeverity.Warning, message.Severity);
            Assert.Equal("Theme", message.Kind);
            Assert.Equal(expected, message.Text);
            Assert.Single(registry.Themes["A/Farm"].Slots);
        }

        [Fact]
        public void ACountThatMayBe0IsFine()
        {
            Load(Silo + "<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Silo\" Count=\"0-2\" Chance=\"0.01\">" + Scatter + "</Slot></Theme>");

            Assert.Empty(Log.Messages);
        }

        // --- one id written twice -----------------------------------------------------

        [Theory]
        [InlineData("<Structure Prefab=\"Silo\" MaxSlope=\"abc\" /><Structure Prefab=\"Silo\" MaxSlope=\"20\" />", "Structure")]
        [InlineData("<Theme Id=\"Silo\" Owner=\"SPRT\" Weight=\"x\"><Anchor Ref=\"A\" /></Theme><Theme Id=\"Silo\" Owner=\"SPRT\"><Anchor Ref=\"A\" /></Theme>", "Theme")]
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
            // The entry goes with its structure; A's structures of the same ids have nothing to do with it.
            ContentRegistry registry = Load(Silo + "<Structure Prefab=\"Shed\" /><Structure Prefab=\"Car\" />" + Farm,
                "<Pool Id=\"P\"><Entry Prefab=\"Silo\" Wieght=\"5\" /><Entry Prefab=\"Shed\" Weight=\"x\" /><Entry Prefab=\"Hut\" /></Pool>"
                + "<Theme Id=\"Camp\" Owner=\"SPRT\"><Anchor Ref=\"P\" /><Slot><Entry Prefab=\"Car\" Wieght=\"9\" /><Entry Prefab=\"Hut2\" />" + Scatter + "</Slot></Theme>");

            Assert.Equal(3, Errors.Count);
            Assert.All(Errors, m => Assert.Equal("B", m.Mod));
            Assert.Equal("B/Hut", registry.Pools["B/P"].Entries.Single().Ref);
            Assert.Equal("B/Hut2", registry.Pools["B/Camp/#theme-slot1"].Entries.Single().Ref);
            // An inline entry with a wrong Weight still defines its structure, B's own.
            Assert.Equal("B", registry.Structures["B/Shed"].Mod);
            Assert.False(registry.Structures.ContainsKey("B/Silo"));
            Assert.False(registry.Structures.ContainsKey("B/Car"));
        }

        [Theory]
        [InlineData("<Theme Id=\"Farm\" Mode=\"extend\"><Slot Ref=\"Silo\">" + Scatter + "</Slot></Theme>")]
        [InlineData("<Theme Id=\"Farm\" Mode=\"Add\" Weight=\"2\"><Anchor Ref=\"Silo\" /></Theme>")]
        [InlineData("<Pool Id=\"P\" Mode=\"extend\" NothingWeight=\"1\"><Entry Ref=\"Silo\" /></Pool>")]
        public void AnUnreadableModeGivesOneMessage(string xml)
        {
            ContentRegistry registry = Load(Silo + Farm + "<Pool Id=\"P\"><Entry Ref=\"Silo\" /></Pool><Theme Id=\"Other\" Owner=\"SPRT\"><Anchor Ref=\"P\" /></Theme>", xml);

            Assert.Contains("the only Mode is Extend", Assert.Single(Log.Messages).Text);
            Assert.Equal("A", registry.Themes["A/Farm"].Mod);
            Assert.Equal(1, registry.Disabled);
        }

        // --- entries written in a slot ------------------------------------------------

        [Theory]
        [InlineData("<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor><Entry Ref=\"Silo\" /><Entry Ref=\"Sillo\" Weight=\"5\" /></Anchor></Theme>", "Theme", "Farm", "anchor: entry 'Sillo' is dropped: no structure or pool has the id 'Sillo'")]
        [InlineData("<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Silo\"><Scatter Distance=\"5\" /></Slot><Slot><Entry Ref=\"Sillo\" /><Entry Ref=\"Silo\" /><Scatter Distance=\"5\" /></Slot></Theme>",
            "Theme", "Farm", "slot 2: entry 'Sillo' is dropped: no structure or pool has the id 'Sillo'")]
        [InlineData("<Structure Prefab=\"Yard\"><Slot><Entry Ref=\"Sillo\" /><Entry Ref=\"Silo\" /><Scatter Distance=\"5\" /></Slot></Structure><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Yard\" /></Theme>",
            "Structure", "Yard", "slot 1: entry 'Sillo' is dropped: no structure or pool has the id 'Sillo'")]
        public void AWrongReferenceAmongASlotsEntriesIsAnError(string xml, string kind, string id, string expected)
        {
            ContentRegistry registry = Load(Silo + xml);

            ContentMessage message = Assert.Single(Log.Messages);
            Assert.Equal(ContentSeverity.Error, message.Severity);
            Assert.Equal(kind, message.Kind);
            Assert.Equal(id, message.Id);
            Assert.Equal(expected, message.Text);
            Assert.True(registry.Themes.ContainsKey("A/Farm"));
        }

        [Fact]
        public void MessagesAboutASlotsEntriesDontShowTheMadeUpPoolId()
        {
            Load(Silo + "<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /><Slot><Entry Ref=\"Silo\"><Conditions><Planets Allowed=\"Mars\" Blocked=\"Mars\" /></Conditions></Entry><Entry Ref=\"Gone\" />"
                + Scatter + "<Conditions><Planets Allowed=\"Pertam\" Blocked=\"Pertam\" /></Conditions></Slot></Theme>");

            // From the validator, about the entries and the slot; none from the scan.
            Assert.Contains(Errors, m => m.Text == "slot 1: entry 'Gone' is dropped: no structure or pool has the id 'Gone'");
            Assert.Contains(Warnings, m => m.Text.StartsWith("slot 1: entry 'Silo': every planet it allows is also blocked"));
            Assert.All(Log.Messages, m => Assert.DoesNotContain("#", m.Text + m.Id));
        }

        // --- warnings that would not be true ------------------------------------------

        [Fact]
        public void NothingIsCalledUnreferencedInAModWithARejectedDefinition()
        {
            Load("<Defaults Loot=\"\" /><Structure Prefab=\"Silo\" Profile=\"Building\" MaxHeightVariation=\"x\" /><StructureProfile Id=\"Building\" Loot=\"Basic\" />"
                + "<Pool Id=\"P\"><Entry Prefab=\"Shed\" /></Pool><Theme Id=\"Farm\" Owner=\"SPRT\" Weight=\"x\" Loot=\"Other\"><Anchor Ref=\"P\" /></Theme>"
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

        // --- what a mistake costs, and who is blamed for it ---------------------------

        [Theory]
        [InlineData("<Pool Id=\"P\"><Entry Prefab=\"Shed\" MaxSlope=\"x\"><Slot><Scatter Distance=\"5\" /><Entry Prefab=\"Inner\" /></Slot></Entry><Entry Prefab=\"Other\" /></Pool>")]
        [InlineData("<Pool Id=\"P\"><Entry Prefab=\"Shed\" Profile=\"Nope\" /><Entry Prefab=\"Other\" /></Pool>")]
        [InlineData("<Pool Id=\"P\"><Entry Prefab=\"Shed\"><Slot Ref=\"Other\" Required=\"true\" Chance=\"5\"><Scatter Distance=\"5\" /></Slot></Entry><Entry Prefab=\"Other\" /></Pool>")]
        [InlineData("<Pool Id=\"P\"><Entry Prefab=\"Shed\" /><Entry Prefab=\"Other\" /></Pool><Pool Id=\"Q\"><Entry Prefab=\"Shed\" /></Pool>")]
        public void AnInlineEntryNeverReachesAnotherModsStructure(string pools)
        {
            // B's structure 'Shed' is rejected in four different ways; its entry must go
            // with it and not become a reference to A's 'Shed'.
            ContentRegistry registry = Load("<Structure Id=\"Shed\" Prefab=\"AShed\" />" + Silo + Farm, pools + "<Theme Id=\"Camp\" Owner=\"SPRT\"><Anchor Ref=\"P\" /></Theme>");

            Assert.Equal("B/Other", registry.Pools["B/P"].Entries.Single().Ref);
            Assert.Equal("A", registry.Structures["A/Shed"].Mod);
            Assert.False(registry.Structures.ContainsKey("B/Shed"));
            Assert.True(registry.Themes.ContainsKey("B/Camp"));
        }

        [Fact]
        public void AStructureWithoutAPrefabStillClashesAndItsSlotsAreRead()
        {
            ModContent content = TestContent.Build(Log, "<Structure Id=\"X\"><Slot><Entry Prefab=\"In\" />" + Scatter + "</Slot></Structure><Structure Id=\"X\" Prefab=\"P\" />");

            Assert.Equal(2, Log.ErrorCount);
            Assert.Equal("a structure needs a Prefab", Log.Messages[0].Text);
            Assert.StartsWith("defined 2 times in this mod", Log.Messages[1].Text);
            Assert.Equal("In", content.Structures.Single().Id);
        }

        [Fact]
        public void AnExtensionIsNotBlamedForACycleOfTheDefinitionsThemselves()
        {
            Load("<Pool Id=\"P\"><Entry Ref=\"Q\" /></Pool><Pool Id=\"Q\"><Entry Ref=\"P\" /></Pool>", "<Pool Id=\"A/P\" Mode=\"Extend\"><Entry Ref=\"Q\" /></Pool>");

            Assert.Equal(2, Errors.Count);
            Assert.All(Errors, m => Assert.Equal("A", m.Mod));
        }

        [Fact]
        public void AnExtensionIsNotBlamedForAnAnchorThatLeadsToNothingAnyway()
        {
            ContentRegistry registry = Load(Silo + "<Pool Id=\"N\" NothingWeight=\"1\"><Entry Ref=\"Silo\" /></Pool><Pool Id=\"P\"><Entry Ref=\"N\" /></Pool><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"P\" /></Theme>",
                "<Pool Id=\"A/P\" Mode=\"Extend\"><Entry Ref=\"A/N\" /></Pool>");

            ContentMessage error = Assert.Single(Errors);
            Assert.Equal("A", error.Mod);
            Assert.Equal("Theme", error.Kind);
            Assert.Empty(registry.Themes);
        }

        [Fact]
        public void EveryRejectedExtensionCounts()
        {
            ContentRegistry registry = Load(Silo + Farm + "<Pool Id=\"P\"><Entry Ref=\"Silo\" /></Pool><Theme Id=\"Other\" Owner=\"SPRT\"><Anchor Ref=\"P\" /></Theme>",
                "<Theme Id=\"A/Farm\" Mode=\"Extend\" Weight=\"1\" /><Theme Id=\"A/Farm\" Mode=\"Extend\" Weight=\"2\" /><Pool Id=\"A/P\" Mode=\"Extend\" NothingWeight=\"1\" />");

            Assert.Equal(3, Errors.Count);
            Assert.Equal(3, registry.Disabled);
        }

        [Theory]
        [InlineData("<Pool Id=\"P\"><Entry Ref=\"Shed\" Wieght=\"2\" /><Entry Ref=\"Silo\" /></Pool><Theme Id=\"Camp\" Owner=\"SPRT\"><Anchor Ref=\"P\" /></Theme>")]
        [InlineData("<Pool Id=\"P\"><Entry Ref=\"Silo\" /></Pool><Theme Id=\"Camp\" Owner=\"SPRT\"><Anchor Ref=\"P\" /><Slot Ref=\"Shed\" Count=\"x\"><Scatter Distance=\"5\" /></Slot></Theme>")]
        [InlineData("<Pool Id=\"P\"><Entry Ref=\"Silo\" /></Pool><Theme Id=\"Camp\" Owner=\"SPRT\"><Anchor Ref=\"P\" /></Theme><Theme Id=\"A/Nowhere\" Mode=\"Extend\"><Slot Ref=\"Shed\"><Scatter Distance=\"5\" /></Slot></Theme>")]
        public void NothingIsCalledUnreferencedAfterADroppedEntrySlotOrSkippedExtension(string xml)
        {
            // What was dropped or skipped named 'Shed'.
            Load(Silo + "<Structure Prefab=\"Shed\" />" + xml);

            Assert.DoesNotContain(Warnings, m => m.Text.StartsWith("no pool, slot or anchor refers"));
        }

        [Fact]
        public void AMissingSetNamedInAProfileIsReportedOnceAtTheProfile()
        {
            // Reached directly and as a pool's profile, from another file than the profile's.
            var files = TestContent.Read(Log, "A", "<StructureProfile Id=\"B\" Processing=\"Nope\" />",
                "<Structure Prefab=\"S1\" Profile=\"B\" /><Pool Id=\"P\" Profile=\"B\"><Entry Prefab=\"S2\" /><Entry Prefab=\"S3\" Processing=\"\" /></Pool><Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"P\" /></Theme>");
            ModContent content = DefinitionBuilder.Build(files, Log);
            ValueResolver.Resolve(content, new System.Collections.Generic.Dictionary<string, ModContent> { { content.Id, content } }, Log);
            ContentRegistry registry = RegistryMerger.Merge(new[] { content }, Log);
            ContentValidator.Run(registry, new Scrapyard.UnitTests.Prefabs.FakeGameData { AnyPrefab = true });

            ContentMessage error = Assert.Single(Errors);
            Assert.Equal(ContentFileReader.ManifestPath, error.File);
            Assert.Equal("StructureProfile", error.Kind);
            Assert.Equal("B", error.Id);
            Assert.Equal("A/S3", registry.Structures.Keys.Single());
        }

        [Theory]
        [InlineData("<ClearInventories Typ=\"CargoContainer\" />")]
        [InlineData("<ClearInventories Type=\"\" Typ=\"CargoContainer\" />")]
        public void AMistypedAttributeOnAClearingRuleCostsTheSet(string rule)
        {
            // Read without its mistyped attribute, the rule would clear every block.
            ContentRegistry registry = Load(Silo + "<ProcessingRules Id=\"Clean\"><ClearInventories Type=\"Beacon\" />" + rule + "</ProcessingRules>"
                + "<Structure Prefab=\"Shed\" Processing=\"Clean\" /><Pool Id=\"P\"><Entry Ref=\"Silo\" /><Entry Ref=\"Shed\" /></Pool><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"P\" /></Theme>");

            Assert.Equal(3, Errors.Count);
            Assert.Equal("ProcessingRules", Errors[0].Kind);
            Assert.Equal("Clean", Errors[0].Id);
            Assert.Equal("<ClearInventories>: unknown attribute 'Typ'. The whole rule set is not used", Errors[0].Text);
            Assert.StartsWith("this set has an error (see above)", Errors[1].Text);
            Assert.StartsWith("Processing names 'Clean': the processing rule set 'Clean' has an error of its own and is not used", Errors[2].Text);
            Assert.Empty(registry.ProcessingRuleSets);
            Assert.Equal("A/Silo", registry.Structures.Keys.Single());
        }

        [Theory]
        [InlineData("ClearInventories")]
        [InlineData("RemoveBlocks")]
        public void ASelectorWithTheSchemaInstancePrefixCostsTheSet(string element)
        {
            // The serializer drops xsi:Subtype: the clearing rule would clear every block.
            ContentRegistry registry = Load(Silo + "<ProcessingRules Id=\"Clean\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\"><" + element + " xsi:Subtype=\"Freight2\" /></ProcessingRules>"
                + "<Structure Prefab=\"Shed\" Processing=\"Clean\" /><Pool Id=\"P\"><Entry Ref=\"Silo\" /><Entry Ref=\"Shed\" /></Pool><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"P\" /></Theme>");

            Assert.Equal(3, Errors.Count);
            Assert.Equal("<" + element + ">: unknown attribute 'xsi:Subtype'. The whole rule set is not used", Errors[0].Text);
            Assert.StartsWith("this set has an error (see above)", Errors[1].Text);
            Assert.StartsWith("Processing names 'Clean': the processing rule set 'Clean' has an error of its own and is not used", Errors[2].Text);
            Assert.Empty(registry.ProcessingRuleSets);
            Assert.Equal("A/Silo", registry.Structures.Keys.Single());
        }

        [Fact]
        public void AWrongProcessingRuleCostsWhatNamesTheSet()
        {
            ContentRegistry registry = Load(Silo + "<ProcessingRules Id=\"Clean\"><RemoveBlocks Type=\"Warhead\" Nmae=\"x\" /><RemoveBlocks Type=\"Beacon\" /></ProcessingRules>"
                + "<Structure Prefab=\"Shed\" Processing=\"Clean\" /><Pool Id=\"P\"><Entry Ref=\"Silo\" /><Entry Ref=\"Shed\" /></Pool><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"P\" /></Theme>");

            Assert.Equal(3, Errors.Count);
            Assert.Equal("ProcessingRules", Errors[0].Kind);
            Assert.Equal("Clean", Errors[0].Id);
            Assert.Equal("<RemoveBlocks>: unknown attribute 'Nmae'. The whole rule set is not used", Errors[0].Text);
            Assert.StartsWith("Processing names 'Clean': the processing rule set 'Clean' has an error of its own and is not used", Errors[2].Text);
            Assert.Empty(registry.ProcessingRuleSets);
            Assert.Equal("A/Silo", registry.Structures.Keys.Single());
        }

        [Fact]
        public void InvalidSignalColourAndRangeLeaveTheDefaultLabelInUse()
        {
            ContentRegistry registry = Load("<Defaults Owner=\"SCRAP\"><Signal Label=\"Scrapyard\" Colour=\"red\"><Range Visible=\"5000\" /></Signal></Defaults>" + Silo + Farm);

            Assert.Empty(Errors);
            Assert.Equal(2, Warnings.Count);
            Assert.Equal("Scrapyard", registry.Themes["A/Farm"].Signal.Label);
            Assert.Equal(0xFFC341, registry.Themes["A/Farm"].Signal.Colour);
        }

        [Fact]
        public void AThemeCanTurnOffItsSignal()
        {
            ContentRegistry registry = Load(Silo + "<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /><Signal Enabled=\"false\" /></Theme>");

            Assert.Empty(Log.Messages);
            Assert.False(registry.Themes["A/Farm"].Signal.Enabled);
        }

        [Fact]
        public void IdsAreComparedExactly()
        {
            ContentRegistry registry = Load(Silo + "<Pool Id=\"Anchors\"><Entry Ref=\"Silo\" /></Pool><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"anchors\" /></Theme>");

            Assert.Contains(Errors, m => m.Text.StartsWith("the anchor can't be placed: no structure or pool has the id 'anchors'"));
            Assert.Empty(registry.Themes);
        }

        // --- the order of the validator's passes ---------------------------------------

        [Fact]
        public void APoolThatGoesForACycleIsNotHeldAgainstAnAnchor()
        {
            // N has a NothingWeight, but it goes with the cycle before anchors are checked.
            ContentRegistry registry = Load("<Structure Prefab=\"S\"><Slot Ref=\"S\">" + Scatter + "</Slot></Structure><Structure Prefab=\"Hut\" />"
                + "<Pool Id=\"N\" NothingWeight=\"1\"><Entry Ref=\"S\" /></Pool><Pool Id=\"P\"><Entry Ref=\"N\" /><Entry Ref=\"Hut\" /></Pool>"
                + "<Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"P\" /></Theme>");

            Assert.DoesNotContain(Errors, m => m.Kind == "Theme");
            Assert.Equal("A/Hut", registry.Pools["A/P"].Entries.Single().Ref);
            Assert.True(registry.Themes.ContainsKey("A/T"));
        }

        [Fact]
        public void APoolLeftWithNothingToGiveAfterTheAnchorCheckGoesToo()
        {
            // The anchor check leaves B's entry out of P, and P then has no weight left.
            ContentRegistry registry = Load("<Structure Prefab=\"a\" /><Pool Id=\"P\"><Entry Ref=\"a\" Weight=\"0\" /></Pool><Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"P\" /></Theme>",
                "<Pool Id=\"N\" NothingWeight=\"1\"><Entry Prefab=\"b\" /></Pool><Pool Id=\"A/P\" Mode=\"Extend\"><Entry Ref=\"N\" /></Pool>");

            Assert.False(registry.Pools.ContainsKey("A/P"));
            Assert.Empty(registry.Themes);
        }
    }
}
