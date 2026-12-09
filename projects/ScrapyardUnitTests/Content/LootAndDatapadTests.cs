using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    public class LootAndDatapadTests
    {
        private const string Block = "<Block Type=\"CargoContainer\" Subtype=\"LargeBlockLockers\" />";

        private readonly ContentLog _log = new ContentLog();

        private ModContent Build(string inManifest, string inFile1 = null)
        {
            return TestContent.Build(_log, inManifest, inFile1);
        }

        private LootRuleSet Loot(string rulesXml)
        {
            return Build("<LootRules Id=\"Basic\">" + rulesXml + "</LootRules>").LootRuleSets.Single();
        }

        private void AssertRuleError(string expected)
        {
            var message = TestContent.OnlyError(_log);
            Assert.Equal("LootRules", message.Kind);
            Assert.Equal("Basic", message.Id);
            Assert.StartsWith("rule 1: ", message.Text);
            Assert.Contains(expected, message.Text);
        }

        // --- loot ---------------------------------------------------------------------

        [Fact]
        public void LootRulesAreReadInOrder()
        {
            LootRuleSet set = Loot("<Rule Container=\"Cargo\" Count=\"0-6\">" + Block + "<Block Type=\"OxygenGenerator\" /></Rule>"
                + "<Rule Container=\"Locker\" Fraction=\"0.5\">" + Block + "</Rule>");

            Assert.Empty(_log.Messages);
            Assert.Equal("Basic", set.Id);
            Assert.Equal("Scrap", set.Mod);
            Assert.Equal(new[] { "Cargo", "Locker" }, set.Rules.Select(r => r.Container));
            Assert.Equal(6, set.Rules[0].Count.Value.Max);
            Assert.Null(set.Rules[0].Fraction);
            Assert.Null(set.Rules[0].Datapads);
            Assert.Equal("LargeBlockLockers", set.Rules[0].Blocks[0].Subtype);
            Assert.Equal(0.5f, set.Rules[1].Fraction);
            Assert.Null(set.Rules[1].Count);
        }

        [Theory]
        [InlineData("<Block Type=\"OxygenGenerator\" />")]
        [InlineData("<Block Type=\"OxygenGenerator\" Subtype=\"\" />")]
        public void BlockWithoutSubtypeMatchesAll(string block)
        {
            LootRuleSet set = Loot("<Rule Container=\"O2\" Count=\"1\">" + block + "</Rule>");

            Assert.Empty(_log.Messages);
            Assert.Equal("OxygenGenerator", set.Rules[0].Blocks[0].Type);
            Assert.Null(set.Rules[0].Blocks[0].Subtype);
        }

        [Fact]
        public void RuleWithoutBlockIsAnError()
        {
            LootRuleSet set = Loot("<Rule Container=\"Cargo\" Count=\"1\" />");

            AssertRuleError("needs at least one <Block>");
            Assert.Empty(set.Rules);
        }

        [Fact]
        public void BlockWithoutTypeIsAnError()
        {
            Loot("<Rule Container=\"Cargo\" Count=\"1\"><Block Subtype=\"LargeBlockLockers\" /></Rule>");

            AssertRuleError("a <Block> needs a Type");
        }

        [Fact]
        public void RuleWithCountAndFractionIsAnError()
        {
            Loot("<Rule Container=\"Cargo\" Count=\"1\" Fraction=\"0.5\">" + Block + "</Rule>");

            AssertRuleError("both Count and Fraction");
        }

        [Fact]
        public void RuleWithNeitherIsAnError()
        {
            Loot("<Rule Container=\"Cargo\">" + Block + "</Rule>");

            AssertRuleError("needs a Count or a Fraction");
        }

        [Theory]
        [InlineData("")]
        [InlineData("Container=\"\"")]
        public void RuleWithoutContainerIsAnError(string attribute)
        {
            Loot("<Rule " + attribute + " Count=\"1\">" + Block + "</Rule>");

            AssertRuleError("needs a Container");
        }

        [Theory]
        [InlineData("Fraction=\"1.5\"")]
        [InlineData("Fraction=\"-0.1\"")]
        [InlineData("Fraction=\"half\"")]
        [InlineData("Count=\"3-1\"")]
        public void BadAmountIsAnError(string attribute)
        {
            Loot("<Rule Container=\"Cargo\" " + attribute + ">" + Block + "</Rule>");

            AssertRuleError(attribute);
        }

        [Fact]
        public void ABadRuleIsLeftOutAndTheOthersStay()
        {
            LootRuleSet set = Loot("<Rule Container=\"A\" Count=\"x\">" + Block + "</Rule><Rule Container=\"B\" Count=\"1\">" + Block + "</Rule>");

            Assert.Equal(1, _log.ErrorCount);
            Assert.Equal("B", Assert.Single(set.Rules).Container);
        }

        [Fact]
        public void DatapadDropDefaults()
        {
            LootRuleSet set = Loot("<Rule Container=\"Locker\" Fraction=\"0.5\">" + Block + "<Datapads From=\"Stories\" /></Rule>");

            Assert.Empty(_log.Messages);
            DatapadDrop drop = set.Rules[0].Datapads;
            Assert.Equal("Scrap/Stories", drop.From);
            Assert.Equal(1f, drop.Chance);
            Assert.Equal(1, drop.Count.Min);
            Assert.Equal(1, drop.Count.Max);
        }

        [Fact]
        public void DatapadDropIsRead()
        {
            DatapadDrop drop = Loot("<Rule Container=\"Locker\" Fraction=\"0.5\">" + Block + "<Datapads From=\"Stories\" Chance=\"0.2\" Count=\"1-3\" /></Rule>").Rules[0].Datapads;

            Assert.Equal(0.2f, drop.Chance);
            Assert.Equal(3, drop.Count.Max);
        }

        [Theory]
        [InlineData("<Datapads />", "needs From")]
        [InlineData("<Datapads From=\"Stories\" Chance=\"2\" />", "Chance=\"2\"")]
        [InlineData("<Datapads From=\"Stories\" Count=\"some\" />", "Count=\"some\"")]
        [InlineData("<Datapads From=\"Other/Stories/Twice\" />", "From=\"Other/Stories/Twice\"")]
        public void BadDatapadDropCostsTheRuleItsDatapadsOnly(string datapads, string expected)
        {
            LootRuleSet set = Loot("<Rule Container=\"Locker\" Fraction=\"0.5\">" + Block + datapads + "</Rule>");

            Assert.Contains("rule 1: <Datapads> ", TestContent.OnlyError(_log).Text);
            Assert.Contains(expected, _log.Messages[0].Text);
            LootRule rule = Assert.Single(set.Rules);
            Assert.Null(rule.Datapads);
            Assert.Equal(0.5f, rule.Fraction);
        }

        // --- datapads -----------------------------------------------------------------

        [Fact]
        public void DatapadSetIsRead()
        {
            var content = Build("", "<DatapadSet Id=\"Stories\">\n    <Datapad Title=\"Day 41\">\n      The pump failed again last night. Marta says the well is fine and it's the wiring.\n\n"
                + "      We have water for six days. After that we walk to the depot.\n    </Datapad>\n"
                + "    <Datapad Title=\"Notice\" Weight=\"2\">\n      Rent is due on the first.\n    </Datapad>\n  </DatapadSet>");

            Assert.Empty(_log.Messages);
            DatapadSet set = Assert.Single(content.DatapadSets);
            Assert.Equal("Stories", set.Id);
            Assert.Equal(TestContent.File1, set.File);
            Assert.Equal("Day 41", set.Entries[0].Title);
            Assert.Equal(1f, set.Entries[0].Weight);
            Assert.Equal("The pump failed again last night. Marta says the well is fine and it's the wiring.\n\nWe have water for six days. After that we walk to the depot.", set.Entries[0].Body);
            Assert.Equal(2f, set.Entries[1].Weight);
            Assert.Equal("Rent is due on the first.", set.Entries[1].Body);
        }

        [Theory]
        [InlineData("<Datapad>Text</Datapad>", "needs a Title")]
        [InlineData("<Datapad Title=\" \">Text</Datapad>", "needs a Title")]
        [InlineData("<Datapad Title=\"Empty\" />", "datapad 1 'Empty': the datapad has no text")]
        [InlineData("<Datapad Title=\"Blank\">\n   \n  </Datapad>", "the datapad has no text")]
        [InlineData("<Datapad Title=\"Lead\">Go to {GPS} at once.</Datapad>", "'{' starts a placeholder")]
        [InlineData("<Datapad Title=\"Odd\">A } alone.</Datapad>", "a single '}'")]
        [InlineData("<Datapad Title=\"Heavy\" Weight=\"-1\">Text</Datapad>", "Weight=\"-1\"")]
        public void BadDatapadIsLeftOutWithAnError(string datapad, string expected)
        {
            var content = Build("<DatapadSet Id=\"Stories\">" + datapad + "<Datapad Title=\"Good\">Fine.</Datapad></DatapadSet>");

            var message = TestContent.OnlyError(_log);
            Assert.Equal("DatapadSet", message.Kind);
            Assert.Equal("Stories", message.Id);
            Assert.Contains(expected, message.Text);
            Assert.Equal("Good", Assert.Single(content.DatapadSets[0].Entries).Title);
        }

        [Theory]
        [InlineData("One line.", "One line.")]
        [InlineData("\n\n      First.\n      Second.\n\n", "First.\nSecond.")]
        [InlineData("\r\n    First.\r\n\r\n    Second.\r\n  ", "First.\n\nSecond.")]
        [InlineData("\n    Indented:\n      deeper line\n    back\n", "Indented:\n  deeper line\nback")]
        [InlineData("\n\tTabbed.\n\tAgain.   \n", "Tabbed.\nAgain.")]
        [InlineData("Set {{x}} to 5.", "Set {x} to 5.")]
        [InlineData("\n   First.\n   \n\n     Third.", "First.\n\n\n  Third.")]
        [InlineData("First on the tag's line.\n      Second.\n\n      Third.\n    ", "First on the tag's line.\nSecond.\n\nThird.")]
        [InlineData("First.\n      Second.\n        deeper", "First.\nSecond.\n  deeper")]
        public void DatapadTextIsCleaned(string written, string expected)
        {
            string text;
            string problem;

            Assert.True(DatapadText.Clean(written, out text, out problem));
            Assert.Equal(expected, text);
            Assert.Null(problem);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \n\t\n ")]
        [InlineData("{GPS}")]
        [InlineData("open { only")]
        [InlineData("odd {{{ braces")]
        public void DatapadTextRejectsEmptyTextAndPlaceholders(string written)
        {
            string text;
            string problem;

            Assert.False(DatapadText.Clean(written, out text, out problem));
            Assert.Null(text);
            Assert.NotNull(problem);
        }

        // --- processing rules ---------------------------------------------------------

        [Fact]
        public void ProcessingRulesAreRead()
        {
            var content = Build("<ProcessingRules Id=\"Strip\"><RemoveBlocks Name=\"DeleteThisBlock\" /><RemoveBlocks Type=\"RemoteControl\" Subtype=\"\" /></ProcessingRules>");

            Assert.Empty(_log.Messages);
            ProcessingRuleSet set = Assert.Single(content.ProcessingRuleSets);
            Assert.Equal("Strip", set.Id);
            Assert.Equal("DeleteThisBlock", set.Rules[0].Name);
            Assert.Null(set.Rules[0].Type);
            Assert.Equal("RemoteControl", set.Rules[1].Type);
            Assert.Null(set.Rules[1].Subtype);
        }

        [Theory]
        [InlineData("<RemoveBlocks />")]
        [InlineData("<RemoveBlocks Name=\"\" Type=\"\" />")]
        public void RemoveBlocksNeedsOneOfNameTypeSubtype(string rule)
        {
            var content = Build("<ProcessingRules Id=\"Strip\">" + rule + "<RemoveBlocks Type=\"Beacon\" /></ProcessingRules>");

            // A set that has lost a rule would leave blocks in that are meant to go, so the whole set goes.
            Assert.Equal(2, _log.ErrorCount);
            Assert.Contains("rule 1: <RemoveBlocks> needs a Name, a Type or a Subtype", _log.Messages[0].Text);
            Assert.StartsWith("this set has an error (see above)", _log.Messages[1].Text);
            Assert.Empty(content.ProcessingRuleSets);
            Assert.True(content.IsRejected("ProcessingRules", "Strip"));
        }

        // --- ids ----------------------------------------------------------------------

        [Theory]
        [InlineData("<LootRules><Rule Container=\"A\" Count=\"1\"><Block Type=\"X\" /></Rule></LootRules>")]
        [InlineData("<DatapadSet Id=\"\"><Datapad Title=\"T\">x</Datapad></DatapadSet>")]
        [InlineData("<ProcessingRules Id=\"A,B\"><RemoveBlocks Type=\"X\" /></ProcessingRules>")]
        public void SetWithoutAProperIdIsAnError(string xml)
        {
            var content = Build(xml);

            Assert.Single(_log.Messages);
            Assert.Empty(content.LootRuleSets);
            Assert.Empty(content.DatapadSets);
            Assert.Empty(content.ProcessingRuleSets);
        }

        [Fact]
        public void DuplicateIdsPerKindAreErrors()
        {
            var content = Build("<LootRules Id=\"X\" /><DatapadSet Id=\"X\" /><ProcessingRules Id=\"X\" /><LootRules Id=\"Keep\" />",
                "<LootRules Id=\"X\" /><DatapadSet Id=\"X\" /><ProcessingRules Id=\"X\" />");

            Assert.Equal(3, _log.ErrorCount);
            Assert.Equal(new[] { "LootRules", "DatapadSet", "ProcessingRules" }, _log.Messages.Select(m => m.Kind));
            Assert.All(_log.Messages, m => Assert.Contains(TestContent.File1, m.Text));
            Assert.Equal("Keep", Assert.Single(content.LootRuleSets).Id);
            Assert.Empty(content.DatapadSets);
            Assert.Empty(content.ProcessingRuleSets);
            Assert.True(content.IsRejected("LootRules", "X"));
        }

        [Fact]
        public void DifferentKindsMayShareAnId()
        {
            var content = Build("<LootRules Id=\"X\" /><DatapadSet Id=\"X\" /><ProcessingRules Id=\"X\" /><Pool Id=\"X\" />");

            Assert.Empty(_log.Messages);
            Assert.Single(content.LootRuleSets);
            Assert.Single(content.DatapadSets);
            Assert.Single(content.ProcessingRuleSets);
        }
    }
}
