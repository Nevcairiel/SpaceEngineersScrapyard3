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

        private bool _child, _uncertain, _sent;
        private ToolPending _pending;
        private MeasureAction _placement;

        public bool Draw(ToolControls tool, MeasureClient client, RectangleF alert)
        {
            Strip = Details = default(RectangleF);
            var camera = MyAPIGateway.Session?.Camera;
            if (camera == null || !client.Authorized() || !tool.Check(false) || !HudPanel.Available)
            {
                _strip.Layout.Invalidate();
                _details.Layout.Invalidate();
                return false;
            }
            var size = camera.ViewportSize;
            var offset = camera.ViewportOffset;
            if (!size.IsValid() || !offset.IsValid()) return false;
            var from = client.From;
            var last = client.Last;
            if (from != _from || last != _last || _child != tool.Child || _placement != tool.Placement ||
                _pending != client.Pending || _sent != tool.Sent || _uncertain != client.Uncertain)
            {
                MeasurePanel.Strip(_strip.Layout, tool.Child, from != null, tool.Placement, client.Pending);
                MeasurePanel.Populate(_details.Layout, from, last, tool.Sent, client.Uncertain, tool.Child);
                _from = from;
                _last = last;
                _child = tool.Child;
                _placement = tool.Placement;
                _pending = client.Pending;
                _sent = tool.Sent;
                _uncertain = client.Uncertain;
            }
            float width = (float)Math.Min(size.X - 32, Math.Max(520, Math.Ceiling(size.Y * 520 / 1080)));
            if (!_strip.Layout.Prepare(size, 16, width, alert)) return false;
            var strip = _strip.Layout.Bounds;
            bool details = _details.Layout.Count != 0;
            if (details && !_details.Layout.Prepare(size, strip.Bottom + 8, width, alert)) return false;
            if (!_strip.Draw(offset, MeasurePanel.Cyan)) return false;
            Strip = strip;
            if (details)
            {
                if (!_details.Draw(offset, MeasurePanel.Amber, client.PreviewFraction)) return false;
                Details = _details.Layout.Bounds;
            }
            return true;
        }
    }
}
