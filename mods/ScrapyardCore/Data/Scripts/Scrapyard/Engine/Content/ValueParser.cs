using System.Collections.Generic;
using System.Globalization;
using Scrapyard.Engine.Content.Schema;
using Scrapyard.Engine.Content.Xml;
using VRageMath;

namespace Scrapyard.Engine.Content
{
    /// <summary>Pure scalar syntax and the geometry checks that need several components together.</summary>
    public static class ValueParser
    {
        internal static bool Float(string text, ValueRule rule, out float value)
        {
            double number;
            value = 0;
            if (!Number(text, out number) || number < (rule.Minimum ?? float.MinValue)
                || number > (rule.Maximum ?? float.MaxValue)) return false;
            value = (float)number;
            return true;
        }

        // Numbers with one or more spaces between them, and none around them.
        internal static bool Floats(string text, ValueRule rule, out List<float> values)
        {
            values = null;
            if (text.Length == 0 || text[0] == ' ' || text[text.Length - 1] == ' ')
                return false;

            var read = new List<float>();
            foreach (string part in text.Split(' '))
            {
                float value;
                if (part.Length == 0)
                    continue;
                if (!Float(part, rule, out value))
                    return false;
                read.Add(value);
            }

            values = read;
            return true;
        }

        internal static bool Count(string text, out IntRange value, out string reason)
        {
            if (!HasSpace(text)) return IntRange.TryParse(text, out value, out reason);
            value = default(IntRange);
            reason = null;
            return false;
        }

        internal static bool Distance(string text, out FloatRange value, out string reason)
        {
            if (!HasSpace(text)) return FloatRange.TryParse(text, out value, out reason);
            value = default(FloatRange);
            reason = null;
            return false;
        }

        // Callers decide when a conditional vector is needed. Once requested it must be complete.
        public static bool Vector(VectorRule shape, VectorXml xml, string name, Where at, ContentLog log, out Vector3 value, bool onGround = false)
        {
            value = Vector3.Zero;
            if (xml == null && shape.Use == Presence.Optional) return true;
            bool heightOptional = shape.Height == Presence.Optional || (shape.Height == Presence.Conditional && onGround);
            // The name may carry a prefix saying where the element is, such as "slot 2: <Pinned> Offset".
            int split = name.LastIndexOf(' ') + 1;
            string element = name.Substring(0, split) + "<" + name.Substring(split) + "> is ";
            double x = 0;
            double y = 0;
            double z = 0;
            bool noHeight = heightOptional && xml != null && xml.y == null;
            if (xml == null || !Number(xml.x, out x) || (!noHeight && !Number(xml.y, out y)) || !Number(xml.z, out z))
            {
                string written = xml == null
                    ? "missing"
                    : Written("x", xml.x) + (noHeight ? "" : " " + Written("y", xml.y)) + " " + Written("z", xml.z);
                log.Error(at, element + written + ": expected "
                    + (heightOptional ? "x and z, and optionally y" : "x, y and z") + ", each a number");
                return false;
            }

            value = new Vector3((float)x, (float)y, (float)z);
            if (float.IsInfinity(value.X) || float.IsInfinity(value.Y) || float.IsInfinity(value.Z))
            {
                log.Error(at, element + "x=\"" + xml.x + "\" y=\"" + xml.y + "\" z=\"" + xml.z
                    + "\": a number is too large");
                value = Vector3.Zero;
                return false;
            }
            return true;
        }

        /// <summary>
        /// The ids of a comma-separated list. Null for an absent attribute, an empty list for
        /// an empty one ("none here").
        /// </summary>
        public static List<string> IdList(string text)
        {
            if (text == null)
                return null;

            var ids = new List<string>();
            foreach (string part in text.Split(','))
            {
                string id = part.Trim();
                if (id.Length > 0)
                    ids.Add(id);
            }
            return ids;
        }

        public static bool IsReference(string text)
        {
            if (text == null)
                return false;

            int slash = text.IndexOf(ContentIds.Separator);
            return slash < 0 ? IsId(text) : IsId(text.Substring(0, slash)) && IsId(text.Substring(slash + 1));
        }

        /// <summary>An id as an author may write it: not empty, no '/' or ',', no spaces around it.</summary>
        public static bool IsId(string text)
        {
            return !string.IsNullOrEmpty(text) && text.Trim() == text && text.IndexOf('/') < 0 && text.IndexOf(',') < 0;
        }

        /// <summary>
        /// Up and Forward can be omitted together. If supplied, both are nonzero and at a right angle. Lengths
        /// slightly off 1 are normalised without a message.
        /// </summary>
        /// <param name="which">Said before each message, such as "slot 2: &lt;Pinned&gt; ".</param>
        public static bool Directions(VectorXml upXml, VectorXml forwardXml, Where at, ContentLog log, out Vector3? vertical, out Vector3? facing, string which = "")
        {
            vertical = facing = null;
            if (upXml == null && forwardXml == null) return true;
            if (upXml == null || forwardXml == null)
            {
                log.Error(at, which + "<Up> and <Forward> go together; only <" + (upXml == null ? "Forward" : "Up") + "> is given");
                return false;
            }

            Vector3 up, forward;
            bool ok = Vector(ContentRules.Direction, upXml, which + "Up", at, log, out up);
            ok &= Vector(ContentRules.Direction, forwardXml, which + "Forward", at, log, out forward);
            if (!ok)
                return false;

            if (up.Length() < MinDirectionLength || forward.Length() < MinDirectionLength)
            {
                log.Error(at, which + "<" + (up.Length() < MinDirectionLength ? "Up" : "Forward") + "> has no length; a direction such as x=\"0\" y=\"1\" z=\"0\" is expected");
                return false;
            }

            up = Vector3.Normalize(up);
            forward = Vector3.Normalize(forward);
            if (System.Math.Abs(Vector3.Dot(up, forward)) > MaxDirectionDot)
            {
                log.Error(at, which + "<Up> and <Forward> must be at a right angle to each other");
                return false;
            }

            vertical = up;
            facing = forward;
            return true;
        }

        // The range types themselves allow spaces; content files don't, as for plain numbers.
        private static bool HasSpace(string text)
        {
            foreach (char c in text)
                if (char.IsWhiteSpace(c)) return true;
            return false;
        }

        internal const float MinDirectionLength = 0.001f;

        // About one degree off a right angle.
        internal const float MaxDirectionDot = 0.02f;

        // Plain decimal notation only: no spaces, no exponent, no thousands separator.
        internal static bool Number(string text, out double number)
        {
            return double.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number)
                && !double.IsNaN(number) && !double.IsInfinity(number);
        }

        internal static string Describe(ValueRule rule)
        {
            string min = rule.Minimum?.ToString(CultureInfo.InvariantCulture);
            string max = rule.Maximum?.ToString(CultureInfo.InvariantCulture);
            if (min != null && max != null) return "a number from " + min + " to " + max;
            if (min != null) return "a number of " + min + " or more";
            return max == null ? "a number" : "a number of " + max + " or less";
        }

        private static string Written(string name, string text)
        {
            return text == null ? "without " + name : name + "=\"" + text + "\"";
        }
    }
}
