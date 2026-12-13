using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    public class LootMessagesTests : PipelineTestBase
    {
        private const string Rule = "<Rule Container=\"C\" Count=\"1\"><Block Type=\"CargoContainer\" />";
        private const string Uses = "<Structure Prefab=\"S\" Loot=\"L\" /><Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"S\" /></Theme>";

        [Fact]
        public void ARuleKeepsItsNumberAsWrittenWhenRulesBeforeItAreLeftOut()
        {
            Load(Uses + "<LootRules Id=\"L\"><Rule Count=\"1\"><Block Type=\"X\" /></Rule>" + Rule + "<Datapads From=\"Nope\" /></Rule></LootRules>");

            Assert.Equal(new[] { "rule 1: needs a Container: the id of a container type definition", "rule 2: <Datapads> From=\"Nope\": no datapad set has the id 'Nope'. The rule drops no datapads" },
                Errors.Select(m => m.Text));
        }

        [Fact]
        public void AMistypedAttributeIsReportedOnceAsTheUnknownNameItIs()
        {
            Load(Uses + "<LootRules Id=\"L\">" + Rule + "<Datapads from=\"D\" /></Rule></LootRules>"
                + "<Theme Id=\"U\" Owner=\"SPRT\"><Anchor Ref=\"S\" /><Slot Ref=\"S\"><Scatter distance=\"5\" /></Slot><Slot Ref=\"S\"><Pinned><Offset X=\"1\" y=\"1\" z=\"1\" /></Pinned></Slot></Theme>"
                + "<Structure Prefab=\"V\"><Pivot X=\"1\" y=\"1\" z=\"1\" /></Structure><Pool Id=\"P\"><Entry Ref=\"V\" /></Pool>");

            Assert.Equal(new[] { "unknown attribute 'from'", "unknown attribute 'distance'", "unknown attribute 'X'", "unknown attribute 'X'" },
                Errors.Where(m => m.Text.Contains("unknown attribute")).Select(m => m.Text.Substring(m.Text.IndexOf("unknown"), m.Text.IndexOf('\'', m.Text.IndexOf('\'') + 1) - m.Text.IndexOf("unknown") + 1)));
            Assert.DoesNotContain(Errors, m => m.Text.Contains("needs") || m.Text.Contains("is missing") || m.Text.Contains("expected"));
        }

        [Fact]
        public void ACommentInsideADatapadCostsTheDatapad()
        {
            ContentRegistry registry = Load(Uses + "<LootRules Id=\"L\">" + Rule + "<Datapads From=\"D\" /></Rule></LootRules>"
                + "<DatapadSet Id=\"D\"><Datapad Title=\"a\">First.\n<!-- todo -->\nSecond.</Datapad><Datapad Title=\"b\">Whole.</Datapad></DatapadSet>");

            Assert.Equal("the text in <Datapad> is split by a comment or a CDATA section, and only its last piece would be read. Write the text in one piece. The datapad is left out",
                Assert.Single(Errors).Text);
            Assert.Equal("b", Assert.Single(registry.DatapadSets["A/D"].Entries).Title);
        }

        [Fact]
        public void WhatCanNeverDoAnythingGetsAWarning()
        {
            Load("<Structure Prefab=\"S\" Loot=\"L\" /><Pool Id=\"P\"><Entry Ref=\"S\" /><Entry Ref=\"S2\" Weight=\"0\" /></Pool><Structure Prefab=\"S2\" Loot=\"M\" />"
                + "<Theme Id=\"T\" Owner=\"SPRT\" Weight=\"0\"><Anchor Ref=\"P\" /><Slot Ref=\"S\">" + Scatter + "<Conditions><Atmosphere>Required</Atmosphere></Conditions></Slot>"
                + "<Conditions><Atmosphere>Forbidden</Atmosphere></Conditions></Theme>"
                + "<LootRules Id=\"L\"><Rule Container=\"C\" Count=\"0\"><Block Type=\"X\" /><Datapads From=\"D\" Count=\"0\" Chance=\"0\" /></Rule></LootRules>"
                + "<LootRules Id=\"M\"><Rule Container=\"C\" Fraction=\"0\"><Block Type=\"X\" /></Rule></LootRules><DatapadSet Id=\"D\" />");

            Assert.Empty(Errors);
            Assert.Equal(new[]
            {
                "entry 'S2': its Weight is 0, so it is never picked",
                "its Weight is 0, so the theme never appears",
                "rule 1: <Datapads> From=\"D\": the datapad set has no entries, so the rule drops no datapads",
                "rule 1: <Datapads>: its Chance is 0, so the rule drops no datapads",
                "rule 1: <Datapads>: its Count is 0, so the rule drops no datapads",
                "rule 1: its Count is 0, so it fills nothing",
                "rule 1: its Fraction is 0, so it fills nothing",
                "the slot for 'S': its conditions can't hold together with the theme's, so it is never used",
            }, Warnings.Select(m => m.Text).OrderBy(t => t, System.StringComparer.Ordinal));
        }

        [Fact]
        public void APlanetThatIsAllowedAndBlockedIsSaidOnce()
        {
            Load(Silo() + "<Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /><Conditions><Planets Allowed=\"Mars\" Blocked=\"Mars\" /></Conditions></Theme>");

            Assert.Equal("every planet it allows is also blocked (Mars), so the theme never appears", Assert.Single(Log.Messages).Text);
        }

        [Fact]
        public void ANegativeCountIsCalledThat()
        {
            Load(Silo() + "<Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Silo\" Count=\"-1\">" + Scatter + "</Slot></Theme>");

            Assert.Equal("slot 1: Count=\"-1\": '-1' is below 0; a whole number from 0 on or a range like 4-6 is expected.", Assert.Single(Errors).Text);
        }

        private static string Silo()
        {
            return "<Structure Prefab=\"Silo\" />";
        }
    }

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

        // --- datapads the game would cut ----------------------------------------------

        private DatapadSet Datapads(string datapad)
        {
            return Build("<DatapadSet Id=\"Stories\">" + datapad + "<Datapad Title=\"Good\">Fine.</Datapad></DatapadSet>").DatapadSets.Single();
        }

        [Fact]
        public void ABodyOfTheGamesLimitStays()
        {
            DatapadSet set = Datapads("<Datapad Title=\"Long\">" + new string('a', 1000) + "</Datapad>");

            Assert.Empty(_log.Messages);
            Assert.Equal(new[] { "Long", "Good" }, set.Entries.Select(e => e.Title));
            Assert.Equal(1000, set.Entries[0].Body.Length);
        }

        [Fact]
        public void ABodyOneOverTheGamesLimitIsLeftOutAndTheSetStays()
        {
            DatapadSet set = Datapads("<Datapad Title=\"Long\">" + new string('a', 1001) + "</Datapad>");

            var message = TestContent.OnlyError(_log);
            Assert.Equal("DatapadSet", message.Kind);
            Assert.Equal("Stories", message.Id);
            Assert.Equal("datapad 1 'Long': its text is 1001 UTF-16 units long once its indentation is removed (most characters are one unit, an emoji two), and the game keeps only the first 1000. The datapad is left out",
                message.Text);
            Assert.Equal("Good", Assert.Single(set.Entries).Title);
        }

        [Fact]
        public void ABodyIsMeasuredAfterCleaning()
        {
            // Ten indented lines of 99 characters: 1085 written, 999 once cleaned.
            string body = "\n" + string.Join("\n", Enumerable.Repeat("        " + new string('a', 99), 10)) + "\n    ";
            Assert.True(body.Length > 1000);

            DatapadSet set = Datapads("<Datapad Title=\"Indented\">" + body + "</Datapad>");

            Assert.Empty(_log.Messages);
            Assert.Equal(999, set.Entries[0].Body.Length);
        }

        [Fact]
        public void ABodyIsMeasuredInUtf16Units()
        {
            // 999 characters and one outside the Basic Multilingual Plane, which takes two units.
            Datapads("<Datapad Title=\"Long\">" + new string('a', 999) + "\U0001D11E</Datapad>");

            Assert.Contains("its text is 1001 UTF-16 units long", TestContent.OnlyError(_log).Text);
        }

        [Fact]
        public void ATitleOfTheGamesLimitStays()
        {
            DatapadSet set = Datapads("<Datapad Title=\"" + new string('t', 250) + "\">Text</Datapad>");

            Assert.Empty(_log.Messages);
            Assert.Equal(2, set.Entries.Count);
        }

        [Fact]
        public void ATitleOneOverTheGamesLimitIsLeftOutAndTheSetStays()
        {
            string title = new string('t', 251);
            DatapadSet set = Datapads("<Datapad Title=\"" + title + "\">Text</Datapad>");

            Assert.Equal("datapad 1 '" + title + "': its Title is 251 UTF-16 units long (most characters are one unit, an emoji two), and the game keeps only the first 250. The datapad is left out",
                TestContent.OnlyError(_log).Text);
            Assert.Equal("Good", Assert.Single(set.Entries).Title);
        }

        [Fact]
        public void ATitleIsMeasuredInUtf16UnitsOverTheLimit()
        {
            // 249 characters and one outside the Basic Multilingual Plane: 250 characters, 251 units.
            DatapadSet set = Datapads("<Datapad Title=\"" + new string('t', 249) + "\U0001D11E\">Text</Datapad>");

            Assert.Contains("its Title is 251 UTF-16 units long", TestContent.OnlyError(_log).Text);
            Assert.Equal("Good", Assert.Single(set.Entries).Title);
        }

        [Fact]
        public void ATitleIsMeasuredInUtf16UnitsAtTheLimit()
        {
            // 248 characters and one outside the Basic Multilingual Plane: 250 units, which the game keeps.
            DatapadSet set = Datapads("<Datapad Title=\"" + new string('t', 248) + "\U0001D11E\">Text</Datapad>");

            var message = Assert.Single(_log.Messages);
            Assert.Equal(ContentSeverity.Warning, message.Severity);
            Assert.Contains("its Title holds a character outside the Basic Multilingual Plane", message.Text);
            Assert.Equal(2, set.Entries.Count);
        }

        [Fact]
        public void HasSurrogateFindsAnySurrogateUnitAlsoALoneOne()
        {
            // Not as theory data: the test runner turns a lone surrogate in it into U+FFFD.
            Assert.True(DatapadText.HasSurrogate("a\uD834b"));
            Assert.True(DatapadText.HasSurrogate("a\uDD1Eb"));
            Assert.True(DatapadText.HasSurrogate("\uD834\uDD1E"));
        }

        [Fact]
        public void HasSurrogateIsFalseForTextOfTheBasicMultilingualPlane()
        {
            Assert.False(DatapadText.HasSurrogate("Gr\u00FC\u00DFe \u6771\u4EAC \uFFFD"));
        }

        [Fact]
        public void ACharacterOutsideTheBasicMultilingualPlaneInTheTitleIsAWarning()
        {
            DatapadSet set = Datapads("<Datapad Title=\"Clef \U0001D11E\">Text</Datapad>");

            var message = Assert.Single(_log.Messages);
            Assert.Equal(ContentSeverity.Warning, message.Severity);
            Assert.Equal("datapad 1 'Clef \U0001D11E': its Title holds a character outside the Basic Multilingual Plane, such as an emoji. A world loaded from its XML sector file loses that character",
                message.Text);
            Assert.Equal(2, set.Entries.Count);
        }

        [Fact]
        public void ACharacterOutsideTheBasicMultilingualPlaneInTheBodyIsAWarning()
        {
            DatapadSet set = Datapads("<Datapad Title=\"Clef\">A clef: \U0001D11E.</Datapad>");

            var message = Assert.Single(_log.Messages);
            Assert.Equal(ContentSeverity.Warning, message.Severity);
            Assert.Equal("datapad 1 'Clef': its text holds a character outside the Basic Multilingual Plane, such as an emoji. A world loaded from its XML sector file loses that character",
                message.Text);
            Assert.Equal("A clef: \U0001D11E.", set.Entries[0].Body);
        }

        [Fact]
        public void TextOfTheBasicMultilingualPlaneOnlyGivesNoWarning()
        {
            // Accents, a dash, CJK and symbols: one UTF-16 unit each.
            DatapadSet set = Datapads("<Datapad Title=\"Gr\u00FC\u00DFe aus \u00C6r\u00F8sk\u00F8bing\">\u00C7a va \u2014 \u6771\u4EAC \u2713 \u00BD \u20AC \uFFFD</Datapad>");

            Assert.Empty(_log.Messages);
            Assert.Equal(2, set.Entries.Count);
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
            Assert.Equal("DeleteThisBlock", set.RemoveBlocks[0].Name);
            Assert.Null(set.RemoveBlocks[0].Type);
            Assert.Equal("RemoteControl", set.RemoveBlocks[1].Type);
            Assert.Null(set.RemoveBlocks[1].Subtype);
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
            Assert.Equal("this set has an error (see above). With a rule missing, pieces would keep blocks or items they are meant to lose, so the set is not used", _log.Messages[1].Text);
            Assert.Empty(content.ProcessingRuleSets);
            Assert.True(content.IsRejected("ProcessingRules", "Strip"));
        }

        [Fact]
        public void ClearingRulesAreRead()
        {
            var content = Build("<ProcessingRules Id=\"Empty\"><ClearInventories Name=\"Spare parts\" /><ClearInventories Type=\"CargoContainer\" />"
                + "<ClearInventories Subtype=\"LargeBlockSmallContainer\" /><ClearInventories Type=\"CargoContainer\" Subtype=\"LargeBlockSmallContainer\" Name=\"Spare parts\" />"
                + "<ClearInventories Type=\"CargoContainer\" Subtype=\"\" Name=\"\" /></ProcessingRules>");

            Assert.Empty(_log.Messages);
            ProcessingRuleSet set = Assert.Single(content.ProcessingRuleSets);
            Assert.Empty(set.RemoveBlocks);
            Assert.Equal(new[] { "Spare parts|-|-", "-|CargoContainer|-", "-|-|LargeBlockSmallContainer", "Spare parts|CargoContainer|LargeBlockSmallContainer", "-|CargoContainer|-" },
                set.ClearInventories.Select(Parts));
        }

        [Fact]
        public void AClearingRuleWithoutAnyPartIsMeantForEveryBlock()
        {
            var content = Build("<ProcessingRules Id=\"Empty\"><ClearInventories /></ProcessingRules>");

            Assert.Empty(_log.Messages);
            Assert.Equal(new[] { "-|-|-" }, Assert.Single(content.ProcessingRuleSets).ClearInventories.Select(Parts));
        }

        [Theory]
        [InlineData("<ClearInventories Type=\"\" />")]
        [InlineData("<ClearInventories Name=\"\" Type=\"\" Subtype=\"\" />")]
        public void AClearingRuleThatLeavesEveryPartItWritesEmptyCostsTheSet(string rule)
        {
            var content = Build("<ProcessingRules Id=\"Empty\"><ClearInventories Type=\"Beacon\" />" + rule + "</ProcessingRules>");

            // An attribute emptied by mistake must not become "every block".
            Assert.Equal(2, _log.ErrorCount);
            Assert.Equal("rule 2: <ClearInventories> leaves every Name, Type and Subtype it writes empty. Write the block it is for, or none of the three to clear every block",
                _log.Messages[0].Text);
            Assert.Equal("this set has an error (see above). With a rule missing, pieces would keep blocks or items they are meant to lose, so the set is not used", _log.Messages[1].Text);
            Assert.Empty(content.ProcessingRuleSets);
            Assert.True(content.IsRejected("ProcessingRules", "Empty"));
        }

        [Fact]
        public void BothKindsOfRuleMayAlternate()
        {
            var content = Build("<ProcessingRules Id=\"Strip\"><RemoveBlocks Name=\"A\" /><ClearInventories Type=\"X\" /><RemoveBlocks Type=\"B\" /><ClearInventories />"
                + "<RemoveBlocks Subtype=\"C\" /></ProcessingRules>");

            Assert.Empty(_log.Messages);
            ProcessingRuleSet set = Assert.Single(content.ProcessingRuleSets);
            Assert.Equal(new[] { "A|-|-", "-|B|-", "-|-|C" }, set.RemoveBlocks.Select(Parts));
            Assert.Equal(new[] { "-|X|-", "-|-|-" }, set.ClearInventories.Select(Parts));
        }

        [Fact]
        public void EachKindIsNumberedOnItsOwnInMessages()
        {
            Build("<ProcessingRules Id=\"Strip\"><RemoveBlocks Name=\"A\" /><ClearInventories Type=\"X\" /><RemoveBlocks Type=\"\" /><ClearInventories Subtype=\"\" /></ProcessingRules>");

            Assert.Equal(3, _log.ErrorCount);
            Assert.StartsWith("rule 2: <RemoveBlocks> needs a Name, a Type or a Subtype", _log.Messages[0].Text);
            Assert.StartsWith("rule 2: <ClearInventories> leaves every Name, Type and Subtype it writes empty", _log.Messages[1].Text);
        }

        private static string Parts(BlockSelector rule)
        {
            return (rule.Name ?? "-") + "|" + (rule.Type ?? "-") + "|" + (rule.Subtype ?? "-");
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
