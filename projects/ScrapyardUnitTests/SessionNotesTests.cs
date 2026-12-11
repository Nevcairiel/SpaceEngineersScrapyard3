using System.Collections.Generic;
using Scrapyard.Tests;
using Xunit;

namespace Scrapyard.UnitTests
{
    public class SessionNotesTests
    {
        [Fact]
        public void NotesComeBackAsTheyWereWritten()
        {
            var notes = new Dictionary<string, string>
            {
                { "plain", "12" },
                { "text", "a=b\nc\r\nd%0Ae%" },
                { "empty", "" },
            };

            Dictionary<string, string> read = SessionNotes.Parse(SessionNotes.Format(notes));

            Assert.Equal(3, read.Count);
            Assert.Equal("12", read["plain"]);
            Assert.Equal("a=b\nc\r\nd%0Ae%", read["text"]);
            Assert.Equal("", read["empty"]);
        }

        [Fact]
        public void EveryNoteIsOneLine()
        {
            string text = SessionNotes.Format(new Dictionary<string, string> { { "a", "1\n2" }, { "b", "3" } });
            Assert.Equal("a=1%0A2\nb=3\n", text);
        }

        [Theory]
        [InlineData("a", true)]
        [InlineData("half-cluster.id", true)]
        [InlineData(null, false)]
        [InlineData("", false)]
        [InlineData("a=b", false)]
        [InlineData("a\nb", false)]
        [InlineData("a\rb", false)]
        public void ANameHasNoEqualsSignAndNoLineBreak(string name, bool expected)
        {
            Assert.Equal(expected, SessionNotes.IsName(name));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("no equals sign\n\n")]
        public void TextWithoutNotesGivesNone(string text)
        {
            Assert.Empty(SessionNotes.Parse(text));
        }
    }
}
