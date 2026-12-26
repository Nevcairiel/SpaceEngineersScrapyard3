using System;
using System.Globalization;
using System.Linq;
using Scrapyard.Engine.Content.Schema;

namespace Scrapyard.Authoring
{
    /// <summary>What the editor and the wiki both say about a value, from the catalogue.</summary>
    internal static class SchemaText
    {
        public static string Join(params string[] parts) => string.Join(" ", parts.Where(s => !string.IsNullOrEmpty(s)));

        /// <summary>What it takes, with the unit. Null when its purpose says it already.</summary>
        public static string Takes(SchemaValue v)
        {
            string units = string.IsNullOrEmpty(v.Units) ? null : "in " + v.Units + ".";
            // The version says itself which one it takes.
            if (v.Use == Presence.Forbidden || v.Kind == ValueKind.Version) return null;
            if (v.Binding == null) return units == null ? null : "In" + units.Substring(2);
            return (v.Kind == ValueKind.References ? "Each item is " : "Takes ") + (v.OnlyChoice ?? v.Binding.Expected)
                + (units == null ? "." : ", " + units);
        }

        /// <summary>Number descriptions already contain the raw bounds. This names stricter resolved ones.</summary>
        public static string Limit(SchemaValue v)
        {
            if (v.Minimum != v.Rule.Minimum)
                return "At least " + v.Minimum.Value.ToString(CultureInfo.InvariantCulture) + ", also when it comes from the profile.";
            return v.Kind == ValueKind.Text && v.Maximum.HasValue
                ? "At most " + v.Maximum.Value.ToString(CultureInfo.InvariantCulture) + " characters." : null;
        }

        public static bool SaysRequired(string omission) => omission.StartsWith("Required", StringComparison.Ordinal);
    }
}
