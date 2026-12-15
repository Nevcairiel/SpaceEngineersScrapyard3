using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Content;
using Xunit;

namespace Scrapyard.UnitTests.Commands
{
    public class ContentLookupTests
    {
        private readonly Dictionary<string, int> _items = new Dictionary<string, int>
        {
            { "A/Farm", 1 }, { "B/Farm", 2 }, { "A/Works", 3 }, { "B/Paddock", 4 },
            // A pool made from a slot's entries: nobody types its id.
            { "A/Farm/slot 1", 5 },
        };

        private string Key(string typed, out string error)
        {
            return ContentLookup.Key(_items, typed, "theme", out error);
        }

        [Theory]
        [InlineData("theme", "Theme")]
        [InlineData("structure", "Structure")]
        public void SpawnLookupWithholdsTheRejectedInput(string label, string kind)
        {
            var log = new ContentLog();
            log.Error("A", "Scrapyard/Manifest.xml", kind, "Bad", @"MaxSlope=""C:\private\server""");
            Assert.Null(ContentLookup.Key(_items, "Bad", label, out string error, log, kind));
            Assert.Contains("written but not used", error);
            Assert.Contains("[path withheld]", error);
            Assert.DoesNotContain("private", error);
            Assert.Contains("private", log.Messages[0].Text);
        }

        [Fact]
        public void TheFullKey()
        {
            string error;

            Assert.Equal("B/Farm", Key("B/Farm", out error));
            Assert.Null(error);
        }

        [Fact]
        public void ABareIdThatOneModHas()
        {
            string error;

            Assert.Equal("A/Works", Key("Works", out error));
            Assert.Null(error);
        }

        [Fact]
        public void ABareIdInTwoModsNamesBoth()
        {
            string error;

            Assert.Null(Key("Farm", out error));
            Assert.Equal("2 mods have a theme 'Farm': write A/Farm or B/Farm", error);
        }

        [Fact]
        public void AnUnknownIdSaysSoAndListsWhatThereIs()
        {
            string error;

            Assert.Null(Key("Mine", out error));
            Assert.Equal("there is no theme 'Mine'. There are: A/Farm, A/Works, B/Farm, B/Paddock", error);
        }

        [Fact]
        public void AnUnknownFullKey()
        {
            string error;

            Assert.Null(Key("C/Farm", out error));
            Assert.StartsWith("there is no theme 'C/Farm'. There are: ", error);
        }

        [Fact]
        public void CaseMustMatchAndTheErrorSaysHowItIsWritten()
        {
            string error;

            Assert.Null(Key("works", out error));
            Assert.Equal("there is no theme 'works'. Ids are told apart by case: there is A/Works", error);
            Assert.Null(Key("a/works", out error));
            Assert.Equal("there is no theme 'a/works'. Ids are told apart by case: there is A/Works", error);
        }

        [Fact]
        public void ALongListIsCutShort()
        {
            var many = new Dictionary<string, int>();
            for (int i = 0; i < 30; i++)
                many.Add("M/S" + i.ToString("00"), i);
            string error;

            Assert.Null(ContentLookup.Key(many, "X", "structure", out error));
            Assert.Equal("there is no structure 'X'. There are 30, among them: M/S00, M/S01, M/S02, M/S03, M/S04, M/S05, M/S06, M/S07, M/S08, M/S09", error);
        }

        [Fact]
        public void NothingAtAll()
        {
            string error;

            Assert.Null(ContentLookup.Key(new Dictionary<string, int>(), "Farm", "theme", out error));
            Assert.Equal("there is no theme 'Farm': no theme is loaded", error);
        }

