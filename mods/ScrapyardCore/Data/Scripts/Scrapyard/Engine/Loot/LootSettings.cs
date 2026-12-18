namespace Scrapyard.Engine.Loot
{
    /// <summary>
    /// The loot's values. The defaults are first values, to be tuned in the game; the world
    /// settings fill the same object (Loot.*), and tests set their own.
    /// </summary>
    public sealed class LootSettings
    {
        /// <summary>
        /// The units of one tick, over all clusters, as <see cref="LootQueue"/> spends them:
        /// beginning a piece, every block the roll picked whatever becomes of it, and taking
        /// out a cluster whose record is gone. 0 or below: loot is off, and no cluster is
        /// taken.
        /// </summary>
        public int ContainersPerTick = 25;
    }
}
