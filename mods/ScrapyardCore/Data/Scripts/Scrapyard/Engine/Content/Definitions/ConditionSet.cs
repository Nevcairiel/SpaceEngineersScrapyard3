using System.Collections.Generic;

namespace Scrapyard.Engine.Content.Definitions
{
    public enum AtmosphereRule
    {
        Any,
        Required,
        Forbidden,
    }

    /// <summary>Where something may appear. All parts must hold.</summary>
    public sealed class ConditionSet
    {
        public AtmosphereRule Atmosphere;

        /// <summary>Planet generator ids, such as EarthLike. Empty: any planet.</summary>
        public List<string> AllowedPlanets = new List<string>();

        public List<string> BlockedPlanets = new List<string>();
    }
}
