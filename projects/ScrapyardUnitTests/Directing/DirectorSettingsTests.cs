using Scrapyard.Engine.Directing;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public class DirectorSettingsTests
    {
        [Fact]
        public void TheDefaultsAreThePlansTable()
        {
            var settings = new DirectorSettings();
            Assert.Equal(60, settings.RunIntervalTicks);
            Assert.Equal(4, settings.PlayersPerRun);
            Assert.Equal(900, settings.EvaluationIntervalTicks);
            Assert.Equal(6000, settings.TravelDistanceTrigger);
            Assert.Equal(0.6, settings.SpawnChancePerTrigger);
            Assert.Equal(3600, settings.RetryDelayTicks);
            Assert.Equal(15000, settings.AreaRadius);
            Assert.Equal(10, settings.MaxClustersPerArea);
            Assert.Equal(1, settings.MaxSpawnsInFlight);
            Assert.Equal(2500, settings.MinSpawnDistance);
            Assert.Equal(10000, settings.MaxSpawnDistance);
            Assert.Equal(2500, settings.MinPlayerDistance);
            Assert.Equal(300, settings.MinGridClearance);
            Assert.Equal(24, settings.MaxCandidatesPerJob);
            Assert.Equal(4, settings.CandidatesPerTick);
            Assert.Equal(50, settings.TravelSeen);
        }

        [Fact]
        public void TheDefaultsGiveNoWarning()
        {
            Assert.Empty(new DirectorSettings().Warnings());
        }

        [Fact]
        public void AnAreaSmallerThanTheRingGivesAWarning()
        {
            var settings = new DirectorSettings { AreaRadius = 5000 };
            string warning = Assert.Single(settings.Warnings());
            Assert.Contains("AreaRadius", warning);
            Assert.Contains("MaxSpawnDistance", warning);
        }

        [Fact]
        public void AnAreaAsLargeAsTheRingGivesNone()
        {
            Assert.Empty(new DirectorSettings { AreaRadius = 10000 }.Warnings());
        }
    }
}
