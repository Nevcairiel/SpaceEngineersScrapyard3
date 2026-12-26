using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Scrapyard.Engine.Commands;
using Xunit;

namespace Scrapyard.UnitTests.Commands
{
    public class CommandBodyTests
    {
        private static List<string> Pack(bool heading, params string[] rows)
        {
            var bodies = new List<string>();
            string ticket = CommandWire.NewTicket(new Random());
            CommandWire.SendLines(rows, "Commands", body =>
            {
                var packet = CommandWire.Pack(ticket, body);
                Assert.InRange(packet.Length, 18, 2000);
                string back, text;
                Assert.True(CommandWire.TryUnpack(packet, out back, out text));
                Assert.Equal(ticket, back);
                Assert.Equal(body, text);
                bodies.Add(body);
            }, heading);
            return bodies;
        }

        [Fact]
        public void NoSpacersAndNoHeadingsOnSingleAnswers()
        {
            Assert.Empty(Pack(false));
            Assert.Empty(Pack(true, ""));
            Assert.Equal(new[] { "Done" }, Pack(true, "Done"));
            Assert.Equal(new[] { "Summary\n\nÉ\n三\nend" }, Pack(false, "Summary", "", "É\n三", "end"));
            Assert.Equal(new[] { "\nx\n" }, Pack(false, "", "x", ""));
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("de-DE")]
        public void CurrentHelpFitsOnePrivateMessage(string culture)
        {
            const string expected = "Commands (/sy [help])\n"
                + "/sy spawn\n"
                + "/sy theme <id> [seed <n>] [here | at <place>]\n"
                + "/sy structure <id> [seed <n>] [here | at <place>]\n"
                + "/sy repeat <cluster id> [here | at <place>]\n"
                + "/sy clusters [within <metres>] (default 10000 m)\n"
                + "/sy director [on | off] (until restart)\n"
                + "/sy settings [group] (clipboard)\n"
                + "/sy settings <key> [value]\n"
                + "/sy settings reset <key>\n"
                + "/sy diagnostics (clipboard, or /sy diag)\n"
                + "/sy content (clipboard)\n"
                + "/sy errors (clipboard)\n"
                + "/sy debug (on | off) (more detail in the log, saved)\n"
                + "For authors of content:\n"
                + "/sy show (theme | structure | pool) <id> (clipboard)\n"
                + "/sy show slot theme <id> (anchor | <number>) (clipboard)\n"
                + "/sy show slot structure <id> <number> (clipboard)\n"
                + "/sy tool (then G > Character Tools. Reload changes the tool, and the screen shows its buttons)\n"
                + "/sy measure parent [as <structure>]\n"
                + "/sy measure [ground | fixed] [as <structure>] (clipboard, if it gives a pin)\n"
                + "/sy measure clear\n"
                + "/sy ground [metres]\n"
                + "/sy ground copy (clipboard)\n"
                + "/sy ground clear\n"
                + "/sy loot inspect (clipboard)\n"
                + "/sy loot preview [rules]\n"
                + "/sy loot overlaps [rules]\n"
                + "/sy loot clear\n"
                + "How to write it:\n"
                + "<id> is in the list of /sy content. Write Mod/Id if two mods have the same one.\n"
                + "Put it in \"quotes\" if it has a space or is a word such as here, seed or at.\n"
                + "<place> is x y z, or a GPS that you copied in the game.\n"
                + "Without a place: ahead of you, like here. /sy repeat uses the old place, even if the cluster still stands there.";
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                // Build the definitions (including the range hint) under this culture.
                var catalogue = new CommandCatalogue();
                var messages = new List<string>();
                CommandWire.SendLines(catalogue.HelpLines(), catalogue.HelpTopic, messages.Add, true);
                string body = Assert.Single(messages);
                Assert.Equal(expected, body);
                byte[] packet = CommandWire.Pack("0123456789abcdef", body);
                Assert.Equal(17 + Encoding.UTF8.GetByteCount(expected), packet.Length);
                Assert.InRange(packet.Length - 17, 1, 1983);
                string ticket, text;
                Assert.True(CommandWire.TryUnpack(packet, out ticket, out text));
                Assert.Equal("0123456789abcdef", ticket);
                Assert.Equal(expected, text);
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        [Fact]
        public void SeparatorAndHeadingCountAgainstTheUtf8Limit()
        {
            string row = new string('x', 1977);
            Assert.Equal(new[] { "É三\n" + row }, Pack(true, "É三", row));
            Assert.Equal(new[] { "É三", row + "!" }, Pack(false, "É三", row + "!"));
            string detail = row.Substring(9);
            Assert.Equal(new[] { "Commands\nÉ三\n" + detail }, Pack(true, "É三", detail));
            Assert.Equal(new[] { "É三\n" + detail + "!" }, Pack(true, "É三", detail + "!"));
        }

        [Fact]
        public void ContinuationsHaveRoomForATopicOnlyAfterFittingWholeDetails()
        {
            string full = new string('a', 1983);
            string next = new string('b', 1981);
            Assert.Equal(new[] { "Total", full, "Commands\none\ntwo", full, next + "\nx", "end" },
                Pack(false, "Total", full, "one", "two", full, next, "x", "end"));
        }

        [Fact]
        public void OversizeDetailFitsAloneAndNeverCutsASurrogatePair()
        {
            string prefix = new string('z', 1979);
            Assert.Equal(new[] { "a", prefix + "…", "Commands\nb\nc" },
                Pack(false, "a", prefix + "\U0001F600!", "b", "c"));
            Assert.Equal(new[] { prefix + "\U0001F600" }, Pack(true, prefix + "\U0001F600"));
        }

        [Fact]
        public void ReentrantRepliesHaveIndependentBuffers()
        {
            var bodies = new List<string>();
            string full = new string('z', 1983);
            CommandWire.SendLines(new[] { full, "one", "two" }, "Director", body =>
            {
                bodies.Add(body);
                if (body == full)
                    CommandWire.SendLines(new[] { "Total", "#2" }, "Clusters", bodies.Add);
            });
            Assert.Equal(new[] { full, "Total\n#2", "Director\none\ntwo" }, bodies);
        }
    }
}
