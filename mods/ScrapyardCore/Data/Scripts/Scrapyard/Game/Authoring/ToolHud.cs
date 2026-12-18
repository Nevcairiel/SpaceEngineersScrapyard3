using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Hud;
using Scrapyard.Game.Hud;
using VRageMath;

namespace Scrapyard.Game.Authoring
{
    internal sealed class ToolHud
    {
        private readonly HudPanel _panel = new HudPanel();
        private readonly MeasureLayout _layout;
        public RectangleF Strip, Details;
        public bool PreviewVisible { get; private set; }

        public ToolHud()
        {
            _layout = new MeasureLayout(_panel.Measure);
        }

        // Return permission to arm the meter, independent of read-only details.
        public bool Draw(ToolControls tool, MeasureClient client, RectangleF alert)
        {
            Strip = Details = default(RectangleF);
            PreviewVisible = false;
            if (!client.Authorized() || !AuthoringTool.HudVisible()) return false;
            bool equipped = tool.Check(false);
            if (!equipped && client.From == null) return false;
            var camera = MyAPIGateway.Session.Camera;
            var size = camera.ViewportSize;
            var offset = camera.ViewportOffset;
            if (!size.IsValid() || !offset.IsValid()) return false;
            PreviewVisible = true;
            if (!HudPanel.Available) return false;

            _layout.Prepare(size, alert, client, tool, equipped);
            if (_layout.ShowStrip)
            {
                if (!_panel.Draw(_layout.Strip, offset, MeterColours.Background, MeterColours.Ruler, ruler: true)) return false;
                Strip = _layout.Strip.Bounds;
            }
            if (_layout.ShowDetails)
            {
                if (!_panel.Draw(_layout.Details, offset, MeterColours.Background, MeterColours.Measured, client.PreviewFraction)) return false;
                Details = _layout.Details.Bounds;
            }
            if (_layout.ShowFeedback)
            {
                if (!_panel.Draw(_layout.Feedback, offset, MeterColours.Background)) return false;
                var box = _layout.Feedback.Bounds;
                if (_layout.Compact) Strip = box;
                else Details = new RectangleF(box.X, _layout.ShowDetails ? Details.Y : box.Y,
                    box.Width, Details.Height + box.Height);
            }
            return _layout.ShowStrip;
        }
    }
}
