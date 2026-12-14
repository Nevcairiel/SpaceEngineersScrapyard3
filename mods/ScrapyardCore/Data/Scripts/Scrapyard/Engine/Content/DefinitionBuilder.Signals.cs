using System.Text;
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

            if (xml.Enabled == "true" || xml.Enabled == "false")
                result.Enabled = xml.Enabled == "true";
            else if (xml.Enabled != null)
                log.Warning(at, "<Signal> Enabled: expected true or false. The setting is inherited");

            if (xml.Label != null)
            {
                result.Label = SignalLabel(xml.Label);
                if (result.Label == null)
                    log.Warning(at, "<Signal> Label: expected one nonblank line without controls, zero-width spaces or direction overrides, at most "
                        + MaxLabelBytes + " UTF-8 bytes. The label is inherited");
            }

            if (xml.Colour != null)
            {
                result.Colour = SignalColour(xml.Colour);
                if (!result.Colour.HasValue)
                    log.Warning(at, "<Signal> Colour: expected #RRGGBB in hexadecimal. The colour is inherited");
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
            return label.Length == 0 || Encoding.UTF8.GetByteCount(label) > MaxLabelBytes ? null : label;
        }

        private static int? SignalColour(string text)
        {
            if (text.Length != 7 || text[0] != '#')
                return null;
            int rgb = 0;
            for (int i = 1; i < text.Length; i++)
            {
                char c = text[i];
                int digit;
                if (c >= '0' && c <= '9')
                    digit = c - '0';
                else if (c >= 'A' && c <= 'F')
                    digit = c - 'A' + 10;
                else if (c >= 'a' && c <= 'f')
                    digit = c - 'a' + 10;
                else
                    return null;
                rgb = rgb * 16 + digit;
            }
            return rgb;
        }
    }
}
