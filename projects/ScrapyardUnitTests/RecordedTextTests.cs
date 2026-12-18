using Scrapyard.Tests;
using Xunit;

namespace Scrapyard.UnitTests
{
    public class RecordedTextTests
    {
        [Fact]
        public void EqualTextsHaveNoDifference()
        {
            Assert.Equal(-1, RecordedText.FirstDifference(new[] { "a", "b", "" }, new[] { "a", "b", "" }, null));
            Assert.Equal(-1, RecordedText.FirstDifference(new[] { "" }, new[] { "" }, "(end)"));
        }

        [Fact]
        public void TheFirstDifferingLineIsFound()
        {
            Assert.Equal(1, RecordedText.FirstDifference(new[] { "a", "b", "c", "d" }, new[] { "a", "x", "c", "y" }, null));
            Assert.Equal(0, RecordedText.FirstDifference(new[] { "a" }, new[] { "A" }, null));
        }

        [Fact]
        public void AShorterExpectedTextDiffersWhereItEnds()
        {
            Assert.Equal(2, RecordedText.FirstDifference(new[] { "a", "b" }, new[] { "a", "b", "c" }, null));
            Assert.Equal(2, RecordedText.FirstDifference(new[] { "a", "b" }, new[] { "a", "b", "" }, "(end)"));
        }

        [Fact]
        public void AShorterActualTextDiffersWhereItEnds()
        {
            Assert.Equal(2, RecordedText.FirstDifference(new[] { "a", "b", "c" }, new[] { "a", "b" }, null));
            Assert.Equal(0, RecordedText.FirstDifference(new[] { "a" }, new string[0], "(end)"));
        }

        [Fact]
        public void ALineThatReadsAsTheEndMatchesAMissingOneAtEitherEnd()
        {
            Assert.Equal(-1, RecordedText.FirstDifference(new[] { "a" }, new[] { "a", "(the end)" }, "(the end)"));
            Assert.Equal(-1, RecordedText.FirstDifference(new[] { "a", "(the end)" }, new[] { "a" }, "(the end)"));
            Assert.Equal(1, RecordedText.FirstDifference(new[] { "a" }, new[] { "a", "(the end)" }, null));
            Assert.Equal(1, RecordedText.FirstDifference(new[] { "a", "(the end)" }, new[] { "a" }, null));
        }
    }
}
