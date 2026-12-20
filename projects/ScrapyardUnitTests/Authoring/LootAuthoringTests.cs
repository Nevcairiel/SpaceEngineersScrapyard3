using System;
using System.Linq;
using System.Text;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Loot;
using Scrapyard.UnitTests.Content;
using Scrapyard.UnitTests.Prefabs;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public class LootAuthoringTests : PipelineTestBase
    {
        private static LootBlock Block(string type, string subtype) =>
            new LootBlock(type, subtype, 1, Vector3I.Zero, 2);

        private BlockMatch Read(string fragment)
        {
            var registry = Load("<LootRules Id=\"L\"><Rule Container=\"C\" Count=\"1\">" +
                fragment + "</Rule></LootRules>");
            Assert.Empty(Errors);
            return Assert.Single(Assert.Single(registry.LootRuleSets["A/L"].Rules).Blocks);
        }

        [Theory]
        [InlineData("CargoContainer")]
        [InlineData("MyObjectBuilder_CargoContainer")]
        public void InspectWritesOneExactSelector(string type)
        {
            var selector = LootSelector.Create(type, "LargeBlockSmallContainer");
            Assert.False(selector.Wildcard);
            Assert.Equal("<Block Type=\"CargoContainer\" Subtype=\"LargeBlockSmallContainer\" />", selector.Xml);
            var match = Read(selector.Xml);
            Assert.Equal("CargoContainer", match.Type);
            Assert.Equal("LargeBlockSmallContainer", match.Subtype);
        }

        [Fact]
        public void EmptySubtypeWarnsAndMatchesBothGenerators()
        {
            var selector = LootSelector.Create("MyObjectBuilder_OxygenGenerator", "");
            Assert.True(selector.Wildcard);
            Assert.Equal("<Block Type=\"OxygenGenerator\" />", selector.Xml);
            var match = Read(selector.Xml);
            Assert.Null(match.Subtype);
            var rule = new LootRule { Blocks = { match } };
            Assert.True(LootEligibility.Matches(rule, Block("OxygenGenerator", "")));
            Assert.True(LootEligibility.Matches(rule, Block("OxygenGenerator", "OxygenGeneratorSmall")));
            Assert.False(LootEligibility.Matches(rule, Block("oxygenGenerator", "")));
        }

        [Fact]
        public void AttributeTextSurvivesTheContentReaderWithoutInjectingAnotherBlock()
        {
            const string type = "T&<\"'>\t\r\n";
            const string subtype = " Œ雪\U0001F680\t\r\n\" /><Block Type=\"Other&amp; ";
            var selector = LootSelector.Create(type, subtype);
            Assert.False(selector.Wildcard);
            var match = Read(selector.Xml);
            Assert.Equal(type, match.Type);
            Assert.Equal(subtype, match.Subtype);
        }

        [Fact]
        public void InvalidInputCannotBecomeAWildcardOrPartialSelector()
        {
            Assert.Null(LootSelector.Create("", "S"));
            Assert.Null(LootSelector.Create("MyObjectBuilder_", "S"));
            Assert.Null(LootSelector.Create("MyObjectBuilder_ ", "S"));
            Assert.Null(LootSelector.Create("MyObjectBuilder_MyObjectBuilder_T", "S"));
            foreach (var bad in new[] { null, "A\0", "\u0001", "\u000b", "\ud800", "\udc00", "x\ud800y", "\ufffe", "\uffff" })
            {
                Assert.Null(LootSelector.Create(bad, "S"));
                Assert.Null(LootSelector.Create("T", bad));
            }
        }

        [Fact]
        public void ByteLimitIncludesEscapingAndMultibyteCharacters()
        {
            const string special = "雪&";
            var bytes = Encoding.UTF8.GetByteCount(LootSelector.Create("T", special).Xml);
            var exact = special + new string('s', LootSelector.MaxBytes - bytes);
            var selector = LootSelector.Create("T", exact);
            Assert.Equal(LootSelector.MaxBytes, Encoding.UTF8.GetByteCount(selector.Xml));
            Assert.Equal(exact, Read(selector.Xml).Subtype);
            Assert.Null(LootSelector.Create("T", exact + "s"));
            Assert.Null(LootSelector.Create("T", new string('&', LootSelector.MaxBytes)));
            Assert.Null(LootSelector.Create(new string('t', LootSelector.MaxBytes + 1), ""));
        }

        [Fact]
        public void InvalidGroupSizesDoNotChangeTheCounts()
        {
            var tally = new LootTally(new LootRuleSet());
            var cargo = Block("Cargo", "Small");
            Assert.Empty(tally.Add(cargo, 1));
            foreach (int copies in new[] { -1, 0, int.MaxValue })
                Assert.Throws<ArgumentException>(() => tally.Add(cargo, copies));
            Assert.Equal(1, tally.Total);
            Assert.Equal(1, tally.Unmatched);
            Assert.Equal(0, tally.Overlaps);
        }

        [Fact]
        public void CountEachRuleOnceEvenWithDuplicatesGapsAndZeroPicks()
        {
            Game = new FakeGameData { AnyPrefab = true }.WithEmptyContainer("Missing");
            var rules = Load("<LootRules Id=\"L\">" +
                "<Rule Container=\"C\" Count=\"0\"><Block Type=\"MyObjectBuilder_Cargo\" /><Block Type=\"Cargo\" Subtype=\"Small\" /></Rule>" +
                "<Rule Container=\"Missing\" Count=\"1\"><Block Type=\"Cargo\" /></Rule>" +
                "<Rule Container=\"C\" Fraction=\"1\"><Block Type=\"Cargo\" Subtype=\"Small\" /></Rule>" +
                "<Rule Container=\"D\" Count=\"1\"><Block Type=\"Cargo\" Subtype=\"Small\" /></Rule></LootRules>")
                .LootRuleSets["A/L"];
            Assert.Contains("Missing", Assert.Single(Errors).Text);
            var tally = new LootTally(rules);
            Assert.Equal(new[] { 1, 3, 4 }, tally.Add(Block("Cargo", "Small"), 2));
            Assert.Equal(new[] { 1 }, tally.Add(Block("Cargo", "small"), 1));
            Assert.Empty(tally.Add(Block("cargo", "Small"), 3));
            Assert.Equal(6, tally.Total);
            Assert.Equal(3, tally.Unmatched);
            Assert.Equal(2, tally.Overlaps);
            Assert.Equal(new[] { 3, 2, 2 }, Enumerable.Range(0, rules.Rules.Count).Select(tally.CountAt));
        }
    }
}
