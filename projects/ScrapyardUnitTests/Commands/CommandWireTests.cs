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
    }
}
