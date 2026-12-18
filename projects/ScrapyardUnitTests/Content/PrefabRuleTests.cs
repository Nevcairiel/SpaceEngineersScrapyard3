using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.UnitTests.Prefabs;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    /// <summary>What the validator checks once the prefabs are measured: pinned slots and loot.</summary>
    public class PrefabRuleTests : PipelineTestBase
    {
        private const string Why = "A pinned piece touches no terrain, and the game doesn't keep such a grid static; a static piece beside its parent is pinned with OnGround=\"true\"";
        private const string Theme = "<Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"Hall\" /></Theme>";
        private const string Structures = "<Structure Prefab=\"Shed\" /><Structure Prefab=\"Cart\" />";

        // Shed and Hall have a static grid, Cart has none. Hall is one large block: 2.5 m each way.
        public PrefabRuleTests()
        {
            Game = new FakeGameData { AnyDefinition = true }
                .With(new PrefabBuilder("Hall").Grid(isStatic: true).Armor(0, 0, 0).Build())
                .With(new PrefabBuilder("Shed").Grid(isStatic: true).Armor(0, 0, 0).Build())
                .With(new PrefabBuilder("Cart").Grid(large: false).Armor(0, 0, 0).Build());
        }

        private static string Pin(double x = 1, bool onGround = false)
        {
            return "<Pinned" + (onGround ? " OnGround=\"true\"" : "") + "><Offset x=\"" + x.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\" y=\"0\" z=\"0\" /></Pinned>";
        }

        private static string Hall(string slotRef, string slotAttributes = "", string pin = null)
        {
            return "<Structure Prefab=\"Hall\"><Slot Ref=\"" + slotRef + "\"" + slotAttributes + ">" + (pin ?? Pin()) + "</Slot></Structure>";
        }

        // Every message, as "E|W mod Kind 'id': text".
        private List<string> All()
        {
            return Log.Messages.Select(m => (m.Severity == ContentSeverity.Error ? "E " : "W ") + m.Mod + " " + m.Kind + " '" + m.Id + "': " + m.Text).ToList();
        }

        // Every message but the "nothing refers to this" ones, as "E|W mod Kind 'id': text".
        private List<string> Said()
        {
            return Log.Messages.Where(m => !m.Text.StartsWith("no ") && !m.Text.StartsWith("nothing "))
                .Select(m => (m.Severity == ContentSeverity.Error ? "E " : "W ") + m.Mod + " " + m.Kind + " '" + m.Id + "': " + m.Text).ToList();
        }

        // ---- A plain pinned slot places dynamic pieces only ----

        [Fact]
        public void APlainPinnedSlotThatCanPlaceAStaticStructureIsAnError()
        {
            ContentRegistry registry = Load(Hall("Shed") + Structures + Theme);

            Assert.Equal(new[] { "E A Structure 'Hall': the pinned slot for 'Shed' can place structure 'Shed', which has a static grid. " + Why + ". The slot is not used" }, Said());
            Assert.Empty(registry.Structures["A/Hall"].Slots);
            Assert.Single(registry.Themes);
        }

        [Theory]
        [InlineData("<Pinned>")]
        [InlineData("<Pinned Yaw='90'>")]
        public void ThroughAPoolAndAPoolInAPoolToo(string start)
        {
            ContentRegistry registry = Load(Hall("P", pin: Pin().Replace("<Pinned>", start)) + Structures + Theme
                + "<Pool Id=\"P\"><Entry Ref=\"Cart\" /><Entry Ref=\"Q\" /></Pool><Pool Id=\"Q\"><Entry Ref=\"Shed\" /></Pool>");

            Assert.Equal(new[] { "E A Structure 'Hall': the pinned slot for 'P' can place structure 'Shed', which has a static grid. " + Why + ". The slot is not used" }, Said());
            Assert.Empty(registry.Structures["A/Hall"].Slots);
        }

        [Fact]
        public void ThroughEntriesWrittenInTheSlotToo()
        {
            ContentRegistry registry = Load("<Structure Prefab=\"Hall\"><Slot><Entry Ref=\"Cart\" /><Entry Ref=\"Shed\" />" + Pin() + "</Slot></Structure>" + Structures + Theme);

            Assert.Equal(new[] { "E A Structure 'Hall': the pinned slot for its own entries (slot 1) can place structure 'Shed', which has a static grid. " + Why + ". The slot is not used" }, Said());
            Assert.DoesNotContain(registry.Pools.Values, p => p.Generated);
        }

        [Fact]
        public void WithOnGroundAStaticStructureIsFine()
        {
            ContentRegistry registry = Load(Hall("Shed", pin: Pin(onGround: true)) + Structures + Theme);

            Assert.Empty(Said());
            Assert.Single(registry.Structures["A/Hall"].Slots);
        }

        [Fact]
        public void AnEntryWithAWeightOfZeroDoesNotCount()
        {
            Load(Hall("P") + Structures + Theme + "<Pool Id=\"P\"><Entry Ref=\"Cart\" /><Entry Ref=\"Shed\" Weight=\"0\" /></Pool>");

            Assert.Equal(new[] { "W A Pool 'P': entry 'Shed': its Weight is 0, so it is never picked" }, Said());
        }

        [Fact]
        public void AStaticStructureThatAnotherErrorTakesOutIsNotBlamed()
        {
            ContentRegistry registry = Load(Hall("P") + "<Structure Prefab=\"Shed\" Processing=\"Nope\" /><Structure Prefab=\"Cart\" />" + Theme
                + "<Pool Id=\"P\"><Entry Ref=\"Cart\" /><Entry Ref=\"Shed\" /></Pool>");

            Assert.DoesNotContain(Said(), m => m.Contains("pinned slot"));
            Assert.Single(registry.Structures["A/Hall"].Slots);
        }

        [Fact]
        public void ARequiredSlotTakesItsOwnerWithIt()
        {
            ContentRegistry registry = Load(Hall("Shed", " Required=\"true\"") + Structures + Theme);

            Assert.Equal(new[]
            {
                "E A Structure 'Hall': the Required pinned slot for 'Shed' can place structure 'Shed', which has a static grid. " + Why + ". So this structure is not used either",
                "E A Theme 'T': the anchor can't be placed: 'Hall' is not used (see its error). A theme can't do without its anchor, so it is not used",
            }, Said());
            Assert.Equal(new[] { "A/Shed", "A/Cart" }, registry.Structures.Keys);
            Assert.Empty(registry.Themes);
        }

        [Fact]
        public void ARequiredSlotOfAThemeTakesTheThemeWithIt()
        {
            ContentRegistry registry = Load(Structures + "<Structure Prefab=\"Hall\" /><Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"Hall\" /><Slot Ref=\"Shed\" Required=\"true\">" + Pin() + "</Slot></Theme>");

            Assert.Equal(new[] { "E A Theme 'T': the Required pinned slot for 'Shed' can place structure 'Shed', which has a static grid. " + Why + ". So this theme is not used either" }, Said());
            Assert.Empty(registry.Themes);
        }

        [Fact]
        public void ARequiredSlotOfAnotherModsThemeExtensionCostsThatExtension()
        {
            ContentRegistry registry = Load(
                "<Structure Prefab=\"Hall\" /><Structure Prefab=\"Cart\" />" + Theme,
                "<Structure Prefab=\"Shed\" /><Theme Id=\"A/T\" Mode=\"Extend\"><Slot Ref=\"Shed\" Required=\"true\">" + Pin() + "</Slot><Slot Ref=\"A/Cart\">" + Scatter + "</Slot></Theme>");

            Assert.Equal(new[]
            {
                "E B Theme 'A/T': the Required pinned slot for 'Shed' can place structure 'Shed', which has a static grid. " + Why + ". So this extension of the theme is not used; the theme itself stays",
            }, Said());
            Assert.Empty(registry.Themes["A/T"].Slots);
            Assert.Equal(1, registry.Disabled);
        }

        [Fact]
        public void AnExtensionTakenOutForItsPinnedSlotIsSkippedInTheInventory()
        {
            ContentRegistry registry = Load(
                "<Structure Prefab=\"Hall\" /><Structure Prefab=\"Cart\" />" + Theme,
                "<Structure Prefab=\"Shed\" /><Theme Id=\"A/T\" Mode=\"Extend\"><Slot Ref=\"Shed\" Required=\"true\">" + Pin() + "</Slot><Slot Ref=\"A/Cart\">" + Scatter + "</Slot></Theme>");

            Assert.Contains("  Extension  A/T  Scrapyard/Manifest.xml  skipped\n", Scrapyard.Engine.Reports.ContentReports.Inventory(registry).Text);
        }

        [Fact]
        public void TwoWrongSlotsAreBothSaidWhateverTheirOrder()
        {
            // The hall's Required slot takes the hall out; the yard's slot for the hall is wrong all the same.
            Game.With(new PrefabBuilder("Yard").Grid(isStatic: true).Armor(0, 0, 0).Build());

            Load(Hall("Shed", " Required=\"true\"") + Structures + "<Structure Prefab=\"Yard\"><Slot Ref=\"Hall\">" + Pin() + "</Slot></Structure>"
                + "<Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"Yard\" /></Theme>");

            Assert.Equal(new[]
            {
                "E A Structure 'Hall': the Required pinned slot for 'Shed' can place structure 'Shed', which has a static grid. " + Why + ". So this structure is not used either",
                "E A Structure 'Yard': the pinned slot for 'Hall' can place structure 'Hall', which has a static grid. " + Why + ". The slot is not used",
            }, Said());
        }

        // ---- What another mod adds to a pool a pinned slot draws from ----

        private const string ModWithCars = "<Structure Prefab=\"Cart\" /><Pool Id=\"Cars\"><Entry Ref=\"Cart\" /></Pool>" + Theme;
        private const string ModThatAddsAShed = "<Structure Prefab=\"Shed\" /><Pool Id=\"A/Cars\" Mode=\"Extend\"><Entry Ref=\"Shed\" /></Pool>";

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AStaticStructureAddedToAPinnedSlotsPoolByAnotherModCostsThatEntry(bool addOnFirst)
        {
            string a = "A|" + Hall("Cars") + ModWithCars, b = "B|" + ModThatAddsAShed;
            ContentRegistry registry = addOnFirst ? LoadNamed(b, a) : LoadNamed(a, b);

            Assert.Equal(new[]
            {
                "E B Pool 'A/Cars': the entry 'Shed' this extension adds is left out: a pinned slot of structure 'A/Hall' can draw from this pool, and the entry is a structure with a static grid. " + Why,
            }, Said());
            Assert.Equal(new[] { "A/Cart" }, registry.Pools["A/Cars"].Entries.Select(e => e.Ref));
            Assert.Single(registry.Structures["A/Hall"].Slots);
            Assert.Single(registry.Themes);
        }

        [Fact]
        public void TheEntryThatLeadsThereThroughItsOwnPoolIsTheOneLeftOut()
        {
            ContentRegistry registry = Load(Hall("Cars") + ModWithCars,
                "<Structure Prefab=\"Shed\" /><Pool Id=\"Mine\"><Entry Ref=\"Shed\" /></Pool><Pool Id=\"A/Cars\" Mode=\"Extend\"><Entry Ref=\"Mine\" /></Pool>");

            Assert.Equal(new[]
            {
                "E B Pool 'A/Cars': the entry 'Mine' this extension adds is left out: a pinned slot of structure 'A/Hall' can draw from this pool, and the entry leads to structure 'Shed', which has a static grid. " + Why,
            }, Said());
            Assert.Single(registry.Pools["A/Cars"].Entries);
            Assert.Single(registry.Pools["B/Mine"].Entries);
        }

        [Fact]
        public void TheSameEntryIsUsedWhenNoPlainPinnedSlotDrawsFromThePool()
        {
            ContentRegistry registry = Load(Hall("Cars", pin: Pin(onGround: true)) + ModWithCars, ModThatAddsAShed);

            Assert.Empty(Said());
            Assert.Equal(2, registry.Pools["A/Cars"].Entries.Count);
        }

        // ---- An offset far from the parent ----

        [Theory]
        [InlineData(3.75, false)]
        [InlineData(-3.5, false)]
        [InlineData(4, true)]
        [InlineData(-4, true)]
        public void APinnedOffsetFarOutsideTheParentIsAWarning(double x, bool warns)
        {
            // The hall reaches 1.25 m to each side; grown by its longest side, 2.5 m, that is 3.75 m.
            Load(Hall("Cart", pin: Pin(x)) + Structures + Theme);

            Assert.Equal(warns
                ? new[] { "W A Structure 'Hall': the pinned slot for 'Cart': its Offset puts the piece far outside this structure. Check its signs and its axes: y is up and -z is forward" }
                : new string[0], Said());
        }

        [Fact]
        public void AFootprintCountsTogetherWithWhatWasMeasured()
        {
            // The pivot moves to the footprint, 6 m along x: the block then lies at -7.25 to -4.75
            // and the footprint at -1 to 1. Together they are 8.25 m long, so anything within
            // -15.5 to 9.25 is near enough; either box alone would not reach -12.
            Load("<Structure Prefab=\"Hall\"><Footprint><Min x=\"5\" y=\"0\" z=\"-1\" /><Max x=\"7\" y=\"2\" z=\"1\" /></Footprint><Slot Ref=\"Cart\">" + Pin(-12) + "</Slot><Slot Ref=\"Cart\">"
                + Pin(9) + "</Slot></Structure>" + Structures + Theme);

            Assert.Empty(Said());
        }

        [Fact]
        public void OnAThemesSlotOnlyWhenItHoldsForEveryStructureTheAnchorCanBe()
        {
            // A second anchor of five blocks in a row: 12.5 m long, so 10 m to the side is near enough.
            Game.With(new PrefabBuilder("Long").Grid(isStatic: true).Armor(0, 0, 0).Armor(1, 0, 0).Armor(2, 0, 0).Armor(3, 0, 0).Armor(4, 0, 0).Build());
            const string Slot = "<Slot Ref=\"Cart\">";
            string content = Structures + "<Structure Prefab=\"Hall\" /><Structure Prefab=\"Long\" />";

            Load(content + "<Pool Id=\"Anchors\"><Entry Ref=\"Hall\" /><Entry Ref=\"Long\" /></Pool><Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"Anchors\" />" + Slot + Pin(10) + "</Slot></Theme>");
            Assert.Empty(Said());

            Load(content + "<Pool Id=\"Anchors\"><Entry Ref=\"Hall\" /><Entry Ref=\"Long\" /></Pool><Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"Anchors\" />" + Slot + Pin(40) + "</Slot></Theme>");
            Assert.Equal(new[] { "W A Theme 'T': the pinned slot for 'Cart': its Offset puts the piece far outside every structure the anchor can be. Check its signs and its axes: y is up and -z is forward" }, Said());

            Load(Structures + "<Structure Prefab=\"Hall\" /><Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"Hall\" />" + Slot + Pin(10) + "</Slot></Theme>");
            Assert.Equal(new[] { "W A Theme 'T': the pinned slot for 'Cart': its Offset puts the piece far outside the anchor's structure. Check its signs and its axes: y is up and -z is forward" }, Said());
        }

        [Fact]
        public void AnOffsetOnTheGroundIsNotChecked()
        {
            Load(Hall("Cart", pin: Pin(100, onGround: true)) + Structures + Theme);

            Assert.Empty(Said());
        }

        // ---- Loot and processing against the game ----

        private const string Loot = "<Structure Prefab=\"Hall\" Loot=\"L\" />" + Theme;

        private void OnlyTheseExist()
        {
            Game = new FakeGameData()
                .With(new PrefabBuilder("Hall").Grid(isStatic: true).Armor(0, 0, 0).Block("CargoContainer", "Small", 1, 0, 0).Build())
                .WithContainer("Box").WithBlock("CargoContainer", "Small");
        }

        [Fact]
        public void AMissingContainerTypeCostsTheRule()
        {
            OnlyTheseExist();

            ContentRegistry registry = Load(Loot + "<LootRules Id=\"L\"><Rule Container=\"Nope\" Count=\"1\"><Block Type=\"CargoContainer\" /></Rule>"
                + "<Rule Container=\"Box\" Count=\"1\"><Block Type=\"CargoContainer\" /></Rule></LootRules>");

            Assert.Equal(new[] { "E A LootRules 'L': rule 1: Container=\"Nope\": the game has no container type with this name. The rule is left out" }, Said());
            Assert.Equal(2, Assert.Single(registry.LootRuleSets["A/L"].Rules).Number);
            Assert.Equal("A/L", registry.Structures["A/Hall"].Loot);
        }

        private const string SetFillsNothing = "W A LootRules 'L': the set has no rule that can be used, so it fills nothing";

        [Fact]
        public void AContainerTypeWithoutItemsCostsTheRuleWithoutTheLaterWarnings()
        {
            OnlyTheseExist();
            Game.WithEmptyContainer("Bare");

            // Rule 1 would get warnings for its Count of 0 and its unknown block, were it kept.
            ContentRegistry registry = Load(Loot + "<LootRules Id=\"L\"><Rule Container=\"Bare\" Count=\"0\"><Block Type=\"Modded\" /></Rule>"
                + "<Rule Container=\"Box\" Count=\"1\"><Block Type=\"CargoContainer\" /></Rule></LootRules>");

            Assert.Equal(new[] { "E A LootRules 'L': rule 1: Container=\"Bare\": the game's container type with this name holds no items, so the rule would fill nothing. The rule is left out" },
                Said());
            Assert.Equal(2, Assert.Single(registry.LootRuleSets["A/L"].Rules).Number);
        }

        [Fact]
        public void ANamedSetWrittenWithoutRulesFillsNothing()
        {
            OnlyTheseExist();

            ContentRegistry registry = Load(Loot + "<LootRules Id=\"L\" />");

            Assert.Equal(new[] { SetFillsNothing }, Said());
            Assert.Equal("A/L", registry.Structures["A/Hall"].Loot);
        }

        [Fact]
        public void ASetEmptiedByItsLastRulesMissingTypeFillsNothing()
        {
            OnlyTheseExist();

            ContentRegistry registry = Load(Loot + "<LootRules Id=\"L\"><Rule Container=\"Nope\" Count=\"1\"><Block Type=\"CargoContainer\" /></Rule></LootRules>");

            // Said also to a mod with errors.
            Assert.Equal(new[] { "E A LootRules 'L': rule 1: Container=\"Nope\": the game has no container type with this name. The rule is left out", SetFillsNothing }, Said());
            Assert.Empty(registry.LootRuleSets["A/L"].Rules);
            Assert.Equal("A/L", registry.Structures["A/Hall"].Loot);
        }

        [Fact]
        public void ASetEmptiedByATypeWithoutItemsFillsNothing()
        {
            OnlyTheseExist();
            Game.WithEmptyContainer("Bare");

            Load(Loot + "<LootRules Id=\"L\"><Rule Container=\"Bare\" Count=\"1\"><Block Type=\"CargoContainer\" /></Rule></LootRules>");

            Assert.Equal(new[]
            {
                "E A LootRules 'L': rule 1: Container=\"Bare\": the game's container type with this name holds no items, so the rule would fill nothing. The rule is left out",
                SetFillsNothing,
            }, Said());
        }

        [Fact]
        public void AnEmptySetNamedByAProfileOrTheDefaultsOrAnotherModFillsNothing()
        {
            OnlyTheseExist();

            Load("<Defaults Loot=\"L\" /><StructureProfile Id=\"Unused\" Loot=\"M\" /><LootRules Id=\"L\" /><LootRules Id=\"M\" /><LootRules Id=\"N\" />",
                "<Structure Prefab=\"Hall\" Loot=\"A/N\" />" + Theme);

            Assert.Equal(new[]
            {
                SetFillsNothing,
                "W A LootRules 'M': the set has no rule that can be used, so it fills nothing",
                "W A LootRules 'N': the set has no rule that can be used, so it fills nothing",
                "W A StructureProfile 'Unused': nothing names this profile",
            }, All().OrderBy(line => line, System.StringComparer.Ordinal));
        }

        [Fact]
        public void AnEmptySetNamedOnlyByAThemeFillsNothing()
        {
            OnlyTheseExist();

            Load("<Structure Prefab=\"Hall\" /><Theme Id=\"T\" Owner=\"SPRT\" Loot=\"L\"><Anchor Ref=\"Hall\" /></Theme><LootRules Id=\"L\" />");

            Assert.Equal(new[] { SetFillsNothing }, All());
        }

        [Fact]
        public void OfTwoModsEmptySetsOfOneNameOnlyTheNamedOneFillsNothing()
        {
            OnlyTheseExist();

            Load("<LootRules Id=\"L\" />", "<Structure Prefab=\"Hall\" Loot=\"L\" />" + Theme + "<LootRules Id=\"L\" />");

            Assert.Equal(new[]
            {
                "W A LootRules 'L': no structure, profile, theme or mod default names this loot rule set",
                "W B LootRules 'L': the set has no rule that can be used, so it fills nothing",
            }, All().OrderBy(line => line, System.StringComparer.Ordinal));
        }

        [Fact]
        public void AnEmptySetNothingNamesIsOnlyUnreferenced()
        {
            OnlyTheseExist();

            Load("<Structure Prefab=\"Hall\" />" + Theme + "<LootRules Id=\"L\" />");

            Assert.Empty(Said());
            Assert.Equal("no structure, profile, theme or mod default names this loot rule set", Assert.Single(Log.Messages).Text);
        }

        [Fact]
        public void AnUnknownBlockTypeIsAWarning()
        {
            OnlyTheseExist();

            ContentRegistry registry = Load("<Structure Prefab=\"Hall\" Loot=\"L\" Processing=\"Strip\" />" + Theme
                + "<LootRules Id=\"L\"><Rule Container=\"Box\" Count=\"1\"><Block Type=\"CargoContainer\" /><Block Type=\"MyObjectBuilder_CargoContainer\" Subtype=\"Small\" />"
                + "<Block Type=\"Modded\" Subtype=\"Thing\" /><Block Type=\"Reactor\" /></Rule></LootRules>"
                + "<ProcessingRules Id=\"Strip\"><RemoveBlocks Name=\"Anything\" /><RemoveBlocks Subtype=\"Thing\" /><RemoveBlocks Subtype=\"Small\" Name=\"X\" />"
                + "<RemoveBlocks Type=\"CargoContainer\" Subtype=\"Big\" /></ProcessingRules>");

            Assert.Equal(new[]
            {
                "W A LootRules 'L': rule 1: <Block Type=\"Modded\" Subtype=\"Thing\">: the game has no such block, so this matches nothing. A block mod may be missing",
                "W A LootRules 'L': rule 1: <Block Type=\"Reactor\">: the game has no such block, so this matches nothing. A block mod may be missing",
                "W A ProcessingRules 'Strip': rule 2: <RemoveBlocks Subtype=\"Thing\">: the game has no such block, so this matches nothing. A block mod may be missing",
                "W A ProcessingRules 'Strip': rule 4: <RemoveBlocks Type=\"CargoContainer\" Subtype=\"Big\">: the game has no such block, so this matches nothing. A block mod may be missing",
            }, Said());

            // The rules stay as they are.
            Assert.Equal(4, registry.LootRuleSets["A/L"].Rules.Single().Blocks.Count);
            Assert.Equal(4, registry.ProcessingRuleSets["A/Strip"].RemoveBlocks.Count);
        }

        [Fact]
        public void AnUnknownBlockTypeInAClearingRuleIsTheSameWarningNumberedWithinItsKind()
        {
            OnlyTheseExist();

            // The kinds alternate; neither a name alone nor no part at all names a block type.
            ContentRegistry registry = Load("<Structure Prefab=\"Hall\" Processing=\"Strip\" />" + Theme
                + "<ProcessingRules Id=\"Strip\"><ClearInventories Name=\"Anything\" /><RemoveBlocks Subtype=\"Thing\" /><ClearInventories Type=\"Modded\" />"
                + "<RemoveBlocks Name=\"Nothing\" /><ClearInventories /><ClearInventories Type=\"CargoContainer\" Subtype=\"Small\" /><ClearInventories Subtype=\"Big\" Name=\"X\" />"
                + "</ProcessingRules>");

            Assert.Equal(new[]
            {
                "W A ProcessingRules 'Strip': rule 1: <RemoveBlocks Subtype=\"Thing\">: the game has no such block, so this matches nothing. A block mod may be missing",
                "W A ProcessingRules 'Strip': rule 2: <ClearInventories Type=\"Modded\">: the game has no such block, so this matches nothing. A block mod may be missing",
                "W A ProcessingRules 'Strip': rule 5: <ClearInventories Subtype=\"Big\">: the game has no such block, so this matches nothing. A block mod may be missing",
            }, Said());

            // The rules stay as they are.
            Assert.Equal(5, registry.ProcessingRuleSets["A/Strip"].ClearInventories.Count);
            Assert.Equal(2, registry.ProcessingRuleSets["A/Strip"].RemoveBlocks.Count);
        }

        private const string FillsNothing = ": none of the structures that can get this loot has a block the rule names, once processing has removed what it removes. So the rule fills nothing; check the Type and Subtype of its blocks";

        [Fact]
        public void ALootRuleWhoseBlocksAreInNoStructureThatCanGetItIsAWarning()
        {
            Game = new FakeGameData { AnyDefinition = true }
                .With(new PrefabBuilder("Hall").Grid(isStatic: true).Armor(0, 0, 0)
                    .Block("CargoContainer", "Small", 1, 0, 0).Block("CargoContainer", "Big", 2, 0, 0, b => b.Name = "DeleteMe").Build());

            Load("<Structure Prefab=\"Hall\" Loot=\"L\" Processing=\"Strip\" />" + Theme + "<ProcessingRules Id=\"Strip\"><RemoveBlocks Name=\"DeleteMe\" /></ProcessingRules>"
                + "<LootRules Id=\"L\">"
                + "<Rule Container=\"Box\" Count=\"1\"><Block Type=\"CargoContainer\" Subtype=\"Small\" /></Rule>"
                + "<Rule Container=\"Box\" Count=\"1\"><Block Type=\"MyObjectBuilder_CargoContainer\" /></Rule>"
                + "<Rule Container=\"Box\" Count=\"1\"><Block Type=\"CargoContainer\" Subtype=\"Big\" /></Rule>"
                + "<Rule Container=\"Box\" Count=\"1\"><Block Type=\"Reactor\" /><Block Type=\"Cargo\" /></Rule>"
                + "<Rule Container=\"Box\" Count=\"1\"><Block Type=\"Reactor\" /><Block Type=\"CubeBlock\" /></Rule>"
                + "</LootRules>");

            Assert.Equal(new[] { "W A LootRules 'L': rule 3" + FillsNothing, "W A LootRules 'L': rule 4" + FillsNothing }, Said());
        }

        [Fact]
        public void NotWhenOneOfItsBlockTypesIsUnknown()
        {
            OnlyTheseExist();

            Load(Loot + "<LootRules Id=\"L\"><Rule Container=\"Box\" Count=\"1\"><Block Type=\"Reactor\" /></Rule></LootRules>");

            Assert.Equal(new[] { "W A LootRules 'L': rule 1: <Block Type=\"Reactor\">: the game has no such block, so this matches nothing. A block mod may be missing" }, Said());
        }

        private const string Reactors = "<LootRules Id=\"L\"><Rule Container=\"Box\" Count=\"1\"><Block Type=\"Reactor\" /></Rule></LootRules>";

        private void WithAPlant()
        {
            Game.With(new PrefabBuilder("Plant").Grid(isStatic: true).Armor(0, 0, 0).Block("Reactor", "Large", 1, 0, 0).Build());
        }

        [Fact]
        public void OnlyTheStructuresThatCanGetTheSetCount()
        {
            WithAPlant();

            // The plant has a reactor, but only the hall gets the set.
            Load("<Structure Prefab=\"Hall\" Loot=\"L\" /><Structure Prefab=\"Plant\" />" + Theme + Reactors);
            Assert.Equal(new[] { "W A LootRules 'L': rule 1" + FillsNothing }, Said());

            // Another mod's structure gets it and has one; the set's own mod has a structure without.
            Load("<Structure Prefab=\"Plant\" Loot=\"B/L\" /><Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"Plant\" /></Theme>", "<Structure Prefab=\"Hall\" Loot=\"\" />" + Theme + Reactors);
            Assert.Empty(Said());

            // Another mod's structure gets it and has none.
            Load("<Structure Prefab=\"Hall\" Loot=\"B/L\" />" + Theme, Reactors);
            Assert.Equal(new[] { "W B LootRules 'L': rule 1" + FillsNothing }, Said());
        }

        [Fact]
        public void AStructureWithoutLootOfItsOwnGetsItsThemes()
        {
            WithAPlant();
            const string Farm = "<Theme Id=\"T\" Owner=\"SPRT\" Loot=\"L\"><Anchor Ref=\"Hall\" /><Slot Ref=\"Shed\">";

            // Reached through a slot of the anchor's own, two steps from the theme.
            Load("<Structure Prefab=\"Hall\" /><Structure Prefab=\"Shed\"><Slot Ref=\"Plant\">" + Scatter + "</Slot></Structure><Structure Prefab=\"Plant\" />" + Farm + Scatter + "</Slot></Theme>" + Reactors);
            Assert.Empty(Said());

            // The plant has loot of its own, so the theme's set never reaches it.
            Load("<Structure Prefab=\"Hall\" /><Structure Prefab=\"Shed\"><Slot Ref=\"Plant\">" + Scatter + "</Slot></Structure><Structure Prefab=\"Plant\" Loot=\"\" />" + Farm + Scatter + "</Slot></Theme>" + Reactors);
            Assert.Equal(new[] { "W A LootRules 'L': rule 1" + FillsNothing }, Said());
        }

        [Fact]
        public void AStructureThatGetsTheSetOnlyWhenSpawnedAloneCounts()
        {
            WithAPlant();

            // The plant is in no theme; spawned alone it takes the set of its mod's Defaults, which name an Owner.
            Load("<Defaults Owner=\"SPRT\" Loot=\"L\" /><Structure Prefab=\"Hall\" /><Structure Prefab=\"Plant\" />" + Theme + Reactors);
            Assert.Empty(Said());

            // With loot of its own it never takes the Defaults' set.
            Load("<Defaults Owner=\"SPRT\" Loot=\"L\" /><Structure Prefab=\"Hall\" /><Structure Prefab=\"Plant\" Loot=\"\" />" + Theme + Reactors);
            Assert.Equal(new[] { "W A LootRules 'L': rule 1" + FillsNothing }, Said());
        }

        [Fact]
        public void APieceAStructureSpawnedAloneCanGiveCountsForTheAnchorsDefaults()
        {
            WithAPlant();

            // Another mod's plant, without Defaults of its own, reached only through the slot of a hall that is in no theme.
            Load("<Defaults Owner=\"SPRT\" Loot=\"L\" /><Structure Prefab=\"Hall\"><Slot Ref=\"B/Plant\">" + Scatter + "</Slot></Structure>" + Reactors, "<Structure Prefab=\"Plant\" />");
            Assert.Empty(Said());

            // Without the slot, nothing of mod A can bring it.
            Load("<Defaults Owner=\"SPRT\" Loot=\"L\" /><Structure Prefab=\"Hall\" />" + Reactors, "<Structure Prefab=\"Plant\" />");
            Assert.Equal(new[] { "W A LootRules 'L': rule 1" + FillsNothing }, Said());

            // With loot of its own the plant keeps that, in a cluster of mod A's anchor too.
            Load("<Defaults Owner=\"SPRT\" Loot=\"L\" /><Structure Prefab=\"Hall\"><Slot Ref=\"B/Plant\">" + Scatter + "</Slot></Structure>" + Reactors, "<Structure Prefab=\"Plant\" Loot=\"\" />");
            Assert.Equal(new[] { "W A LootRules 'L': rule 1" + FillsNothing }, Said());
        }

        [Fact]
        public void AStructureOfAModWithoutAnOwnerInItsDefaultsIsNeverSpawnedAlone()
        {
            WithAPlant();

            // /sy structure refuses the plant, so only the hall gets the set, through the theme.
            Load("<Defaults Loot=\"L\" /><Structure Prefab=\"Hall\" /><Structure Prefab=\"Plant\" />" + Theme + Reactors);
            Assert.Equal(new[] { "W A LootRules 'L': rule 1" + FillsNothing }, Said());
        }

        [Fact]
        public void AnAnchorWithLootOfItsOwnStillGivesTheDefaultsToItsPiecesAlsoThroughAnExtension()
        {
            WithAPlant();

            // Mod B's plant is reached only through B's extension of A's pool, which only the hall's slot draws from.
            Load("<Defaults Owner=\"SPRT\" Loot=\"L\" /><Structure Prefab=\"Hall\" Loot=\"\"><Slot Ref=\"Cars\">" + Scatter + "</Slot></Structure>"
                + "<Structure Prefab=\"Shed\" /><Pool Id=\"Cars\"><Entry Ref=\"Shed\" /></Pool>" + Reactors,
                "<Structure Prefab=\"Plant\" /><Pool Id=\"A/Cars\" Mode=\"Extend\"><Entry Ref=\"Plant\" /></Pool>");
            Assert.Empty(Said());
        }

        [Theory]
        [InlineData("Chance=\"0\"")]
        [InlineData("Count=\"0\"")]
        public void ASlotThatNeverPlacesAnythingGivesNoUserInATheme(string never)
        {
            WithAPlant();

            Load("<Structure Prefab=\"Hall\" /><Structure Prefab=\"Plant\" /><Theme Id=\"T\" Owner=\"SPRT\" Loot=\"L\"><Anchor Ref=\"Hall\" /><Slot Ref=\"Plant\" " + never + ">"
                + Scatter + "</Slot></Theme>" + Reactors);
            Assert.Contains("W A LootRules 'L': rule 1" + FillsNothing, Said());
        }

        [Theory]
        [InlineData("Chance=\"0\"")]
        [InlineData("Count=\"0\"")]
        public void ASlotThatNeverPlacesAnythingGivesNoUserAlone(string never)
        {
            WithAPlant();

            Load("<Defaults Owner=\"SPRT\" Loot=\"L\" /><Structure Prefab=\"Hall\"><Slot Ref=\"B/Plant\" " + never + ">" + Scatter + "</Slot></Structure>" + Reactors,
                "<Structure Prefab=\"Plant\" />");
            Assert.Contains("W A LootRules 'L': rule 1" + FillsNothing, Said());
        }

        [Fact]
        public void NotForASetNothingGetsNorWhereAnErrorMayHaveTakenOutItsStructure()
        {
            Load("<Structure Prefab=\"Hall\" />" + Theme + Reactors);
            Assert.DoesNotContain(Said(), m => m.Contains("fills nothing"));

            Load(Loot + Reactors + "<Structure Prefab=\"Missing\" />");
            Assert.DoesNotContain(Said(), m => m.Contains("fills nothing"));

            // The error is in the mod of a structure that gets the set.
            Load("<Structure Prefab=\"Hall\" Loot=\"B/L\" /><Structure Prefab=\"Missing\" />" + Theme, Reactors);
            Assert.DoesNotContain(Said(), m => m.Contains("fills nothing"));
        }

        // ---- More of the pinned rule ----

        [Fact]
        public void TheFirstOwnerInOrderOfItsKeyIsNamedForAnAddedEntry()
        {
            ContentRegistry registry = Load(
                "<Structure Prefab=\"Hall\"><Slot Ref=\"Cars\">" + Pin() + "</Slot></Structure><Structure Id=\"Barn\" Prefab=\"Hall\"><Slot Ref=\"Cars\">" + Pin() + "</Slot></Structure>" + ModWithCars,
                ModThatAddsAShed);

            string error = Assert.Single(Said());
            Assert.Contains("a pinned slot of structure 'A/Barn' can draw from this pool", error);
            Assert.Single(registry.Pools["A/Cars"].Entries);
        }

        [Fact]
        public void AnAddedEntryWithAWeightOfZeroStays()
        {
            ContentRegistry registry = Load(Hall("Cars") + ModWithCars, "<Structure Prefab=\"Shed\" /><Pool Id=\"A/Cars\" Mode=\"Extend\"><Entry Ref=\"Shed\" Weight=\"0\" /></Pool>");

            Assert.DoesNotContain(Said(), m => m.StartsWith("E "));
            Assert.Equal(2, registry.Pools["A/Cars"].Entries.Count);
        }

        [Fact]
        public void TheFirstStaticStructureFoundIsNamed()
        {
            Game.With(new PrefabBuilder("Barn").Grid(isStatic: true).Armor(0, 0, 0).Build());

            Load(Hall("P") + Structures + "<Structure Prefab=\"Barn\" />" + Theme + "<Pool Id=\"P\"><Entry Ref=\"Cart\" /><Entry Ref=\"Barn\" /><Entry Ref=\"Shed\" /></Pool>");

            Assert.Contains("can place structure 'Barn', which", Assert.Single(Said()));
        }

        [Fact]
        public void AThemesOwnSlotThatIsNotRequiredIsLeftOut()
        {
            ContentRegistry registry = Load(Structures + "<Structure Prefab=\"Hall\" /><Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"Hall\" /><Slot Ref=\"Shed\">" + Pin() + "</Slot></Theme>");

            Assert.EndsWith(". The slot is not used", Assert.Single(Said()));
            Assert.Empty(registry.Themes["A/T"].Slots);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TwoWrongRequiredSlotsOfOneExtensionCostItOnce(bool addOnFirst)
        {
            string a = "A|<Structure Prefab=\"Hall\" /><Structure Prefab=\"Cart\" />" + Theme;
            string b = "B|<Structure Prefab=\"Shed\" /><Theme Id=\"A/T\" Mode=\"Extend\"><Slot Ref=\"Shed\" Required=\"true\">" + Pin() + "</Slot><Slot Ref=\"Shed\" Required=\"true\">" + Pin(2)
                + "</Slot><Slot><Entry Ref=\"A/Cart\" />" + Scatter + "</Slot></Theme>";
            ContentRegistry registry = addOnFirst ? LoadNamed(b, a) : LoadNamed(a, b);

            Assert.Equal(2, Said().Count);
            Assert.All(Said(), m => Assert.EndsWith("So this extension of the theme is not used; the theme itself stays", m));
            Assert.Empty(registry.Themes["A/T"].Slots);
            Assert.DoesNotContain(registry.Pools.Values, p => p.Generated);
            Assert.Equal(1, registry.Disabled);
        }

        [Fact]
        public void AnExtensionOfAThemeThatGoesForItsOwnPinnedSlotIsOnlyToldThatItIsSkipped()
        {
            ContentRegistry registry = Load(
                Structures + "<Structure Prefab=\"Hall\" /><Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"Hall\" /><Slot Ref=\"Shed\" Required=\"true\">" + Pin() + "</Slot></Theme>",
                "<Structure Prefab=\"Shed\" /><Theme Id=\"A/T\" Mode=\"Extend\"><Slot Ref=\"Shed\" Required=\"true\">" + Pin() + "</Slot></Theme>");

            Assert.Equal(new[]
            {
                "E A Theme 'T': the Required pinned slot for 'Shed' can place structure 'Shed', which has a static grid. " + Why + ". So this theme is not used either",
                "W B Theme 'A/T': this mod's extension is skipped: the theme of mod 'A' it adds to is not used (see its error)",
            }, Said());
            Assert.Equal(2, registry.Disabled);
        }

        [Fact]
        public void AnEntryAddedToAPoolThatThenGoesIsOnlyToldThatItIsSkipped()
        {
            // The cart's Required pinned slot takes the cart out, and with it the only entry of the pool.
            Load(Hall("Cars") + "<Structure Prefab=\"Shed\" /><Structure Prefab=\"Cart\"><Slot Ref=\"Shed\" Required=\"true\">" + Pin() + "</Slot></Structure>"
                + "<Pool Id=\"Cars\"><Entry Ref=\"Cart\" /></Pool>" + Theme,
                "<Structure Prefab=\"Shed\" /><Pool Id=\"A/Cars\" Mode=\"Extend\"><Entry Ref=\"Shed\" /></Pool>");

            Assert.Equal(new[] { "W B Pool 'A/Cars': this mod's extension is skipped: the pool of mod 'A' it adds to is not used (see its error)" }, Said().Where(m => m.Contains(" B ")));
        }
    }
}
