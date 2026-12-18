namespace Scrapyard.Engine.Commands
{
    // One fixed caption per session. Never keep a grid name or a report in HUD state.
    public sealed class CommandAlert
    {
        private ReplySeverity _severity;
        private long _until;

        public void Observe(string reply, long tick)
        {
            var severity = CommandWire.Severity(reply);
            if (severity == ReplySeverity.Normal) return;
            _severity = severity;
            _until = tick + 180;
        }

        public bool Active(long tick) => tick < _until && _severity != ReplySeverity.Normal;

        public ReplySeverity Visible(long tick, int hud)
        {
            return Active(tick) && (hud == 1 || hud == 2) ? _severity : ReplySeverity.Normal;
        }

        public void Clear()
        {
            _severity = ReplySeverity.Normal;
        }
    }
}
