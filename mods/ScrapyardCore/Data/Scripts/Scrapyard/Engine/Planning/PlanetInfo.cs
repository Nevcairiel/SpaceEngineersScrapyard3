namespace Scrapyard.Engine.Planning
{
    /// <summary>What conditions ask about the planet a cluster is planned on.</summary>
    public sealed class PlanetInfo
    {
        /// <summary>The planet generator's id, such as EarthLike, as the game writes it.</summary>
        public string Generator;
        public bool HasAtmosphere;
    }
}
