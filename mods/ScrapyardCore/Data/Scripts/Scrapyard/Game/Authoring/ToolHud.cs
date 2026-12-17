using System;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using Scrapyard.Game.Hud;
using VRageMath;

namespace Scrapyard.Game.Authoring
{
    internal sealed class ToolHud
    {
        private readonly HudPanel _strip = new HudPanel(2, true);
        private readonly HudPanel _details = new HudPanel(8, false);
        private MeasureRole _from;
        private MeasureResult _last;
        public RectangleF Strip, Details;

        public ToolHud()
        {
            // The chat actions are available even before handheld input is connected.
            _strip.Layout.Add(null, MeasurePanel.Cyan, "SY Authoring Tool", MeasurePanel.White, .88f);
            _strip.Layout.Add(null, MeasurePanel.Cyan, "/sy measure from     /sy measure", MeasurePanel.Cyan, .7f);
        }

        public void Draw(AuthoringTool tool, MeasureClient client, RectangleF alert)
        {
            Strip = Details = default(RectangleF);
            var session = MyAPIGateway.Session;
            var camera = session?.Camera;
            var gui = MyAPIGateway.Gui;
            if (camera == null || !tool.Equipped() || gui == null ||
                !MeasurePanel.Visible(session.Config.HudState, gui.ChatEntryVisible, gui.IsCursorVisible, gui.ActiveGamePlayScreen) ||
                !HudPanel.Available)
            {
                _strip.Layout.Invalidate();
                _details.Layout.Invalidate();
                return;
            }
            var size = camera.ViewportSize;
            var offset = camera.ViewportOffset;
            if (!size.IsValid() || !offset.IsValid()) return;
            var from = client != null && client.CanDraw ? client.From : null;
            var last = from != null ? client.Last : null;
            if (from != _from || last != _last)
            {
                MeasurePanel.Populate(_details.Layout, from, last);
                _from = from;
                _last = last;
            }
            float width = (float)Math.Min(size.X - 32, Math.Max(500, Math.Ceiling(size.Y * 500 / 1080)));
            if (!_strip.Layout.Prepare(size, 16, width, alert)) return;
            var strip = _strip.Layout.Bounds;
            bool details = from != null && _details.Layout.Prepare(size, strip.Bottom + 8, width, alert);
            if (!_strip.Draw(offset, MeasurePanel.Cyan)) return;
            Strip = strip;
            if (details && _details.Draw(offset, MeasurePanel.Amber, client.PreviewFraction))
                Details = _details.Layout.Bounds;
        }
    }
}
