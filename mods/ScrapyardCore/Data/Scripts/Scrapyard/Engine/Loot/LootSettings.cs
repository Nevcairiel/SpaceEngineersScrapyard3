namespace Scrapyard.Engine.Loot
{
    /// <summary>
    /// The loot's values. The defaults are first values, to be tuned in the game; tests set
    /// their own, and the settings file is to fill the same object.
    /// </summary>
    public sealed class LootSettings
    {
        /// <summary>
        /// Blocks emptied or filled, and pieces begun, in one tick at most, over all clusters.
        /// Emptying and filling 50 containers took 0.4 to 0.7 ms on the dev server (phase 9,
        /// task 1). 0 or below: loot is off, and no cluster is taken.
        /// </summary>
        public int ContainersPerTick = 25;
    }
}
