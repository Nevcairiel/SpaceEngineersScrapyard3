using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Schema;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Content.Xml;
using Scrapyard.UnitTests.Prefabs;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    public class SharedContentRulesTests
    {
        private static ContentRegistry Load(string body)
        {
            var files = new FakeContentFiles();
            string xml = "<ScrapyardManifest Id='M' SchemaVersion='1'>" + body + "</ScrapyardManifest>";
            files.AddFile(files.AddMod("M"), ContentFileReader.ManifestPath, xml);
            return ContentLoader.Load(files, FakeGameData.For(xml));
        }

        [Fact]
        public void ScannerShapeIncludesRestrictedInputInEveryContext()
        {
            foreach (var e in ContentSchema.All)
            {
                var known = KnownNames.Find(e.Name);
                Assert.Equal(known.Attributes.OrderBy(x => x), e.Attributes.Select(a => a.Name).OrderBy(x => x));
                Assert.Equal(known.Repeatable.OrderBy(x => x), e.Children.Where(x => x.Repeatable).Select(x => x.Name).OrderBy(x => x));
                Assert.Equal(known.HasText, e.Text != null);
            }
            Assert.Contains("Scatter", KnownNames.Find("Anchor").Children);
            Assert.Equal(Presence.Forbidden, ContentSchema.Find("Anchor", "Scatter").Use);
            var registry = Load("<Structure Prefab='P'/><Theme Id='T' Owner='A'><Anchor Ref='P'><Scatter Distance='1'/></Anchor></Theme>");
            Assert.Contains(registry.Log.Messages, m => m.Text.Contains("an anchor has no parent"));
        }

        [Fact]
        public void RequiredInputsComeFromTheSameRulesAsTheirReaders()
        {
            var manifest = ContentSchema.Find(null, "ScrapyardManifest");
            Assert.Same(ContentRules.ModId, manifest.Attribute("Id").Rule);
            Assert.Same(ContentRules.Version, manifest.Attribute("SchemaVersion").Rule);
            Assert.Same(ContentRules.Path, ContentSchema.Find("ScrapyardManifest", "File").Text.Rule);
            foreach (var root in new[] { "ScrapyardContent", "ScrapyardManifest" })
            {
                Assert.Same(ContentRules.Nonempty, ContentSchema.Find(root, "Structure").Attribute("Prefab").Rule);
                Assert.Same(ContentRules.Id, ContentSchema.Find(root, "Theme").Attribute("Id").Rule);
                Assert.Equal(Presence.Required, ContentSchema.Find(root, "Structure").Attribute("Prefab").Use);
            }
            Assert.Equal(Presence.Conditional, ContentSchema.Find("Pool", "Entry").Attribute("Prefab").Use);
            Assert.Equal(Presence.Required, ContentSchema.Find("Slot", "Scatter").Attribute("Distance").Use);
            Assert.Equal(Presence.Required, ContentSchema.Find("LootRules", "Rule").Attribute("Container").Use);
            Assert.Equal(Presence.Required, ContentSchema.Find("Rule", "Block").Use);
            Assert.Equal(Presence.Required, ContentSchema.Find("Rule", "Block").Attribute("Type").Use);
            Assert.Same(ContentRules.RequiredReference, ContentSchema.Find("Rule", "Datapads").Attribute("From").Rule);
            Assert.Same(ContentRules.Body, ContentSchema.Find("DatapadSet", "Datapad").Text.Rule);
            Assert.Same(ContentRules.Title, ContentSchema.Find("DatapadSet", "Datapad").Attribute("Title").Rule);
            Assert.False(ContentRules.Title.Accepts(" \u00a0"));
            Assert.True(ContentRules.Nonempty.Accepts(" "));
            Assert.True(ContentRules.Loot.Accepts(""));
            Assert.False(ContentRules.Reference.Accepts(""));
        }

        [Theory]
        [InlineData("MaxSlope", "90", "90.01", 0f, 90f)]
        [InlineData("Yaw", "-360", "-360.1", -360f, 360f)]
        [InlineData("Yaw", "+360", "360.1", -360f, 360f)]
        [InlineData("MaxHeightVariation", "-0", "-.1", 0f, null)]
        public void AcceptedAndRejectedEndpointsAgreeWithDeclaredBounds(string name, string good, string bad, float min, float? max)
        {
            var field = ContentSchema.Find("ScrapyardContent", "Structure").Attribute(name);
            Assert.Equal(min, field.Minimum);
            Assert.Equal(max, field.Maximum);
            Assert.Same(field.Rule, ContentSchema.Find("Slot", "Entry").Attribute(name).Rule);
            string Piece(string n) => "<Structure Prefab='P' " + name + "='" + n + "'/>";
            Assert.Single(Load(Piece(good)).Structures);
            var rejected = Load(Piece(bad));
            Assert.Empty(rejected.Structures);
            Assert.Contains(rejected.Log.Messages, m => m.Text.Contains(name));
        }

        [Fact]
        public void RawSlotBoundsAndFinalAnchorBoundsApplyAtDifferentStages()
        {
            var anchor = ContentSchema.Find("Theme", "Anchor");
            var profile = ContentSchema.Find("ScrapyardContent", "SlotProfile");
            foreach (var key in new[] { "Chance", "Count" })
            {
                var input = profile.Attribute(key);
                Assert.Same(input.Rule, anchor.Attribute(key).Rule);
                Assert.Equal(0f, input.Minimum);
                Assert.Equal(1f, anchor.Attribute(key).Minimum);
                var registry = Load("<Structure Prefab='P'/><SlotProfile Id='Zero' " + key + "='0'/>" +
                    "<Theme Id='T' Owner='A'><Anchor Profile='Zero' Ref='P'/></Theme>");
                Assert.Empty(registry.Themes);
                Assert.Contains(registry.Log.Messages, m => m.Text.Contains("an anchor is always placed"));
            }
        }

        [Fact]
        public void SameBooleanGrammarPreservesTheCallersErrorPolicy()
        {
            var signal = ContentSchema.Find("Theme", "Signal").Attribute("Enabled");
            Assert.Same(signal.Rule, ContentSchema.Find("ScrapyardManifest", "Structure").Attribute("ForceStatic").Rule);
            Assert.Equal(new[] { "true", "false" }, signal.Choices);
            var registry = Load("<Defaults Owner='A'><Signal Enabled='false'/></Defaults>" +
                "<Structure Prefab='P'/><Structure Prefab='Bad' ForceStatic='True'/>" +
                "<Theme Id='T'><Anchor Ref='P'/><Signal Enabled='True'/></Theme>");
            Assert.Equal("M/P", Assert.Single(registry.Structures).Key);
            var theme = registry.Themes["M/T"];
            Assert.False(theme.Signal.Enabled);
            Assert.Equal(OriginKind.ModDefaults, theme.Origins["Signal.Enabled"].Kind);
            Assert.Collection(registry.Log.Messages,
                error => Assert.Equal(ContentSeverity.Error, error.Severity),
                warning => Assert.Equal(ContentSeverity.Warning, warning.Severity));
        }

        [Fact]
        public void VectorFramesKeepTheirOwnPresenceAndRoundingRules()
        {
            Assert.Equal(Presence.Required, ContentSchema.Find("Footprint", "Min").Use);
            Assert.Equal(Presence.Required, ContentSchema.Find("Pinned", "Offset").Use);
            Assert.Equal(Presence.Conditional, ContentSchema.Find("Pinned", "Offset").Attribute("y").Use);
            Assert.Equal(Presence.Optional, ContentSchema.Find("Line", "Offset").Attribute("y").Use);
            const string justOver = "340282350000000000000000000000000000000";
            var log = new ContentLog();
            var xml = new VectorXml { x = justOver, y = "0", z = "1" };
            Assert.True(ValueParser.Vector(ContentRules.Pivot, xml, "Pivot", default, log, out var vector));
            Assert.Equal(float.MaxValue, vector.X);
            Assert.False(Fields.GroundOffset.TryRead(justOver, default, log, out _));
            xml.x = xml.y = "999999999999999999999999999999999999999999999";
            Assert.False(ValueParser.Vector(ContentRules.Pivot, xml, "Pivot", default, log, out _));
            Assert.Equal(2, log.ErrorCount);
            Assert.Contains("a number is too large", log.Messages.Last().Text);
        }

        [Fact]
        public void BaseValuesRemainBuiltInAndExplicitFalseAndZeroWin()
        {
            var registry = Load("<Structure Prefab='P'/><Theme Id='T' Owner='A'><Anchor Ref='P'/>" +
                "<Slot Ref='P' Chance='0' Required='false'><Scatter Distance='1'/></Slot></Theme>");
            var theme = registry.Themes["M/T"];
            Assert.Equal(1, theme.Weight);
            Assert.Equal(1, theme.Anchor.Count.Min);
            Assert.Equal(1, theme.Anchor.Chance);
            Assert.Equal(0, theme.Anchor.Spacing);
            Assert.Equal(OriginKind.BuiltIn, theme.Anchor.Origins["Chance"].Kind);
            var slot = Assert.Single(theme.Slots);
            Assert.Equal(0, slot.Chance);
            Assert.False(slot.Required);
            Assert.Equal(OriginKind.Direct, slot.Origins["Chance"].Kind);
            Assert.Equal(OriginKind.Direct, slot.Origins["Required"].Kind);
        }

        [Theory]
        [InlineData("Pinned", "Yaw", "360", "360.1")]
        [InlineData("Pinned", "Yaw", "-360", "-360.1")]
        [InlineData("Line", "Direction", "360", "360.1")]
        [InlineData("Line", "Direction", "-360", "-360.1")]
        public void PlacementAnglesAreBoundedThroughTheLoader(string kind, string field, string edge, string outside)
        {
            string Theme(string angle, string required)
            {
                string placement = kind == "Pinned"
                    ? "<Pinned OnGround='true' Yaw='" + angle + "'><Offset x='2' z='1'/></Pinned>"
                    : "<Line Distance='3' Direction='" + angle + "'/>";
                return "<Structure Prefab='P'/><Theme Id='T' Owner='A'><Anchor Ref='P'/>" +
                    "<Slot Ref='P' Required='" + required + "'>" + placement + "</Slot></Theme>";
            }

            var valid = Load(Theme(edge, "true"));
            Assert.Empty(valid.Log.Messages);
            var placement = Assert.Single(valid.Themes["M/T"].Slots).Placement;
            float expected = float.Parse(edge, System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(expected, kind == "Pinned" ? Assert.IsType<PinnedPlacement>(placement).Yaw
                : Assert.IsType<LinePlacement>(placement).Direction);

            foreach (string required in new[] { "true", "false" })
            {
                var invalid = Load(Theme(outside, required));
                Assert.Equal("slot 1: <" + kind + "> " + field + "=\"" + outside + "\": expected " +
                    (kind == "Pinned" ? "one or more numbers from -360 to 360, with spaces between them" : "a number from -360 to 360"),
                    invalid.Log.Messages.First(m => m.Severity == ContentSeverity.Error).Text);
                if (required == "true") Assert.Empty(invalid.Themes);
                else Assert.Empty(invalid.Themes["M/T"].Slots);
            }
        }

        [Fact]
        public void PivotHeightIsRequiredOnlyWhenThePivotIsWritten()
        {
            var registry = Load("<Structure Prefab='P'/><Structure Prefab='Q'><Pivot x='0' z='0'/></Structure>");
            Assert.Equal("M/P", Assert.Single(registry.Structures).Key);
            Assert.Equal("<Pivot> is x=\"0\" without y z=\"0\": expected x, y and z, each a number",
                registry.Log.Messages.Single(m => m.Severity == ContentSeverity.Error).Text);
        }

        [Fact]
        public void ContainerNamesMustBeNonemptyAndAreLookedUpVerbatim()
        {
            var log = new ContentLog();
            var mod = TestContent.Build(log, "<LootRules Id='L'><Rule Container='' Count='1'><Block Type='CargoContainer'/></Rule>" +
                "<Rule Container=' ' Count='1'><Block Type='CargoContainer'/></Rule></LootRules>");
            Assert.Equal("rule 1: needs a Container: the id of a container type definition", TestContent.OnlyError(log).Text);
            Assert.Equal(" ", Assert.Single(Assert.Single(mod.LootRuleSets).Rules).Container);
        }

        [Fact]
        public void ManifestIdRejectsADotBeforeResolution()
        {
            var log = new ContentLog();
            Assert.True(TestContent.Read(log, "A.B", "").Unusable);
            Assert.Equal("Id=\"A.B\": the manifest needs an Id made of letters, digits, '_' and '-'", TestContent.OnlyError(log).Text);
        }

        [Theory]
        [InlineData("Profile", "Named")]
        [InlineData("ForceStatic", "false")]
        [InlineData("GroundOffset", "0")]
        [InlineData("MaxSlope", "10")]
        [InlineData("MaxHeightVariation", "3")]
        [InlineData("Processing", "")]
        [InlineData("Loot", "")]
        public void InlineFieldsAreConditionalEvenWhenEmptyOrFalse(string key, string value)
        {
            foreach (string parent in new[] { "Pool", "Slot", "Anchor" })
            {
                var field = ContentSchema.Find(parent, "Entry").Attribute(key);
                Assert.Equal(Presence.Conditional, field.Use);
                Assert.Contains("Only together with Prefab", field.Constraints);
                string entry = "<Entry Ref='P' " + key + "='" + value + "'/>";
                string body = parent == "Pool" ? "<Pool Id='Set'>" + entry + "</Pool>"
                    : "<Theme Id='T' Owner='A'>" + (parent == "Slot"
                        ? "<Anchor Ref='P'/><Slot><Scatter Distance='1'/>" + entry + "</Slot>"
                        : "<Anchor>" + entry + "</Anchor>") + "</Theme>";
                var registry = Load("<Structure Prefab='P'/>" + body);
                Assert.Contains(registry.Log.Messages, m => m.Text.Contains(key + " is a structure setting and has no effect on a reference"));
                if (parent == "Slot") Assert.Empty(registry.Themes["M/T"].Slots);
                else if (parent == "Anchor") Assert.Empty(registry.Themes);
                else Assert.Empty(registry.Pools);
            }
        }
    }
}
