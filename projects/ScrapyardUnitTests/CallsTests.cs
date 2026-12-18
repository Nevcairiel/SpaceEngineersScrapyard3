using System;
using System.Collections.Generic;
using Scrapyard.Engine;
using Xunit;

namespace Scrapyard.UnitTests
{
    public class CallsTests
    {
        private readonly List<int> _called = new List<int>();

        // Notes the call, and throws for the indexes given, each with its own message.
        private Action<int> Call(params int[] throwing)
        {
            return i =>
            {
                _called.Add(i);
                if (Array.IndexOf(throwing, i) >= 0)
                    throw new InvalidOperationException("call " + i + " throws");
            };
        }

        [Fact]
        public void NoCallIsMadeForACountOfZero()
        {
            Calls.Each(0, Call(0));

            Assert.Empty(_called);
        }

        [Fact]
        public void EveryCallIsMadeInOrderWhenNoneThrows()
        {
            Calls.Each(3, Call());

            Assert.Equal(new[] { 0, 1, 2 }, _called);
        }

        [Fact]
        public void TheOthersAreCalledWhenTheFirstThrows()
        {
            var thrown = Assert.Throws<InvalidOperationException>(() => Calls.Each(3, Call(0)));

            Assert.Equal("call 0 throws", thrown.Message);
            Assert.Equal(new[] { 0, 1, 2 }, _called);
        }

        [Fact]
        public void TheLastThrowsAfterEveryOtherWasCalled()
        {
            var thrown = Assert.Throws<InvalidOperationException>(() => Calls.Each(3, Call(2)));

            Assert.Equal("call 2 throws", thrown.Message);
            Assert.Equal(new[] { 0, 1, 2 }, _called);
        }

        [Fact]
        public void WhenSeveralThrowEveryCallIsMadeAndTheFirstExceptionLeaves()
        {
            var thrown = Assert.Throws<InvalidOperationException>(() => Calls.Each(5, Call(1, 2, 4)));

            Assert.Equal("call 1 throws", thrown.Message);
            Assert.Equal(new[] { 0, 1, 2, 3, 4 }, _called);
        }

        [Fact]
        public void TheFirstExceptionKeepsItsOwnStack()
        {
            var thrown = Assert.Throws<InvalidOperationException>(() => Calls.Each(2, Call(0, 1)));

            Assert.Contains(nameof(CallsTests), thrown.StackTrace);
        }

        [Fact]
        public void AGoodLogGetsTheLine()
        {
            var lines = new List<string>();

            Calls.Log(lines.Add, "Scrapyard: a line");

            Assert.Equal(new[] { "Scrapyard: a line" }, lines);
        }

        [Fact]
        public void AMissingLogLosesTheLineAndNothingElse()
        {
            Calls.Log(null, "Scrapyard: a line");
        }

        [Fact]
        public void ALogThatThrowsLosesTheLineAndNothingElse()
        {
            var lines = new List<string>();

            Calls.Log(line =>
            {
                lines.Add(line);
                throw new InvalidOperationException("the log throws");
            }, "Scrapyard: a line");

            Assert.Equal(new[] { "Scrapyard: a line" }, lines);
        }
    }
}
