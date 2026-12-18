namespace Scrapyard.Engine.Spawning
{
    /// <summary>
    /// The defaults of the world settings Spawn.*: how much work a tick is given. First
    /// values, corrected by what a whole cluster costs.
    /// </summary>
    public static class SpawnSettings
    {
        /// <summary>Blocks whose pieces are started in one tick, over all spawn jobs.</summary>
        public const int BlocksPerTick = 1000;

        /// <summary>Terrain samples taken in one tick, over all plan jobs.</summary>
        public const int SamplesPerTick = 500;

        /// <summary>A piece found still working in more than this many ticks after its start has failed.</summary>
        public const int PieceTimeoutTicks = 600;
    }
}
