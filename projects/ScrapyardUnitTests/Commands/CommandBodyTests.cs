using System;
using System.Collections.Generic;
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

        [Fact]
        public void CurrentHelpUsesLessThanHalfItsOldBytes()
        {
            string body = Assert.Single(Pack(true, AdminCommands.Help.Split('\n')));
            Assert.Equal("Commands\n" + AdminCommands.Help, body);
            Assert.InRange(Encoding.UTF8.GetByteCount(body), 1, 496);
            Assert.Contains("Mod/Id", body);
            Assert.Contains("Quote IDs with spaces", body);
            Assert.Contains("Spawn ahead", body);
            Assert.Contains("Repeat at original site", body);
            Assert.DoesNotContain("\n\n", body);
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
