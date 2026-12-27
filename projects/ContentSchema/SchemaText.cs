using System;
using System.Globalization;
using System.Linq;
using Scrapyard.Engine.Content.Schema;

namespace Scrapyard.Authoring
{
    /// <summary>What the editor and the wiki both say about a value, from the catalogue.</summary>
    internal static class SchemaText
    {
        public const string Repeatable = "You can write it several times.";

        public static string Join(params string[] parts) => string.Join(" ", parts.Where(s => !string.IsNullOrEmpty(s)));

        /// <summary>What can be written, with the unit. Null for the text of an element, whose purpose says it.</summary>
        public static string Value(SchemaValue v)
        {
            if (v.Use == Presence.Forbidden || v.Name == null) return null;
            string expected = v.OnlyChoice ?? v.Binding?.Expected
                ?? (v.Kind == ValueKind.Number ? "a number" : v.Kind == ValueKind.List ? "names, with commas between them" : "text");
            return expected + (string.IsNullOrEmpty(v.Units) ? "." : ", in " + v.Units + ".")
                + (v.Kind == ValueKind.References ? " If you write several, put commas between them." : "");
        }

        /// <summary>Number descriptions already contain the raw bounds. This names stricter resolved ones.</summary>
        public static string Limit(SchemaValue v)
        {
            if (v.Minimum != v.Rule.Minimum)
                return "At least " + v.Minimum.Value.ToString(CultureInfo.InvariantCulture) + ", also when it comes from the SlotProfile.";
            return v.Kind == ValueKind.Text && v.Maximum.HasValue
                ? "At most " + v.Maximum.Value.ToString(CultureInfo.InvariantCulture) + " characters." : null;
        }

        public static bool SaysRequired(string omission) => omission.StartsWith("Required", StringComparison.Ordinal);
    }
}
