namespace Scrapyard.Engine.Authoring
{
    // One instance per client session. Read the raw totals even when the
    // item is ineligible so a focus reset cannot become a large adjustment.
    public sealed class WheelInput
    {
        private int? _last;

        public void Read(ref ToolButtons buttons, int previous, int current, int delta)
        {
            buttons.UnitsPerNotch = 120;
            buttons.WheelReset = _last.HasValue && _last.Value != previous ||
                previous != 0 && current == 0 || (long)current - previous != delta;
            buttons.WheelDelta = buttons.WheelReset ? 0 : delta;
            _last = current;
        }
    }
}
