using System;
using VRageMath;

namespace Scrapyard.Engine.Hud
{
    // All coordinates here are relative to the camera viewport.
    public sealed class PanelLayout
    {
        public struct Row
        {
            public string Label, Text, Fitted, ColumnSample, Trailing;
            public float LabelSize => Right ? Scale : LabelScale;
            public Color Accent, Colour;
            public Color? Bar;
            public float BarY, BarHeight;
            internal bool ContinuesBar;
            public float Scale, Y, X, LabelY, Height, TrailingX, TrailingY;
            public bool Optional, Right, Visible;
            public int Suffix;
        }

        public const int Pad = 14;
        public const float LabelScale = .68f;
        public readonly Row[] Rows;
        public int Count { get; private set; }
        public RectangleF Bounds { get; private set; }
        public int Revision { get; private set; }
        private bool _valid, _overflow;
        private Vector2 _viewport, _sample;
        private RectangleF _reserved;
        private float _top, _width;
        private readonly Func<string, float, Vector2> _measure;
        private readonly int _indent;

        public PanelLayout(int capacity, int indent, Func<string, float, Vector2> measure)
        {
            Rows = new Row[capacity];
            _indent = indent;
            _measure = measure;
        }

        public void Invalidate()
        {
            _valid = false;
            Bounds = default(RectangleF);
        }

        public void Clear()
        {
            Invalidate();
            Array.Clear(Rows, 0, Count);
            Count = 0;
            _overflow = false;
        }

        public void Add(string label, Color accent, string text, Color colour, float scale,
            bool optional = false, int suffix = -1, bool right = false, string columnSample = null,
            Color? bar = null, bool continuesBar = false, string trailing = null)
        {
            Invalidate();
            if (Count == Rows.Length)
            {
                if (optional) return;
                // Later warnings take precedence over the last optional detail.
                int drop = Count - 1;
                while (drop >= 0 && !Rows[drop].Optional) drop--;
                if (drop < 0) { _overflow = true; return; }
                for (int i = drop + 1; i < Count; i++) Rows[i - 1] = Rows[i];
                Count--;
            }
            Rows[Count++] = new Row { Label = Literal(label), Accent = accent, Bar = bar, ContinuesBar = continuesBar, Text = Literal(text),
                Colour = colour, Scale = scale, Optional = optional, Suffix = suffix, Right = right, ColumnSample = columnSample,
                Trailing = Literal(trailing) };
        }

        public void Message(string text, Color colour, float scale = .68f, bool continued = false, int suffix = -1)
        {
            Add(null, colour, text, colour, scale, suffix: suffix,
                bar: continued ? (Color?)null : colour, continuesBar: continued);
        }

        private static string Literal(string value)
        {
            if (value == null) return null;
            char[] chars = null;
            for (int i = 0; i < value.Length; i++)
                if (char.IsControl(value[i]) || value[i] == '\u2028' || value[i] == '\u2029')
                {
                    if (chars == null) chars = value.ToCharArray();
                    chars[i] = ' ';
                }
            return chars == null ? value : new string(chars);
        }

        private static bool Good(Vector2 size) =>
            size.X > 0 && size.Y > 0 && size.X <= 65536 && size.Y <= 65536;

