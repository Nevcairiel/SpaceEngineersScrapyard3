using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    public class ValueResolverTests
    {
        private const string Scatter = "<Scatter Distance=\"5\" />";

        private readonly ContentLog _log = new ContentLog();

        // The mod "Scrap", built and resolved. A second text becomes a mod "Other" that is
        // built and resolved as well.
        private ModContent Resolve(string xml, string otherModXml = null)
        {
            ModContent mod = TestContent.Build(_log, xml);
            var mods = new Dictionary<string, ModContent> { { mod.Id, mod } };
            if (otherModXml != null)
            {
                ModContent other = DefinitionBuilder.Build(TestContent.Read(_log, "Other", otherModXml), _log);
                mods[other.Id] = other;
                ValueResolver.Resolve(other, mods, _log);
            }

            ValueResolver.Resolve(mod, mods, _log);
            return mod;
        }

        private static StructureDef Structure(ModContent mod, string id)
        {
            return mod.Structures.Single(s => s.Id == id).Def;
        }

        // --- structures ---------------------------------------------------------------

        [Fact]
        public void AMaxSlopeOfNinetyIsAllowedSoThatTheCheckCanBeSwitchedOff()
        {
            // No fitted slope is steeper than 90°, so this means any slope.
            StructureDef def = Structure(Resolve("<Structure Prefab=\"A\" MaxSlope=\"90\" />"), "A");

            Assert.Empty(_log.Messages);
            Assert.Equal(90f, def.MaxSlope);
        }

        [Fact]
        public void PosesIsInheritedFromTheSlotsProfile()
        {
            ModContent mod = Resolve("<SlotProfile Id=\"Garage\" Poses=\"false\">" + Scatter + "</SlotProfile>"
                + "<Structure Prefab=\"S\"><Slot Ref=\"A\" Profile=\"Garage\" /><Slot Ref=\"B\" Profile=\"Garage\" Poses=\"true\" /><Slot Ref=\"C\">" + Scatter + "</Slot></Structure>"
                + "<Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"S\" Poses=\"false\" /></Theme><Theme Id=\"U\" Owner=\"SPRT\"><Anchor Ref=\"S\" /></Theme>");

            Assert.Empty(_log.Messages);
            Assert.Equal(new[] { false, true, true }, Structure(mod, "S").Slots.Select(s => s.Poses));
            Assert.Equal(new[] { false, true }, mod.Themes.Select(t => t.Def.Anchor.Poses));
        }

        [Fact]
        public void BuiltInDefaultsApplyWhenNothingIsStated()
        {
            StructureDef def = Structure(Resolve("<Structure Prefab=\"A\" />"), "A");

            Assert.Empty(_log.Messages);
            Assert.Equal(25f, def.MaxSlope);
            Assert.Equal(3f, def.MaxHeightVariation);
            Assert.Equal(0f, def.GroundOffset);
            Assert.Empty(def.Processing);
            Assert.Null(def.Loot);
            Assert.Empty(def.Slots);
        }

        [Fact]
        public void OwnValueBeatsProfileBeatsDefaultsBeatsBuiltIn()
        {
            ModContent mod = Resolve(
                "<Defaults MaxSlope=\"20\" MaxHeightVariation=\"5\" GroundOffset=\"-0.1\" Processing=\"FromDefaults\" />"
                + "<StructureProfile Id=\"P\" MaxSlope=\"30\" MaxHeightVariation=\"6\" GroundOffset=\"-0.2\" Processing=\"FromProfile\" />"
                + "<StructureProfile Id=\"Partial\" MaxSlope=\"31\" />"
                + "<Structure Prefab=\"Own\" Profile=\"P\" MaxSlope=\"40\" MaxHeightVariation=\"7\" GroundOffset=\"-0.3\" Processing=\"A, B\" />"
                + "<Structure Prefab=\"Profiled\" Profile=\"P\" />"
                + "<Structure Prefab=\"Mixed\" Profile=\"Partial\" GroundOffset=\"1\" />"
                + "<Structure Prefab=\"Plain\" />");

            Assert.Empty(_log.Messages);

            StructureDef own = Structure(mod, "Own");
            Assert.Equal(40f, own.MaxSlope);
            Assert.Equal(7f, own.MaxHeightVariation);
            Assert.Equal(-0.3f, own.GroundOffset);
            Assert.Equal(new[] { "Scrap/A", "Scrap/B" }, own.Processing);

            StructureDef profiled = Structure(mod, "Profiled");
            Assert.Equal(30f, profiled.MaxSlope);
            Assert.Equal(6f, profiled.MaxHeightVariation);
            Assert.Equal(-0.2f, profiled.GroundOffset);
            Assert.Equal(new[] { "Scrap/FromProfile" }, profiled.Processing);

            // Each setting is looked up on its own.
            StructureDef mixed = Structure(mod, "Mixed");
            Assert.Equal(31f, mixed.MaxSlope);
            Assert.Equal(5f, mixed.MaxHeightVariation);
            Assert.Equal(1f, mixed.GroundOffset);
            Assert.Equal(new[] { "Scrap/FromDefaults" }, mixed.Processing);

            StructureDef plain = Structure(mod, "Plain");
            Assert.Equal(20f, plain.MaxSlope);
            Assert.Equal(5f, plain.MaxHeightVariation);
            Assert.Equal(-0.1f, plain.GroundOffset);
            Assert.Equal(new[] { "Scrap/FromDefaults" }, plain.Processing);
        }

        [Fact]
        public void GroundOffsetIsOwnOnlyWhenWrittenOnTheStructure()
        {
            ModContent mod = Resolve("<Defaults GroundOffset=\"-1\" /><StructureProfile Id=\"P\" GroundOffset=\"-2\" />"
                + "<Structure Prefab=\"Own\" Profile=\"P\" GroundOffset=\"0\" /><Structure Prefab=\"Profiled\" Profile=\"P\" /><Structure Prefab=\"Plain\" />");

            Assert.True(Structure(mod, "Own").GroundOffsetIsOwn);
            Assert.Equal(0f, Structure(mod, "Own").GroundOffset);
            Assert.False(Structure(mod, "Profiled").GroundOffsetIsOwn);
            Assert.False(Structure(mod, "Plain").GroundOffsetIsOwn);
        }

        [Fact]
        public void InlineEntryTakesThePoolsProfile()
        {
            ModContent mod = Resolve("<StructureProfile Id=\"Building\" MaxSlope=\"8\" /><Pool Id=\"Sheds\" Profile=\"Building\"><Entry Prefab=\"Shed\" /></Pool>");

            Assert.Empty(_log.Messages);
            Assert.Equal(8f, Structure(mod, "Shed").MaxSlope);
        }

        [Fact]
        public void InlineEntryWithItsOwnProfileIgnoresThePools()
        {
            ModContent mod = Resolve("<StructureProfile Id=\"Building\" MaxSlope=\"8\" MaxHeightVariation=\"1\" /><StructureProfile Id=\"Vehicle\" MaxSlope=\"15\" />"
                + "<Pool Id=\"Sheds\" Profile=\"Building\"><Entry Prefab=\"Car\" Profile=\"Vehicle\" /></Pool>");

            Assert.Empty(_log.Messages);
            Assert.Equal(15f, Structure(mod, "Car").MaxSlope);
            // Not the pool profile's 1: an item has one profile.
            Assert.Equal(3f, Structure(mod, "Car").MaxHeightVariation);
        }

        [Fact]
        public void RefEntryDoesNotTakeThePoolsProfile()
        {
            ModContent mod = Resolve("<StructureProfile Id=\"Building\" MaxSlope=\"8\" /><Structure Prefab=\"Shed\" /><Pool Id=\"Sheds\" Profile=\"Building\"><Entry Ref=\"Shed\" /></Pool>");

            Assert.Empty(_log.Messages);
            Assert.Equal(25f, Structure(mod, "Shed").MaxSlope);
        }

        [Fact]
        public void EmptyProcessingMeansNoneAndStopsTheSearch()
        {
            ModContent mod = Resolve("<Defaults Processing=\"Strip\" /><StructureProfile Id=\"Clean\" Processing=\"\" />"
                + "<Structure Prefab=\"A\" Processing=\"\" /><Structure Prefab=\"B\" Profile=\"Clean\" /><Structure Prefab=\"C\" />");

            Assert.Empty(Structure(mod, "A").Processing);
            Assert.Empty(Structure(mod, "B").Processing);
            Assert.Equal(new[] { "Scrap/Strip" }, Structure(mod, "C").Processing);
        }

        // --- loot ---------------------------------------------------------------------

        [Fact]
        public void StructureLootIgnoresModDefaults()
        {
            ModContent mod = Resolve("<Defaults Loot=\"Basic\" /><StructureProfile Id=\"Vehicle\" Loot=\"CarLoot\" />"
                + "<Structure Prefab=\"Plain\" /><Structure Prefab=\"Car\" Profile=\"Vehicle\" /><Structure Prefab=\"Safe\" Profile=\"Vehicle\" Loot=\"SafeLoot\" />");

            Assert.Null(Structure(mod, "Plain").Loot);
            Assert.Equal("Scrap/CarLoot", Structure(mod, "Car").Loot);
            Assert.Equal("Scrap/SafeLoot", Structure(mod, "Safe").Loot);
        }

        [Fact]
        public void LootForPrefersStructureThenTheme()
        {
            var theme = new ThemeDef { Loot = "ThemeLoot" };
            var bare = new ThemeDef();

            Assert.Equal("Own", ValueResolver.LootFor(new StructureDef { Loot = "Own" }, new StructureDef(), theme));
            Assert.Equal("ThemeLoot", ValueResolver.LootFor(new StructureDef(), new StructureDef(), theme));
            Assert.Null(ValueResolver.LootFor(new StructureDef(), new StructureDef(), bare));
            Assert.Equal("Own", ValueResolver.LootFor(new StructureDef { Loot = "Own" }, new StructureDef(), bare));
        }

        [Fact]
        public void EmptyLootMeansNone()
        {
            ModContent mod = Resolve("<Defaults Loot=\"Basic\" /><Structure Prefab=\"Rock\" Loot=\"\" />"
                + "<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Rock\" /></Theme><Theme Id=\"Ruin\" Owner=\"SPRT\" Loot=\"\"><Anchor Ref=\"Rock\" /></Theme>");

            ThemeDef farm = mod.Themes[0].Def;
            ThemeDef ruin = mod.Themes[1].Def;
            Assert.Equal("Scrap/Basic", farm.Loot);
            Assert.Null(ruin.Loot);
            // The structure says it never holds loot, in any theme.
            Assert.Null(ValueResolver.LootFor(Structure(mod, "Rock"), Structure(mod, "Rock"), farm));
            Assert.Null(ValueResolver.LootFor(new StructureDef(), new StructureDef(), ruin));
        }

        // --- themes -------------------------------------------------------------------

        [Fact]
        public void ThemeTakesOwnerLootConditionsFromDefaults()
        {
            ModContent mod = Resolve("<Defaults Owner=\"SCRAP\" Loot=\"Basic\"><Conditions><Atmosphere>Required</Atmosphere></Conditions></Defaults>"
                + "<Theme Id=\"Farm\"><Anchor Ref=\"A\" /></Theme>"
                + "<Theme Id=\"Base\" Owner=\"PIRATE\" Loot=\"BaseLoot\"><Anchor Ref=\"A\" /><Conditions><Atmosphere>Forbidden</Atmosphere></Conditions></Theme>");

            Assert.Empty(_log.Messages);
            ThemeDef farm = mod.Themes[0].Def;
            Assert.Equal("SCRAP", farm.Owner);
            Assert.Equal("Scrap/Basic", farm.Loot);
            Assert.Equal(AtmosphereRule.Required, farm.Conditions.Atmosphere);
            Assert.Equal("Scrap/A", farm.Anchor.Ref);

            ThemeDef b = mod.Themes[1].Def;
            Assert.Equal("PIRATE", b.Owner);
            Assert.Equal("Scrap/BaseLoot", b.Loot);
            Assert.Equal(AtmosphereRule.Forbidden, b.Conditions.Atmosphere);
        }

        [Fact]
        public void ThemeWithoutDefaultsHasNoLootOrConditions()
        {
            ThemeDef theme = Resolve("<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"A\" /></Theme>").Themes[0].Def;

            Assert.Equal("SPRT", theme.Owner);
            Assert.Null(theme.Loot);
            Assert.Null(theme.Conditions);
        }

        [Fact]
        public void AThemeNeedsAnOwnerItsOwnOrTheDefault()
        {
            // Nothing may spawn as grids nobody owns.
            ModContent mod = Resolve("<Theme Id=\"Farm\"><Anchor Ref=\"A\" /></Theme>");

            var message = TestContent.OnlyError(_log);
            Assert.Equal("Theme", message.Kind);
            Assert.Equal("Farm", message.Id);
            Assert.StartsWith("a theme needs an Owner", message.Text);
            Assert.Empty(mod.Themes);
            Assert.True(mod.IsRejected("Theme", "Farm"));
        }

        [Fact]
        public void ConditionsReplaceAndAreNotCombined()
        {
            ModContent mod = Resolve("<Defaults><Conditions><Atmosphere>Required</Atmosphere><Planets Blocked=\"Pertam\" /></Conditions></Defaults>"
                + "<Theme Id=\"Mars\" Owner=\"SPRT\"><Anchor Ref=\"A\" /><Conditions><Planets Allowed=\"Mars\" /></Conditions></Theme>"
                + "<Theme Id=\"Anywhere\" Owner=\"SPRT\"><Anchor Ref=\"A\" /><Conditions /></Theme>");

            ConditionSet mars = mod.Themes[0].Def.Conditions;
            Assert.Equal(AtmosphereRule.Any, mars.Atmosphere);
            Assert.Equal(new[] { "Mars" }, mars.AllowedPlanets);
            Assert.Empty(mars.BlockedPlanets);

            ConditionSet anywhere = mod.Themes[1].Def.Conditions;
            Assert.Equal(AtmosphereRule.Any, anywhere.Atmosphere);
            Assert.Empty(anywhere.BlockedPlanets);
        }

        // --- slots --------------------------------------------------------------------

        [Fact]
        public void SlotDefaults()
        {
            SlotDef slot = Structure(Resolve("<Structure Prefab=\"S\"><Slot Ref=\"A\">" + Scatter + "</Slot></Structure>"), "S").Slots.Single();

            Assert.Empty(_log.Messages);
            Assert.Equal(1, slot.Count.Min);
            Assert.Equal(1, slot.Count.Max);
            Assert.Equal(1f, slot.Chance);
            Assert.Equal(0f, slot.Spacing);
            Assert.False(slot.Required);
            Assert.IsType<ScatterPlacement>(slot.Placement);
        }

        [Fact]
        public void SlotTakesPlacementFromItsProfile()
        {
            ModContent mod = Resolve("<SlotProfile Id=\"Near\"><Scatter Distance=\"5-10\" /></SlotProfile><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"A\" /><Slot Ref=\"Cars\" Profile=\"Near\" Chance=\"0.3\" /></Theme>");

            Assert.Empty(_log.Messages);
            SlotDef slot = mod.Themes[0].Def.Slots.Single();
            Assert.Equal(10, Assert.IsType<ScatterPlacement>(slot.Placement).Distance.Max);
            Assert.Equal(0.3f, slot.Chance);
        }

        [Fact]
        public void SlotsOwnPlacementReplacesTheProfiles()
        {
            ModContent mod = Resolve("<SlotProfile Id=\"Near\"><Scatter Distance=\"5-10\" Yaw=\"90\" /></SlotProfile>"
                + "<Structure Prefab=\"S\"><Slot Ref=\"A\" Profile=\"Near\"><Scatter Distance=\"20\" /></Slot><Slot Ref=\"B\" Profile=\"Near\"><Line Distance=\"3\" /></Slot></Structure>");

            Assert.Empty(_log.Messages);
            var slots = Structure(mod, "S").Slots;
            var scatter = (ScatterPlacement)slots[0].Placement;
            Assert.Equal(20, scatter.Distance.Max);
            // The placement is replaced as a whole; the profile's Yaw doesn't carry over.
            Assert.Null(scatter.Yaw);
            Assert.IsType<LinePlacement>(slots[1].Placement);
        }

        [Fact]
        public void SlotWithNoPlacementFromEitherIsAnError()
        {
            ModContent mod = Resolve("<SlotProfile Id=\"Rare\" Chance=\"0.1\" /><Structure Prefab=\"S\"><Slot Ref=\"A\" Profile=\"Rare\" /><Slot Ref=\"B\" /><Slot Ref=\"C\">" + Scatter + "</Slot></Structure>");

            Assert.Equal(2, _log.ErrorCount);
            Assert.StartsWith("slot 1: needs a placement", _log.Messages[0].Text);
            Assert.StartsWith("slot 2: needs a placement", _log.Messages[1].Text);
            Assert.Equal("S", _log.Messages[0].Id);
            // The slots are left out; the structure stays.
            Assert.Equal("Scrap/C", Structure(mod, "S").Slots.Single().Ref);
        }

        [Fact]
        public void AnchorWithoutPlacementIsFine()
        {
            ModContent mod = Resolve("<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"A\" /></Theme>");

            Assert.Empty(_log.Messages);
            Assert.Null(mod.Themes[0].Def.Anchor.Placement);
        }

        [Fact]
        public void SlotProfileGivesCountChanceSpacingRequired()
        {
            ModContent mod = Resolve("<SlotProfile Id=\"P\" Count=\"2-3\" Chance=\"0.5\" Spacing=\"4\" Required=\"true\">" + Scatter + "</SlotProfile>"
                + "<Structure Prefab=\"S\"><Slot Ref=\"A\" Profile=\"P\" /><Slot Ref=\"B\" Profile=\"P\" Count=\"7\" Chance=\"1\" Spacing=\"0\" Required=\"false\" /></Structure>");

            Assert.Empty(_log.Messages);
            var slots = Structure(mod, "S").Slots;
            Assert.Equal(2, slots[0].Count.Min);
            Assert.Equal(3, slots[0].Count.Max);
            Assert.Equal(0.5f, slots[0].Chance);
            Assert.Equal(4f, slots[0].Spacing);
            Assert.True(slots[0].Required);

            Assert.Equal(7, slots[1].Count.Max);
            Assert.Equal(1f, slots[1].Chance);
            Assert.Equal(0f, slots[1].Spacing);
            Assert.False(slots[1].Required);
        }

        [Fact]
        public void SpacingFallsBackToTheModDefaults()
        {
            ModContent mod = Resolve("<Defaults Spacing=\"3\" /><SlotProfile Id=\"Wide\" Spacing=\"9\" />"
                + "<Structure Prefab=\"S\"><Slot Ref=\"A\">" + Scatter + "</Slot><Slot Ref=\"B\" Profile=\"Wide\">" + Scatter + "</Slot><Slot Ref=\"C\" Spacing=\"0\">" + Scatter + "</Slot></Structure>");

            Assert.Equal(new[] { 3f, 9f, 0f }, Structure(mod, "S").Slots.Select(s => s.Spacing));
        }

        [Fact]
        public void PlacementChecksRunOnTheFinalPlacement()
        {
            ModContent mod = Resolve("<SlotProfile Id=\"OnTop\"><Pinned><Offset x=\"0\" y=\"3\" z=\"0\" /></Pinned></SlotProfile>"
                + "<Structure Prefab=\"S\"><Slot Ref=\"A\" Profile=\"OnTop\" Count=\"2\" /></Structure>");

            Assert.Contains("slot 1: a Count above 1 on a pinned slot", TestContent.OnlyError(_log).Text);
            Assert.Empty(Structure(mod, "S").Slots);
        }

        [Fact]
        public void AnchorRulesRunOnTheFinalValues()
        {
            ModContent mod = Resolve("<SlotProfile Id=\"Near\">" + Scatter + "</SlotProfile><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"A\" Profile=\"Near\" /></Theme>");

            Assert.StartsWith("anchor: an anchor has no parent", TestContent.OnlyError(_log).Text);
            Assert.Empty(mod.Themes);
            Assert.True(mod.IsRejected("Theme", "Farm"));
        }

        // --- a slot that can't be used ------------------------------------------------

        [Fact]
        public void RequiredSlotThatCantBeUsedDisablesItsOwner()
        {
            ModContent mod = Resolve("<Structure Prefab=\"S\"><Slot Ref=\"A\" Required=\"true\" Chance=\"5\">" + Scatter + "</Slot></Structure>"
                + "<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"A\" /><Slot Ref=\"B\" Required=\"true\" /></Theme>");

            Assert.Equal(4, _log.ErrorCount);
            Assert.Contains("slot 1 is Required and can't be used (see its error), so this structure is not used either", _log.Messages.Select(m => m.Text));
            Assert.Contains("slot 1 is Required and can't be used (see its error), so this theme is not used either", _log.Messages.Select(m => m.Text));
            Assert.Empty(mod.Structures);
            Assert.Empty(mod.Themes);
            Assert.True(mod.IsRejected("Structure", "S"));
            Assert.True(mod.IsRejected("Theme", "Farm"));
        }

        [Fact]
        public void RequiredFromTheProfileCountsToo()
        {
            ModContent mod = Resolve("<SlotProfile Id=\"Must\" Required=\"true\" /><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"A\" /><Slot Ref=\"B\" Profile=\"Must\" /></Theme>");

            Assert.Equal(2, _log.ErrorCount);
            Assert.Empty(mod.Themes);
        }

        [Fact]
        public void OptionalSlotThatCantBeUsedIsLeftOut()
        {
            ModContent mod = Resolve("<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"A\" /><Slot Ref=\"B\" Chance=\"5\">" + Scatter + "</Slot><Slot Ref=\"C\">" + Scatter + "</Slot></Theme>");

            Assert.Equal(1, _log.ErrorCount);
            Assert.Equal("Scrap/C", mod.Themes.Single().Def.Slots.Single().Ref);
        }

        [Fact]
        public void ExtensionGetsItsSlotsAndNothingElse()
        {
            ModContent mod = Resolve("<Defaults Owner=\"SCRAP\" Spacing=\"2\" /><Theme Id=\"Farm\" Mode=\"Extend\"><Slot Ref=\"MySheds\">" + Scatter + "</Slot></Theme>");

            Assert.Empty(_log.Messages);
            ThemeDef def = mod.Themes.Single().Def;
            Assert.Null(def.Anchor);
            Assert.Null(def.Owner);
            Assert.Equal(2f, def.Slots.Single().Spacing);
        }

        // --- profile names ------------------------------------------------------------

        [Fact]
        public void ProfileOfAnotherModIsFound()
        {
            ModContent mod = Resolve(
                "<StructureProfile Id=\"Building\" MaxSlope=\"1\" /><Structure Prefab=\"Shed\" Profile=\"Other/Building\" />"
                + "<Structure Prefab=\"Hut\" Profile=\"Scrap/Building\" />"
                + "<Structure Prefab=\"S\"><Slot Ref=\"A\" Profile=\"Other/Near\" /></Structure>",
                "<StructureProfile Id=\"Building\" MaxSlope=\"8\" /><SlotProfile Id=\"Near\"><Scatter Distance=\"5-10\" /></SlotProfile>");

            Assert.Empty(_log.Messages);
            Assert.Equal(8f, Structure(mod, "Shed").MaxSlope);
            Assert.Equal(1f, Structure(mod, "Hut").MaxSlope);
            Assert.IsType<ScatterPlacement>(Structure(mod, "S").Slots.Single().Placement);
        }

        [Fact]
        public void ProfilesAreLocalToTheirMod()
        {
            ModContent mod = Resolve("<Structure Prefab=\"Shed\" Profile=\"Building\" />", "<StructureProfile Id=\"Building\" MaxSlope=\"8\" />");

            Assert.Equal("Profile=\"Building\": no structure profile has the id 'Building' (mod 'Other' has one of that id; to mean that one, write Profile=\"Other/Building\")", TestContent.OnlyError(_log).Text);
            Assert.Empty(mod.Structures);
        }

        [Fact]
        public void UnknownProfileDisablesTheItem()
        {
            ModContent mod = Resolve("<Defaults MaxSlope=\"20\" /><Structure Prefab=\"Shed\" Profile=\"Bulding\" /><Structure Prefab=\"S\"><Slot Ref=\"A\" Profile=\"Nope\">" + Scatter + "</Slot></Structure>");

            Assert.Equal(3, _log.ErrorCount);
            Assert.Equal("Structure", _log.Messages[0].Kind);
            Assert.Equal("Shed", _log.Messages[0].Id);
            Assert.Equal("Profile=\"Bulding\": no structure profile has the id 'Bulding'", _log.Messages[0].Text);
            Assert.Equal("slot 1: Profile=\"Nope\": no slot profile has the id 'Nope'", _log.Messages[1].Text);
            // The profile that can't be found may have said Required.
            Assert.Equal("slot 1 can't be used (see its error), and whether it is Required can't be told, so it is taken as Required and this structure is not used either",
                _log.Messages[2].Text);
            Assert.True(mod.IsRejected("Structure", "Shed"));
            Assert.True(mod.IsRejected("Structure", "S"));
        }

        [Fact]
        public void UnknownModInProfileRefIsAnError()
        {
            ModContent mod = Resolve("<Structure Prefab=\"Shed\" Profile=\"Nobody/Building\" /><Structure Prefab=\"Hut\" Profile=\"Other/Missing\" />", "");

            Assert.Equal(2, _log.ErrorCount);
            Assert.Equal("this mod uses content of mod 'Nobody', which is not loaded, in 1 place: Scrapyard/Manifest.xml: Structure 'Shed': Profile=\"Nobody/Building\". "
                + "What needs it is not used; a structure or rule that only takes its loot or datapads from it stays and gets none. In a reference, what stands before '/' is the id of a mod", _log.Messages[0].Text);
            Assert.Equal("Profile=\"Other/Missing\": mod 'Other' has no structure profile with the id 'Missing'", _log.Messages[1].Text);
            Assert.Empty(mod.Structures);
        }

        [Fact]
        public void AProfileWithAnErrorOfItsOwnIsNamedAsSuch()
        {
            ModContent mod = Resolve("<StructureProfile Id=\"Building\" MaxSlope=\"steep\" /><Structure Prefab=\"Shed\" Profile=\"Building\" />");

            Assert.Equal(2, _log.ErrorCount);
            Assert.Contains("has an error of its own", _log.Messages[1].Text);
            Assert.Empty(mod.Structures);
        }

        [Fact]
        public void UnknownPoolProfileIsReportedOnceAtThePool()
        {
            ModContent mod = Resolve("<StructureProfile Id=\"Vehicle\" /><Structure Prefab=\"Hut\" />"
                + "<Pool Id=\"Sheds\" Profile=\"Bulding\"><Entry Prefab=\"A\" /><Entry Prefab=\"B\" /><Entry Prefab=\"Car\" Profile=\"Vehicle\" /><Entry Ref=\"Hut\" /></Pool>");

            var message = TestContent.OnlyError(_log);
            Assert.Equal("Pool", message.Kind);
            Assert.Equal("Sheds", message.Id);
            Assert.Contains("no structure profile has the id 'Bulding'", message.Text);
            Assert.Equal(new[] { "Car", "Hut" }, mod.Structures.Select(s => s.Id).OrderBy(id => id));
            Assert.True(mod.IsRejected("Structure", "A"));
            // The pool stays; its entries for A and B now lead nowhere, which validation reports.
            Assert.Single(mod.Pools);
        }

        [Fact]
        public void UnknownPoolProfileWithoutInlineEntriesIsStillAnError()
        {
            Resolve("<Structure Prefab=\"Hut\" /><Pool Id=\"Sheds\" Profile=\"Bulding\"><Entry Ref=\"Hut\" /></Pool>");

            Assert.Equal("Sheds", TestContent.OnlyError(_log).Id);
        }

        [Fact]
        public void UsedProfilesAreMarked()
        {
            ModContent mod = Resolve("<StructureProfile Id=\"A\" /><StructureProfile Id=\"B\" /><StructureProfile Id=\"C\" /><SlotProfile Id=\"S\">" + Scatter + "</SlotProfile><SlotProfile Id=\"T\" />"
                + "<Structure Prefab=\"X\" Profile=\"A\"><Slot Ref=\"Y\" Profile=\"S\" /></Structure><Pool Id=\"P\" Profile=\"B\"><Entry Prefab=\"Y\" /></Pool>");

            Assert.Empty(_log.Messages);
            Assert.Equal(new[] { true, true, false }, mod.StructureProfiles.Select(p => p.Used));
            Assert.Equal(new[] { true, false }, mod.SlotProfiles.Select(p => p.Used));
        }
    }
}
