using System;
using System.Text;
using Scrapyard.Engine.Commands;
using Xunit;

namespace Scrapyard.UnitTests.Commands
{
    public class CommandWireTests
    {
        [Fact]
        public void WhatIsPackedComesOutAgain()
        {
            string ticket, text;

            Assert.True(CommandWire.TryUnpack(CommandWire.Pack("1f", "/sy theme \"Höfe\" at 1 2 3"), out ticket, out text));
            Assert.Equal("1f", ticket);
            Assert.Equal("/sy theme \"Höfe\" at 1 2 3", text);
        }

        [Fact]
        public void TheTextMayHaveLineBreaksOfItsOwnAndMayBeEmpty()
        {
            string ticket, text;

            Assert.True(CommandWire.TryUnpack(CommandWire.Pack("t", "a\nb"), out ticket, out text));
            Assert.Equal("a\nb", text);
            Assert.True(CommandWire.TryUnpack(CommandWire.Pack("t", ""), out ticket, out text));
            Assert.Equal("", text);
        }

        [Theory]
        [InlineData("no break at all")]
        [InlineData("\nno ticket")]
        [InlineData("")]
        public void OtherDataIsNoMessage(string sent)
        {
            string ticket, text;

            Assert.False(CommandWire.TryUnpack(Encoding.UTF8.GetBytes(sent), out ticket, out text));
            Assert.Null(ticket);
            Assert.Null(text);
        }

        [Fact]
        public void NoDataAndTooMuchDataAreNoMessage()
        {
            string ticket, text;

            Assert.False(CommandWire.TryUnpack(null, out ticket, out text));
            Assert.True(CommandWire.TryUnpack(CommandWire.Pack("t", new string('x', CommandWire.MostBytes - 2)), out ticket, out text));
            Assert.False(CommandWire.TryUnpack(CommandWire.Pack("t", new string('x', CommandWire.MostBytes - 1)), out ticket, out text));
        }

        [Fact]
        public void TicketsDifferAndHaveNoBreak()
        {
            var random = new Random(1);
            string first = CommandWire.NewTicket(random), second = CommandWire.NewTicket(random);

            Assert.NotEqual(first, second);
            Assert.Equal(16, first.Length);
            Assert.DoesNotContain("\n", first);
        }

        [Fact]
        public void ATicketIsTwoDrawsAsEightLowerCaseHexDigitsEach()
        {
            var random = new Random(158);
            var same = new Random(158);
            for (int i = 0; i < 100; i++)
                Assert.Equal(same.Next().ToString("x8") + same.Next().ToString("x8"), CommandWire.NewTicket(random));
        }

        [Fact]
        public void TheRoomOfALineIsWhatTheWireLeavesBesideTheTicketOfTheEnginesClient()
        {
            Assert.Equal(16, CommandWire.TicketLength);
            Assert.Equal(1983, CommandWire.MostLineBytes);
        }

        [Fact]
        public void ALineOfTheWholeRoomIsSentWholeAndFillsTheWire()
        {
            // "\u00e9" is two bytes: the "a" and 991 of them are 1983.
            string line = "a" + new string('\u00e9', 991);
            string back, text;

            Assert.Equal(line, CommandWire.Fit(line, CommandWire.MostLineBytes));
            byte[] data = CommandWire.Pack(CommandWire.NewTicket(new Random(1)), line);
            Assert.Equal(2000, data.Length);
            Assert.True(CommandWire.TryUnpack(data, out back, out text));
            Assert.Equal(line, text);
        }

        [Fact]
        public void ALineOneByteLongerIsCutAndStillFitsTheWire()
        {
            // 1980 bytes of "a" and the ellipsis's three are 1983.
            string line = CommandWire.Fit(new string('a', 1984), CommandWire.MostLineBytes);
            string back, text;

            Assert.Equal(new string('a', 1980) + "\u2026", line);
            byte[] data = CommandWire.Pack(CommandWire.NewTicket(new Random(1)), line);
            Assert.Equal(2000, data.Length);
            Assert.True(CommandWire.TryUnpack(data, out back, out text));
            Assert.Equal(line, text);
        }

        [Fact]
        public void ALineIsCutAtTheLastWholeCharacterThatFits()
        {
            // 1978 bytes of "a" and a character of three or of four bytes are more than the
            // 1980 that leave room for the ellipsis: it is left out whole.
            int most = CommandWire.MostLineBytes;
            Assert.Equal(new string('a', 1978) + "\u2026", CommandWire.Fit(new string('a', 1978) + "\u20ac" + new string('b', 10), most));
            Assert.Equal(new string('a', 1978) + "\u2026", CommandWire.Fit(new string('a', 1978) + "\ud83d\ude00" + new string('b', 10), most));
            // The length first: a failure that shows half a character aborts the test run.
            Assert.Equal(1979, CommandWire.Fit(new string('a', 1976) + "\ud83d\ude00" + new string('b', 10), most).Length);
            Assert.Equal(new string('a', 1976) + "\ud83d\ude00\u2026", CommandWire.Fit(new string('a', 1976) + "\ud83d\ude00" + new string('b', 10), most));
        }

        [Fact]
        public void ALineIsFittedToTheLimitGiven()
        {
            Assert.Equal("abcdef", CommandWire.Fit("abcdef", 6));
            Assert.Equal("abcd\u2026", CommandWire.Fit("abcdefgh", 7));
        }
    }
}
