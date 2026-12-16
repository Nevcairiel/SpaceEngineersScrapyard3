using System;
using System.Text;

namespace Scrapyard.Engine.Reports
{
    // Bound the text while composing it. A failure is never a partial report.
    public sealed class ReportText
    {
        public const int Limit = ReportWire.Payload * ReportWire.MaxParts;
        private readonly StringBuilder _text = new StringBuilder();
        private int _size;
        public bool Full { get; private set; }

        public void Line(string value = "")
        {
            if (Full) return;
            if (value.Length >= Limit - _size) { Full = true; return; }
            Append(Safe(value));
        }

        // A validated source filename may contain punctuation and Unicode folder
        // names. Check the surrounding prose separately, never trust the whole row.
        internal void FileLine(string prefix, string file, string suffix = "")
        {
            if (Full) return;
            if ((long)prefix.Length + (file?.Length ?? 0) + suffix.Length >= Limit - _size) { Full = true; return; }
            Append(Safe(prefix) + File(file) + Safe(suffix));
        }

        private void Append(string value)
        {
            _size += Encoding.UTF8.GetByteCount(value) + 1;
            if (_size > Limit) { Full = true; return; }
            _text.Append(value).Append('\n');
        }

        public override string ToString() => Full ? null : _text.ToString();

        // Scan once. A slash inside Mod/Id or Scrapyard/File.xml is valid,
        // as is the /sy command in a hint. Withhold rooted and traversing paths.
        private static bool Hidden(char c)
        {
            return char.IsControl(c) || c == '\u061c' || c == '\ufeff' ||
                c >= '\u200b' && c <= '\u200f' || c >= '\u2028' && c <= '\u202e' ||
                c >= '\u2060' && c <= '\u206f';
        }

        private static bool UnsafeSlash(string value, int i)
        {
            if (i > 0)
            {
                char previous = value[i - 1];
                if (previous == '/' || previous == ':' || previous == '.') return true;
                // Mod IDs use ASCII letters, digits, hyphens and underscores.
                // A glyph that only looks blank cannot stand in for one of them.
                if (previous >= 'a' && previous <= 'z' || previous >= 'A' && previous <= 'Z' ||
                    previous >= '0' && previous <= '9' || previous == '_' || previous == '-') return false;
            }
            return !(i + 2 < value.Length && value[i + 1] == 's' && value[i + 2] == 'y' &&
                (i + 3 == value.Length || char.IsWhiteSpace(value[i + 3])));
        }

        public static string File(string value)
        {
            if (string.IsNullOrEmpty(value)) return "(none)";
            if (Content.ContentFileReader.LeavesTheMod(value)) return "[path withheld]";
            var path = new StringBuilder();
            foreach (string part in value.Split('/', '\\'))
            {
                if (part.Length == 0 || part == ".") continue;
                if (part.Trim().Length != part.Length || part[part.Length - 1] == '.') return "[path withheld]";
                foreach (char c in part)
                {
                    if (Hidden(c) || "<>\"|?*".IndexOf(c) >= 0 ||
                        c == '\u00ad' || c == '\u034f' || c == '\u115f' || c == '\u1160' || c == '\u180e' ||
                        c == '\u3164' || c == '\uffa0' || c >= '\udb40' && c <= '\udb43')
                        return "[path withheld]";
                }
                if (path.Length > 0) path.Append('/');
                path.Append(part);
            }
            return path.ToString();
        }

        public static string Safe(string value)
        {
            if (value == null) return "(none)";
            char[] clean = null;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '\\' || c == '/' && UnsafeSlash(value, i) ||
                    c == '.' && i == value.Length - 1 && i > 0 && value[i - 1] == '.')
                    return "[path withheld]";
                if (Hidden(c) && c != '\u200c' && c != '\u200d')
                {
                    if (clean == null) clean = value.ToCharArray();
                    clean[i] = ' ';
                }
            }
            return clean == null ? value : new string(clean);
        }
    }

    public sealed class ReportResult
    {
        public static readonly ReportResult EmptyErrors = new ReportResult(null, null);
        public readonly string Text, Error;

        private ReportResult(string text, string error)
        {
            Text = text;
            Error = error;
        }

        public static ReportResult Done(ReportText report)
        {
            return report.Full ? Problem("Report exceeds 240 KiB. Check the server log or narrow the request.")
                : new ReportResult(report.ToString(), null);
        }

        public static ReportResult Problem(string message) => new ReportResult(null, ReportText.Safe(message));
    }
}
