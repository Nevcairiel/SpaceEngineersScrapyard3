using System;
using System.Text;
using Sandbox.ModAPI;
using Scrapyard.Engine.Hud;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Game.Hud
{
    internal sealed class HudPanel
    {
        private const string Font = "White";
        private static readonly MyStringId Solid = MyStringId.GetOrCompute("SquareSimple");
        private readonly StringBuilder _buffer = new StringBuilder();
        public static bool Available => MyScreenSpaceText.IsFontAvailable(Font) &&
            MyScreenSpaceSprite.IsMaterialAvailable(Solid);

        public Vector2 Measure(string text, float scale) =>
            MyScreenSpaceText.MeasurePixels(Font, _buffer.Clear().Append(text), scale);

        private static void Bar(float x, float y, float width, float height, Color colour)
        {
            var rect = new Rectangle((int)x, (int)y, (int)width, (int)height);
            MyScreenSpaceSprite.DrawPixels(Solid, rect, null, colour);
        }

        public bool Draw(PanelLayout layout, Vector2 offset, Color background) =>
            Draw(layout, offset, background, default(Color));

        public bool Draw(PanelLayout layout, Vector2 offset, Color background, Color accent,
            float fraction = 0, bool ruler = false)
        {
            var box = layout.Bounds;
            if (box.Width <= 0) return false;
            var at = box.Position + offset;
            Bar(at.X, at.Y, box.Width, box.Height, background);
            if (ruler)
            {
                Bar(at.X, at.Y, 84, 3, accent);
                float y = at.Y + 8 + layout.Rows[0].Height / 2;
                Bar(at.X + 14, y + 4, 26, 2, accent);
                for (int j = 0; j < 5; j++)
                {
                    int h = j % 2 == 0 ? 10 : 6;
                    Bar(at.X + 14 + j * 6, y + 4 - h, 2, h, accent);
                }
            }
            if (fraction > 0) Bar(at.X, at.Y + box.Height - 2, Math.Max(1, box.Width * Math.Min(1, fraction)), 2, accent);
            for (int i = 0; i < layout.Count; i++)
            {
                var row = layout.Rows[i];
                if (row.Visible && row.Bar.HasValue)
                    Bar(at.X, at.Y + row.BarY, 3, row.BarHeight, row.Bar.Value);
            }
            for (int i = 0; i < layout.Count; i++)
            {
                var row = layout.Rows[i];
                if (!row.Visible) continue;
                if (row.Label != null)
                    MyScreenSpaceText.DrawPixels(Font, row.Label, at + new Vector2(PanelLayout.Pad + (ruler ? 36 : 0),
                        row.LabelY), row.LabelSize, row.Accent);
                MyScreenSpaceText.DrawPixels(Font, row.Fitted, at + new Vector2(row.X, row.Y), row.Scale, row.Colour);
                if (row.Trailing != null)
                    MyScreenSpaceText.DrawPixels(Font, row.Trailing, at + new Vector2(row.TrailingX, row.TrailingY),
                        row.Scale, row.Colour);
            }
            return true;
        }
    }
}
