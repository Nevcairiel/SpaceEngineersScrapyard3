using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Commands;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Commands
{
    public class AdminCommandTests
    {
        private static AdminCommand Parsed(string text)
        {
            AdminCommand command;
            string error;
            Assert.True(AdminCommands.TryParse(text, out command, out error), error);
            Assert.Null(error);
            return command;
        }

        private static string Error(string text)
        {
            AdminCommand command;
            string error;
            Assert.False(AdminCommands.TryParse(text, out command, out error));
            Assert.Null(command);
            Assert.NotNull(error);
            return error;
        }

        [Fact]
        public void AThemeByItsId()
        {
            AdminCommand command = Parsed("/sy theme Farm");

            Assert.Equal(CommandKind.Theme, command.Kind);
            Assert.Equal("Farm", command.Id);
            Assert.Null(command.Seed);
            Assert.Null(command.At);
        }

        [Fact]
        public void AThemeWithSeedAndPlace()
        {
            AdminCommand command = Parsed("/sy theme \"ScrapyardExample/Farm\" seed 110 at 1.5 -2 3e3");

            Assert.Equal(CommandKind.Theme, command.Kind);
            Assert.Equal("ScrapyardExample/Farm", command.Id);
            Assert.Equal(110, command.Seed);
            Assert.Equal(new Vector3D(1.5, -2, 3000), command.At);
        }

        [Fact]
        public void PlaceAndSeedInEitherOrder()
        {
            AdminCommand command = Parsed("/sy theme Farm at 1 2 3 seed -7");

            Assert.Equal(-7, command.Seed);
            Assert.Equal(new Vector3D(1, 2, 3), command.At);
        }

        [Fact]
        public void APlaceKeepsEveryDigit()
        {
            AdminCommand command = Parsed("/sy theme Farm at -45123.456789012345 14700.000000000002 -2160.9999999999995");

            Assert.Equal(new Vector3D(-45123.456789012345, 14700.000000000002, -2160.9999999999995), command.At);
        }

        [Fact]
        public void AStructureWithSpacesInItsId()
        {
            AdminCommand command = Parsed("/sy structure \"(NPC-SY) Hangar #01\"");

            Assert.Equal(CommandKind.Structure, command.Kind);
            Assert.Equal("(NPC-SY) Hangar #01", command.Id);
        }

        [Theory]
        [InlineData("/SY Help")]
        [InlineData("/sy")]
        [InlineData("  /sy   help  ")]
        public void Help(string text)
        {
            Assert.Equal(CommandKind.Help, Parsed(text).Kind);
        }

        [Fact]
        public void WordsInAnyCaseButTheIdAsTyped()
        {
            AdminCommand command = Parsed("/Sy THEME farm SEED 3 AT 0 0 0");

            Assert.Equal(CommandKind.Theme, command.Kind);
            Assert.Equal("farm", command.Id);
            Assert.Equal(3, command.Seed);
        }

        [Theory]
        [InlineData("hello")]
        [InlineData("/system x")]
        [InlineData("")]
        [InlineData("say /sy theme Farm")]
        [InlineData(null)]
        public void OtherTextIsNotTheEngines(string text)
        {
            AdminCommand command;
            string error;

            Assert.False(AdminCommands.TryParse(text, out command, out error));
            Assert.Null(command);
            Assert.Null(error);
        }

        [Fact]
        public void AMissingId()
        {
            Assert.Contains("needs the id", Error("/sy theme"));
            Assert.Contains("needs the id", Error("/sy structure"));
        }

        [Fact]
        public void AWordWhereTheIdShouldBe()
        {
            // An id that is one of the words has to be quoted.
            Assert.Contains("needs the id", Error("/sy theme seed 5"));
            Assert.Equal("seed", Parsed("/sy theme \"seed\" seed 5").Id);
        }

        [Fact]
        public void ASeedThatIsNoInteger()
        {
            Assert.Contains("'1.5'", Error("/sy theme Farm seed 1.5"));
            Assert.Contains("whole number", Error("/sy theme Farm seed x"));
            Assert.Contains("whole number", Error("/sy theme Farm seed"));
            Assert.Contains("whole number", Error("/sy theme Farm seed 99999999999"));
        }

        [Fact]
        public void APlaceWithTwoNumbers()
        {
            Assert.Contains("three numbers", Error("/sy theme Farm at 1 2"));
            Assert.Contains("three numbers", Error("/sy theme Farm at 1 2 seed 4"));
        }

        [Fact]
        public void ANumberWithAComma()
        {
            string error = Error("/sy theme Farm at 1,5 2 3");

            Assert.Contains("'1,5'", error);
            Assert.Contains("point", error);
        }

        [Theory]
        [InlineData("/sy theme Farm at NaN 0 0")]
        [InlineData("/sy theme Farm at 1e999 0 0")]
        [InlineData("/sy theme Farm at Infinity 0 0")]
        public void APlaceThatIsNoPlace(string text)
        {
            Assert.Contains("three numbers", Error(text));
        }

        [Fact]
        public void AnUnknownWord()
        {
            Assert.Contains("'place'", Error("/sy place Farm"));
            Assert.Contains("'there'", Error("/sy theme Farm there"));
            Assert.Contains("'now'", Error("/sy help now"));
        }

        [Fact]
        public void TheSameOptionTwice()
        {
            Assert.Contains("twice", Error("/sy theme Farm seed 1 seed 2"));
            Assert.Contains("twice", Error("/sy theme Farm at 1 2 3 at 1 2 3"));
        }

        [Fact]
        public void AnUnclosedQuote()
        {
            Assert.Contains("quote", Error("/sy structure \"(NPC-SY) Hangar #01"));
        }

        [Fact]
        public void AnEmptyId()
        {
            Assert.Contains("needs the id", Error("/sy theme \"\""));
        }

        [Fact]
        public void EveryErrorPointsToTheHelp()
        {
            Assert.EndsWith("/sy help", Error("/sy theme"));
            Assert.EndsWith("/sy help", Error("/sy repeat"));
            Assert.EndsWith("/sy help", Error("/sy clusters within x"));
        }

        [Fact]
        public void ParentKeywordOnlyAppliesToUnquotedOptions()
        {
            var selection = Parsed("/sy measure PaReNt as \"parent\"");
            Assert.Equal(MeasureAction.From, selection.Measure);
            Assert.Equal("parent", selection.Id);
            Assert.Equal("from", Parsed("/sy measure parent as from").Id);
            Assert.Equal("parent", Parsed("/sy measure as \"parent\"").Id);
            Assert.Contains("/sy measure parent", Error("/sy measure parent as parent"));
            Assert.Equal(Error("/sy measure unknown"), Error("/sy measure from"));
            Assert.Equal(Error("/sy measure unknown as A/B"), Error("/sy measure FrOm as A/B"));
        }

        [Fact]
        public void TheHelpNamesEveryCommand()
        {
            var catalogue = CommandCatalogue.Default;
            Assert.Contains("/sy [help]", catalogue.HelpTopic);
            string[] lines = catalogue.HelpLines().ToArray();
            Assert.Equal(33, lines.Length);
            Assert.Contains("/sy spawn", lines);
            Assert.Contains("/sy loot inspect (clipboard)", lines);
            Assert.Contains("/sy loot preview [rules]", lines);
            Assert.Contains("/sy loot overlaps [rules]", lines);
            Assert.Contains("/sy loot clear", lines);
            Assert.Contains("/sy ground [metres]", lines);
            Assert.Contains("/sy ground copy (clipboard)", lines);
            Assert.Contains("/sy ground clear", lines);
            Assert.Contains("/sy measure parent [as <structure>]", lines);
            Assert.Contains("/sy measure [ground | fixed] [as <structure>] (clipboard, if it gives a pin)", lines);
            Assert.Contains("/sy measure clear", lines);
            Assert.Contains("/sy theme <id> [seed <n>] [here | at <place>]", lines);
            Assert.Contains("/sy structure <id> [seed <n>] [here | at <place>]", lines);
            Assert.Contains("/sy clusters [within <metres>] (default 10000 m)", lines);
            Assert.Contains("/sy repeat <cluster id> [here | at <place>]", lines);
            Assert.Contains("/sy director [on | off] (until restart)", lines);
        }

        // What an admin needs stands before the line, what only an author needs behind it.
        [Fact]
        public void TheHelpNamesTheCommandsForAuthorsLast()
        {
            string[] lines = CommandCatalogue.Default.HelpLines().ToArray();
            int authors = System.Array.IndexOf(lines, "For authors of content:"), end = System.Array.IndexOf(lines, "How to write it:");
            Assert.InRange(authors, 1, end - 1);
            string Name(string line) => line.Split(' ')[1];
            Assert.Equal(new[] { "spawn", "theme", "structure", "repeat", "clusters", "director", "settings", "diagnostics", "content", "errors", "debug" },
                lines.Take(authors).Select(Name).Distinct());
            Assert.Equal(new[] { "show", "tool", "measure", "ground", "loot" }, lines.Skip(authors + 1).Take(end - authors - 1).Select(Name).Distinct());
        }

        [Fact]
        public void TheHelpSaysThatOffHoldsUntilTheServerRestarts()
        {
            string line = CommandCatalogue.Default.HelpLines().Single(l => l.StartsWith("/sy director [on | off] ", System.StringComparison.Ordinal));

            Assert.Contains("until restart", line);
        }

        [Fact]
        public void TheHelpSaysBothFormsOfAPlace()
        {
            Assert.Contains("<place> is x y z, or a GPS that you copied in the game.", CommandCatalogue.Default.HelpLines());
        }

        [Fact]
        public void TheClustersNearby()
        {
            AdminCommand command = Parsed("/sy clusters");

            Assert.Equal(CommandKind.Clusters, command.Kind);
            Assert.Null(command.Within);
            Assert.Null(command.Id);
            Assert.Null(command.Cluster);
        }

        [Fact]
        public void TheClustersWithinADistance()
        {
            AdminCommand command = Parsed("/sy CLUSTERS Within 500");

            Assert.Equal(CommandKind.Clusters, command.Kind);
            Assert.Equal(500, command.Within);
            Assert.Equal(2.5, Parsed("/sy clusters within 2.5").Within);
        }

        [Fact]
        public void ARepeatByItsId()
        {
            AdminCommand command = Parsed("/sy repeat 12");

            Assert.Equal(CommandKind.Repeat, command.Kind);
            Assert.Equal(12L, command.Cluster);
            Assert.Null(command.At);
            Assert.Null(command.Seed);
            Assert.Null(command.Id);
        }

        [Fact]
        public void ARepeatAtAPlace()
        {
            AdminCommand command = Parsed("/sy repeat 12 at 1 2 3");

            Assert.Equal(CommandKind.Repeat, command.Kind);
            Assert.Equal(12L, command.Cluster);
            Assert.Equal(new Vector3D(1, 2, 3), command.At);
        }

        [Fact]
        public void ARepeatWithoutAnId()
        {
            Assert.Contains("repeat needs the id of a cluster after it", Error("/sy repeat"));
            Assert.Contains("repeat needs the id of a cluster after it", Error("/sy repeat at 1 2 3"));
        }

        [Theory]
        [InlineData("/sy repeat x", "'x'")]
        [InlineData("/sy repeat -1", "'-1'")]
        [InlineData("/sy repeat 0", "'0'")]
        [InlineData("/sy repeat 1.5", "'1.5'")]
        [InlineData("/sy repeat 99999999999999999999", "'99999999999999999999'")]
        public void ARepeatWithAnIdThatIsNone(string text, string named)
        {
            string error = Error(text);

            Assert.Contains("repeat needs the id of a cluster after it: a whole number from 1 up, as /sy clusters lists them", error);
            Assert.Contains("not " + named, error);
        }

        [Fact]
        public void ARepeatTakesNoSeed()
        {
            // The seed is the record's: a repeat with another seed would be another cluster.
            Assert.Contains("'seed' is not understood: at <x> <y> <z>", Error("/sy repeat 12 seed 4"));
        }

        [Fact]
        public void ARepeatWithAPlaceThatIsNone()
        {
            Assert.Contains("three numbers", Error("/sy repeat 12 at 1 2"));
            Assert.Contains("twice", Error("/sy repeat 12 at 1 2 3 at 1 2 3"));
        }

        [Theory]
        [InlineData("/sy clusters within -5", "'-5'")]
        [InlineData("/sy clusters within x", "'x'")]
        [InlineData("/sy clusters within 0", "'0'")]
        [InlineData("/sy clusters within NaN", "'NaN'")]
        [InlineData("/sy clusters within 1e999", "'1e999'")]
        [InlineData("/sy clusters within Infinity", "'Infinity'")]
        public void AClustersWithinThatIsNoDistance(string text, string named)
        {
            string error = Error(text);

            Assert.Contains("within needs a distance in metres after it, a number above 0", error);
            Assert.Contains("not " + named, error);
        }

        [Fact]
        public void AClustersWithinWithoutANumber()
        {
            Assert.Contains("within needs a distance in metres after it", Error("/sy clusters within"));
        }

        [Fact]
        public void AClustersWithSomethingElse()
        {
            Assert.Contains("'at' is not understood: within <metres>", Error("/sy clusters at 1 2 3"));
            Assert.Contains("twice", Error("/sy clusters within 5 within 6"));
        }

        [Fact]
        public void AnUnknownWordNamesEveryCommand()
        {
            Assert.Equal("'place' is not understood: spawn, theme, structure, clusters, repeat, director, settings, diagnostics, content, errors, show, debug, measure, tool, ground, loot or help. /sy help", Error("/sy place Farm"));
        }

        [Theory]
        [InlineData("/sy spawn")]
        [InlineData("  /SY   Spawn  ")]
        public void SpawnAlone(string text)
        {
            AdminCommand command = Parsed(text);

            Assert.Equal(CommandKind.Spawn, command.Kind);
            Assert.False(command.Copy);
        }

        [Theory]
        [InlineData("/sy spawn Farm", "Farm")]
        [InlineData("/sy spawn here", "here")]
        [InlineData("/sy spawn \"\"", "")]
        public void SpawnWithAnythingBehindIt(string text, string word)
        {
            Assert.Equal("'" + word + "' is invalid. Use /sy spawn. /sy help", Error(text));
        }

        [Theory]
        [InlineData("/sy director")]
        [InlineData("/SY DIRECTOR")]
        [InlineData("  /sy   Director  ")]
        public void TheDirectorsStatus(string text)
        {
            AdminCommand command = Parsed(text);

            Assert.Equal(CommandKind.Director, command.Kind);
            Assert.Null(command.Switch);
            Assert.Null(command.Id);
        }

        [Theory]
        [InlineData("/sy director on", true)]
        [InlineData("/sy director ON", true)]
        [InlineData("/Sy DIRECTOR On", true)]
        [InlineData("/sy director off", false)]
        [InlineData("/sy director OFF", false)]
        [InlineData("/sy Director oFF", false)]
        public void TheDirectorSwitched(string text, bool on)
        {
            AdminCommand command = Parsed(text);

            Assert.Equal(CommandKind.Director, command.Kind);
            Assert.Equal(on, command.Switch);
        }

        [Theory]
        [InlineData("/sy director on now", "now")]
        [InlineData("/sy director off off", "off")]
        [InlineData("/sy director maybe", "maybe")]
        [InlineData("/sy director status", "status")]
        [InlineData("/sy director \"on\"", "on")]
        [InlineData("/sy director \"off\"", "off")]
        [InlineData("/sy director 1", "1")]
        [InlineData("/sy director \"\"", "")]
        public void TheDirectorWithAnythingElse(string text, string word)
        {
            Assert.Equal("'" + word + "' is invalid. Use /sy director [on | off]. /sy help", Error(text));
        }

        // A word as long as a message can hold is repeated in part: the answer, with the
        // ticket, must stay within what a client takes, 2000 bytes, and keep the three forms.
        [Theory]
        [InlineData("/sy director ", "")]
        [InlineData("/sy director on ", "")]
        [InlineData("/sy director off ", "")]
        [InlineData("/sy director ", "a")]
        public void TheDirectorWithAVeryLongWord(string start, string before)
        {
            string word = before + new string('x', 1900);

            Assert.Equal("'" + (before + new string('x', 40)).Substring(0, 40) + "\u2026' is invalid. Use /sy director [on | off]. /sy help", Error(start + word));
        }

        private const string Ticket = "0123456789abcdef";

        /// <summary>The answer fits a message of the wire with a ticket of 16 characters, as the client makes them.</summary>
        private static void FitsTheWire(string answer)
        {
            byte[] data = CommandWire.Pack(Ticket, answer);
            string ticket, text;
            Assert.True(data.Length <= CommandWire.MostBytes, data.Length + " bytes");
            Assert.True(CommandWire.TryUnpack(data, out ticket, out text));
            Assert.Equal(answer, text);
        }

        // Every error that repeats a typed word, with {0} for the word: in the line, and in the
        // answer as the answer repeats it. A word of 1900 characters, and one of two-byte
        // characters as long as a message of the wire can carry with the ticket: each is
        // repeated as its first 40 units and an ellipsis.
        [Theory]
        [InlineData("/sy help {0}", "'{0}' after help is not understood")]
        [InlineData("/sy {0}", "'{0}' is not understood: spawn, theme, structure, clusters, repeat, director, settings, diagnostics, content, errors, show, debug, measure, tool, ground, loot or help")]
        [InlineData("/sy spawn {0}", "'{0}' is invalid. Use /sy spawn")]
        [InlineData("/sy theme Farm {0}", "'{0}' is not understood: seed <number>, at <x> <y> <z>, at <GPS entry> or here")]
        [InlineData("/sy structure Truck seed 5 {0}", "'{0}' is not understood: seed <number>, at <x> <y> <z>, at <GPS entry> or here")]
        [InlineData("/sy theme Farm seed {0}", "seed needs a whole number after it, from -2147483648 to 2147483647, not '{0}'")]
        [InlineData("/sy clusters {0}", "'{0}' is not understood: within <metres>")]
        [InlineData("/sy clusters within {0}", "within needs a distance in metres after it, a number above 0, not '{0}'")]
        [InlineData("/sy repeat {0}", "repeat needs the id of a cluster after it: a whole number from 1 up, as /sy clusters lists them, not '{0}'")]
        [InlineData("/sy repeat 12 {0}", "'{0}' is not understood: at <x> <y> <z>, at <GPS entry> or here")]
        [InlineData("/sy theme Farm at {0}, 1 2",
            "at needs three numbers after it, x, y and z, or a GPS entry as the game copies it: GPS:<name>:<x>:<y>:<z>:. '{0}' is none: the numbers are set apart by spaces, and decimals are written with a point")]
        [InlineData("/sy theme Farm at GPS:a:1:{0}:2:", "at needs a GPS entry as the game copies it, GPS:<name>:<x>:<y>:<z>:, or three numbers. Its y, '{0}', is no number")]
        [InlineData("/sy director {0}", "'{0}' is invalid. Use /sy director [on | off]")]
        public void AVeryLongWordIsRepeatedInPart(string line, string answer)
        {
            string error = Error(string.Format(line, new string('w', 1900)));
            Assert.Equal(string.Format(answer, new string('w', 40) + "\u2026") + ". /sy help", error);
            FitsTheWire(error);

            // The longest line of two-byte characters a message of the wire carries.
            int room = CommandWire.MostBytes - System.Text.Encoding.UTF8.GetByteCount(Ticket + "\n" + string.Format(line, ""));
            string request = string.Format(line, new string('\u00e9', room / 2));
            string ticket, text;
            Assert.True(CommandWire.TryUnpack(CommandWire.Pack(Ticket, request), out ticket, out text));
            error = Error(text);
            Assert.Equal(string.Format(answer, new string('\u00e9', 40) + "\u2026") + ". /sy help", error);
            FitsTheWire(error);
        }

        [Fact]
        public void AnIdLongerThanAnErrorRepeatsIsParsedWhole()
        {
            // Only an error's repeat is cut: the lookup gets the id as it was typed.
            string id = new string('w', 1900);

            Assert.Equal(id, Parsed("/sy structure " + id + " seed 5 at 1 2 3").Id);
            Assert.Equal("Mod/" + new string('\u20ac', 201), Parsed("/sy theme \"Mod/" + new string('\u20ac', 201) + "\"").Id);
        }

        [Fact]
        public void AVeryLongGpsEntryIsRepeatedInPart()
        {
            // The entry is repeated from its start: "GPS:a:" and 34 more units.
            string error = Error("/sy theme Farm at GPS:a:" + new string('w', 1900));

            Assert.Equal("at needs a GPS entry as the game copies it, GPS:<name>:<x>:<y>:<z>:, or three numbers. 'GPS:a:" + new string('w', 34)
                + "\u2026' ends before the colon after its x. /sy help", error);
            FitsTheWire(error);
        }

        [Fact]
        public void AWordOfFortyUnitsIsRepeatedWholeAndOneOfFortyOneIsCut()
        {
            Assert.Equal("'" + new string('x', 40) + "' is invalid. Use /sy director [on | off]. /sy help", Error("/sy director " + new string('x', 40)));
            Assert.Equal("'" + new string('x', 40) + "\u2026' is invalid. Use /sy director [on | off]. /sy help", Error("/sy director " + new string('x', 41)));
        }

        [Fact]
        public void ALongWordIsNotCutWithinACharacterOfTwoUnits()
        {
            // The emoji is units 40 and 41: the first 39 units are kept.
            string word = new string('x', 39) + "\U0001F600" + new string('x', 1900);

            Assert.Equal("'" + new string('x', 39) + "\u2026' is invalid. Use /sy director [on | off]. /sy help", Error("/sy director " + word));
            Assert.Equal("'" + new string('x', 38) + "\U0001F600\u2026' is invalid. Use /sy director [on | off]. /sy help",
                Error("/sy director " + new string('x', 38) + "\U0001F600" + new string('x', 1900)));
            Assert.Equal("'" + new string('x', 40) + "' is invalid. Use /sy director [on | off]. /sy help", Error("/sy director " + new string('x', 40)));
        }

        // Entries as the game copies them to the clipboard (MyGps.ConvertToString), with the
        // colour as #AARRGGBB after the coordinates, and as older versions wrote them, without.
        [Theory]
        [InlineData("/sy theme Farm", "")]
        [InlineData("/sy theme Farm", "#FF75C9F1:")]
        [InlineData("/sy structure \"(NPC-SY) Hangar #01\"", "")]
        [InlineData("/sy structure \"(NPC-SY) Hangar #01\"", "#FF75C9F1:")]
        [InlineData("/sy repeat 12", "")]
        [InlineData("/sy repeat 12", "#FF75C9F1:")]
        public void AGpsEntryAfterAt(string command, string after)
        {
            AdminCommand parsed = Parsed(command + " at GPS:My old base 2:-45123.5:14700.25:-2160.125:" + after);

            Assert.Equal(new Vector3D(-45123.5, 14700.25, -2160.125), parsed.At);
            Assert.False(parsed.Here);
        }

        [Fact]
        public void AGpsEntryLeavesTheRestAsItWas()
        {
            Assert.Equal("Farm", Parsed("/sy theme Farm at GPS:My Base:1:2:3:#FF75C9F1:").Id);
            Assert.Equal("(NPC-SY) Hangar #01", Parsed("/sy structure \"(NPC-SY) Hangar #01\" at GPS:My Base:1:2:3:").Id);
            Assert.Equal(12L, Parsed("/sy repeat 12 at GPS:My Base:1:2:3:").Cluster);
            Assert.Equal(CommandKind.Repeat, Parsed("/sy repeat 12 at GPS:My Base:1:2:3:").Kind);
        }

        [Fact]
        public void AGpsEntryAndASeed()
        {
            AdminCommand after = Parsed("/sy theme Farm at GPS:My Base:1:2:3:#FF75C9F1: seed 4");
            AdminCommand before = Parsed("/sy structure Truck seed 4 at GPS:My Base:1:2:3:");

            Assert.Equal(4, after.Seed);
            Assert.Equal(new Vector3D(1, 2, 3), after.At);
            Assert.Equal(4, before.Seed);
            Assert.Equal(new Vector3D(1, 2, 3), before.At);
        }

        [Fact]
        public void AGpsEntryKeepsEveryDigit()
        {
            // The game rounds what it reads to two decimals; the engine takes the place as written.
            AdminCommand command = Parsed("/sy repeat 3 at GPS:Spot:-45123.456789012345:14700.000000000002:-2160.9999999999995:");

            Assert.Equal(new Vector3D(-45123.456789012345, 14700.000000000002, -2160.9999999999995), command.At);
        }

        // What the game reads as an entry: a name of up to 32 characters without a colon, and
        // three numbers of digits, points and minus signs, each ended by a colon. What comes
        // after the z's colon is not read.
        [Theory]
        [InlineData("GPS::1:2:3:")]
        [InlineData("GPS:12345678901234567890123456789012:1:2:3:")]
        [InlineData("GPS:a name with  two  spaces:1:2:3:")]
        [InlineData("GPS:at seed here:1:2:3:")]
        [InlineData("GPS:Joe's \"spot\":1:2:3:")]
        [InlineData("GPS:Base:1:2:3:#FF75C9F1:more:")]
        [InlineData("GPS:Base:1.0:02:3.:")]
        public void AGpsEntryAsTheGameReadsIt(string entry)
        {
            Assert.Equal(new Vector3D(1, 2, 3), Parsed("/sy repeat 12 at " + entry).At);
        }

        [Fact]
        public void AGpsEntryWithSignsAndDecimals()
        {
            Assert.Equal(new Vector3D(-0.5, 0.25, -7), Parsed("/sy theme Farm at GPS:Base:-.5:.25:-7:#FF75C9F1:").At);
        }

        [Fact]
        public void AGpsEntryInQuotes()
        {
            Assert.Equal(new Vector3D(1, 2, 3), Parsed("/sy repeat 12 at \"GPS:My Base:1:2:3:#FF75C9F1:\"").At);
        }

        [Theory]
        [InlineData("GPS:My Base:1:2", "'GPS:My Base:1:2' ends before the colon after its y")]
        [InlineData("GPS:My Base:1:2:", "'GPS:My Base:1:2:' ends before the colon after its z")]
        [InlineData("GPS:My Base:1:2:3", "'GPS:My Base:1:2:3' ends before the colon after its z")]
        [InlineData("GPS:My Base:1:", "'GPS:My Base:1:' ends before the colon after its y")]
        [InlineData("GPS:My Base:1", "'GPS:My Base:1' ends before the colon after its x")]
        [InlineData("GPS:My Base:", "'GPS:My Base:' ends before the colon after its x")]
        [InlineData("GPS:My Base", "Its name, after GPS:, runs past 32 characters or has no colon after it")]
        [InlineData("GPS:", "Its name, after GPS:, runs past 32 characters or has no colon after it")]
        [InlineData("GPS:123456789012345678901234567890123:1:2:3:", "Its name, after GPS:, runs past 32 characters or has no colon after it")]
        [InlineData("GPS:1234567890123456 8901234567890123:1:2:3:", "Its name, after GPS:, runs past 32 characters or has no colon after it")]
        [InlineData("GPS:Base:1:two:3:", "Its y, 'two', is no number")]
        [InlineData("GPS:Base:x:2:3:", "Its x, 'x', is no number")]
        [InlineData("GPS:Base:1:2:z:", "Its z, 'z', is no number")]
        [InlineData("GPS:Base:1::3:", "Its y, '', is no number")]
        [InlineData("GPS:Base:1,5:2:3:", "Its x, '1,5', is no number")]
        [InlineData("GPS:Base:1e3:2:3:", "Its x, '1e3', is no number")]
        [InlineData("GPS:Base:+1:2:3:", "Its x, '+1', is no number")]
        [InlineData("GPS:Base:1.2.3:2:3:", "Its x, '1.2.3', is no number")]
        [InlineData("GPS:Base:1-:2:3:", "Its x, '1-', is no number")]
        public void AGpsEntryThatIsNone(string entry, string says)
        {
            string error = Error("/sy repeat 12 at " + entry);

            Assert.Contains("at needs a GPS entry as the game copies it, GPS:<name>:<x>:<y>:<z>:, or three numbers. " + says, error);
            Assert.EndsWith("/sy help", error);
        }

        [Fact]
        public void AGpsEntryWithANumberTooLargeForADouble()
        {
            string large = "1" + new string('0', 400);

            // Repeated as its first 40 digits: an error repeats at most 40 units of what was typed.
            Assert.Contains("Its x, '1" + new string('0', 39) + "\u2026', is no number", Error("/sy repeat 12 at GPS:Base:" + large + ":2:3:"));
        }

        // The splitter keeps a name's spaces together up to 32 characters, as the game reads
        // a name, and ends the entry at white space after its colon.
        [Fact]
        public void AGpsNameOf32CharactersWithASpace()
        {
            Assert.Equal(new Vector3D(1, 2, 3), Parsed("/sy repeat 12 at GPS:1234567890123456 890123456789012:1:2:3:").At);
        }

        [Fact]
        public void AGpsNameOf33CharactersWithASpace()
        {
            Assert.Contains("Its name, after GPS:, runs past 32 characters or has no colon after it", Error("/sy repeat 12 at GPS:1234567890123456 8901234567890123:1:2:3:"));
        }

        [Fact]
        public void AGpsEntryEndsAtWhiteSpace()
        {
            Assert.Contains("here and at are both given", Error("/sy repeat 12 at GPS:My Base:1:2:3: here"));
            Assert.Equal(4, Parsed("/sy theme Farm at GPS:My Base:1:2:3:#FF75C9F1:\nseed 4").Seed);
            Assert.Equal(new Vector3D(1, 2, 3), Parsed("/sy repeat 12 at GPS:My Base:1:2:3:#FF75C9F1: ").At);
        }

        [Fact]
        public void AGpsNameWithATabOrAHash()
        {
            Assert.Equal(new Vector3D(1, 2, 3), Parsed("/sy repeat 12 at GPS:My\tBase:1:2:3:").At);
            Assert.Equal(new Vector3D(1, 2, 3), Parsed("/sy repeat 12 at GPS:Base #2 west:1:2:3:#FF75C9F1:").At);
        }

        [Fact]
        public void AQuotedAtJoinsNoGpsEntry()
        {
            // "at" in quotes is an id, not the word of the syntax: what follows is split as always.
            Assert.Contains("'GPS:My' is not understood", Error("/sy theme \"at\" GPS:My Base:1:2:3:"));
        }

        [Fact]
        public void AGpsEntryCutOffInEveryCommand()
        {
            Assert.Contains("ends before the colon after its z", Error("/sy theme Farm at GPS:My Base:1:2:3"));
            Assert.Contains("ends before the colon after its z", Error("/sy structure Truck at GPS:My Base:1:2:3 seed 4"));
            Assert.Contains("ends before the colon after its z", Error("/sy repeat 12 at GPS:My Base:1:2:3"));
        }

        [Fact]
        public void AGpsEntryIsWrittenAsTheGameWritesIt()
        {
            // The game reads "GPS:" in capitals only: anything else is taken for the three numbers.
            string error = Error("/sy theme Farm at gps:Base:1:2:3:");

            Assert.Contains("at needs three numbers after it, x, y and z, or a GPS entry as the game copies it: GPS:<name>:<x>:<y>:<z>:", error);
        }

        [Fact]
        public void AGpsEntryOnlyAfterAt()
        {
            // Elsewhere an entry is words like any other.
            Assert.Contains("'GPS:My' is not understood", Error("/sy theme Farm GPS:My Base:1:2:3:"));
        }

        [Fact]
        public void TwoGpsEntries()
        {
            Assert.Contains("at is given twice", Error("/sy repeat 12 at GPS:A b:1:2:3: at GPS:C d:4:5:6:"));
        }

        [Theory]
        [InlineData("/sy theme Farm here", CommandKind.Theme)]
        [InlineData("/sy structure \"(NPC-SY) Hangar #01\" here", CommandKind.Structure)]
        [InlineData("/sy repeat 12 HERE", CommandKind.Repeat)]
        public void Here(string text, CommandKind kind)
        {
            AdminCommand command = Parsed(text);

            Assert.Equal(kind, command.Kind);
            Assert.True(command.Here);
            Assert.Null(command.At);
        }

        [Fact]
        public void HereKeepsTheRestAsItWas()
        {
            Assert.Equal(12L, Parsed("/sy repeat 12 here").Cluster);
            Assert.Equal(3, Parsed("/sy theme Farm here seed 3").Seed);
            Assert.Equal(3, Parsed("/sy structure Truck seed 3 here").Seed);
            Assert.Equal("Truck", Parsed("/sy structure Truck seed 3 here").Id);
        }

        [Fact]
        public void NotHereWhereItIsNotSaid()
        {
            Assert.False(Parsed("/sy theme Farm").Here);
            Assert.False(Parsed("/sy theme Farm seed 1 at 1 2 3").Here);
            Assert.False(Parsed("/sy repeat 12").Here);
            Assert.False(Parsed("/sy repeat 12 at 1 2 3").Here);
            Assert.False(Parsed("/sy clusters").Here);
        }

        [Theory]
        [InlineData("/sy theme Farm here at 1 2 3")]
        [InlineData("/sy theme Farm at 1 2 3 here")]
        [InlineData("/sy structure Truck at GPS:My Base:1:2:3: here")]
        [InlineData("/sy repeat 12 here at GPS:My Base:1:2:3:#FF75C9F1:")]
        [InlineData("/sy repeat 12 at 1 2 3 here")]
        public void HereAndAt(string text)
        {
            Assert.Contains("here and at are both given: the place is one or the other", Error(text));
        }

        [Fact]
        public void HereTwice()
        {
            Assert.Contains("here is given twice", Error("/sy theme Farm here here"));
            Assert.Contains("here is given twice", Error("/sy repeat 12 here here"));
        }

        [Fact]
        public void HereWhereTheIdShouldBe()
        {
            // As with the other words, an id "here" has to be quoted.
            Assert.Contains("theme needs the id of a theme after it", Error("/sy theme here"));
            Assert.Contains("repeat needs the id of a cluster after it", Error("/sy repeat here"));
            Assert.Equal("here", Parsed("/sy theme \"here\" here").Id);
        }

        [Fact]
        public void AnUnknownWordSaysEveryFormOfAPlace()
        {
            Assert.Contains("'there' is not understood: seed <number>, at <x> <y> <z>, at <GPS entry> or here", Error("/sy theme Farm there"));
            Assert.Contains("'seed' is not understood: at <x> <y> <z>, at <GPS entry> or here", Error("/sy repeat 12 seed 4"));
            Assert.Contains("'here' is not understood: within <metres>", Error("/sy clusters here"));
        }
    }
}
