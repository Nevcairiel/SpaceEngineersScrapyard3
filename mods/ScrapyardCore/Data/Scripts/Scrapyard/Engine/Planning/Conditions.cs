using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Planning
{
    /// <summary>Whether a condition set holds on a planet.</summary>
    public static class Conditions
    {
        /// <param name="set">Null: nothing is asked.</param>
        public static bool Hold(ConditionSet set, PlanetInfo planet)
        {
            if (set == null)
                return true;
            if (set.Atmosphere == AtmosphereRule.Required && !planet.HasAtmosphere)
                return false;
            if (set.Atmosphere == AtmosphereRule.Forbidden && planet.HasAtmosphere)
                return false;
            if (set.AllowedPlanets.Count > 0 && !set.AllowedPlanets.Contains(planet.Generator))
                return false;
            return !set.BlockedPlanets.Contains(planet.Generator);
        }
    }
}
