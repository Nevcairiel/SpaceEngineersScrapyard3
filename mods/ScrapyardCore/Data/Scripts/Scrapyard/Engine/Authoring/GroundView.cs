using System;
using System.Globalization;
using Scrapyard.Engine.Hud;
using Scrapyard.Engine.Planning;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    public interface IGroundCanvas
    {
        double Near { get; }
        void Edge(GroundEdge edge);
        Vector3D Project(Vector3D world);
        Vector2 Measure(string text);
        void Label(string text, Vector2 at, Color colour);
        void Stroke(Vector2 start, Vector2 end, int width, Color colour);
    }

    // Projection returns normalized device coordinates. Reserve space in
    // viewport pixels, adding the window origin exactly once at submission.
    public sealed class GroundView
    {
        private readonly RectangleF[] _occupied = new RectangleF[3 + 2 * (WheelSurvey.Limit + 3) + WheelSurvey.Limit];
        private int _count, _points;
        private Vector2 _size, _offset;
        private Vector3D _eye, _forward;
        private IGroundCanvas _canvas;
        private double _near;
        private readonly Vector3D[] _corners = new Vector3D[12];
        private string _low, _high;
        private StandingTrace _trace;

        public void Draw(IGroundCanvas canvas, GroundDraft draft, Vector2 size, Vector2 offset,
            Vector3D eye, Vector3D forward, RectangleF alert, RectangleF strip, RectangleF details)
        {
            if (!draft.Visible || draft.NeedsRefresh || !PiecePose.Unit(forward) || !eye.IsValid() ||
                !(size.X >= 320 && size.Y >= 200 && size.X <= 65536 && size.Y <= 65536 &&
                Math.Abs(offset.X) <= 65536 && Math.Abs(offset.Y) <= 65536)) return;
            _near = canvas.Near;
            if (!(_near > 0 && _near < double.MaxValue)) return;
            _canvas = canvas;
            _size = size;
            _offset = offset;
            _eye = eye;
            _forward = forward;
            _occupied[0] = alert;
            _occupied[1] = strip;
            _occupied[2] = details;
            _count = 3;

            var reply = draft.Snapshot;
            var standing = draft.View.Standing;
            var envelope = draft.Envelope;
            if (envelope != null)
                Outline(envelope, reply.Anchor.Box, standing, reply.Trace.Up);

            var trace = reply.Trace;
            if (trace != _trace)
            {
                _trace = trace;
                _low = Height(trace.Low == trace.High ? "Low/high " : "Low ", standing.Low);
                _high = Height("High ", standing.High);
            }
            // Reserve all priority points before any label can cover another
            // wheel or extremum. Omit an optional dot under a priority mark.
            for (int i = 0; i < WheelSurvey.Limit; i++)
            {
                var hit = draft.Marker(i)?.Hit;
                if (hit.HasValue) Reserve(hit.Value.Point);
            }
            var obstruction = draft.View.Obstruction;
            if (trace.Count > 0)
            {
                if (obstruction.HasValue) Reserve(obstruction.Value);
                Reserve(trace.Points[trace.Low]);
                if (trace.High != trace.Low) Reserve(trace.Points[trace.High]);
            }
            _points = _count;
            if (trace.Count > 0)
            {
                if (obstruction.HasValue) Dot(obstruction.Value, "Small grid", true);
                Dot(trace.Points[trace.Low], _low);
                if (trace.High != trace.Low) Dot(trace.Points[trace.High], _high);
            }
            for (int i = 0; i < WheelSurvey.Limit; i++)
            {
                var hit = draft.Marker(i)?.Hit;
                if (hit.HasValue) Leader(hit.Value);
            }
            for (int i = 0; i < trace.Count; i++)
                if (i != trace.Low && i != trace.High) Dot(trace.Points[i], null);
        }

        private static string Height(string prefix, double metres)
        {
            return prefix + metres.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) + " m";
        }

        private bool Project(Vector3D point, out Vector2 pixel)
        {
            pixel = Vector2.Zero;
            return Vector3D.Dot(point - _eye, _forward) >= _near && Pixel(point, out pixel);
        }

        private bool Pixel(Vector3D point, out Vector2 pixel)
        {
            pixel = Vector2.Zero;
            var p = _canvas.Project(point);
            if (!p.IsValid() || Math.Abs(p.X) > 1e8 || Math.Abs(p.Y) > 1e8) return false;
            pixel = new Vector2((float)((1 + p.X) * _size.X * .5), (float)((1 - p.Y) * _size.Y * .5));
            return true;
        }

        private static bool Clip(double start, double delta, double extent, ref double from, ref double to)
        {
            if (delta == 0) return start >= 0 && start <= extent;
            double a = -start / delta, b = (extent - start) / delta;
            from = Math.Max(from, Math.Min(a, b));
            to = Math.Min(to, Math.Max(a, b));
            return from < to;
        }

        private void Outline(GroundEnvelope envelope, BoundingBox box, Standing standing, Vector3D up)
        {
            for (int i = 0; i < 8; i++) _corners[i] = envelope.Corner(i);
            bool predict = standing.Code == StandingFailure.None || standing.Code == StandingFailure.SmallGrid;
            bool guides = predict && envelope.Correspond(box, standing.World, up);
            if (predict)
                for (int i = 0; i < 4; i++) _corners[8 + i] = GroundEnvelope.Predicted(box, standing.World, i);
            for (int i = 0; i < 4; i++)
            {
                int next = (i + 1) % 4;
                Segment(_corners[i], _corners[next], GroundLine.Bottom);
                Segment(_corners[i + 4], _corners[next + 4], GroundLine.Frame);
                Segment(_corners[i], _corners[i + 4], GroundLine.Frame);
                if (!predict) continue;
                var bottom = _corners[i + 8];
                Segment(bottom, _corners[next + 8], GroundLine.Prediction);
                if (guides)
                {
                    double rise = Vector3D.Dot(_corners[i] - bottom, up);
                    if (Math.Abs(rise) > 1e-6) Segment(bottom, bottom + up * rise, GroundLine.Guide);
                }
            }
        }

        private void Segment(Vector3D a, Vector3D b, GroundLine kind)
        {
            if (!a.IsValid() || !b.IsValid()) return;
            double da = Vector3D.Dot(a - _eye, _forward), db = Vector3D.Dot(b - _eye, _forward);
            if (da < _near && db < _near) return;
            if (da < _near)
            {
                a += (b - a) * ((_near - da) / (db - da));
                da = _near;
            }
            else if (db < _near)
            {
                b += (a - b) * ((_near - db) / (da - db));
                db = _near;
            }
            Vector2 start, end;
            if (!Pixel(a, out start) || !Pixel(b, out end)) return;
            var delta = end - start;
            double from = 0, to = 1;
            if (!Clip(start.X, delta.X, _size.X, ref from, ref to) ||
                !Clip(start.Y, delta.Y, _size.Y, ref from, ref to)) return;
            var edge = new GroundEdge { Kind = kind, Start = a, End = b, A = start, B = end,
                StartDepth = da, EndDepth = db };
            Cut(ref edge, from, to, 0);
        }

        private static double Fraction(ref GroundEdge line, double s)
        {
            return s * line.StartDepth / ((1 - s) * line.EndDepth + s * line.StartDepth);
        }

        // All cuts use the original projected segment. Convert the surviving
        // endpoints back to world fractions only once, after all three panels.
        private void Cut(ref GroundEdge line, double from, double to, int first)
        {
            double x = line.A.X, y = line.A.Y, dx = line.B.X - x, dy = line.B.Y - y;
            for (int i = first; i < 3; i++)
            {
                var r = _occupied[i];
                double a = from, b = to;
                if (r.Width <= 0 || !Clip(x - r.X + 3, dx, r.Width + 6, ref a, ref b) ||
                    !Clip(y - r.Y + 3, dy, r.Height + 6, ref a, ref b)) continue;
                if (a > from) Cut(ref line, from, a, i + 1);
                if (b < to) Cut(ref line, b, to, i + 1);
                return;
            }
            var part = line;
            part.A = _offset + new Vector2((float)(x + dx * from), (float)(y + dy * from));
            part.B = _offset + new Vector2((float)(x + dx * to), (float)(y + dy * to));
            if ((part.B - part.A).LengthSquared() < .01f) return;
            double t = Fraction(ref line, from), u = Fraction(ref line, to);
            var extent = line.End - line.Start;
            part.Start = line.Start + extent * t;
            part.End = line.Start + extent * u;
            part.StartDepth = line.StartDepth + (line.EndDepth - line.StartDepth) * t;
            part.EndDepth = line.StartDepth + (line.EndDepth - line.StartDepth) * u;
            _canvas.Edge(part);
        }

        private bool Free(RectangleF rect, int count, Vector2? endpoint = null)
        {
            if (rect.X < 2 || rect.Y < 2 || rect.Right > _size.X - 2 || rect.Bottom > _size.Y - 2) return false;
            for (int i = 0; i < count; i++)
            {
                var r = _occupied[i];
                // A mark touching the outlined endpoint blocks every
                // route. Allow that shared space only for point marks,
                // never for captions, other leaders or HUD panels.
                if (endpoint.HasValue && i >= 3 && i < _points &&
                    endpoint.Value.X > r.X - 4 && endpoint.Value.X < r.Right + 4 &&
                    endpoint.Value.Y > r.Y - 4 && endpoint.Value.Y < r.Bottom + 4) continue;
                if (r.Width > 0 && rect.X < r.Right + 2 && rect.Right > r.X - 2 &&
                    rect.Y < r.Bottom + 2 && rect.Bottom > r.Y - 2) return false;
            }
            return true;
        }

        private static RectangleF Around(Vector2 p) => new RectangleF(p.X - 5, p.Y - 5, 10, 10);

        private void Reserve(Vector3D world)
        {
            Vector2 p;
            if (Project(world, out p) && Free(Around(p), 3)) _occupied[_count++] = Around(p);
        }

        private void Dot(Vector3D point, string label, bool obstruction = false)
        {
            Vector2 p;
            if (!Project(point, out p) || !Free(Around(p), label == null ? _count : 3)) return;
            int width = label == null ? 4 : 8;
            var side = new Vector2(width * .5f, 0);
            var colour = obstruction ? OverlayColours.Red : OverlayColours.Amber;
            _canvas.Stroke(_offset + p - side, _offset + p + side, width, colour);
            if (label != null) Caption(p, label, colour, false);
        }

        private void Leader(SurfaceHit hit)
        {
            Vector2 p;
            if (!Project(hit.Point, out p) || !Free(Around(p), 3)) return;
            var colour = hit.Kind == SurfaceKind.Grid ? OverlayColours.Cyan : MeterColours.Copy;
            Caption(p, hit.Kind == SurfaceKind.Grid ? "Grid" : "Terrain", colour, true);
        }

        private void Caption(Vector2 p, string label, Color colour, bool wheel)
        {
            var size = _canvas.Measure(label);
            if (!size.IsValid() || size.X <= 0 || size.Y <= 0) return;
            // Keep the tick even if a crowded view has no room for its label.
            Vector2? fallback = null;
            for (int i = 0; i < 4; i++)
            {
                int side = (i & 1) == 0 ? 1 : -1;
                var end = p + new Vector2(side * (wheel ? 23 : 5), (i < 2 ? -1 : 1) * 18);
                var rect = new RectangleF(end.X + (side > 0 ? 5 : -size.X - 5), end.Y - size.Y / 2,
                    size.X + 1, size.Y + 1);
                if (wheel)
                {
                    var path = Path(p, end);
                    if (!Free(path, _count, p)) continue;
                    if (!fallback.HasValue) fallback = end;
                }
                if (!Free(rect, _count)) continue;
                if (wheel) Tick(p, end, colour);
                _occupied[_count++] = rect;
                _canvas.Label(label, _offset + new Vector2(rect.X, rect.Y), colour);
                return;
            }
            if (fallback.HasValue) Tick(p, fallback.Value, colour);
        }

        private static RectangleF Path(Vector2 p, Vector2 end) =>
            new RectangleF(Math.Min(p.X, end.X) - 2, Math.Min(p.Y, end.Y - 9), Math.Abs(end.X - p.X) + 4, 27);

        private void Tick(Vector2 p, Vector2 end, Color colour)
        {
            _occupied[_count++] = Path(p, end);
            _canvas.Stroke(_offset + end, _offset + p, 2, colour);
            var tick = new Vector2(0, 7);
            _canvas.Stroke(_offset + end - tick, _offset + end + tick, 3, colour);
        }
    }
}
