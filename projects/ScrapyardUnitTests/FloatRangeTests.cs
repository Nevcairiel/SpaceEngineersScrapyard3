using System;
using System.Globalization;
using Scrapyard.Engine;
using Xunit;

namespace Scrapyard.UnitTests
{
    public class FloatRangeTests
    {
        [Theory]
        [InlineData("2.5-4", 2.5, 4.0)]
        [InlineData("10", 10.0, 10.0)]
        [InlineData("0.5 - 0.5", 0.5, 0.5)]
        [InlineData("0", 0.0, 0.0)]
        public void ParsesNumbersAndRanges(string text, double min, double max)
        {
            Assert.True(FloatRange.TryParse(text, out var range, out var error));
            Assert.Null(error);
            Assert.Equal(min, range.Min);
            Assert.Equal(max, range.Max);
        }

        [Fact]
        public void ParsesWithDecimalPointOnAGermanSystem()
        {
            var saved = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                Assert.True(FloatRange.TryParse("2.5-4", out var range, out _));
                Assert.Equal(2.5, range.Min);
                Assert.False(FloatRange.TryParse("2,5-4", out _, out _));
            }
            finally
            {
                CultureInfo.CurrentCulture = saved;
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("a")]
        [InlineData("6-4")]
        [InlineData("-3")]
        [InlineData("1-2-3")]
        [InlineData("NaN")]
        [InlineData("Infinity")]
        [InlineData("1e400")]
        [InlineData("1e3")]
        public void RejectsEverythingElse(string text)
        {
            Assert.False(FloatRange.TryParse(text, out _, out var error));
            Assert.False(string.IsNullOrEmpty(error));
        }

        [Theory]
        [InlineData(6.0, 4.0)]
        [InlineData(-0.5, 4.0)]
        [InlineData(double.NaN, 4.0)]
        [InlineData(0.0, double.PositiveInfinity)]
        public void ConstructorRejectsBadEnds(double min, double max)
        {
            Assert.Throws<ArgumentException>(() => new FloatRange(min, max));
        }

        [Fact]
        public void RollStaysInsideTheRange()
        {
            var range = new FloatRange(2.5, 4);
            var random = new Random(5);
            for (int i = 0; i < 1000; i++)
                Assert.InRange(range.Roll(random), 2.5, 4.0);
        }

        [Fact]
        public void RollSpreadsAcrossTheRange()
        {
            var range = new FloatRange(2.5, 4);
            var random = new Random(5);
            double lowest = double.MaxValue;
            double highest = double.MinValue;
            for (int i = 0; i < 1000; i++)
            {
                double value = range.Roll(random);
                lowest = Math.Min(lowest, value);
                highest = Math.Max(highest, value);
            }
            Assert.InRange(lowest, 2.5, 2.6);
            Assert.InRange(highest, 3.9, 4.0);
        }

        [Fact]
        public void ConstructorMessageUsesADecimalPointOnAGermanSystem()
        {
            var saved = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                var e = Assert.Throws<ArgumentException>(() => new FloatRange(6.5, 4.25));
                Assert.Contains("6.5", e.Message);
                Assert.Contains("4.25", e.Message);
            }
            finally
            {
                CultureInfo.CurrentCulture = saved;
            }
        }

        [Fact]
        public void RollOfASingleValueReturnsIt()
        {
            Assert.Equal(2.5, new FloatRange(2.5, 2.5).Roll(new Random(1)));
        }
    }
}
