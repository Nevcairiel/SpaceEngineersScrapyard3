using System.Collections.Generic;
using System.Globalization;
using Scrapyard.Engine.Content.Xml;
using VRageMath;

namespace Scrapyard.Engine.Content
{
    /// <summary>The item a value belongs to, for messages.</summary>
    public struct Where
    {
        public string Mod;
        public string File;
        public string Kind;
        public string Id;

        public Where(string mod, string file, string kind, string id)
        {
            Mod = mod;
            File = file;
            Kind = kind;
            Id = id;
        }
    }

    /// <summary>
    /// Turns attribute text into values. Each method returns false and logs one error naming
    /// the attribute and the text when the text is wrong; it never substitutes a default.
    /// Callers decide what an absent attribute (null) means before calling.
    /// </summary>
    public static class ValueParser
    {
        /// <summary>A number from min to max. Use float.MinValue or float.MaxValue for "no limit".</summary>
        public static bool Float(string text, string name, float min, float max, Where at, ContentLog log, out float value)
        {
            double number;
            if (!Number(text, out number) || number < min || number > max)
            {
                value = 0;
                return Fail(text, name, "expected " + Describe(min, max), at, log);
            }

            value = (float)number;
            return true;
        }

        /// <summary>A chance from 0 to 1.</summary>
        public static bool Chance(string text, string name, Where at, ContentLog log, out float value)
        {
            return Float(text, name, 0, 1, at, log, out value);
        }

        /// <summary>A weight: 0 or more.</summary>
        public static bool Weight(string text, string name, Where at, ContentLog log, out float value)
        {
            return Float(text, name, 0, float.MaxValue, at, log, out value);
        }

        public static bool Bool(string text, string name, Where at, ContentLog log, out bool value)
        {
            value = text == "true";
            return value || text == "false" || Fail(text, name, "expected true or false", at, log);
        }

        /// <summary>A whole number or a range such as 3-4.</summary>
        public static bool Count(string text, string name, Where at, ContentLog log, out IntRange value)
        {
            string error;
            if (HasSpace(text))
            {
                value = default(IntRange);
                return Fail(text, name, "expected a whole number or a range such as 3-4, without spaces", at, log);
            }
            return IntRange.TryParse(text, out value, out error) || Fail(text, name, error, at, log);
        }

        /// <summary>A distance in metres or a range such as 5-10.</summary>
        public static bool Distance(string text, string name, Where at, ContentLog log, out FloatRange value)
        {
            string error;
            if (HasSpace(text))
            {
                value = default(FloatRange);
                return Fail(text, name, "expected a number or a range such as 5-10, without spaces", at, log);
            }
            return FloatRange.TryParse(text, out value, out error) || Fail(text, name, error, at, log);
        }

