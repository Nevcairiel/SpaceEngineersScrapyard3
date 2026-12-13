using System.Collections.Generic;
using Scrapyard.Engine;
using Scrapyard.UnitTests.Loot;
using Xunit;

namespace Scrapyard.UnitTests
{
    public class WeightsTests
    {
        [Theory]
        [InlineData(0.0, 0)]
        [InlineData(0.2499, 0)]
        [InlineData(0.25, 1)]           // 1 of 4: exactly the end of the first share
        [InlineData(0.7499, 1)]
        [InlineData(0.75, 2)]           // 3 of 4: exactly the end of the second share
        [InlineData(0.99999999999999989, 2)]
        public void TheDrawFallsOnTheFirstRunningSumStrictlyAboveIt(double drawn, int index)
        {
            var random = new RandomScript().Double(drawn);

            Assert.Equal(index, Weights.Draw(new List<double> { 1, 2, 1 }, random));
            random.AssertUsedUp();
        }

        [Fact]
        public void OneWeightStillTakesItsDraw()
        {
            var random = new RandomScript().Double(0.5);

            Assert.Equal(0, Weights.Draw(new List<double> { 3 }, random));
            random.AssertUsedUp();
        }

        [Fact]
        public void TheTopOfTheRangeFallsOnTheLastWhateverTheRounding()
        {
            // A draw of 1 gives the total itself, and no running sum before the last lies
            // strictly above it: the comparison is strict, so the last one must take it. The
            // largest double below 1 lands just under the total, above every running sum
            // before the last, whatever their rounding.
            var weights = new List<double> { 0.1f, 0.7f, 0.3f };
            var one = new RandomScript().Double(1);
            var below = new RandomScript().Double(0.99999999999999989);

            Assert.Equal(2, Weights.Draw(weights, one));
            Assert.Equal(2, Weights.Draw(weights, below));
            one.AssertUsedUp();
            below.AssertUsedUp();
        }

        [Fact]
        public void TheWeightsAreSummedInDoublePrecision()
        {
            // In float 16777216 + 1 is 16777216, and the draw would fall on the first.
            var random = new RandomScript().Double(0.99999997);

            Assert.Equal(1, Weights.Draw(new List<double> { 16777216, 1 }, random));
            random.AssertUsedUp();
        }
    }
}
