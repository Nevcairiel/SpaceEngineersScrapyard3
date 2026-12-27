using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Content.Schema;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    public class FieldTests
    {
        private static readonly Where At = new Where("M", "Parts.xml", "SlotProfile", "S");

        [Fact]
        public void OneNumberBindingControlsRangePresenceAndFallback()
        {
            var log = new ContentLog();
            var narrow = Fields.Number("Tilt", ContentRules.Probability, 0.5f);
            var wide = Fields.Number("Tilt", ContentRules.Slope, use: Presence.Required);
            Assert.Equal(Presence.Optional, narrow.Use);
            Assert.Equal("a number from 0 to 1", narrow.Expected);
            Assert.True(narrow.TryRead(null, At, log, out var value));
            Assert.Equal(0.5f, value);
            Assert.True(narrow.TryRead("0", At, log, out value));
            Assert.Equal(0, value);
            Assert.False(narrow.TryRead("2", At, log, out value));
            Assert.Equal(Presence.Required, wide.Use);
            Assert.Equal("a number from 0 to 90", wide.Expected);
            Assert.True(wide.TryRead("2", At, log, out value));
            Assert.Equal(2, value);
            Assert.False(wide.TryRead(null, At, log, out value));
            Assert.False(wide.TryRead("", At, log, out value));
            Assert.Equal(new[]
            {
                "Tilt=\"2\": expected a number from 0 to 1",
                "Tilt is missing: expected a number from 0 to 90",
                "Tilt=\"\": expected a number from 0 to 90",
            }, log.Messages.Select(m => m.Text));
        }

        [Fact]
        public void SwappingTheChoiceTableAndFailurePolicyChangesReadsAndDescriptions()
        {
            var alternate = new ChoiceRule<bool>(ValueKind.Boolean, Presence.Optional,
                new KeyValuePair<string, bool>("no", false), new KeyValuePair<string, bool>("yes", true));
            var reject = Fields.Choice("Watch", ContentRules.Boolean);
            var inherit = Fields.Choice("Watch", alternate, inherit: "setting");
            var log = new ContentLog();
            Assert.Equal("true or false", reject.Expected);
            Assert.Equal("no or yes", inherit.Expected);
            bool ok = true;
            Assert.True(inherit.Read("yes", At, log, ref ok));
            inherit.Read("bad", At, log, ref ok, "slot 3: ");
            Assert.True(ok);
            reject.Read("yes", At, log, ref ok);
            Assert.False(ok);
            Assert.Equal("WARNING M: Parts.xml: SlotProfile 'S': slot 3: Watch: expected no or yes. The setting is inherited", log.Messages[0].ToString());
            Assert.Equal("ERROR M: Parts.xml: SlotProfile 'S': Watch=\"yes\": expected true or false", log.Messages[1].ToString());
        }

        [Fact]
        public void TheCatalogueUsesTheActualReadersIncludingTheirContextVariants()
        {
            Field Binding(string parent, string name, string key) => ContentSchema.Find(parent, name).Attribute(key).Binding;
            Assert.Same(Fields.PoolProfile, Binding("ScrapyardContent", "Pool", "Profile"));
            Assert.Same(Fields.Profile, Binding("Theme", "Slot", "Profile"));
            Assert.Same(Fields.Processing, Binding("ScrapyardManifest", "Structure", "Processing"));
            Assert.Same(Fields.StructureId, Binding("Pool", "Entry", "Id"));
            Assert.Same(Fields.Id, Binding("ScrapyardContent", "StructureProfile", "Id"));
            Assert.Same(Fields.OptionalCount, Binding("Theme", "Anchor", "Count"));
            Assert.Same(Fields.Count, Binding("Rule", "Datapads", "Count"));
            Assert.Same(Fields.SlotChance, Binding("Entry", "Slot", "Chance"));
            Assert.Same(Fields.Chance, Binding("Rule", "Datapads", "Chance"));
            Assert.Same(Fields.Yaws, Binding("Slot", "Scatter", "Yaw"));
            Assert.Same(Fields.Yaws, Binding("Slot", "Pinned", "Yaw"));
            Assert.Same(Fields.HeadingYaw, Binding("Slot", "Line", "Yaw"));
            Assert.Same(Fields.Yaw, Binding("ScrapyardContent", "Structure", "Yaw"));
            Assert.Same(Fields.Atmosphere, ContentSchema.Find("Conditions", "Atmosphere").Text.Binding);
            Assert.Same(Fields.File, ContentSchema.Find("ScrapyardManifest", "File").Text.Binding);
            var log = new ContentLog();
            bool ok = true;
            Assert.Null(Fields.OptionalCount.Read(null, At, log, ref ok));
            Assert.Equal(1, Fields.Count.Read(null, At, log, ref ok).Min);
            Assert.Null(Fields.SlotChance.Read(null, At, log, ref ok));
            Assert.Equal(1, Fields.Chance.Read(null, At, log, ref ok));
            Assert.Null(Fields.HeadingYaw.Read(null, At, log, ref ok));
            Assert.Equal(0, Fields.Yaw.Read(null, At, log, ref ok));
            Assert.Null(Fields.Yaws.Read(null, At, log, ref ok));
            Assert.True(ok);
            Assert.Empty(log.Messages);
        }

        [Fact]
        public void InvalidSignalInheritsOnlyItsOwnField()
        {
            var log = new ContentLog();
            var mod = TestContent.Build(log, "<Structure Prefab='P' ForceStatic='YES'/>" +
                "<Theme Id='T' Owner='A'><Anchor Ref='P'/><Signal Enabled='YES' Label=' Épave ' Colour='#000000'/></Theme>");
            Assert.Empty(mod.Structures);
            var signal = Assert.Single(mod.Themes).Signal;
            Assert.Null(signal.Enabled);
            Assert.Equal("Épave", signal.Label);
            Assert.Equal(0, signal.Colour);
            Assert.Collection(log.Messages,
                e => Assert.Equal("ERROR Scrap: Scrapyard/Manifest.xml: Structure 'P': ForceStatic=\"YES\": expected true or false", e.ToString()),
                w => Assert.Equal("WARNING Scrap: Scrapyard/Manifest.xml: Theme 'T': <Signal> Enabled: expected true or false. The setting is inherited", w.ToString()));
        }

        [Fact]
        public void InvalidProcessingTokensAreReportedInOrderAlongsideOtherErrors()
        {
            var log = new ContentLog();
            var mod = TestContent.Build(log, "<Structure Prefab='Bad' MaxSlope='100' Processing='/one,valid,two/,/one' Loot='a/b/c'/>" +
                "<Structure Prefab='Clean' Processing='' Loot='' GroundOffset='0'/>");
            var kept = Assert.Single(mod.Structures);
            Assert.Equal("Clean", kept.Id);
            Assert.Empty(kept.Values.Processing);
            Assert.Equal("", kept.Values.Loot);
            Assert.Equal(0, kept.Values.GroundOffset);
            const string why = ": expected an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end";
            Assert.Equal(new[]
            {
                "MaxSlope=\"100\": expected a number from 0 to 90", "Processing=\"/one\"" + why,
                "Processing=\"two/\"" + why, "Processing=\"/one\"" + why, "Loot=\"a/b/c\"" + why,
            }, log.Messages.Select(m => m.Text));
            Assert.All(log.Messages, m => Assert.Equal("Bad", m.Id));
        }

        [Fact]
        public void TitleAndBodyFailuresStayInterleaved()
        {
            var log = new ContentLog();
            string title = new string(' ', 251);
            var mod = TestContent.Build(log, "<DatapadSet Id='Lore'><Datapad Title='" + title + "' Weight='-1'/>" +
                "<Datapad Title='Kept'>Hello</Datapad></DatapadSet>");
            Assert.Equal("Kept", Assert.Single(Assert.Single(mod.DatapadSets).Entries).Title);
            string prefix = "datapad 1 '" + title + "': ";
            Assert.Equal(new[]
            {
                prefix + "needs a Title: the datapad's name in the inventory",
                prefix + "the datapad has no text",
                prefix + "its Title is 251 UTF-16 units long (most characters are one unit, an emoji two), and the game keeps only the first 250. The datapad is left out",
                prefix + "Weight=\"-1\": expected a number of 0 or more",
            }, log.Messages.Select(m => m.Text));
        }

        [Theory]
        [InlineData(null, AtmosphereRule.Any)]
        [InlineData("  Required\u00a0", AtmosphereRule.Required)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("  bogus  ")]
        public void AtmosphereDistinguishesMissingElementFromBadText(string text, AtmosphereRule? accepted = null)
        {
            var log = new ContentLog();
            string element = text == null ? "" : "<Atmosphere>" + text + "</Atmosphere>";
            var mod = TestContent.Build(log, "<Defaults><Conditions>" + element + "</Conditions></Defaults>");
            if (accepted.HasValue)
            {
                Assert.Equal(accepted, mod.Defaults.Conditions.Atmosphere);
                Assert.Empty(log.Messages);
            }
            else
            {
                Assert.Null(mod);
                Assert.Equal("<Atmosphere>" + text + "</Atmosphere>: expected Required, Forbidden or Any", log.Messages[0].Text);
            }
        }

        [Fact]
        public void StructureIdMayDefaultButExtensionsRequireAUsableTarget()
        {
            var log = new ContentLog();
            var mod = TestContent.Build(log, "<Structure Prefab='Fallback'/><Structure Id='' Prefab='Invalid'/>" +
                "<Pool Mode='Extend' Id='Local'><Entry Ref='Fallback'/></Pool>" +
                "<Pool Mode='Extend' Id='Other/Remote'><Entry Ref='Fallback'/></Pool><Pool Mode='Extend'/>");
            Assert.Equal("Fallback", Assert.Single(mod.Structures).Id);
            Assert.All(mod.Pools, p => Assert.True(p.Extend));
            Assert.Equal(new[] { "Local", "Other/Remote" }, mod.Pools.Select(p => p.Id));
            Assert.Equal(new[]
            {
                "<Structure> number 2 of this file: Id=\"\": expected a name without '/' or ',' and without spaces at the start or end",
                "<Pool> number 3 of this file: Id is missing: expected the id of what to add to, or ModId/Id for one from another mod, without ',' and without spaces at the start or end"
            }, log.Messages.Select(m => m.Text));
        }

        [Fact]
        public void TypoSuppressesOnlyTheExplainedMissingId()
        {
            var log = new ContentLog();
            TestContent.Build(log, "<StructureProfile ID='Typo'/><StructureProfile/>");
            Assert.Equal(2, log.ErrorCount);
            Assert.Contains("unknown attribute 'ID'", log.Messages[0].Text);
            Assert.Equal("<StructureProfile> number 2 of this file: Id is missing: expected a name without '/' or ',' and without spaces at the start or end", log.Messages[1].Text);
        }
    }
}
