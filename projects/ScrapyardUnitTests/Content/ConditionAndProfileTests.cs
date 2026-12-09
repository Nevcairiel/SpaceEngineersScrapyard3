using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    public class ConditionAndProfileTests
    {
        private readonly ContentLog _log = new ContentLog();

        private ModContent Build(string inManifest, string inFile1 = null)
        {
            return TestContent.Build(_log, inManifest, inFile1);
        }

        private RawTheme Theme(string conditionsXml)
        {
            return Build("<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"A\" />" + conditionsXml + "</Theme>").Themes.SingleOrDefault();
        }

        // --- conditions ---------------------------------------------------------------

        [Theory]
        [InlineData("Required", AtmosphereRule.Required)]
        [InlineData("Forbidden", AtmosphereRule.Forbidden)]
        [InlineData("Any", AtmosphereRule.Any)]
        [InlineData("\n  Required\n", AtmosphereRule.Required)]
        public void AtmosphereAcceptsRequiredForbiddenAny(string text, AtmosphereRule expected)
        {
            RawTheme theme = Theme("<Conditions><Atmosphere>" + text + "</Atmosphere></Conditions>");

            Assert.Empty(_log.Messages);
            Assert.Equal(expected, theme.Conditions.Atmosphere);
        }

        [Theory]
        [InlineData("required")]
        [InlineData("Yes")]
        [InlineData("")]
        public void OtherAtmosphereTextIsAnError(string text)
        {
            RawTheme theme = Theme("<Conditions><Atmosphere>" + text + "</Atmosphere></Conditions>");

            Assert.Contains("expected Required, Forbidden or Any", TestContent.OnlyError(_log).Text);
            Assert.Null(theme);
        }

        [Fact]
        public void PlanetListsAreSplitAndTrimmed()
        {
            RawTheme theme = Theme("<Conditions><Planets Allowed=\"EarthLike, Mars\" Blocked=\" Pertam \" /></Conditions>");

            Assert.Empty(_log.Messages);
            Assert.Equal(new[] { "EarthLike", "Mars" }, theme.Conditions.AllowedPlanets);
            Assert.Equal(new[] { "Pertam" }, theme.Conditions.BlockedPlanets);
            Assert.Equal(AtmosphereRule.Any, theme.Conditions.Atmosphere);
        }

        [Fact]
        public void PlanetAllowedAndBlockedIsAWarning()
        {
            RawTheme theme = Theme("<Conditions><Planets Allowed=\"EarthLike, Mars\" Blocked=\"Mars\" /></Conditions>");

            Assert.Contains("'Mars' is both allowed and blocked", TestContent.OnlyWarning(_log).Text);
            Assert.NotNull(theme);
        }

        [Fact]
        public void NoConditionsElementMeansNotStated()
        {
            Assert.Null(Theme("").Conditions);
        }

        [Fact]
        public void EmptyConditionsElementMeansNone()
        {
            RawTheme theme = Theme("<Conditions />");

            Assert.Empty(_log.Messages);
            Assert.NotNull(theme.Conditions);
            Assert.Equal(AtmosphereRule.Any, theme.Conditions.Atmosphere);
            Assert.Empty(theme.Conditions.AllowedPlanets);
            Assert.Empty(theme.Conditions.BlockedPlanets);
        }

        [Fact]
        public void EntryConditionsAreRead()
        {
            var content = Build("<Pool Id=\"P\"><Entry Ref=\"Cactus\"><Conditions><Planets Allowed=\"Mars\" /></Conditions></Entry><Entry Ref=\"Tree\" /></Pool>");

            Assert.Empty(_log.Messages);
            Assert.Equal(new[] { "Mars" }, content.Pools[0].Def.Entries[0].Conditions.AllowedPlanets);
            Assert.Null(content.Pools[0].Def.Entries[1].Conditions);
        }

        [Fact]
        public void EntryWithBadConditionsIsDropped()
        {
            var content = Build("<Pool Id=\"P\"><Entry Ref=\"A\"><Conditions><Atmosphere>Thick</Atmosphere></Conditions></Entry><Entry Ref=\"B\" /></Pool>");

            Assert.StartsWith("entry 1: <Atmosphere>Thick", TestContent.OnlyError(_log).Text);
            Assert.Equal("Scrap/B", Assert.Single(content.Pools[0].Def.Entries).Ref);
        }

        [Fact]
        public void SlotConditionsAreRead()
        {
            var content = Build("<Structure Prefab=\"S\"><Slot Ref=\"A\"><Scatter Distance=\"5\" /><Conditions><Atmosphere>Forbidden</Atmosphere></Conditions></Slot>"
                + "<Slot Ref=\"B\"><Scatter Distance=\"5\" /><Conditions><Atmosphere>Soup</Atmosphere></Conditions></Slot></Structure>");

            Assert.StartsWith("slot 2: <Atmosphere>Soup", TestContent.OnlyError(_log).Text);
            var slots = content.Structures[0].Slots;
            Assert.Equal(AtmosphereRule.Forbidden, slots[0].Def.Conditions.Atmosphere);
            Assert.True(slots[1].Invalid);
        }

        // --- a theme's and a structure's own values -----------------------------------

        [Fact]
        public void ThemeOwnerAndLootAreRead()
        {
            var content = Build("<Theme Id=\"Farm\" Owner=\"SCRAP\" Loot=\"FarmLoot\"><Anchor Ref=\"A\" /></Theme><Theme Id=\"Ruin\" Loot=\"\"><Anchor Ref=\"A\" /></Theme>");

            Assert.Empty(_log.Messages);
            Assert.Equal("SCRAP", content.Themes[0].Owner);
            Assert.Equal("FarmLoot", content.Themes[0].Loot);
            Assert.Null(content.Themes[1].Owner);
            Assert.Equal("", content.Themes[1].Loot);
        }

        [Theory]
        [InlineData("Owner=\"\"", "expected a faction tag")]
        [InlineData("Owner=\" SCRAP\"", "expected a faction tag")]
        [InlineData("Loot=\"A,B\"", "Loot=\"A,B\"")]
        public void BadThemeOwnerOrLootRejectsTheTheme(string attribute, string expected)
        {
            var content = Build("<Theme Id=\"Farm\" " + attribute + "><Anchor Ref=\"A\" /></Theme>");

            Assert.Contains(expected, TestContent.OnlyError(_log).Text);
            Assert.Empty(content.Themes);
        }

        [Fact]
        public void StructureStatesOnlyWhatIsWritten()
        {
            var content = Build("<Structure Prefab=\"A\" GroundOffset=\"-1.5\" Processing=\"Strip, Rust\" />"
                + "<Structure Prefab=\"B\" MaxSlope=\"8\" MaxHeightVariation=\"2\" Loot=\"CarLoot\" Processing=\"\" />");

            Assert.Empty(_log.Messages);
            StructureValues a = content.Structures[0].Values;
            Assert.Equal(-1.5f, a.GroundOffset);
            Assert.Null(a.MaxSlope);
            Assert.Null(a.MaxHeightVariation);
            Assert.Equal(new[] { "Strip", "Rust" }, a.Processing);
            Assert.Null(a.Loot);

            StructureValues b = content.Structures[1].Values;
            Assert.Null(b.GroundOffset);
            Assert.Equal(8f, b.MaxSlope);
            Assert.Equal(2f, b.MaxHeightVariation);
            Assert.Equal("CarLoot", b.Loot);
            Assert.Empty(b.Processing);
        }

        [Theory]
        [InlineData("MaxSlope=\"91\"")]
        [InlineData("MaxSlope=\"-1\"")]
        [InlineData("MaxHeightVariation=\"-0.5\"")]
        [InlineData("GroundOffset=\"deep\"")]
        [InlineData("Processing=\"Other/Strip/Twice\"")]
        [InlineData("Loot=\"Other/Loot/Twice\"")]
        public void BadStructureValueRejectsTheStructure(string attribute)
        {
            var content = Build("<Structure Prefab=\"A\" " + attribute + " />");

            Assert.Contains(attribute, TestContent.OnlyError(_log).Text);
            Assert.Empty(content.Structures);
            Assert.True(content.IsRejected("Structure", "A"));
        }

        // --- profiles -----------------------------------------------------------------

        [Fact]
        public void StructureProfileIsRead()
        {
            var content = Build("<StructureProfile Id=\"Building\" MaxSlope=\"8\" MaxHeightVariation=\"2\" GroundOffset=\"-0.5\" /><StructureProfile Id=\"Vehicle\" MaxSlope=\"15\" Loot=\"CarLoot\" />");

            Assert.Empty(_log.Messages);
            Assert.Equal(new[] { "Building", "Vehicle" }, content.StructureProfiles.Select(p => p.Id));
            Assert.Equal(-0.5f, content.StructureProfiles[0].Values.GroundOffset);
            Assert.Null(content.StructureProfiles[1].Values.GroundOffset);
            Assert.Equal("CarLoot", content.StructureProfiles[1].Values.Loot);
            Assert.Null(content.StructureProfiles[1].Values.Processing);
        }

        [Fact]
        public void SlotProfileIsRead()
        {
            var content = Build("<SlotProfile Id=\"NearAnchor\" Chance=\"0.5\" Spacing=\"3\"><Scatter Distance=\"5-10\" /></SlotProfile><SlotProfile Id=\"Must\" Required=\"true\" Count=\"2\" />");

            Assert.Empty(_log.Messages);
            SlotValues near = content.SlotProfiles[0].Values;
            Assert.Equal(0.5f, near.Chance);
            Assert.Equal(3f, near.Spacing);
            Assert.Null(near.Count);
            Assert.Null(near.Required);
            Assert.Equal(10, Assert.IsType<ScatterPlacement>(near.Placement).Distance.Max);

            SlotValues must = content.SlotProfiles[1].Values;
            Assert.True(must.Required);
            Assert.Equal(2, must.Count.Value.Max);
            Assert.Null(must.Placement);
        }

        [Theory]
        [InlineData("<StructureProfile Id=\"P\" MaxSlope=\"steep\" />", "StructureProfile", "MaxSlope=\"steep\"")]
        [InlineData("<SlotProfile Id=\"P\" Chance=\"2\" />", "SlotProfile", "Chance=\"2\"")]
        [InlineData("<SlotProfile Id=\"P\"><Scatter /></SlotProfile>", "SlotProfile", "<Scatter> needs a Distance")]
        [InlineData("<SlotProfile Id=\"P\"><Scatter Distance=\"5\" /><Line Distance=\"5\" /></SlotProfile>", "SlotProfile", "more than one placement")]
        public void BadProfileIsRejected(string xml, string kind, string expected)
        {
            var content = Build(xml);

            var message = TestContent.OnlyError(_log);
            Assert.Equal(kind, message.Kind);
            Assert.Equal("P", message.Id);
            Assert.Contains(expected, message.Text);
            Assert.Empty(content.StructureProfiles);
            Assert.Empty(content.SlotProfiles);
            Assert.True(content.IsRejected(kind, "P"));
        }

        [Fact]
        public void ProfileWithoutAnIdIsAnError()
        {
            Build("<StructureProfile MaxSlope=\"8\" /><SlotProfile Id=\"A/B\" />");

            Assert.Equal(2, _log.ErrorCount);
        }

        [Fact]
        public void SameProfileIdTwiceIsAnError()
        {
            var content = Build("<StructureProfile Id=\"Building\" MaxSlope=\"8\" /><SlotProfile Id=\"Near\" />", "<StructureProfile Id=\"Building\" MaxSlope=\"9\" /><SlotProfile Id=\"Near\" />");

            Assert.Equal(2, _log.ErrorCount);
            Assert.All(_log.Messages, m => Assert.Contains("defined 2 times", m.Text));
            Assert.Empty(content.StructureProfiles);
            Assert.Empty(content.SlotProfiles);
            Assert.True(content.IsRejected("StructureProfile", "Building"));
        }

        [Fact]
        public void StructureAndSlotProfileMayShareAnId()
        {
            var content = Build("<StructureProfile Id=\"Yard\" MaxSlope=\"8\" /><SlotProfile Id=\"Yard\" Chance=\"0.5\" />");

            Assert.Empty(_log.Messages);
            Assert.Single(content.StructureProfiles);
            Assert.Single(content.SlotProfiles);
        }

        // --- defaults -----------------------------------------------------------------

        [Fact]
        public void WithoutDefaultsNothingIsStated()
        {
            ModDefaults defaults = Build("").Defaults;

            Assert.NotNull(defaults);
            Assert.Null(defaults.Owner);
            Assert.Null(defaults.Spacing);
            Assert.Null(defaults.Conditions);
            Assert.Null(defaults.Structure.MaxSlope);
            Assert.Null(defaults.Structure.Loot);
            Assert.Null(defaults.Structure.Processing);
        }

        [Fact]
        public void DefaultsAreRead()
        {
            ModDefaults defaults = Build("<Defaults Owner=\"SCRAP\" Loot=\"BasicLoot\" Processing=\"StripLegacyHelpers\" MaxSlope=\"12\" MaxHeightVariation=\"4\" GroundOffset=\"-0.2\" Spacing=\"3\">"
                + "<Conditions><Atmosphere>Required</Atmosphere></Conditions></Defaults>").Defaults;

            Assert.Empty(_log.Messages);
            Assert.Equal("SCRAP", defaults.Owner);
            Assert.Equal("BasicLoot", defaults.Structure.Loot);
            Assert.Equal(new[] { "StripLegacyHelpers" }, defaults.Structure.Processing);
            Assert.Equal(12f, defaults.Structure.MaxSlope);
            Assert.Equal(4f, defaults.Structure.MaxHeightVariation);
            Assert.Equal(-0.2f, defaults.Structure.GroundOffset);
            Assert.Equal(3f, defaults.Spacing);
            Assert.Equal(AtmosphereRule.Required, defaults.Conditions.Atmosphere);
        }

        [Fact]
        public void AWrongDefaultMeansTheModIsNotUsed()
        {
            ModContent content = Build("<Defaults Owner=\"\" MaxSlope=\"steep\" Spacing=\"-1\" Loot=\"BasicLoot\"><Conditions><Atmosphere>Thin</Atmosphere></Conditions></Defaults>"
                + "<Structure Prefab=\"Silo\" />");

            // Each mistake has its error, then one says what follows from them.
            Assert.Null(content);
            Assert.Equal(5, _log.ErrorCount);
            Assert.All(_log.Messages, m => Assert.Equal("Defaults", m.Kind));
            Assert.Contains("MaxSlope=\"steep\"", _log.Messages[0].Text);
            Assert.Contains("none of this mod's content is used", _log.Messages[4].Text);
        }

        [Theory]
        [InlineData("MaxSlope=\"8,5\"")]
        [InlineData("MaxHeightVariation=\"-1\"")]
        [InlineData("GroundOffset=\"low\"")]
        [InlineData("Owner=\" SCRAP\"")]
        [InlineData("Loot=\"A,B\"")]
        [InlineData("Processing=\"Other/Strip/Twice\"")]
        [InlineData("Spacing=\"wide\"")]
        [InlineData("MaxSlop=\"8\"")]
        public void EachKindOfWrongDefaultCounts(string attribute)
        {
            Assert.Null(Build("<Defaults " + attribute + " /><Structure Prefab=\"Silo\" />"));
            Assert.Equal(2, _log.ErrorCount);
        }

        [Fact]
        public void AWrongNameInTheDefaultsConditionsCounts()
        {
            Assert.Null(Build("<Defaults><Conditions><Atmosfere>Required</Atmosfere></Conditions></Defaults>"));
            Assert.Equal(2, _log.ErrorCount);
        }

        [Theory]
        [InlineData("<StructureProfile Id=\"P\" MaxSlop=\"8\" />", "StructureProfile")]
        [InlineData("<SlotProfile Id=\"P\"><Scatter Distanse=\"5\" Distance=\"5\" /></SlotProfile>", "SlotProfile")]
        public void UnknownNameInAProfileRejectsIt(string xml, string kind)
        {
            ModContent content = Build(xml);

            Assert.EndsWith(UnknownNameScan.NotUsed, TestContent.OnlyError(_log).Text);
            Assert.Empty(content.StructureProfiles);
            Assert.Empty(content.SlotProfiles);
            Assert.True(content.IsRejected(kind, "P"));
        }

        [Fact]
        public void TwoDefaultsElementsIsAnError()
        {
            // The serializer reads one of the two, so neither can be relied on.
            Assert.Null(Build("<Defaults Owner=\"A\" /><Defaults Owner=\"B\" />"));

            Assert.Equal(2, _log.ErrorCount);
            Assert.Contains("<Defaults> appears more than once", _log.Messages[0].Text);
        }
    }
}
