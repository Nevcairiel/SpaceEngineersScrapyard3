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
        private readonly GroundLayout _ground;
        private readonly GroundHud _preview;
        public RectangleF Strip, Details;
        public bool PreviewVisible { get; private set; }

        public ToolHud()
        {
            _layout = new MeasureLayout(_panel.Measure);
            _ground = new GroundLayout(_panel.Measure);
            _preview = new GroundHud(_panel);
        }

        // Return permission to arm the meter, independent of read-only details.
        public bool Draw(ToolControls tool, MeasureClient client, GroundClient ground,
            ToolButtons buttons, RectangleF alert, out GroundPanel shown)
        {
            shown = null;
            Strip = Details = default(RectangleF);
            PreviewVisible = false;
            if (!client.Authorized() || !AuthoringTool.HudVisible()) return false;
            bool equipped = tool.Check(false);
            if (!equipped && (tool.Active == 1 ? ground.Draft.View == null : client.From == null)) return false;
            var camera = MyAPIGateway.Session.Camera;
            var size = camera.ViewportSize;
            var offset = camera.ViewportOffset;
            if (!size.IsValid() || !offset.IsValid()) return false;
            PreviewVisible = tool.Active == 0;
            if (!HudPanel.Available) return false;

            if (tool.Active == 1)
            {
                var captured = equipped ? ground.Input.Capture(buttons) : null;
                _ground.Prepare(size, alert, ground, tool, buttons, equipped);
                if (_ground.ShowStrip)
                {
                    if (!_panel.Draw(_ground.Strip, offset, MeterColours.Background, MeterColours.Ruler, ruler: true))
                        return false;
                    Strip = _ground.Strip.Bounds;
                }
                if (_ground.ShowDetails)
                {
                    if (!_panel.Draw(_ground.Details, offset, MeterColours.Background)) return false;
                    Details = _ground.Details.Bounds;
                }
                if (_ground.ShowDetails && tool.Active == 1 && !MyAPIGateway.Utilities.IsDedicated)
                    _preview.Draw(camera, ground.Draft, alert, Strip, Details);
                if (!_ground.ShowStrip || tool.Active != 1) return false;
                shown = captured;
                return true;
            }

            _layout.Prepare(size, alert, client, tool, equipped, buttons);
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
            return _layout.ShowStrip && tool.Active == 0;
        }
    }
}
