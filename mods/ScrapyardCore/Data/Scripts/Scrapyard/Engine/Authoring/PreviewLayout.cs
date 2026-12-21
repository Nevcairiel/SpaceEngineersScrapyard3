using System;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    internal sealed class PreviewLabels
    {
        public readonly string Tag, Waiting, Diagnostic;
        private readonly string _hit, _reference, _source, _warning, _frame, _advice, _mode;
        private float _width, _height;
        public readonly string[] Lines = new string[6];
        public string FittedDiagnostic;
        public Vector2 TagSize;
        public float Height;
        private bool _missing, _relative;

        public PreviewLabels(MeasureRole role, string hit, string reference, MeasureResult pair)
        {
            Tag = pair == null ? "[P] Parent" : "[M] Measured";
            Waiting = Tag + " \u00b7 preview unavailable";
            _hit = hit;
            _reference = reference;
            string source = role.Part ? "prefab group" : role.Source == FrameSource.Tracked ? "tracked" :
                role.Source == FrameSource.LiveOverride ? "live as " + LivePiece.Label(role.Key) : "live";
            string count = role.Count + (role.Grids > role.Count ? " of " + role.Grids : "") +
                (role.Count == 1 && role.Grids <= 1 ? " grid" : " grids");
            if (role.Groups > 1) count += " \u00b7 " + role.Groups + " groups";
            _source = (role.Drawing.Box != role.Drawing.MeasuredBox ? "Footprint override \u00b7 " : "") +
                (role.Moving ? "Moving snapshot" : "Snapshot") + " \u00b7 " + count + " \u00b7 " + source;
            if (role.Drawing.Box != role.Drawing.MeasuredBox || role.Moving)
                Diagnostic = Tag + "  " + (role.Drawing.Box != role.Drawing.MeasuredBox ? "Footprint override" : "") +
                    (role.Moving ? " Moving snapshot" : "");
            if (role.Part)
                _warning = "Measure only \u00b7 spawns with " + LivePiece.Label(role.Owner) + " \u00b7 no slot";
            else if (role.Notice == FrameNotice.OtherGroupsRespawn || role.Check?.Groups > 1)
                _warning = "Other groups respawn. Avoid duplicate slots.";
            _frame = role.FrameAdvice;
            _advice = role.Check?.Advice(pair);
            if (pair != null)
            {
                bool ground = pair.Values.Mode == PinMode.Ground;
                _mode = (ground ? "Ground \u00b7 XZ and yaw" : "Fixed") + " \u00b7 " + MeasureText.Reason(pair.Reason) +
                    (ground && !role.RequiresGround ? " \u00b7 pitch/roll reset" : "");
            }
        }

        // Preserve each name's disambiguating suffix, including when both names are long.
        private static string Fit(IPreviewCanvas canvas, string text, float width)
        {
            if (text == null || canvas.Measure(text).X <= width) return text;
            int keep = text.Length;
            if (keep >= 4 && text[keep - 1] == ')' && text[keep - 3] == '(') keep -= 4;
            string end = "\u2026" + text.Substring(keep);
            while (keep > 0)
            {
                keep--;
                if (keep > 0 && char.IsHighSurrogate(text[keep - 1])) continue;
                string result = text.Substring(0, keep) + end;
                if (canvas.Measure(result).X <= width) return result;
            }
            return null;
        }

        public bool Fit(IPreviewCanvas canvas, float width, float height, bool ready, bool relative)
        {
            if (_width == width && _height == height && _missing == !ready && _relative == relative) return true;
            _width = 0;
            TagSize = canvas.Measure(Tag);
            if (!(TagSize.X > 0 && TagSize.X < width && TagSize.Y > 0 && TagSize.Y < 256)) return false;
            Height = TagSize.Y + 3;
            string title = (ready ? Tag : Waiting) + "  ";
            float room = width - canvas.Measure(title).X;
            if (_reference == null) title += Fit(canvas, _hit, room);
            else
            {
                const string link = " > ";
                room = (room - canvas.Measure(link).X) * 0.5f;
                title += Fit(canvas, _hit, room) + link + Fit(canvas, _reference, room);
            }
            FittedDiagnostic = Fit(canvas, Diagnostic, width);
            Lines[0] = Fit(canvas, title, width);
            Lines[1] = Fit(canvas, _source, width);
            Lines[2] = Fit(canvas, _warning, width);
            Lines[3] = Fit(canvas, _frame, width);
            Lines[4] = Fit(canvas, _advice, width);
            Lines[5] = relative && ready ? Fit(canvas, _mode, width) : null;
            _width = width;
            _height = height;
            _missing = !ready;
            _relative = relative;
            return true;
        }
    }

    // Keep details together off the reticle. Project only the short role tags.
    internal sealed class PreviewLayout
    {
        private Vector2 _size, _offset, _first, _firstSize;
        private float _top, _width;
        private RectangleF _alert, _strip, _details;

        public bool Begin(Vector2 size, Vector2 offset, RectangleF alert, RectangleF strip, RectangleF details)
        {
            if (!(size.X >= 320 && size.Y >= 200 && size.X <= 65536 && size.Y <= 65536 &&
                Math.Abs(offset.X) <= 65536 && Math.Abs(offset.Y) <= 65536)) return false;
            _size = size;
            _alert = alert;
            _offset = offset;
            _width = size.X * 0.45f;
            _strip = strip;
            _details = details;
            _top = Math.Max(12, Math.Max(strip.Bottom, details.Bottom) + 8);
            _firstSize = Vector2.Zero;
            return true;
        }

        public bool DrawDetails(IPreviewCanvas canvas, PreviewLabels labels, bool child, bool ready, bool relative)
        {
            if (!labels.Fit(canvas, _width, _size.Y, ready, relative)) return false;
            float left = _size.X - _width - 10;
            // The panel has the confirmed names, but only the local binding knows if a grid is missing.
            bool panel = _details.Width > 0;
            int count = !panel ? labels.Lines.Length : !ready || labels.FittedDiagnostic != null ? 1 : 0;
            for (int i = 0; i < count; i++)
            {
                string line = panel && ready ? labels.FittedDiagnostic : labels.Lines[i];
                if (line == null) continue;
                if (left < _alert.Right && _top < _alert.Bottom && _top + labels.Height > _alert.Y)
                    _top = _alert.Bottom;
                if (_top + labels.Height > _size.Y - 4) continue;
                canvas.Text(child, line, _offset + new Vector2(left, _top));
                _top += labels.Height;
            }
            if (count > 0) _top += 10;
            return ready;
        }

        public void DrawTag(IPreviewCanvas canvas, PreviewLabels labels, bool child,
            Vector3D centre, Vector3D camera, Vector3D forward)
        {
            if (Vector3D.Dot(centre - camera, forward) <= 0) return;
            var p = canvas.Project(centre);
            if (!p.IsValid() || Math.Abs(p.X) > 1 || Math.Abs(p.Y) > 1) return;
            var size = labels.TagSize;
            float x = (float)((1 + p.X) * _size.X - size.X) * 0.5f;
            float y = (float)((1 - p.Y) * _size.Y) * 0.5f - size.Y - 8;
            // Both roles have drawn their text, including any gap for the alert.
            // Keep room for missing-grid notices beneath an equipped panel.
            float left = _size.X - _width - 10;
            float stackBottom = _details.Width > 0 ? Math.Max(_top, _details.Bottom + labels.Height * 2 + 28) : _top;
            if (x + size.X > left - 6 && y < stackBottom) return;
            bool centreColumn = x < _size.X / 2 + 28 && x + size.X > _size.X / 2 - 28;
            if (centreColumn && y < _size.Y / 2 + 28 && y + size.Y > _size.Y / 2 - 28)
                y = _size.Y / 2 - size.Y - 32;
            if (_firstSize.X > 0 && x < _first.X + _firstSize.X + 4 && x + size.X > _first.X - 4 &&
                y < _first.Y + _firstSize.Y + 4 && y + size.Y > _first.Y - 4)
            {
                y = _first.Y - size.Y - 5;
                if (centreColumn && y < _size.Y / 2 + 28 && y + size.Y > _size.Y / 2 - 28)
                    y = _size.Y / 2 - size.Y - 32;
            }
            if (x < 4 || y < 4 || x + size.X > _size.X - 4 || y + size.Y > _size.Y - 4 ||
                x + size.X > left - 6 && y < stackBottom) return;
            // The detail stack still identifies this role while its projected tag is obscured.
            if (x < _alert.Right && x + size.X > _alert.X && y < _alert.Bottom && y + size.Y > _alert.Y) return;
            if (x + size.X > _strip.X && y < _strip.Bottom && y + size.Y > _strip.Y ||
                x + size.X > _details.X && y < _details.Bottom && y + size.Y > _details.Y) return;
            _first = new Vector2(x, y);
            _firstSize = size;
            canvas.Text(child, labels.Tag, _offset + _first);
        }
    }
}
