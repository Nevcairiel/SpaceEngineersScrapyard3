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
        private readonly LootLayout _loot;
        private readonly GroundHud _preview;
        public RectangleF Strip, Details;
        public bool PreviewVisible { get; private set; }

        public ToolHud()
        {
            _layout = new MeasureLayout(_panel.Measure);
            _ground = new GroundLayout(_panel.Measure);
            _loot = new LootLayout(_panel.Measure);
            _preview = new GroundHud(_panel);
        }

        // Only painted bounds participate in marker avoidance.
        private bool DrawPanels(ToolLayout layout, Vector2 offset, float progress = 0)
        {
            if (layout.ShowStrip)
            {
                if (!_panel.Draw(layout.Strip, offset, MeterColours.Background, MeterColours.Ruler, ruler: true))
                    return false;
                Strip = layout.Strip.Bounds;
            }
            if (layout.ShowDetails)
            {
                if (!_panel.Draw(layout.Details, offset, MeterColours.Background, MeterColours.Measured, progress))
                    return false;
                Details = layout.Details.Bounds;
            }
            return true;
        }

        // Return permission to arm the meter, independent of read-only details.
        public bool Draw(ToolControls tool, MeasureClient client, MeasureView outlines, GroundClient ground,
            ToolButtons buttons, RectangleF alert, out GroundPanel shown)
        {
            shown = null;
            Strip = Details = default(RectangleF);
            PreviewVisible = false;
            if (!client.Authorized() || !AuthoringTool.HudVisible()) return false;
            bool equipped = tool.Check(false);
            bool loot = tool.Active == AuthorTool.Loot;
            if (!equipped && (loot ? tool.Loot.View == null || tool.LootMode == LootOperation.Inspect :
                tool.Active == AuthorTool.Ground ? ground.Draft.View == null : client.From == null)) return false;
            var camera = MyAPIGateway.Session.Camera;
            var size = camera.ViewportSize;
            var offset = camera.ViewportOffset;
            if (!size.IsValid() || !offset.IsValid()) return false;
            PreviewVisible = tool.Active == AuthorTool.Measure;
            if (!HudPanel.Available) return false;

            if (loot)
            {
                tool.Loot.PresentedChoice(null);
                var points = tool.LootMode == LootOperation.Inspect ? null : tool.Loot.Positions(equipped);
                var view = tool.Loot.View;
                _loot.Prepare(size, alert, tool, buttons, equipped, view, points == null);
                if (!DrawPanels(_loot, offset)) return false;
                if (_loot.ShowDetails)
                {
                    tool.Loot.PresentedChoice(_loot.DrawnChoice);
                    if (!_loot.ShowingResult) return _loot.ShowStrip && tool.Active == AuthorTool.Loot;
                    tool.Loot.Displayed(view, equipped);
                    if (points != null && !tool.PasteBlocked && tool.Active == AuthorTool.Loot && tool.Loot.View == view)
                        _preview.DrawLoot(camera, view, tool.LootMode, points, alert, Strip, Details);
                }
                return _loot.ShowStrip && tool.Active == AuthorTool.Loot;
            }

            if (tool.Active == AuthorTool.Ground)
            {
                var captured = equipped ? ground.Input.Capture(buttons) : null;
                _ground.Prepare(size, alert, ground, tool, buttons, equipped);
                if (!DrawPanels(_ground, offset)) return false;
                if (_ground.ShowDetails && tool.Active == AuthorTool.Ground && !MyAPIGateway.Utilities.IsDedicated)
                    _preview.Draw(camera, ground.Draft, alert, Strip, Details);
                if (!_ground.ShowStrip || tool.Active != AuthorTool.Ground) return false;
                shown = captured;
                return true;
            }

            _layout.Prepare(size, alert, client, tool, equipped, buttons,
                outlines?.Outlines() ?? default(Outlines));
            if (!DrawPanels(_layout, offset, client.PreviewFraction)) return false;
            if (_layout.ShowFeedback)
            {
                if (!_panel.Draw(_layout.Feedback, offset, MeterColours.Background)) return false;
                var box = _layout.Feedback.Bounds;
                if (_layout.Compact) Strip = box;
                else Details = new RectangleF(box.X, _layout.ShowDetails ? Details.Y : box.Y,
                    box.Width, Details.Height + box.Height);
            }
            return _layout.ShowStrip && tool.Active == AuthorTool.Measure;
        }
    }
}
