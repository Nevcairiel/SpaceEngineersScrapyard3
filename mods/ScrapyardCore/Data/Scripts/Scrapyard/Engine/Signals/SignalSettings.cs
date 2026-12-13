using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Signals
{
    /// <summary>One world's signal settings. Distances are in metres.</summary>
    public sealed class SignalSettings
    {
        public bool Enabled;
        public double VisibleRange = 8000;
        public double DiscoveryRange = 2000;
        public int IntervalSeconds = 15;
        public int VisibleSeconds = 3;

        /// <summary>A standalone structure has no theme and never gets a signal.</summary>
        public bool Allows(ThemeDef theme)
        {
            return Enabled && theme != null && theme.Signal.Enabled;
        }
    }
}
