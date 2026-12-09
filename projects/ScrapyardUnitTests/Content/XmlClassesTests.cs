using System.IO;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Xml;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    /// <summary>The example of design section 4.4, kept in Samples, read into the XML classes.</summary>
    public class XmlClassesTests
    {
        private static string Sample(string name)
        {
            return File.ReadAllText(Path.Combine(RepositoryPaths.Root, "projects", "ScrapyardUnitTests", "Content", "Samples", name));
        }

        private static T Load<T>(string name)
        {
            return FakeContentFiles.Deserialize<T>(Sample(name));
        }

        [Theory]
        [InlineData("Manifest.xml")]
        [InlineData("Structures.xml")]
        [InlineData("Themes.xml")]
        [InlineData("Loot.xml")]
        [InlineData("Stories.xml")]
        public void TheDesignExampleHasNoUnknownNames(string name)
        {
            var log = new ContentLog();
            UnknownNameScan.Run(Sample(name), "Scrapyard", name, log);

            Assert.Empty(log.Messages);
        }

        [Fact]
        public void ManifestLoads()
        {
            var manifest = Load<ManifestXml>("Manifest.xml");

            Assert.Equal("1", manifest.SchemaVersion);
            Assert.Equal("Scrapyard", manifest.Id);
            Assert.Equal(4, manifest.Files.Count);
            Assert.Equal("Scrapyard/Structures.xml", manifest.Files[0]);
            Assert.Equal("SCRAP", manifest.Defaults.Owner);
            Assert.Equal("BasicLoot", manifest.Defaults.Loot);
            Assert.Equal("StripLegacyHelpers", manifest.Defaults.Processing);
            Assert.Equal("Required", manifest.Defaults.Conditions.Atmosphere);
            Assert.Null(manifest.Defaults.Conditions.Planets);
            Assert.Null(manifest.Defaults.MaxSlope);

            var rules = Assert.Single(manifest.ProcessingRules);
            Assert.Equal("StripLegacyHelpers", rules.Id);
            Assert.Equal(2, rules.RemoveBlocks.Count);
            Assert.Equal("DeleteThisBlock", rules.RemoveBlocks[0].Name);
            Assert.Null(rules.RemoveBlocks[0].Type);
            Assert.Equal("RemoteControl", rules.RemoveBlocks[1].Type);

            Assert.Equal(2, manifest.StructureProfiles.Count);
            Assert.Equal("Building", manifest.StructureProfiles[0].Id);
            Assert.Equal("8", manifest.StructureProfiles[0].MaxSlope);
            Assert.Equal("-0.5", manifest.StructureProfiles[0].GroundOffset);
            Assert.Null(manifest.StructureProfiles[1].GroundOffset);

            var slotProfile = Assert.Single(manifest.SlotProfiles);
            Assert.Equal("NearAnchor", slotProfile.Id);
            Assert.Equal("5-10", slotProfile.Scatter.Distance);
            Assert.Null(slotProfile.Pinned);
        }

        [Fact]
        public void StructuresAndPoolsLoad()
        {
            var content = Load<ContentXml>("Structures.xml");

            Assert.Equal(2, content.Structures.Count);
            var hangar = content.Structures[0];
            Assert.Equal("(NPC-SY) Hangar #01", hangar.Prefab);
            Assert.Null(hangar.Id);
            Assert.Equal("Building", hangar.Profile);
            Assert.Equal(2, hangar.Slots.Count);

            var car = hangar.Slots[0];
            Assert.Equal("GarageCars", car.Ref);
            Assert.Equal("3", car.Pinned.Offset.y);
            Assert.Equal("1", car.Pinned.Forward.x);
            Assert.Equal("1", car.Pinned.Up.y);
            Assert.Null(car.Pinned.OnGround);
            Assert.Null(car.Scatter);

            var dumpster = hangar.Slots[1];
            Assert.Equal("0.5", dumpster.Chance);
            Assert.Equal("true", dumpster.Pinned.OnGround);
            Assert.Equal("90", dumpster.Pinned.Yaw);
            Assert.Equal("-3", dumpster.Pinned.Offset.z);
            Assert.Null(dumpster.Pinned.Forward);

            var fence = content.Structures[1].Slots[0];
            Assert.Equal("15-20", fence.Count);
            Assert.Equal("90", fence.Line.Direction);
            Assert.Equal("0", fence.Line.Yaw);
            Assert.Equal("12", fence.Line.Offset.x);
            Assert.Null(fence.Line.Distance);

            Assert.Equal(5, content.Pools.Count);
            var anchors = content.Pools[0];
            Assert.Equal("FarmAnchors", anchors.Id);
            Assert.Equal("Building", anchors.Profile);
            Assert.Null(anchors.NothingWeight);
            Assert.Equal(4, anchors.Entries.Count);
            Assert.Equal("(NPC-SY) Silo #01", anchors.Entries[0].Prefab);
            Assert.Equal("-1.5", anchors.Entries[0].GroundOffset);
            Assert.Null(anchors.Entries[0].Ref);
            Assert.Equal("(NPC-SY) Hangar #01", anchors.Entries[2].Ref);
            Assert.Null(anchors.Entries[2].Prefab);

            Assert.Equal("1", content.Pools[1].NothingWeight);
            Assert.Equal("4", content.Pools[1].Entries[0].Weight);
        }

        [Fact]
        public void ThemeLoads()
        {
            var theme = Assert.Single(Load<ContentXml>("Themes.xml").Themes);

            Assert.Equal("Farm", theme.Id);
            Assert.Null(theme.Weight);
            Assert.Equal("FarmAnchors", theme.Anchor.Ref);
            Assert.Null(theme.Anchor.Line);
            Assert.Equal(4, theme.Slots.Count);
            Assert.Equal("35-40", theme.Slots[0].Scatter.Distance);
            Assert.Equal("NearAnchor", theme.Slots[1].Profile);
            Assert.Equal("0.3", theme.Slots[1].Chance);
            Assert.Null(theme.Slots[1].Scatter);
            Assert.Equal("4-6", theme.Slots[2].Count);
            Assert.Equal("25-60", theme.Slots[2].Line.Distance);
            Assert.Null(theme.Slots[2].Line.Offset);
        }

        [Fact]
        public void LootLoads()
        {
            var loot = Assert.Single(Load<ContentXml>("Loot.xml").LootRules);

            Assert.Equal("BasicLoot", loot.Id);
            Assert.Equal(3, loot.Rules.Count);
            Assert.Equal("(NPC-SY)CargoContainer-LootContainer", loot.Rules[0].Container);
            Assert.Equal("0-6", loot.Rules[0].Count);
            Assert.Null(loot.Rules[0].Fraction);
            Assert.Equal(3, loot.Rules[0].Blocks.Count);
            Assert.Equal("LargeBlockSmallContainer", loot.Rules[0].Blocks[0].Subtype);
            Assert.Null(loot.Rules[0].Datapads);

            Assert.Equal("0.5", loot.Rules[1].Fraction);
            Assert.Equal("SettlerStories", loot.Rules[1].Datapads.From);
            Assert.Equal("0.2", loot.Rules[1].Datapads.Chance);
            Assert.Null(loot.Rules[1].Datapads.Count);

            Assert.Equal("OxygenGenerator", loot.Rules[2].Blocks[0].Type);
            Assert.Null(loot.Rules[2].Blocks[0].Subtype);
        }

        [Fact]
        public void DatapadsLoadWithTheirTextAsWritten()
        {
            var set = Assert.Single(Load<ContentXml>("Stories.xml").DatapadSets);

            Assert.Equal("SettlerStories", set.Id);
            Assert.Equal(2, set.Datapads.Count);
            Assert.Equal("Day 41", set.Datapads[0].Title);
            Assert.Null(set.Datapads[0].Weight);
            Assert.Contains("The pump failed again last night.", set.Datapads[0].Body);
            Assert.Contains("After that we walk to the depot.", set.Datapads[0].Body);
            // The blank line between the two paragraphs is kept.
            Assert.Matches(@"wiring\.\r?\n\s*\r?\n\s*We have water", set.Datapads[0].Body);
            Assert.Equal("2", set.Datapads[1].Weight);
        }

        [Fact]
        public void AbsentAndEmptyAreDifferent()
        {
            var content = FakeContentFiles.Deserialize<ContentXml>(
                "<ScrapyardContent><Structure Prefab=\"A\" Processing=\"\"><Slot Ref=\"x\"><Conditions /></Slot></Structure></ScrapyardContent>");

            Assert.Equal("", content.Structures[0].Processing);
            Assert.Null(content.Structures[0].Loot);
            Assert.NotNull(content.Structures[0].Slots[0].Conditions);
            Assert.Null(content.Structures[0].Slots[0].Conditions.Atmosphere);
        }

        [Fact]
        public void ElementsMayComeInAnyOrder()
        {
            var content = FakeContentFiles.Deserialize<ContentXml>(
                "<ScrapyardContent><Pool Id=\"a\" /><Structure Prefab=\"A\" /><Pool Id=\"b\" /><Structure Prefab=\"B\" /></ScrapyardContent>");

            Assert.Equal(2, content.Pools.Count);
            Assert.Equal(2, content.Structures.Count);
            Assert.Equal("B", content.Structures[1].Prefab);
        }
    }
}
