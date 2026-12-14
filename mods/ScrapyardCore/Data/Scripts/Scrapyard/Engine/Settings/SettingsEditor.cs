using System;
using Node = Scrapyard.Engine.Settings.WorldSettingsReader.Node;

namespace Scrapyard.Engine.Settings
{
    /// <summary>One local text replacement, followed by the same validation used at startup.</summary>
    internal static class SettingsEditor
    {
        internal const string FixFile = "Fix settings XML while stopped and reload the world.";

        public static string Prepare(SettingsFile current, Setting field, string input,
            Func<string, SettingsRoot> deserialize, out SettingsFile next)
        {
            next = current;
            if (!current.Resolution.Editable ||
                !SettingsFile.SameBytes(current.Bytes, SettingsFile.Encode(current.Text, current.Bom)))
                return FixFile;

            bool reset = input == null;
            var value = new WorldSettings();
            if (!reset && !field.Apply(value, input))
                return field.Key + " requires " + field.Allowed + ".";

            string formatted = field.Format(value);
            var source = reset ? SettingSource.BuiltIn : SettingSource.WorldFile;
            if (current.Resolution.SourceOf(field) == source && field.Format(current.Resolution.Values) == formatted)
                return null;

            string xml = Replace(current.Text, field, value, reset);
            if (xml == null) return "Keep one example for " + field.Key + " while stopped and reload.";
            byte[] bytes = SettingsFile.Encode(xml, current.Bom);
            if (bytes.Length > SettingsFile.MaxBytes) return "Settings would exceed 64 KiB. Shorten the file while stopped.";

            var candidate = SettingsFile.Parse(bytes, deserialize);
            var result = candidate.Resolution;
            if (result.PairFallback && field.RelatedKey != null)
                return field.Key + " conflicts with " + field.RelatedKey + " (" +
                    SettingsCatalogue.Find(field.RelatedKey).Format(current.Resolution.Values) + ").";
            if (!result.Editable || result.SourceOf(field) != source || field.Format(result.Values) != formatted)
                return "Could not verify " + field.Key + ". Check the settings XML.";
            foreach (var other in SettingsCatalogue.All)
            {
                if (field == other) continue;
                if (result.Input(other) != current.Resolution.Input(other) ||
                    result.SourceOf(other) != current.Resolution.SourceOf(other))
                    return "Edit would affect " + other.Key + ". Check the settings XML.";
            }
            next = candidate;
            return null;
        }

        private static string Replace(string xml, Setting field, WorldSettings value, bool reset)
        {
            Node root = WorldSettingsReader.Scan(xml);
            Node group = root.Child(field.Group);
            Node active = group?.Child(field.Name);
            if (active != null && !reset)
            {
                int first = active.Content, end = active.Close;
                while (first < end && char.IsWhiteSpace(xml[first])) first++;
                while (end > first && char.IsWhiteSpace(xml[end - 1])) end--;
                return Splice(xml, first, end, field.Format(value));
            }

            string example = SettingsTemplate.Example(field);
            int slot = -1;
            if (group != null)
            {
                foreach (int start in group.Comments)
                {
                    if (string.CompareOrdinal(xml, start, example, 0, example.Length) != 0) continue;
                    if (slot >= 0) return null;
                    slot = start;
                }
            }

            if (reset)
                return Splice(xml, active.Start, active.End, slot < 0 ? example : "");

            string element = SettingsTemplate.Active(field, value);
            if (slot >= 0)
                return Splice(xml, slot, slot + example.Length, element);
            return Append(xml, group ?? root, group == null, field, element);
        }

        private static string Splice(string xml, int first, int end, string replacement)
        {
            return xml.Substring(0, first) + replacement + xml.Substring(end);
        }

        private static string Indent(string xml, int start)
        {
            int i = start;
            while (i > 0 && (xml[i - 1] == ' ' || xml[i - 1] == '\t')) i--;
            return i == 0 || xml[i - 1] == '\n' || xml[i - 1] == '\r' ? xml.Substring(i, start - i) : null;
        }

        private static string Append(string xml, Node parent, bool addGroup, Setting field, string element)
        {
            int at = parent.Close;
            bool empty = parent.Content == parent.End;
            int last = xml.LastIndexOfAny(new[] { '\r', '\n' }, at - 1);
            string nl = last < 0 ? "\n" : xml[last] == '\r' ? "\r" :
                last > 0 && xml[last - 1] == '\r' ? "\r\n" : "\n";
            string outer = Indent(xml, parent.Start) ?? (addGroup ? "" : "  ");
            string inner = parent.Children.Count == 0 ? null : Indent(xml, parent.Children[0].Start);
            inner = inner ?? outer + (outer.EndsWith("\t", StringComparison.Ordinal) ? "\t" : "  ");
            string pad = addGroup ? inner + (inner.EndsWith("\t", StringComparison.Ordinal) ? "\t" : "  ") : inner;
            string block = pad + SettingsTemplate.Documentation(field, nl, pad) + nl + pad + element + nl;
            if (addGroup)
                block = inner + "<" + field.Group + ">" + nl + block + inner + "</" + field.Group + ">" + nl;
            if (empty)
                return Splice(xml, at - 2, at, ">" + nl + block + outer + "</" + parent.Name + ">");
            string tail = Indent(xml, at);
            return tail == null ? Splice(xml, at, at, nl + block + outer) : xml.Insert(at - tail.Length, block);
        }
    }
}