        [Fact]
        public void ADefinitionWithAnErrorSaysWhyItIsNotUsed()
        {
            var log = new ContentLog();
            log.Warning("A", "Themes.xml", Kinds.Theme, "Works", "a warning takes nothing out");
            log.Error("A", "Themes.xml", Kinds.Structure, "Works", "another kind");
            log.Error("A", "Themes.xml", Kinds.Theme, "Works", "its Owner faction 'NOPE' does not exist");
            log.Error("A", "Themes.xml", Kinds.Theme, "Works", "a second error");
            log.Error("A", "Themes.xml", null, null, "about the file");

            const string why = "'Works' of mod 'A' is written but not used: its Owner faction 'NOPE' does not exist";
            Assert.Equal(why, ContentLookup.WhyUnused(log, "Works", Kinds.Theme));
            Assert.Equal(why, ContentLookup.WhyUnused(log, "A/Works", Kinds.Theme));
            Assert.Null(ContentLookup.WhyUnused(log, "B/Works", Kinds.Theme));
            Assert.Null(ContentLookup.WhyUnused(log, "Farm", Kinds.Theme));
            Assert.Null(ContentLookup.WhyUnused(log, "works", Kinds.Theme));
        }

        [Fact]
        public void AModsOwnErrorComesBeforeOneAboutAnExtensionOfIt()
        {
            // An error in B's extension of A/Works is logged under the full key and B.
            var log = new ContentLog();
            log.Error("B", "Themes.xml", Kinds.Theme, "A/Works", "its slot names nothing");
            log.Error("A", "Themes.xml", Kinds.Theme, "Works", "its Owner faction 'NOPE' does not exist");

            Assert.Equal("'Works' of mod 'A' is written but not used: its Owner faction 'NOPE' does not exist", ContentLookup.WhyUnused(log, "A/Works", Kinds.Theme));
        }

        [Fact]
        public void TheLookupSaysWhyOnlyWhenNothingHasTheId()
        {
            var log = new ContentLog();
            log.Error("C", "Themes.xml", Kinds.Theme, "Mine", "no anchor");
            log.Error("C", "Themes.xml", Kinds.Theme, "Farm", "no anchor");
            log.Error("C", "Themes.xml", Kinds.Theme, "Works", "no anchor");
            string error;

            Assert.Null(ContentLookup.Key(_items, "Mine", "theme", out error, log, Kinds.Theme));
            Assert.Equal("the theme 'Mine' of mod 'C' is written but not used: no anchor", error);

            // What is there is found, and two of an id are still two.
            Assert.Equal("A/Works", ContentLookup.Key(_items, "Works", "theme", out error, log, Kinds.Theme));
            Assert.Null(error);
            Assert.Null(ContentLookup.Key(_items, "Farm", "theme", out error, log, Kinds.Theme));
            Assert.StartsWith("2 mods have a theme 'Farm'", error);
        }

        [Fact]
        public void AGeneratedPoolIsNotFoundByItsId()
        {
            string error;

            Assert.Null(Key("slot 1", out error));
            Assert.Null(Key("A/Farm/slot 1", out error));
            Assert.DoesNotContain("slot 1,", error);
        }

        [Theory]
        [InlineData(41)]
        [InlineData(200)]
        [InlineData(201)]
        [InlineData(1900)]
        public void AnIdIsRepeatedWholeHoweverLong(int length)
        {
            // A real Mod/Id key runs past the 40 units a typed word is cut at, and the admin
            // compares it with the keys listed. A line too long for the wire is fitted where
            // the server sends it: this one, 1967 bytes at 1900 units, still fits.
            string id = new string('w', length);
            string error;

            Assert.Null(Key(id, out error));
            Assert.Equal("there is no theme '" + id + "'. There are: A/Farm, A/Works, B/Farm, B/Paddock", Sent(error));
        }

        [Theory]
        [InlineData(200)]
        [InlineData(300)]
        public void AnIdThatTwoModsHaveIsRepeatedWholeHoweverLong(int length)
        {
            string id = new string('w', length);
            var items = new Dictionary<string, int> { { "A/" + id, 1 }, { "B/" + id, 2 } };
            string error;

            Assert.Null(ContentLookup.Key(items, id, "theme", out error));
            Assert.Equal("2 mods have a theme '" + id + "': write A/" + id + " or B/" + id, Sent(error));
        }

