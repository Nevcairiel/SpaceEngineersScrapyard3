using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Signals;
using Xunit;

namespace Scrapyard.UnitTests.Signals
{
    public class SignalSettingsTests
    {
        [Fact]
        public void NewThemesHaveIndependentSignals()
        {
            var first = new ThemeDef();
            var second = new ThemeDef();
            first.Signal.Enabled = false;
            first.Signal.Label = "Site";
            first.Signal.Colour = 0;
            Assert.True(second.Signal.Enabled);
            Assert.Equal("Salvage", second.Signal.Label);
            Assert.Equal(0xFFC341, second.Signal.Colour);
        }

        [Fact]
        public void WorldSettingsAreIndependentOfOtherWorldsAndTheDirector()
        {
            var world = new SignalSettings();
            var other = new SignalSettings();
            var director = new DirectorSettings();
            Assert.False(world.Enabled);
            Assert.Equal(8000, world.VisibleRange);
            Assert.Equal(1000, world.DiscoveryRange);
            Assert.Equal(15, world.IntervalSeconds);
            Assert.Equal(5, world.VisibleSeconds);

            other.Enabled = true;
            other.DiscoveryRange = 500;
            director.MinSpawnDistance = 4000;
            Assert.False(world.Enabled);
            Assert.Equal(1000, world.DiscoveryRange);
            world.DiscoveryRange = 1500;
            Assert.Equal(500, other.DiscoveryRange);
            Assert.Equal(4000, director.MinSpawnDistance);
        }

        [Theory]
        [InlineData(false, false, false)]
        [InlineData(false, true, false)]
        [InlineData(true, false, false)]
        [InlineData(true, true, true)]
        public void ASignalNeedsBothSwitchesAndATheme(bool worldOn, bool themeOn, bool allowed)
        {
            var world = new SignalSettings { Enabled = worldOn };
            var theme = new ThemeDef();
            theme.Signal.Enabled = themeOn;
            Assert.Equal(allowed, world.Allows(theme));
            Assert.False(world.Allows(null));
            Assert.Equal(themeOn, theme.Signal.Enabled);
        }
    }
}
