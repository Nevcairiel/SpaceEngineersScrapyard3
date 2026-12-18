using System;
using System.Globalization;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Schema;
using Scrapyard.Engine.Planning;

namespace Scrapyard.Engine.Authoring
{
    public enum GroundWarning { None, StaticLift, DynamicSink, Burial }

    public static class GroundOffset
    {
        public const int MaxSteps = 8;
        private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

        public static string Number(float value)
        {
            string text = PinXml.Number(value);
            float read;
            if (text != null && ValueParser.Float(text, ContentRules.Number, out read) && read == value) return text;
            // G9 at the single-precision boundary rounds above the content
            // reader's upper limit before its cast. Write the exact integer.
            if (Math.Abs(value) != float.MaxValue) return null;
            text = (value < 0 ? "-" : "") + "340282346638528859811704183484516925440";
            return ValueParser.Float(text, ContentRules.Number, out read) && read == value ? text : null;
        }

        public static string Attribute(float verified)
        {
            string text = Number(verified);
            return text == null ? null : "GroundOffset=\"" + text + "\"";
        }

        // An exact typed trial must survive a round trip, ignoring only
        // redundant decimal zeros and a leading plus. Never accept underflow.
        public static bool TryRead(string text, out float value)
        {
            value = 0;
            if (string.IsNullOrEmpty(text) || text.Length > 64) return false;
            float read;
            if (!ValueParser.Float(text, ContentRules.Number, out read)) return false;
            string canonical = Number(read);
            if (canonical == null) return false;
            int first = text[0] == '-' || text[0] == '+' ? 1 : 0;
            int end = text.Length;
            while (first < end && text[first] == '0') first++;
            if (text.IndexOf('.') >= 0)
            {
                while (end > first && text[end - 1] == '0') end--;
                if (end > first && text[end - 1] == '.') end--;
            }
            string digits = first == end ? "0" : text.Substring(first, end - first);
            if (digits[0] == '.') digits = "0" + digits;
            if (text[0] == '-' && digits != "0") digits = "-" + digits;
            if (digits != canonical) return false;
            value = read == 0 ? 0 : read;
            return true;
        }

        public static bool Step(float start, int steps, bool fine, out float result)
        {
            result = start;
            if (steps == 0 || steps < -MaxSteps || steps > MaxSteps) return false;
            decimal delta = (steps < 0 ? -1 : 1) * (fine ? 0.01m : 0.25m);
            float current = start;
            for (int i = 0; i < Math.Abs(steps); i++)
            {
                string text = Number(current);
                decimal exact;
                // Decimal.TryParse can silently round a tiny nonzero tail.
                // Beyond this magnitude even a quarter cannot be represented.
                if (Math.Abs(current) > 4194304 || text == null ||
                    !decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                        Culture, out exact) || exact.ToString(Culture) != text) return false;
                decimal next = exact + delta;
                float stored;
                if (next - exact != delta || !ValueParser.Float(next.ToString(Culture), ContentRules.Number, out stored) ||
                    Math.Abs((double)stored - current - (double)delta) > 0.0001 || Number(stored) == null) return false;
                current = stored == 0 ? 0 : stored;
            }
            result = current;
            return true;
        }

        public static GroundWarning Warning(Standing standing, float offset)
        {
            if (standing.Limit == StandingLimit.StaticLift && offset > 0) return GroundWarning.StaticLift;
            if (standing.Limit == StandingLimit.DynamicSink && offset < 0) return GroundWarning.DynamicSink;
            if (standing.Limit == StandingLimit.Burial && offset < 0) return GroundWarning.Burial;
            return GroundWarning.None;
        }
    }
}
