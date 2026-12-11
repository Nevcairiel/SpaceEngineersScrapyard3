using System.Collections.Generic;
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
    }
}
