using System.Linq;
using System.Text;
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

            Assert.Equal("the text in <Datapad> is split by a comment, and only its last piece would be read. Write the text in one piece. The datapad is left out",
                Assert.Single(Errors).Text);
            Assert.Equal("b", Assert.Single(registry.DatapadSets["A/D"].Entries).Title);
        }

        [Fact]
        public void ACDataSectionBesideTextIsReadWithIt()
        {
            ContentRegistry registry = Load(Uses + "<LootRules Id=\"L\">" + Rule + "<Datapads From=\"D\" /></Rule></LootRules>"
                + "<DatapadSet Id=\"D\"><Datapad Title=\"a\">One <![CDATA[<two> & ]]>three<![CDATA[ four]]></Datapad></DatapadSet>");

            Assert.Empty(Errors);
            Assert.Equal("One <two> & three four", Assert.Single(registry.DatapadSets["A/D"].Entries).Body);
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

        // --- datapad weights ---------------------------------------------------------

        private const string NeverPicked = ": its Weight is 0, so it is never picked";

        private void LoadDatapads(string entries)
        {
            Load(Uses + "<LootRules Id=\"L\">" + Rule + "<Datapads From=\"D\" /></Rule></LootRules><DatapadSet Id=\"D\">" + entries + "</DatapadSet>");
        }

        [Fact]
        public void AnEntryWithAWeightOf0IsNeverPicked()
        {
            LoadDatapads("<Datapad Title=\"a\" Weight=\"2\">A.</Datapad><Datapad Title=\"b\" Weight=\"0\">B.</Datapad><Datapad Title=\"c\">C.</Datapad>");

            Assert.Empty(Errors);
            Assert.Equal(new[] { "datapad 2 'b'" + NeverPicked }, Warnings.Select(m => m.Text));
            Assert.Equal("DatapadSet", Warnings[0].Kind);
            Assert.Equal("D", Warnings[0].Id);
        }

        [Fact]
        public void ASetWhoseEntriesAllWeigh0DropsNoDatapads()
        {
            LoadDatapads("<Datapad Title=\"a\" Weight=\"0\">A.</Datapad><Datapad Title=\"b\" Weight=\"0.0\">B.</Datapad>");

            Assert.Empty(Errors);
            Assert.Equal(new[]
            {
                "datapad 1 'a'" + NeverPicked,
                "datapad 2 'b'" + NeverPicked,
                "rule 1: <Datapads> From=\"D\": every entry of the datapad set has a Weight of 0, so the rule drops no datapads",
            }, Warnings.Select(m => m.Text));
        }

        [Fact]
        public void ASetWithoutEntriesGetsOnlyItsOwnWarning()
        {
            LoadDatapads("");

            Assert.Empty(Errors);
            Assert.Equal(new[] { "rule 1: <Datapads> From=\"D\": the datapad set has no entries, so the rule drops no datapads" }, Warnings.Select(m => m.Text));
        }

        [Fact]
        public void AnEntryLeftOutForAnErrorGetsNoWeightWarning()
        {
            LoadDatapads("<Datapad Title=\"a\" Weight=\"0\">Go to {GPS}.</Datapad>");

            Assert.Equal("datapad 1 'a': '{' starts a placeholder such as {GPS}, and this version knows none; write {{ for a brace in the text", Assert.Single(Errors).Text);
            Assert.Equal(new[] { "rule 1: <Datapads> From=\"D\": the datapad set has no entries, so the rule drops no datapads" }, Warnings.Select(m => m.Text));
        }

        [Fact]
        public void AnEntryOverAllThreeSizeLimitsGetsThreeErrorsAndNoWeightWarning()
        {
            string title = new string('t', 251);
            LoadDatapads("<Datapad Title=\"" + title + "\" Weight=\"0\">" + new string('a', 1000) + "</Datapad><Datapad Title=\"c\">C.</Datapad>");

            string which = "datapad 1 '" + title + "': ";
            Assert.Equal(new[]
            {
                which + "its Title is 251 UTF-16 units long (most characters are one unit, an emoji two), and the game keeps only the first 250. The datapad is left out",
                which + "its text is 1000 UTF-16 units long once its indentation is removed (most characters are one unit, a line break too), and a datapad may have at most 999: "
                    + "the game keeps 1000, but its datapad screen cuts the last one off when a player opens the datapad and saves it. The datapad is left out",
                which + "its Title and text together are 1251 bytes of UTF-8 once the indentation is removed, and a datapad may have at most 900: the game sends a new datapad to a client at once, "
                    + "in one network packet, and a larger one may never arrive. An ASCII letter is one byte, '\u00E4' two and '\u754C' three. The datapad is left out",
            }, Errors.Select(m => m.Text));
            Assert.Empty(Warnings);
        }

        [Fact]
        public void AnEntryWithACharacterOutsideThePlaneAndAWeightOf0GetsNoWeightWarning()
        {
            LoadDatapads("<Datapad Title=\"a\" Weight=\"0\">Grin \U0001F600</Datapad><Datapad Title=\"c\">C.</Datapad>");

            Assert.Equal(new[] { "datapad 1 'a': its text holds a character outside the Basic Multilingual Plane, such as an emoji. The game can't send such a character to a client safely, "
                + "and a world loaded from its XML sector file loses it. The datapad is left out" }, Errors.Select(m => m.Text));
            Assert.Empty(Warnings);
        }

        [Fact]
        public void ADropWithCountAndChance0FromASetOfWeights0GetsEveryWarning()
        {
            Load(Uses + "<LootRules Id=\"L\">" + Rule + "<Datapads From=\"D\" Count=\"0\" Chance=\"0\" /></Rule></LootRules>"
                + "<DatapadSet Id=\"D\"><Datapad Title=\"a\" Weight=\"0\">A.</Datapad></DatapadSet>");

            Assert.Empty(Errors);
            Assert.Equal(new[]
            {
                "datapad 1 'a'" + NeverPicked,
                "rule 1: <Datapads>: its Count is 0, so the rule drops no datapads",
                "rule 1: <Datapads>: its Chance is 0, so the rule drops no datapads",
                "rule 1: <Datapads> From=\"D\": every entry of the datapad set has a Weight of 0, so the rule drops no datapads",
            }, Warnings.Select(m => m.Text));
        }

        [Fact]
        public void AWeightOf0InASetThrownOutAsADuplicateIsNotSaid()
        {
            Load(Uses + "<LootRules Id=\"L\">" + Rule + "</Rule></LootRules>"
                + "<DatapadSet Id=\"D\"><Datapad Title=\"a\" Weight=\"0\">A.</Datapad></DatapadSet><DatapadSet Id=\"D\"><Datapad Title=\"b\">B.</Datapad></DatapadSet>");

            Assert.NotEmpty(Errors);
            Assert.DoesNotContain(Log.Messages, m => m.Text.Contains("never picked"));
        }

        [Fact]
        public void AnEntryWithoutAWrittenWeightIsPicked()
        {
            LoadDatapads("<Datapad Title=\"a\">A.</Datapad>");

            Assert.Empty(Log.Messages);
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

        // --- datapads too large for the game, or with characters it can't send ---------

        private const string BytesError = " bytes of UTF-8 once the indentation is removed, and a datapad may have at most 900: the game sends a new datapad to a client at once, in one network packet, "
            + "and a larger one may never arrive. An ASCII letter is one byte, '\u00E4' two and '\u754C' three. The datapad is left out";

        private const string OutsideThePlane = " holds a character outside the Basic Multilingual Plane, such as an emoji. The game can't send such a character to a client safely, "
            + "and a world loaded from its XML sector file loses it. The datapad is left out";

        private DatapadSet Datapads(string datapad)
        {
            return Build("<DatapadSet Id=\"Stories\">" + datapad + "<Datapad Title=\"Good\">Fine.</Datapad></DatapadSet>").DatapadSets.Single();
        }

        private string[] ErrorTexts()
        {
            return _log.Messages.Where(m => m.Severity == ContentSeverity.Error).Select(m => m.Text).ToArray();
        }

        [Fact]
        public void ADatapadMayHave999UnitsOfText250OfTitleAnd900BytesTogether()
        {
            Assert.Equal(999, DatapadText.MaxBodyLength);
            Assert.Equal(250, DatapadText.MaxTitleLength);
            Assert.Equal(900, DatapadText.MaxBytes);
        }

        [Fact]
        public void ABodyOf999UnitsBreaksTheByteLimitAlone()
        {
            DatapadSet set = Datapads("<Datapad Title=\"Long\">" + new string('a', 999) + "</Datapad>");

            var message = TestContent.OnlyError(_log);
            Assert.Equal("DatapadSet", message.Kind);
            Assert.Equal("Stories", message.Id);
            Assert.Equal("datapad 1 'Long': its Title and text together are 1003" + BytesError, message.Text);
            Assert.Equal("Good", Assert.Single(set.Entries).Title);
        }

        [Fact]
        public void ABodyOf1000UnitsBreaksBothLimitsWithAnErrorForEach()
        {
            DatapadSet set = Datapads("<Datapad Title=\"Long\">" + new string('a', 1000) + "</Datapad>");

            Assert.Equal(new[]
            {
                "datapad 1 'Long': its text is 1000 UTF-16 units long once its indentation is removed (most characters are one unit, a line break too), and a datapad may have at most 999: "
                    + "the game keeps 1000, but its datapad screen cuts the last one off when a player opens the datapad and saves it. The datapad is left out",
                "datapad 1 'Long': its Title and text together are 1004" + BytesError,
            }, ErrorTexts());
            Assert.Equal("Good", Assert.Single(set.Entries).Title);
        }

        [Fact]
        public void ABodyIsMeasuredInUtf16Units()
        {
            // 998 characters and one outside the Basic Multilingual Plane, which takes two units.
            Datapads("<Datapad Title=\"Long\">" + new string('a', 998) + "\U0001D11E</Datapad>");

            string[] errors = ErrorTexts();
            Assert.Equal(3, errors.Length);
            Assert.StartsWith("datapad 1 'Long': its text is 1000 UTF-16 units long", errors[0]);
            Assert.Contains("are 1006 bytes", errors[1]);
            Assert.Equal("datapad 1 'Long': its text" + OutsideThePlane, errors[2]);
        }

        [Fact]
        public void ATitleOfTheLimitStays()
        {
            DatapadSet set = Datapads("<Datapad Title=\"" + new string('t', 250) + "\">Text</Datapad>");

            Assert.Empty(_log.Messages);
            Assert.Equal(2, set.Entries.Count);
        }

        [Fact]
        public void ATitleOneOverTheLimitIsLeftOutAndTheSetStays()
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
            string title = new string('t', 249) + "\U0001D11E";
            DatapadSet set = Datapads("<Datapad Title=\"" + title + "\">Text</Datapad>");

            Assert.Equal(new[]
            {
                "datapad 1 '" + title + "': its Title is 251 UTF-16 units long (most characters are one unit, an emoji two), and the game keeps only the first 250. The datapad is left out",
                "datapad 1 '" + title + "': its Title" + OutsideThePlane,
            }, ErrorTexts());
            Assert.Equal("Good", Assert.Single(set.Entries).Title);
        }

        [Fact]
        public void ATitleIsMeasuredInUtf16UnitsAtTheLimit()
        {
            // 248 characters and one outside the Basic Multilingual Plane: 250 units, within the
            // length; the character alone costs the datapad.
            string title = new string('t', 248) + "\U0001D11E";
            DatapadSet set = Datapads("<Datapad Title=\"" + title + "\">Text</Datapad>");

            Assert.Equal("datapad 1 '" + title + "': its Title" + OutsideThePlane, TestContent.OnlyError(_log).Text);
            Assert.Equal("Good", Assert.Single(set.Entries).Title);
        }

        // Title "T", one byte, and a body of 899 or 900 bytes once cleaned: the letter as
        // often as given, filled up with ASCII.
        [Theory]
        [InlineData("a", 899)]
        [InlineData("\u00E4", 449)]
        [InlineData("\u754C", 299)]
        public void TitleAndBodyHave900BytesAtMost(string letter, int count)
        {
            string fill = string.Concat(Enumerable.Repeat(letter, count));
            string upTo = fill + new string('a', 899 - Encoding.UTF8.GetByteCount(fill));
            Assert.Equal(899, Encoding.UTF8.GetByteCount(upTo));

            DatapadSet set = Datapads("<Datapad Title=\"T\">" + upTo + "</Datapad>");
            Assert.Empty(_log.Messages);
            Assert.Equal(upTo, set.Entries[0].Body);

            // One more byte: an ASCII letter in front.
            set = Datapads("<Datapad Title=\"T\">a" + upTo + "</Datapad>");
            Assert.Equal("datapad 1 'T': its Title and text together are 901" + BytesError, TestContent.OnlyError(_log).Text);
            Assert.Equal("Good", Assert.Single(set.Entries).Title);
        }

        [Fact]
        public void TheBytesAreCountedAfterCleaningWithEachLineBreakOneByte()
        {
            // Nine lines of 99 letters, each indented by sixteen spaces: 1049 units and bytes as
            // written, over both the 999 units and the 900 bytes; once cleaned 899, with the
            // eight line breaks, and 900 with the title.
            string line = "                " + new string('a', 99);
            string written = "\n" + string.Join("\n", Enumerable.Repeat(line, 9)) + "\n    ";
            Assert.Equal(1049, written.Length);
            Assert.Equal(1049, Encoding.UTF8.GetByteCount(written));

            DatapadSet set = Datapads("<Datapad Title=\"T\">" + written + "</Datapad>");
            Assert.Empty(_log.Messages);
            Assert.Equal(899, set.Entries[0].Body.Length);

            // One blank line more, after the first line: one line break, one byte, 901.
            int first = written.IndexOf('\n', 1);
            Datapads("<Datapad Title=\"T\">" + written.Insert(first, "\n") + "</Datapad>");
            Assert.Contains("are 901 bytes", TestContent.OnlyError(_log).Text);
        }

        [Fact]
        public void AMultiByteTitleIsCountedInBytes()
        {
            // "Gr\u00FC\u00DFe": 5 UTF-16 units, 7 bytes.
            const string Title = "Gr\u00FC\u00DFe";
            DatapadSet set = Datapads("<Datapad Title=\"" + Title + "\">" + new string('a', 893) + "</Datapad>");
            Assert.Empty(_log.Messages);
            Assert.Equal(2, set.Entries.Count);

            Datapads("<Datapad Title=\"" + Title + "\">" + new string('a', 894) + "</Datapad>");
            Assert.Equal("datapad 1 '" + Title + "': its Title and text together are 901" + BytesError, TestContent.OnlyError(_log).Text);
        }

        [Fact]
        public void ABlankTitleIsMeasuredAsWritten()
        {
            // 251 spaces: no title, too long, and with a body of 650 one byte too many.
            string title = new string(' ', 251);
            DatapadSet set = Datapads("<Datapad Title=\"" + title + "\">" + new string('a', 650) + "</Datapad>");

            string which = "datapad 1 '" + title + "': ";
            Assert.Equal(new[]
            {
                which + "needs a Title: the datapad's name in the inventory",
                which + "its Title is 251 UTF-16 units long (most characters are one unit, an emoji two), and the game keeps only the first 250. The datapad is left out",
                which + "its Title and text together are 901" + BytesError,
            }, _log.Messages.Select(m => m.Text));
            Assert.All(_log.Messages, m => Assert.Equal(ContentSeverity.Error, m.Severity));
            Assert.Equal("Good", Assert.Single(set.Entries).Title);
        }

        [Fact]
        public void WithoutATitleTheBodysBytesAreStillCounted()
        {
            DatapadSet set = Datapads("<Datapad>" + new string('a', 901) + "</Datapad>");

            Assert.Equal(new[]
            {
                "datapad 1: needs a Title: the datapad's name in the inventory",
                "datapad 1: its Title and text together are 901" + BytesError,
            }, ErrorTexts());
            Assert.Equal(2, _log.Messages.Count);
            Assert.Equal("Good", Assert.Single(set.Entries).Title);
        }

        [Fact]
        public void ACharacterOutsideThePlaneIsFoundAlsoInATextCleaningRefuses()
        {
            DatapadSet set = Datapads("<Datapad Title=\"Lead\">Smile \U0001F600 and go to {GPS}.</Datapad>");

            Assert.Equal(new[]
            {
                "datapad 1 'Lead': '{' starts a placeholder such as {GPS}, and this version knows none; write {{ for a brace in the text",
                "datapad 1 'Lead': its text" + OutsideThePlane,
            }, ErrorTexts());
            Assert.Equal(2, _log.Messages.Count);
            Assert.Equal("Good", Assert.Single(set.Entries).Title);
        }

        [Fact]
        public void ADoubledBraceIsCountedAsTheOneItBecomes()
        {
            // "{{" is one byte once cleaned: 899 bytes of body, 900 written.
            DatapadSet set = Datapads("<Datapad Title=\"T\">{{" + new string('a', 898) + "</Datapad>");
            Assert.Empty(_log.Messages);
            Assert.Equal("{" + new string('a', 898), set.Entries[0].Body);

            Datapads("<Datapad Title=\"T\">{{" + new string('a', 899) + "</Datapad>");
            Assert.Contains("are 901 bytes", TestContent.OnlyError(_log).Text);
        }

        // --- braces in a title ---------------------------------------------------------

        [Fact]
        public void ADoubledBraceInATitleBecomesOne()
        {
            DatapadSet set = Datapads("<Datapad Title=\"{{Log}} }}{{\">Text</Datapad>");

            Assert.Empty(_log.Messages);
            Assert.Equal("{Log} }{", set.Entries[0].Title);
        }

        [Theory]
        [InlineData("To {GPS}", "'{' starts a placeholder such as {GPS}, and this version knows none; write {{ for a brace in the title")]
        [InlineData("Odd {{{", "'{' starts a placeholder such as {GPS}, and this version knows none; write {{ for a brace in the title")]
        [InlineData("A } alone", "a single '}' in the title; write }} for a brace")]
        public void ASingleBraceInATitleLeavesTheDatapadOut(string title, string problem)
        {
            DatapadSet set = Datapads("<Datapad Title=\"" + title + "\">Text</Datapad>");

            Assert.Equal("datapad 1 '" + title + "': " + problem, TestContent.OnlyError(_log).Text);
            Assert.Equal("Good", Assert.Single(set.Entries).Title);
        }

        [Fact]
        public void ATitleIsMeasuredWithItsDoubledBracesAsOne()
        {
            // 251 units written, 250 read, and 900 bytes with the body.
            string title = "{{" + new string('t', 249);
            DatapadSet set = Datapads("<Datapad Title=\"" + title + "\">" + new string('a', 650) + "</Datapad>");
            Assert.Empty(_log.Messages);
            Assert.Equal(250, set.Entries[0].Title.Length);

            Datapads("<Datapad Title=\"" + title + "t\">" + new string('a', 650) + "</Datapad>");
            string[] errors = ErrorTexts();
            Assert.Equal(2, errors.Length);
            Assert.Contains("its Title is 251 UTF-16 units long", errors[0]);
            Assert.Contains("are 901 bytes", errors[1]);
        }

        [Fact]
        public void AWrongTextDoesNotChangeHowTheTitleIsMeasured()
        {
            Datapads("<Datapad Title=\"{{" + new string('t', 249) + "\">To {GPS}</Datapad>");
            Assert.Contains("in the text", TestContent.OnlyError(_log).Text);
        }

        [Fact]
        public void ATitleWithWrongBracesIsMeasuredAsWritten()
        {
            string title = "{{{" + new string('t', 248);
            Datapads("<Datapad Title=\"" + title + "\">" + new string('a', 650) + "</Datapad>");

            string[] errors = ErrorTexts();
            Assert.Equal(3, errors.Length);
            Assert.Contains("in the title", errors[0]);
            Assert.Contains("its Title is 251 UTF-16 units long", errors[1]);
            Assert.Contains("are 901 bytes", errors[2]);
        }

        [Fact]
        public void TitleAndBodyShareTheBytes()
        {
            string title = new string('t', 250);

            DatapadSet set = Datapads("<Datapad Title=\"" + title + "\">" + new string('a', 650) + "</Datapad>");
            Assert.Empty(_log.Messages);
            Assert.Equal(2, set.Entries.Count);

            Datapads("<Datapad Title=\"" + title + "\">" + new string('a', 651) + "</Datapad>");
            Assert.Equal("datapad 1 '" + title + "': its Title and text together are 901" + BytesError, TestContent.OnlyError(_log).Text);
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
        public void ACharacterOutsideTheBasicMultilingualPlaneInTheTitleIsAnError()
        {
            DatapadSet set = Datapads("<Datapad Title=\"Clef \U0001D11E\">Text</Datapad>");

            var message = TestContent.OnlyError(_log);
            Assert.Equal("DatapadSet", message.Kind);
            Assert.Equal("Stories", message.Id);
            Assert.Equal("datapad 1 'Clef \U0001D11E': its Title" + OutsideThePlane, message.Text);
            Assert.Equal("Good", Assert.Single(set.Entries).Title);
        }

        [Fact]
        public void ACharacterOutsideTheBasicMultilingualPlaneInTheBodyIsAnError()
        {
            DatapadSet set = Datapads("<Datapad Title=\"Clef\">A clef: \U0001D11E.</Datapad>");

            Assert.Equal("datapad 1 'Clef': its text" + OutsideThePlane, TestContent.OnlyError(_log).Text);
            Assert.Equal("Good", Assert.Single(set.Entries).Title);
        }

        [Fact]
        public void ACharacterOutsideTheBasicMultilingualPlaneInBothGivesAnErrorForEach()
        {
            DatapadSet set = Datapads("<Datapad Title=\"Smile \U0001F600\">Grin \U0001F600</Datapad>");

            Assert.Equal(new[] { "datapad 1 'Smile \U0001F600': its Title" + OutsideThePlane, "datapad 1 'Smile \U0001F600': its text" + OutsideThePlane }, ErrorTexts());
            Assert.Equal("Good", Assert.Single(set.Entries).Title);
        }

        [Fact]
        public void ALoneSurrogateDoesNotGetPastTheReader()
        {
            // XML can't carry one: the file is not read, with an error of its own, so from a
            // file the datapad's own check (HasSurrogate, above) never sees one.
            var content = Build("", "<DatapadSet Id=\"Stories\"><Datapad Title=\"Lone\">half \uD834 a pair</Datapad></DatapadSet>");

            Assert.Empty(content.DatapadSets);
            Assert.StartsWith("not valid XML: ", TestContent.OnlyError(_log).Text);
        }

        [Fact]
        public void TextOfTheBasicMultilingualPlaneOnlyGivesNoLine()
        {
            // Accents, umlauts, a dash, CJK and symbols: one UTF-16 unit each.
            DatapadSet set = Datapads("<Datapad Title=\"Gr\u00FC\u00DFe aus \u00C6r\u00F8sk\u00F8bing\">\u00C7a va \u2014 \u00E4\u00F6\u00FC \u6771\u4EAC \u2713 \u00BD \u20AC \uFFFD</Datapad>");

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
        [InlineData("   First on the tag's line", "First on the tag's line")]
        [InlineData("First.\rSecond.", "First.\nSecond.")]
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