        /// <summary>
        /// A vector element with x, y and z, such as an Offset. With heightOptional, y may be
        /// left out and is then 0: for offsets of which only the horizontal part is used.
        /// </summary>
        public static bool Vector(VectorXml xml, string name, Where at, ContentLog log, out Vector3 value, bool heightOptional = false)
        {
            value = Vector3.Zero;
            double x = 0;
            double y = 0;
            double z = 0;
            bool noHeight = heightOptional && xml != null && xml.y == null;
            if (xml == null || !Number(xml.x, out x) || (!noHeight && !Number(xml.y, out y)) || !Number(xml.z, out z))
            {
                string written = xml == null
                    ? "missing"
                    : Written("x", xml.x) + (noHeight ? "" : " " + Written("y", xml.y)) + " " + Written("z", xml.z);
                // The name may carry a prefix saying where the element is, such as "slot 2: <Pinned> Offset".
                int split = name.LastIndexOf(' ') + 1;
                log.Error(at.Mod, at.File, at.Kind, at.Id, name.Substring(0, split) + "<" + name.Substring(split) + "> is " + written + ": expected "
                    + (heightOptional ? "x and z, and optionally y" : "x, y and z") + ", each a number");
                return false;
            }

            value = new Vector3((float)x, (float)y, (float)z);
            if (float.IsInfinity(value.X) || float.IsInfinity(value.Y) || float.IsInfinity(value.Z))
            {
                int cut = name.LastIndexOf(' ') + 1;
                log.Error(at.Mod, at.File, at.Kind, at.Id, name.Substring(0, cut) + "<" + name.Substring(cut) + "> is x=\"" + xml.x + "\" y=\"" + xml.y + "\" z=\"" + xml.z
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
        public static IList<string> IdList(string text)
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

        /// <summary>An id as an author may write it: not empty, no '/' or ',', no spaces around it.</summary>
        public static bool Id(string text, string name, Where at, ContentLog log)
        {
            return IsId(text) || Fail(text, name, "expected an id without '/' or ',' and without spaces around it", at, log);
        }

        /// <summary>A reference to a definition: an id of this mod, or "ModId/Id" for another mod's.</summary>
        public static bool Reference(string text, string name, Where at, ContentLog log)
        {
            return IsReference(text) || Fail(text, name, "expected an id, or ModId/Id for another mod's, without ',' and without spaces around it", at, log);
        }

        public static bool IsReference(string text)
        {
            if (text == null)
                return false;

            int slash = text.IndexOf(ContentIds.Separator);
            return slash < 0 ? IsId(text) : IsId(text.Substring(0, slash)) && IsId(text.Substring(slash + 1));
        }

        public static bool IsId(string text)
        {
            return !string.IsNullOrEmpty(text) && text.Trim() == text && text.IndexOf('/') < 0 && text.IndexOf(',') < 0;
        }

        /// <summary>
        /// An Up and Forward pair: both given, neither zero-length, at a right angle. Lengths
        /// slightly off 1 are normalised without a message.
        /// </summary>
        /// <param name="which">Said before each message, such as "slot 2: &lt;Pinned&gt; ".</param>
        public static bool Directions(VectorXml upXml, VectorXml forwardXml, Where at, ContentLog log, out Vector3 up, out Vector3 forward, string which = "")
        {
            up = Vector3.Zero;
            forward = Vector3.Zero;
            if (upXml == null || forwardXml == null)
            {
                log.Error(at.Mod, at.File, at.Kind, at.Id, which + "<Up> and <Forward> go together; only <" + (upXml == null ? "Forward" : "Up") + "> is given");
                return false;
            }

            bool ok = Vector(upXml, which + "Up", at, log, out up);
            ok &= Vector(forwardXml, which + "Forward", at, log, out forward);
            if (!ok)
                return false;

            if (up.Length() < MinDirectionLength || forward.Length() < MinDirectionLength)
            {
                log.Error(at.Mod, at.File, at.Kind, at.Id, which + "<" + (up.Length() < MinDirectionLength ? "Up" : "Forward") + "> has no length; a direction such as x=\"0\" y=\"1\" z=\"0\" is expected");
                return false;
            }

            up = Vector3.Normalize(up);
            forward = Vector3.Normalize(forward);
            if (System.Math.Abs(Vector3.Dot(up, forward)) > MaxDirectionDot)
            {
                log.Error(at.Mod, at.File, at.Kind, at.Id, which + "<Up> and <Forward> must be at a right angle to each other");
                return false;
            }

            return true;
        }

        // The range types themselves allow spaces; content files don't, as for plain numbers.
        private static bool HasSpace(string text)
        {
            if (text == null)
                return false;
            foreach (char c in text)
            {
                if (char.IsWhiteSpace(c))
                    return true;
            }
            return false;
        }

        private const float MinDirectionLength = 0.001f;

        // About one degree off a right angle.
        private const float MaxDirectionDot = 0.02f;

        // Plain decimal notation only: no spaces, no exponent, no thousands separator.
        private static bool Number(string text, out double number)
        {
            return double.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number)
                && !double.IsNaN(number) && !double.IsInfinity(number);
        }

        private static string Describe(float min, float max)
        {
            bool hasMin = min > float.MinValue;
            bool hasMax = max < float.MaxValue;
            if (hasMin && hasMax)
                return "a number from " + Text(min) + " to " + Text(max);
            if (hasMin)
                return "a number of " + Text(min) + " or more";
            if (hasMax)
                return "a number of " + Text(max) + " or less";
            return "a number";
        }

        private static string Text(float value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        private static string Written(string name, string text)
        {
            return text == null ? "without " + name : name + "=\"" + text + "\"";
        }

        private static bool Fail(string text, string name, string expected, Where at, ContentLog log)
        {
            // An attribute that isn't there is not the same mistake as an empty one.
            log.Error(at.Mod, at.File, at.Kind, at.Id, (text == null ? name + " is missing: " : name + "=\"" + text + "\": ") + expected);
            return false;
        }
    }
}