        private bool Fit(ref Row row, float width, float column)
        {
            if (string.IsNullOrEmpty(row.Text) || !(row.Scale > 0 && row.Scale <= 4)) return false;
            var label = row.Label == null ? Vector2.Zero : _measure(row.Label, row.LabelSize);
            if (row.Right) column = label.X;
            if (row.Label != null && (!Good(label) || label.X > column)) return false;
            float start = Pad + _indent + (row.Label == null ? 0 : column + 14);
            var trailing = row.Trailing == null ? Vector2.Zero : _measure(row.Trailing, row.Scale);
            if (row.Trailing != null && (!Good(trailing) || row.Right)) return false;
            row.TrailingX = width - Pad - trailing.X;
            float room = row.TrailingX - start - (row.Trailing == null ? 0 : 14);
            if (room <= 0) return false;
            row.Fitted = row.Text;
            var extent = _measure(row.Text, row.Scale);
            if (!Good(extent)) return false;
            if (extent.X > room)
            {
                if (row.Suffix < 0 || row.Suffix >= row.Text.Length) return false;
                int end = row.Text.Length - row.Suffix;
                if (end < row.Text.Length && char.IsLowSurrogate(row.Text[end]) && char.IsHighSurrogate(row.Text[end - 1]))
                    end--;
                string tail = "\u2026" + row.Text.Substring(end);
                do
                {
                    if (--end <= 0) return false;
                    if (char.IsHighSurrogate(row.Text[end - 1])) continue;
                    row.Fitted = row.Text.Substring(0, end) + tail;
                    extent = _measure(row.Fitted, row.Scale);
                    if (!Good(extent)) return false;
                } while (extent.X > room);
            }
            row.X = row.Right ? width - Pad - extent.X : start;
            row.Height = (float)Math.Ceiling(Math.Max(trailing.Y, Math.Max(label.Y, extent.Y))) + 4;
            row.TrailingY = (row.Height - trailing.Y) / 2;
            row.LabelY = (row.Height - label.Y) / 2;
            row.Y = (row.Height - extent.Y) / 2;
            return true;
        }

        public bool Prepare(Vector2 viewport, float top, float width, RectangleF reserved)
        {
            if (Count == 0 || _overflow) return false;
            var sample = _measure("Mg012", LabelScale);
            if (_valid && _viewport == viewport && _top == top && _width == width &&
                _reserved.Equals(reserved) && _sample == sample) return true;
            Invalidate();
            if (!Good(viewport) || !Good(sample) || !(top >= 16 && top < viewport.Y) ||
                !(width >= 128 && width <= viewport.X - 32)) return false;
            float left = viewport.X - 16 - width;
            float bottom = viewport.Y * .76f;
            if (left < viewport.X / 2 + 40) bottom = Math.Min(bottom, viewport.Y / 2 - 40);
            if (reserved.Width > 0 && reserved.Height > 0 && reserved.Right > left &&
                reserved.X < left + width && reserved.Bottom > top)
                bottom = Math.Min(bottom, reserved.Y - 4);
            float column = 0;
            for (int i = 0; i < Count; i++)
                if (Rows[i].Label != null && !Rows[i].Right)
                {
                    var extent = _measure(Rows[i].Label, LabelScale);
                    if (Rows[i].ColumnSample != null)
                        extent.X = Math.Max(extent.X, _measure(Rows[i].ColumnSample, LabelScale).X);
                    if (Rows[i].Optional && (!Good(extent) || extent.X > width / 3)) continue;
                    column = Math.Max(column, extent.X);
                }
            float height = 16;
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < Count; i++)
                {
                    if (Rows[i].Optional != (pass == 1)) continue;
                    Rows[i].Visible = Fit(ref Rows[i], width, column) &&
                        top + height + Rows[i].Height <= bottom;
                    if (Rows[i].Visible) height += Rows[i].Height;
                    else if (!Rows[i].Optional) return false;
                }
            if (height == 16) return false;
            float y = 8;
            int bar = -1;
            for (int i = 0; i < Count; i++)
            {
                if (!Rows[i].Visible) continue;
                // A wrapped message owns one bar, including the space between lines.
                // Separate messages keep their gap even when their colours match.
                if (!Rows[i].ContinuesBar) bar = Rows[i].Bar.HasValue ? i : -1;
                if (bar == i) Rows[i].BarY = y + 2;
                Rows[i].Y += y;
                Rows[i].LabelY += y;
                Rows[i].TrailingY += y;
                y += Rows[i].Height;
                if (bar >= 0) Rows[bar].BarHeight = y - 2 - Rows[bar].BarY;
            }
            _viewport = viewport;
            _top = top;
            _width = width;
            _reserved = reserved;
            _sample = sample;
            Bounds = new RectangleF(left, top, width, height);
            Revision++;
            return _valid = true;
        }
    }
}
