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
            Assert.Equal(1500, settings.TravelDistanceTrigger);
            Assert.Equal(0.6, settings.SpawnChancePerTrigger);
            Assert.Equal(3600, settings.RetryDelayTicks);
            Assert.Equal(7200, settings.SpawnCooldownTicks);
            Assert.Equal(4000, settings.MaxPlayerAltitude);
            Assert.Equal(15000, settings.AreaRadius);
            Assert.Equal(15, settings.MaxClustersPerArea);
            Assert.Equal(1, settings.MaxSpawnsInFlight);
            Assert.Equal(2500, settings.MinSpawnDistance);
            Assert.Equal(9000, settings.MaxSpawnDistance);
            Assert.Equal(2500, settings.MinPlayerDistance);
            Assert.Equal(2000, settings.MinGridClearance);
            Assert.Equal(96, settings.MaxCandidatesPerJob);
            Assert.Equal(4, settings.CandidatesPerTick);
            Assert.Equal(4, settings.PlansPerJob);
            Assert.Equal(50, settings.TravelSeen);
            Assert.Equal(7200, settings.HeadingLifeTicks);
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
            Assert.Empty(new DirectorSettings { AreaRadius = 9000 }.Warnings());
        }

        [Theory]
        [InlineData(1, true)]
        [InlineData(899, true)]
        [InlineData(900, true)]
        [InlineData(901, false)]
        [InlineData(0, false)]
        [InlineData(-5, false)]
        public void AHeadingLifeAboveZeroButNotAboveTheEvaluationIntervalGivesAWarning(int life, bool warns)
        {
            var settings = new DirectorSettings { HeadingLifeTicks = life, EvaluationIntervalTicks = 900 };
            if (!warns)
            {
                Assert.Empty(settings.Warnings());
                return;
            }

            string warning = Assert.Single(settings.Warnings());
            Assert.Contains("HeadingLifeTicks", warning);
            Assert.Contains("EvaluationIntervalTicks", warning);
            Assert.Contains("ordinary evaluations never set a direction of travel", warning);
            Assert.Contains("a player who waits for a slot is looked at sooner, and can get a direction if the slot comes free before the heading's life is over", warning);
            Assert.DoesNotContain("can get one", warning);
            Assert.DoesNotContain("is ever set", warning);
        }

        [Theory]
        [InlineData(890, 60, 895, true)]
        [InlineData(890, 60, 900, true)]
        [InlineData(890, 60, 901, false)]
        [InlineData(890, 0, 890, true)]
        [InlineData(890, 0, 891, false)]
        [InlineData(890, -5, 890, true)]
        [InlineData(890, -5, 891, false)]
        [InlineData(0, 60, 60, true)]
        [InlineData(0, 60, 61, false)]
        public void TheHeadingLifeIsMeasuredAgainstTheIntervalRoundedUpToRuns(int interval, int run, int life, bool warns)
        {
            // Evaluations come at run ticks: the gap between two is the interval rounded up to
            // a multiple of the run interval (of at least 1), and one run for an interval of 0.
            var settings = new DirectorSettings { HeadingLifeTicks = life, EvaluationIntervalTicks = interval, RunIntervalTicks = run };
            Assert.Equal(warns ? 1 : 0, settings.Warnings().Count);
        }

        [Fact]
        public void TwoWarningsComeInTheirOrder()
        {
            var settings = new DirectorSettings { AreaRadius = 5000, HeadingLifeTicks = 100 };
            var warnings = settings.Warnings();
            Assert.Equal(2, warnings.Count);
            Assert.Contains("AreaRadius", warnings[0]);
            Assert.Contains("HeadingLifeTicks", warnings[1]);
        }
    }
}
