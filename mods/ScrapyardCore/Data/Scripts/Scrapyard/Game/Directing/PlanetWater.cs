using Jakaria.API;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Directing;

namespace Scrapyard.Game.Directing
{
    /// <summary>The water that the water mod gives a planet.</summary>
    internal static class PlanetWater
    {
        /// <summary>
        /// The radius of the water at its highest, with the waves and the tide of calm
        /// weather. Null without the water mod and for a planet without water. Game thread only.
        /// </summary>
        /// <remarks>
        /// The order matters: the API's methods outlive their session, and of a planet
        /// without water all but HasWater throw.
        /// </remarks>
        public static double? HighestRadius(PlanetGround ground)
        {
            if (!WaterModAPI.Registered)
                return null;

            var planet = MyAPIGateway.Entities.GetEntityById(ground.Id) as MyPlanet;
            if (planet == null || !WaterModAPI.HasWater(planet))
                return null;

            return WaterModAPI.GetPhysical(planet).Item4;
        }
    }
}
