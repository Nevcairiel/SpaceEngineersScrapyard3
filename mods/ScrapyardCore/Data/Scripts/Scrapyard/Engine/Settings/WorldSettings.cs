using Scrapyard.Engine.Content;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Loot;
using Scrapyard.Engine.Signals;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;

namespace Scrapyard.Engine.Settings
{
    /// <summary>A fresh candidate for one world load. No content definitions participate.</summary>
    public sealed class WorldSettings
    {
        public readonly DirectorSettings Director = new DirectorSettings();
        public readonly SignalSettings Signals = new SignalSettings();
        public readonly LootSettings Loot = new LootSettings();
        public bool DirectorEnabled = true;
        public bool Debug;
        public int BlocksPerTick = SpawnSettings.BlocksPerTick;
        public int SamplesPerTick = SpawnSettings.SamplesPerTick;
        public int PieceTimeoutTicks = SpawnSettings.PieceTimeoutTicks;
        public bool ClearTrees = true;
        public float StaticBurial = ContentValidator.StaticBurial;
        public long EndedClusterMemoryTicks = TrackingSettings.EndedClusterMemoryTicks;
        public int OwnSplitFrames = TrackingSettings.OwnSplitFrames;
    }
}
