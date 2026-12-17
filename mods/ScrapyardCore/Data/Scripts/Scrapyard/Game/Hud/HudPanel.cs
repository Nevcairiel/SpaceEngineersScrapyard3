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
        private readonly bool _ruler;
        public readonly PanelLayout Layout;

        public HudPanel(int capacity, bool ruler)
        {
            _ruler = ruler;
            Layout = new PanelLayout(capacity, ruler ? 36 : 0, Measure);
        }

        public static bool Available => MyScreenSpaceText.IsFontAvailable(Font) &&
            MyScreenSpaceSprite.IsMaterialAvailable(Solid);

        private Vector2 Measure(string text, float scale) =>
            MyScreenSpaceText.MeasurePixels(Font, _buffer.Clear().Append(text), scale);

        private static void Bar(float x, float y, float width, float height, Color colour)
        {
            var rect = new Rectangle((int)x, (int)y, (int)width, (int)height);
            MyScreenSpaceSprite.DrawPixels(Solid, rect, null, colour);
        }

        public bool Draw(Vector2 offset, Color accent, float fraction = 0)
        {
            var box = Layout.Bounds;
            if (box.Width <= 0) return false;
            var at = box.Position + offset;
            Bar(at.X, at.Y, box.Width, box.Height, new Color(14, 24, 34, 232));
            if (_ruler)
            {
                Bar(at.X, at.Y, 84, 3, accent);
                float y = at.Y + 8 + Layout.Rows[0].Height / 2;
                Bar(at.X + 14, y + 4, 26, 2, accent);
                for (int j = 0; j < 5; j++)
                {
                    int h = j % 2 == 0 ? 10 : 6;
                    Bar(at.X + 14 + j * 6, y + 4 - h, 2, h, accent);
                }
            }
            if (fraction > 0) Bar(at.X, at.Y + box.Height - 2, Math.Max(1, box.Width * Math.Min(1, fraction)), 2, accent);
            for (int i = 0; i < Layout.Count; i++)
            {
                var row = Layout.Rows[i];
                if (row.Visible && row.Label != null)
                    Bar(at.X, at.Y + row.LabelY, 3, row.Height - 4, row.Accent);
            }
            for (int i = 0; i < Layout.Count; i++)
            {
                var row = Layout.Rows[i];
                if (!row.Visible) continue;
                if (row.Label != null)
                    MyScreenSpaceText.DrawPixels(Font, row.Label, at + new Vector2(PanelLayout.Pad + (_ruler ? 36 : 0),
                        row.LabelY), PanelLayout.LabelScale, row.Accent);
                MyScreenSpaceText.DrawPixels(Font, row.Fitted, at + new Vector2(row.X, row.Y), row.Scale, row.Colour);
            }
            return true;
        }
    }
}
