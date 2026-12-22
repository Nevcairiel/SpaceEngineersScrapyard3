using System;
using System.Collections.Generic;
using System.Globalization;
using Scrapyard.Engine.Tracking;
using Xunit;

namespace Scrapyard.UnitTests.Tracking
{
    // What the in-game save and reload case holds for the load of a saved text, outside the game.
    public class SavedTableTests
    {
        private const string Text = "scrapyard-table|2\nnow|100|8\ncluster|3|A/Farm|A/Barn|42|1|2|3|4|5|6|60|90|0|0\n"
            + "grid|10|0|0|A/Barn|1\ngrid|11|0|1|A/Barn|0\n";

        private const string ErrorLine = "Scrapyard: error: the saved cluster table can't be read (";
        private const string UnmatchedLine = "Scrapyard: error: the saved cluster table was read, but asking the loaded world for its grids failed (";
        private const string OwnersLine = "Scrapyard: error: asking a saved grid for its owners failed: ";

        private readonly List<string> _log = new List<string>();

        private ClusterTable Load(string text, out string unread, Func<long, bool> inWorld = null, Func<long, bool> claimed = null)
        {
            return SavedTable.Load(text, inWorld ?? (id => true), claimed ?? (id => false), _log.Add, out unread);
        }

        private static void AssertEmpty(ClusterTable table)
        {
            Assert.NotNull(table);
            Assert.Empty(table.Live);
            Assert.Empty(table.Ended);
            Assert.Equal(0, table.Now);
        }

        [Fact]
        public void AWholeTextGivesItsTableAndNothingElse()
        {
            string unread;
            ClusterTable table = Load(Text, out unread);

            Assert.Equal(2, table.Cluster(3).Grids.Count);
            Assert.Empty(_log);
            Assert.Null(unread);
        }

        [Fact]
        public void AVariableThatIsNoTextIsReportedAndGivesNoClusters()
        {
            bool read;
            string text = SavedTable.TextOf(42L, _log.Add, out read);

            Assert.False(read);
            Assert.Equal("Scrapyard: error: the saved cluster table Scrapyard.Table is no text but a Int64. The engine starts with no clusters", Assert.Single(_log));
            string unread;
            AssertEmpty(Load(text, out unread));
            Assert.Null(unread);
            Assert.Single(_log);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(Text)]
        public void AVariableThatIsATextOrMissingIsPassedOn(string saved)
        {
            bool read;
            Assert.Equal(saved, SavedTable.TextOf(saved, _log.Add, out read));
            Assert.True(read);
            Assert.Empty(_log);
        }

        [Fact]
        public void ACutTextGivesAnEmptyTableOneErrorWithItsLengthAndTheTextAsUnread()
        {
            // A cut at the end of a line would leave a whole text.
            string cut = Text.Substring(0, Text.Length / 2);
            if (cut.EndsWith("\n", StringComparison.Ordinal))
                cut = cut.Substring(0, cut.Length - 1);

            string unread;
            ClusterTable table = Load(cut, out unread);

            AssertEmpty(table);
            string line = Assert.Single(_log);
            Assert.StartsWith(ErrorLine, line);
            Assert.Contains(cut.Length.ToString(CultureInfo.InvariantCulture) + " characters", line);
            Assert.Equal(cut, unread);
        }

        [Fact]
        public void AnOlderVersionGivesAFreshTableOneVersionErrorAndTheTextAsUnread()
        {
            const string old = "scrapyard-table|1\nnow|100|8\ncluster|3|A/Farm|A/Barn|42|1|2|3|4|5|6|60|90|0\ngrid|10|0|0|A/Barn|1\n";

            string unread;
            ClusterTable table = Load(old, out unread);

            AssertEmpty(table);
            Assert.Equal(1, table.NextId);
            string line = Assert.Single(_log);
            Assert.StartsWith(ErrorLine, line);
            Assert.Contains("version 1, this engine reads version 2", line);
            Assert.Equal(old, unread);
        }

        [Fact]
        public void NullGivesAnEmptyTableAndNothingElse()
        {
            string unread;
            ClusterTable table = Load(null, out unread);

            AssertEmpty(table);
            Assert.Empty(_log);
            Assert.Null(unread);
        }

        // A world that throws when asked for a grid can't be matched: as a text that can't be read.
        [Fact]
        public void AWorldThatThrowsGivesAnEmptyTableOneErrorWithTheExceptionAndTheTextAsUnread()
        {
            string unread;
            ClusterTable table = Load(Text, out unread, inWorld: id => { throw new InvalidOperationException("the world throws"); });

            AssertEmpty(table);
            string line = Assert.Single(_log);
            Assert.StartsWith(UnmatchedLine, line);
            Assert.Contains("the world throws", line);
            Assert.Equal(Text, unread);
        }

        [Fact]
        public void OwnersThatThrowForOneGridCountItAsNotClaimedAndKeepTheTable()
        {
            string unread;
            ClusterTable table = Load(Text, out unread, claimed: id =>
            {
                if (id == 10)
                    throw new InvalidOperationException("the owners throw");
                return false;
            });

            ClusterRecord kept = table.Cluster(3);
            Assert.NotNull(kept);
            Assert.Equal(2, kept.Grids.Count);
            TrackedGrid grid;
            Assert.Same(kept, table.Find(10, out grid));
            Assert.False(grid.Claimed);
            Assert.Null(unread);
            string line = Assert.Single(_log);
            Assert.StartsWith(OwnersLine, line);
            Assert.Contains("the owners throw", line);
        }
    }
}
