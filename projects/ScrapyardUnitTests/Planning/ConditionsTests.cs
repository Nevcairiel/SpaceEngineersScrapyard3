using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Xunit;

namespace Scrapyard.UnitTests.Planning
{
    public class ConditionsTests
    {
        [Fact]
        public void NoConditionsHoldEverywhere()
        {
            Assert.True(Conditions.Hold(null, PlanContent.Moon));
            Assert.True(Conditions.Hold(new ConditionSet(), PlanContent.Moon));
            Assert.True(Conditions.Hold(new ConditionSet(), PlanContent.EarthLike));
        }

        [Theory]
        [InlineData(AtmosphereRule.Any, true, true)]
        [InlineData(AtmosphereRule.Any, false, true)]
        [InlineData(AtmosphereRule.Required, true, true)]
        [InlineData(AtmosphereRule.Required, false, false)]
        [InlineData(AtmosphereRule.Forbidden, true, false)]
        [InlineData(AtmosphereRule.Forbidden, false, true)]
        public void TheAtmosphereRuleIsHeldAgainstThePlanet(AtmosphereRule rule, bool hasAtmosphere, bool expected)
        {
            var set = new ConditionSet { Atmosphere = rule };

            Assert.Equal(expected, Conditions.Hold(set, hasAtmosphere ? PlanContent.EarthLike : PlanContent.Moon));
        }

        [Fact]
        public void AnAllowedListLetsOnlyItsPlanetsPass()
        {
            ConditionSet set = PlanContent.Only("EarthLike", "Alien");

            Assert.True(Conditions.Hold(set, PlanContent.EarthLike));
            Assert.False(Conditions.Hold(set, PlanContent.Moon));
        }

        [Fact]
        public void ABlockedListKeepsItsPlanetsOut()
        {
            var set = new ConditionSet();
            set.BlockedPlanets.Add("Moon");

            Assert.True(Conditions.Hold(set, PlanContent.EarthLike));
            Assert.False(Conditions.Hold(set, PlanContent.Moon));
        }

        [Fact]
        public void APlanetThatIsAllowedAndBlockedIsOut()
        {
            ConditionSet set = PlanContent.Only("EarthLike", "Moon");
            set.BlockedPlanets.Add("Moon");

            Assert.True(Conditions.Hold(set, PlanContent.EarthLike));
            Assert.False(Conditions.Hold(set, PlanContent.Moon));
        }

        [Fact]
        public void AllPartsMustHold()
        {
            ConditionSet set = PlanContent.Only("Moon");
            set.Atmosphere = AtmosphereRule.Required;

            Assert.False(Conditions.Hold(set, PlanContent.Moon));
        }

        [Fact]
        public void APlanetIsNamedExactlyAsTheGameWritesIt()
        {
            Assert.False(Conditions.Hold(PlanContent.Only("earthlike"), PlanContent.EarthLike));

            var blocked = new ConditionSet();
            blocked.BlockedPlanets.Add("earthlike");
            Assert.True(Conditions.Hold(blocked, PlanContent.EarthLike));
        }
    }
}
