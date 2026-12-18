namespace Scrapyard.Engine.Tracking
{
    /// <summary>The defaults of the world settings Tracking.*, the numbers of cluster tracking that no content sets.</summary>
    public static class TrackingSettings
    {
        /// <summary>
        /// For how many ticks the place of an ended cluster is remembered, so that no new one
        /// appears where players have just taken one: ten minutes at full simulation speed.
        /// </summary>
        public const long EndedClusterMemoryTicks = 36000;

        /// <summary>
        /// For how many frames after a piece arrived a part that splits off it is the
        /// engine's own making, from the blocks it removed, and stays in the cluster.
        /// </summary>
        public const int OwnSplitFrames = 2;

        // Both attribution and the delay before loot use the same inclusive boundary.
        public static bool WithinSplitWindow(long now, long since, int frames)
        {
            return now - since <= frames;
        }
    }
}
