using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine;
using Xunit;

namespace Scrapyard.UnitTests
{
    public class IntRangeTests
    {
        [Theory]
        [InlineData("3", 3, 3)]
        [InlineData("4-6", 4, 6)]
        [InlineData(" 4 - 6 ", 4, 6)]
        [InlineData("0-0", 0, 0)]
        public void ParsesNumbersAndRanges(string text, int min, int max)
        {
            Assert.True(IntRange.TryParse(text, out var range, out var error));
            Assert.Null(error);
            Assert.Equal(min, range.Min);
            Assert.Equal(max, range.Max);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("a")]
        [InlineData("6-4")]
        [InlineData("-3")]
        [InlineData("1-2-3")]
        [InlineData("2.5")]
        [InlineData("4-")]
        [InlineData("99999999999")]
        public void RejectsEverythingElse(string text)
        {
            Assert.False(IntRange.TryParse(text, out _, out var error));
            Assert.False(string.IsNullOrEmpty(error));
        }

        [Fact]
        public void ErrorNamesTheText()
        {
            IntRange.TryParse("6-4", out _, out var error);
            Assert.Contains("6-4", error);
        }

        [Theory]
        [InlineData(6, 4)]
        [InlineData(-1, 4)]
        public void ConstructorRejectsReversedOrNegativeEnds(int min, int max)
        {
            Assert.Throws<ArgumentException>(() => new IntRange(min, max));
        }

        [Fact]
        public void RollIsRepeatableFromASeed()
        {
            var range = new IntRange(0, 1000);
            var a = new Random(42);
            var b = new Random(42);
            for (int i = 0; i < 100; i++)
                Assert.Equal(range.Roll(a), range.Roll(b));
        }

        [Fact]
        public void RollOfASingleValueReturnsIt()
        {
            Assert.Equal(7, new IntRange(7, 7).Roll(new Random(1)));
        }

        [Fact]
        public void RollIncludesBothEnds()
        {
            var range = new IntRange(4, 6);
            var random = new Random(3);
            var seen = new HashSet<int>();
            for (int i = 0; i < 1000; i++)
                seen.Add(range.Roll(random));
            Assert.Equal(new[] { 4, 5, 6 }, seen.OrderBy(x => x));
        }

        [Fact]
        public void RollCoversTheWidestRangeWithoutOverflow()
        {
            var range = new IntRange(0, int.MaxValue);
            var random = new Random(9);
            for (int i = 0; i < 1000; i++)
                Assert.InRange(range.Roll(random), 0, int.MaxValue);
        }
    }
}