        [Fact]
        public void TwoLongKeysThatDifferOnlyInTheirLastCharacterGetTwoAnswers()
        {
            // As /sy repeat looks up the keys of two records whose mod is gone: each answer
            // names its own key whole.
            string error1, error2;

            Assert.Null(Key("A/" + new string('a', 198) + "1", out error1));
            Assert.Null(Key("A/" + new string('a', 198) + "2", out error2));
            Assert.Equal("there is no theme 'A/" + new string('a', 198) + "1'. There are: A/Farm, A/Works, B/Farm, B/Paddock", error1);
            Assert.Equal("there is no theme 'A/" + new string('a', 198) + "2'. There are: A/Farm, A/Works, B/Farm, B/Paddock", error2);
        }

        [Fact]
        public void ALongKeyIsReturnedWhole()
        {
            string id = new string('w', 300);
            var items = new Dictionary<string, int> { { "A/" + id, 1 }, { "B/Farm", 2 } };
            string error;

            Assert.Equal("A/" + id, ContentLookup.Key(items, "A/" + id, "theme", out error));
            Assert.Null(error);
            Assert.Equal("A/" + id, ContentLookup.Key(items, id, "theme", out error));
            Assert.Null(error);
        }

        // --- answers the server fits to the wire: CommandServer.Run passes every line
        // through CommandWire.Fit ---

        private const string Ticket = "0123456789abcdef";

        // The line fitted as CommandServer.Run fits it; here, not in the server, it is also
        // checked to come back whole through the wire.
        private static string Sent(string line)
        {
            string fitted = CommandWire.Fit(line, CommandWire.MostLineBytes);
            byte[] data = CommandWire.Pack(Ticket, fitted);
            string back, text;

            Assert.True(data.Length <= CommandWire.MostBytes, data.Length + " bytes");
            Assert.True(CommandWire.TryUnpack(data, out back, out text));
            Assert.Equal(Ticket, back);
            Assert.Equal(fitted, text);
            return text;
        }

        // A command as the engine's client sends it, as the server reads it: the id it has.
        private static string Typed(string line)
        {
            string ticket, text, error;
            AdminCommand command;
            Assert.True(CommandWire.TryUnpack(CommandWire.Pack(Ticket, line), out ticket, out text));
            Assert.True(AdminCommands.TryParse(text, out command, out error), error);
            return command.Id;
        }

        [Theory]
        [InlineData("aaa")]
        [InlineData("aaaa")]
        public void AMissingIdBesideTenLongKeysThatFitsTheWireIsSentWhole(string end)
        {
            // Ten keys of 47 units and 133 bytes each; the id is 198 three-byte characters
            // and three or four letters. The line is 1982 or 1983 bytes, as at HEAD.
            string many = new string('\u754c', 43);
            var keys = Enumerable.Range(0, 10).Select(i => "A/0" + i + many).ToList();
            var items = keys.ToDictionary(key => key, key => 1);
            string error;

            Assert.Null(ContentLookup.Key(items, Typed("/sy structure " + new string('\u20ac', 198) + end), "structure", out error));
            Assert.Equal("there is no structure '" + new string('\u20ac', 198) + end + "'. There are: " + string.Join(", ", keys), Sent(error));
        }

        [Fact]
        public void AMissingIdBesideTenLongKeysOneByteTooLongIsSentWithTheListCut()
        {
            // As above with five letters: 1984 bytes, so the tenth key loses two characters
            // of three bytes to the ellipsis.
            string many = new string('\u754c', 43);
            var keys = Enumerable.Range(0, 10).Select(i => "A/0" + i + many).ToList();
            var items = keys.ToDictionary(key => key, key => 1);
            string error;

            Assert.Null(ContentLookup.Key(items, Typed("/sy structure " + new string('\u20ac', 198) + "aaaaa"), "structure", out error));
            Assert.Equal("there is no structure '" + new string('\u20ac', 198) + "aaaaa'. There are: " + string.Join(", ", keys.Take(9)) + ", A/09" + new string('\u754c', 41) + "\u2026",
                Sent(error));
        }

