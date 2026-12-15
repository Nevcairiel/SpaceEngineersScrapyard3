using System.Text;
using Scrapyard.Engine.Content.Schema;
using Scrapyard.Engine.Content.Xml;

namespace Scrapyard.Engine.Content
{
    public static partial class DefinitionBuilder
    {
        internal const int MaxLabelBytes = 64;

        private static SignalValues ReadSignal(ModContent content, SignalXml xml, Where at, string path, ContentLog log)
        {
            var result = new SignalValues();
            // Only a duplicate marks this path. Neither copy can be relied on.
            if (xml == null || HasUnknownName(content, at.File, path + "/Signal[0]"))
                return result;

            int first = log.Messages.Count;
            const string prefix = "<Signal> ";
            bool ok = true;
            result.Enabled = Fields.Enabled.Read(xml.Enabled, at, log, ref ok, prefix);
            result.Label = Fields.Label.Read(xml.Label, at, log, ref ok, prefix);
            result.Colour = Fields.Colour.Read(xml.Colour, at, log, ref ok, prefix);
            if (first < log.Messages.Count)
            {
                result.Issues = new System.Collections.Generic.List<ContentMessage>();
                for (int i = first; i < log.Messages.Count; i++) result.Issues.Add(log.Messages[i]);
                if (at.Kind == Kinds.Defaults) result.DescribeFallback(new Definitions.SignalDef(), null);
            }
            return result;
        }

        internal static string SignalLabel(string text)
        {
            // Check before trimming so a leading or trailing escaped newline is still caught.
            foreach (char c in text)
            {
                if (char.IsControl(c) || c == '\u2028' || c == '\u2029' || c == '\u200B' || c == '\u202D' || c == '\u202E')
                    return null;
            }
            string label = text.Trim();
            return label.Length == 0 || ContentRules.Label.ExceedsLimit(Encoding.UTF8.GetByteCount(label)) ? null : label;
        }
    }
}
