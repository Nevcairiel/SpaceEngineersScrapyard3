using Xunit;
using Xunit.Sdk;

namespace Scrapyard.UnitTests.Loot
{
    /// <summary>The scripted generator fails where the loot tests rely on it to.</summary>
    public class RandomScriptTests
    {
        [Theory]
        [InlineData(-1)]
        [InlineData(0)]
        [InlineData(5)]
        public void ANextOfAnyBoundWhereANextDoubleIsScriptedFails(int max)
        {
            var random = new RandomScript().Double(0.5);

            Assert.Throws<XunitException>(() => random.Next(max));
        }

        [Fact]
        public void ANextDoubleWhereANextIsScriptedFails()
        {
            var random = new RandomScript().Below(3, 1);

            Assert.Throws<XunitException>(() => random.NextDouble());
        }

        [Fact]
        public void ANextWithAnotherBoundFails()
        {
            var random = new RandomScript().Below(3, 1);

            Assert.Throws<XunitException>(() => random.Next(4));
        }

        [Fact]
        public void ACallPastTheEndFailsAndCallsLeftFailTheCheck()
        {
            var random = new RandomScript().Below(3, 1).Double(0.25);

            Assert.Equal(1, random.Next(3));
            Assert.Throws<XunitException>(() => random.AssertUsedUp());
            Assert.Equal(0.25, random.NextDouble());
            random.AssertUsedUp();
            Assert.Throws<XunitException>(() => random.NextDouble());
        }
    }
}