        [Theory]
        [InlineData(70, false)]
        [InlineData(71, true)]
        public void AnIdThatTwoModsWithLongNamesHaveIsSentWholeOrWithTheSecondKeyCut(int modBytes, bool cut)
        {
            // An id of 201 units: with mods of 70 bytes the line is 1983 bytes and comes
            // whole, as at HEAD; with 71 it is 1985 and the second key keeps 198 of its 201.
            string id = new string('\u20ac', 200) + "x";
            string first = "A" + new string('m', modBytes - 1), second = "B" + new string('m', modBytes - 1);
            var items = new Dictionary<string, int> { { first + "/" + id, 1 }, { second + "/" + id, 2 } };
            string error;

            Assert.Null(ContentLookup.Key(items, Typed("/sy structure " + id), "structure", out error));
            Assert.Equal("2 mods have a structure '" + id + "': write " + first + "/" + id + " or " + second + "/" + (cut ? new string('\u20ac', 198) + "\u2026" : id), Sent(error));
        }

        [Theory]
        [InlineData(55, false)]
        [InlineData(56, true)]
        public void AnIdThatTwoModsHaveInAnotherCaseIsSentWholeOrWithTheSecondKeyCut(int modBytes, bool cut)
        {
            // Their ids end in "X", the typed one in "x": with mods of 55 bytes the line is
            // 1983 bytes, with 56 it is 1985.
            string stored = new string('\u20ac', 200) + "X";
            string first = "A" + new string('m', modBytes - 1), second = "B" + new string('m', modBytes - 1);
            var items = new Dictionary<string, int> { { first + "/" + stored, 1 }, { second + "/" + stored, 2 } };
            string error;

            Assert.Null(ContentLookup.Key(items, Typed("/sy structure " + new string('\u20ac', 200) + "x"), "structure", out error));
            Assert.Equal("there is no structure '" + new string('\u20ac', 200) + "x'. Ids are told apart by case: there is " + first + "/" + stored + " and " + second + "/"
                + (cut ? new string('\u20ac', 198) + "\u2026" : stored), Sent(error));
        }

        [Fact]
        public void AShortIdThatAHundredModsHaveIsSentWithTheListCut()
        {
            // Content alone: a hundred keys of 18 bytes, every one listed, would be 2233 bytes.
            var keys = Enumerable.Range(0, 100).Select(i => "M" + i.ToString("00") + new string('x', 13) + "/F").ToList();
            var items = keys.ToDictionary(key => key, key => 1);
            string error;

            Assert.Null(ContentLookup.Key(items, "F", "structure", out error));
            Assert.Equal("100 mods have a structure 'F': write " + string.Join(" or ", keys.Take(88)) + " or M88xxxx\u2026", Sent(error));
        }

        [Theory]
        [InlineData(195)]
        [InlineData(277)]
        public void AnAnswerThatFitsTheWireIsSentWhole(int last)
        {
            // Nine keys of 183 bytes and a tenth of 198 or 280: the line is 1901 or 1983 bytes,
            // 1918 or 2000 with the ticket, and comes as it is.
            var keys = Enumerable.Range(0, 9).Select(i => "A/" + i + new string('a', 180)).ToList();
            keys.Add("A/9" + new string('a', last));
            var items = keys.ToDictionary(key => key, key => 1);
            string error;

            Assert.Null(ContentLookup.Key(items, Typed("/sy structure X"), "structure", out error));
            Assert.Equal("there is no structure 'X'. There are: " + string.Join(", ", keys), Sent(error));
        }

        [Fact]
        public void AnAnswerOneByteTooLongForTheWireIsCut()
        {
            // As above with 278: 1984 bytes, so the last key loses four letters to the ellipsis.
            var keys = Enumerable.Range(0, 9).Select(i => "A/" + i + new string('a', 180)).ToList();
            keys.Add("A/9" + new string('a', 278));
            var items = keys.ToDictionary(key => key, key => 1);
            string error;

            Assert.Null(ContentLookup.Key(items, Typed("/sy structure X"), "structure", out error));
            Assert.Equal("there is no structure 'X'. There are: " + string.Join(", ", keys.Take(9)) + ", A/9" + new string('a', 274) + "\u2026", Sent(error));
        }
    }
}
