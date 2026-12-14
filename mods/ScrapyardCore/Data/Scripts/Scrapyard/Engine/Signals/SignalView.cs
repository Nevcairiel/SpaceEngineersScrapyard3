using System;
using System.Globalization;
using VRageMath;

namespace Scrapyard.Engine.Signals
{
    /// <summary>A live body is required. The active camera determines visibility and displayed distance.</summary>
    public struct SignalFrame
    {
        public Vector3D Body, Camera, Forward, Right, Up;
        public Vector2 Offset, Size;

        public bool Valid
        {
            get
            {
                return Body.IsValid() && Camera.IsValid() && Forward.IsValid() && Forward.LengthSquared() > 0
                    && Right.IsValid() && Up.IsValid() && Right.LengthSquared() > 0 && Up.LengthSquared() > 0
                    && Size.IsValid() && Offset.IsValid() && Size.X >= 64 && Size.Y >= 64
                    && Math.Abs((double)Offset.X) + Size.X < int.MaxValue - 32
                    && Math.Abs((double)Offset.Y) + Size.Y < int.MaxValue - 32;
            }
        }
    }

    /// <summary>A dot or an edge indicator. Angles are clockwise from screen right.</summary>
    public struct SignalGlyph
    {
        public int X, Y, Colour;
        public string Label, Distance;
        public float NameOpacity;
        public float? Angle;

        public float DistanceScale
        {
            get { return 0.5f + 0.2f * NameOpacity; }
        }

        /// <summary>Keep the distance and its shadow inside the viewport, above a bottom-edge marker.</summary>
        public Vector2 DistancePosition(Vector2 offset, Vector2 size, Vector2 textSize)
        {
            float margin = Math.Min(size.X / 2, textSize.X / 2 + 3);
            float x = Math.Max(offset.X + margin, Math.Min(X, offset.X + size.X - margin));
            float y = Y + 12;
            if (y + textSize.Y + 3 > offset.Y + size.Y)
                y = Y - 12 - textSize.Y;
            return new Vector2(x, Math.Max(offset.Y, y));
        }
    }

    /// <summary>One client's simulation clock and cached text. A new set does not start a new pulse.</summary>
    public sealed class SignalView
    {
        private struct Caption
        {
            public string Text;
            public double Value;
            public bool Kilometres;
        }

        private long? _start;
        private long _revision;
        private Caption[] _captions;

        /// <summary>Supply a null frame when the local body or camera is unavailable.</summary>
        public void Draw(long tick, int hud, SignalFrame? frame, SignalDisplay display, SignalMarker[] markers,
            Func<Vector3D, Vector3D> project, Action<SignalGlyph> draw, long revision = 0)
        {
            if (_revision != revision)
            {
                _revision = revision;
                _start = null;
                _captions = null;
            }
            if (markers == null || markers.Length == 0)
            {
                _captions = null;
                return;
            }
            if (_captions != null && _captions.Length != markers.Length)
                _captions = null;
            if (!frame.HasValue || !frame.Value.Valid || !display.Valid)
                return;

            long phase = (tick - (_start ?? tick)) % (60L * display.IntervalSeconds);
            if ((hud != 1 && hud != 2) || phase >= 60L * display.VisibleSeconds)
                return;

            SignalFrame view = frame.Value;
            double rangeSquared = display.Range * display.Range;
            for (int i = 0; i < markers.Length; i++)
            {
                SignalMarker marker = markers[i];
                double distanceSquared = Vector3D.DistanceSquared(view.Camera, marker.Centre);
                if (!(distanceSquared <= rangeSquared))
                    continue;

                SignalGlyph glyph;
                if (!Locate(view, marker.Centre, project, out glyph))
                    continue;
                // A hidden HUD or a set outside camera range cannot consume the first pulse.
                if (!_start.HasValue) _start = tick;
                if (_captions == null)
                    _captions = new Caption[markers.Length];
                glyph.Colour = marker.Colour;
                glyph.Label = glyph.NameOpacity > 0 ? marker.Label : null;
                glyph.Distance = Text(ref _captions[i], Math.Sqrt(distanceSquared));
                draw(glyph);
            }
        }

        private static bool Locate(SignalFrame view, Vector3D centre, Func<Vector3D, Vector3D> project, out SignalGlyph glyph)
        {
            glyph = new SignalGlyph();
            Vector3D delta = centre - view.Camera;
            if (!delta.IsValid() || delta == Vector3D.Zero)
                return false;
            double halfWidth = view.Size.X * 0.5, halfHeight = view.Size.Y * 0.5;
            double dx, dy;
            double depth = Vector3D.Dot(delta, view.Forward);
            if (depth > 0)
            {
                Vector3D point = project(centre);
                if (!point.IsValid())
                    return false;
                dx = point.X * halfWidth;
                dy = -point.Y * halfHeight;
            }
            else
            {
                // Perspective division would mirror points behind us and is undefined on the camera plane.
                dx = Vector3D.Dot(delta, view.Right);
                dy = -Vector3D.Dot(delta, view.Up);
                if (Math.Abs(dx) + Math.Abs(dy) <= -depth * 1e-8)
                    dx = 1;
            }
            if (double.IsInfinity(dx) || double.IsInfinity(dy) || double.IsNaN(dx) || double.IsNaN(dy))
                return false;

            if (depth <= 0 || Math.Abs(dx) > halfWidth - 8 || Math.Abs(dy) > halfHeight - 8)
            {
                const double inset = 24;
                double ratio = Math.Max(Math.Abs(dx) / (halfWidth - inset), Math.Abs(dy) / (halfHeight - inset));
                if (!(ratio > 0))
                    return false;
                glyph.Angle = (float)Math.Atan2(dy, dx);
                dx /= ratio;
                dy /= ratio;
            }
            else
            {
                double radius = Math.Sqrt(dx * dx + dy * dy) / view.Size.X;
                double fade = Math.Min(1, Math.Max(0, (0.15 - radius) / 0.12));
                glyph.NameOpacity = (float)(fade * fade);
            }
            glyph.X = (int)Math.Round(view.Offset.X + halfWidth + dx);
            glyph.Y = (int)Math.Round(view.Offset.Y + halfHeight + dy);
            return true;
        }

        private static string Text(ref Caption caption, double metres)
        {
            bool km = metres >= 1000;
            double value = Math.Round(km ? metres / 1000 : metres, 1, MidpointRounding.AwayFromZero);
            if (caption.Text == null || caption.Kilometres != km || caption.Value != value)
            {
                caption.Kilometres = km;
                caption.Value = value;
                caption.Text = value.ToString("0.#", CultureInfo.InvariantCulture) + (km ? " km" : " m");
            }
            return caption.Text;
        }
    }
}
