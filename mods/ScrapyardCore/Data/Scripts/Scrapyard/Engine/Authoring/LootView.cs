using System;
using Scrapyard.Engine.Hud;
using Scrapyard.Engine.Planning;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    // One binding per delivered snapshot. Filters share the original marker order and lifetime.
    public interface ILootBinding
    {
        bool Changed { get; }
        bool Positions(Vector3D[] points);
        void Stop();
    }

    public sealed class LootView
    {
        private readonly Vector2[] _drawn = new Vector2[LootLimits.Markers];

        private static bool Covers(RectangleF panel, Vector2 p) => panel.Width > 0 &&
            p.X >= panel.X - 12 && p.X <= panel.Right + 12 && p.Y >= panel.Y - 12 && p.Y <= panel.Bottom + 12;

        public void Draw(IGroundCanvas canvas, LootPreview preview, LootOperation mode, Vector3D[] points,
            Vector2 size, Vector2 offset, Vector3D eye, Vector3D forward, RectangleF alert, RectangleF strip, RectangleF details)
        {
            if (preview == null || points == null || mode == LootOperation.Inspect ||
                !(canvas.Near > 0 && canvas.Near < double.MaxValue) || !PiecePose.Unit(forward) || !eye.IsValid() ||
                !(size.X >= 320 && size.Y >= 200 && size.X <= 65536 && size.Y <= 65536 &&
                Math.Abs(offset.X) <= 65536 && Math.Abs(offset.Y) <= 65536)) return;
            int drawn = 0;
            for (int i = 0; i < preview.Markers.Count; i++)
            {
                var m = preview.Markers[i];
                if (mode == LootOperation.Overlaps && m.Matches < 2) continue;
                if (!(Vector3D.Dot(points[i] - eye, forward) >= canvas.Near)) continue;
                var screen = canvas.Project(points[i]);
                if (!screen.IsValid()) continue;
                var p = new Vector2((float)((1 + screen.X) * size.X * .5), (float)((1 - screen.Y) * size.Y * .5));
                if (p.X < 12 || p.Y < 12 || p.X > size.X - 12 || p.Y > size.Y - 12 ||
                    Covers(alert, p) || Covers(strip, p) || Covers(details, p)) continue;
                bool obscured = false;
                for (int j = 0; j < drawn; j++)
                    if ((_drawn[j] - p).LengthSquared() < 324) { obscured = true; break; }
                if (obscured) continue;
                _drawn[drawn++] = p;
                Mark(canvas, p + offset, m.Matches, i == 0 && preview.Eligible);
            }
        }

        private static void Mark(IGroundCanvas canvas, Vector2 p, int matches, bool aimed)
        {
            float radius = aimed ? 8 : 6;
            var x = new Vector2(radius, 0);
            var y = new Vector2(0, radius);
            if (matches == 0)
            {
                canvas.Stroke(p - x * .7f, p + x * .7f, 3, MeterColours.Text);
            }
            else if (matches == 1)
            {
                canvas.Stroke(p - x, p + x, 3, OverlayColours.Cyan);
                canvas.Stroke(p - y, p + y, 3, OverlayColours.Cyan);
            }
            else
            {
                canvas.Stroke(p - x, p - y, 3, OverlayColours.Amber);
                canvas.Stroke(p - y, p + x, 3, OverlayColours.Amber);
                canvas.Stroke(p + x, p + y, 3, OverlayColours.Amber);
                canvas.Stroke(p + y, p - x, 3, OverlayColours.Amber);
            }
        }
    }
}
