using System.Text;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Xml;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Reports;

namespace Scrapyard.Engine.Authoring
{
    /// <summary>One copyable loot selector. Keep the wildcard warning out of the XML.</summary>
    public sealed class LootSelector
    {
        // Bound the escaped fragment separately from the later packet carrying the raw IDs.
        public const int MaxBytes = ReportWire.Payload;
        public readonly string Xml;
        public readonly bool Wildcard;

        private LootSelector(string xml, bool wildcard)
        {
            Xml = xml;
            Wildcard = wildcard;
        }

        // Null means the definition could not be represented. Only a known empty subtype
        // authorizes a type-only selector. The game adapter must distinguish a failed read.
        public static LootSelector Create(string type, string subtype)
        {
            if (type == null || subtype == null ||
                type.Length > MaxBytes || subtype.Length > MaxBytes) return null;

            string plain = BlockRemoval.TypeName(type);
            if (string.IsNullOrWhiteSpace(plain)) return null;
            bool wildcard = subtype.Length == 0;
            var block = new BlockXml { Type = plain, Subtype = wildcard ? null : subtype };
            var read = DefinitionBuilder.ReadBlockMatch(block, new Where(), new ContentLog(), "");
            if (read == null || BlockRemoval.TypeName(read.Type) != plain || read.Subtype != block.Subtype)
                return null;

            var text = new StringBuilder("<Block Type=\"");
            if (!Attribute(text, plain)) return null;
            if (!wildcard)
            {
                text.Append("\" Subtype=\"");
                if (!Attribute(text, subtype)) return null;
            }
            string xml = text.Append("\" />").ToString();
            return ReportWire.Utf8.GetByteCount(xml) <= MaxBytes ? new LootSelector(xml, wildcard) : null;
        }

        // Literal tabs and line breaks would be normalized to spaces by the XML reader.
        private static bool Attribute(StringBuilder text, string value)
        {
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '&': text.Append("&amp;"); break;
                    case '<': text.Append("&lt;"); break;
                    case '>': text.Append("&gt;"); break;
                    case '"': text.Append("&quot;"); break;
                    case '\t': text.Append("&#x9;"); break;
                    case '\n': text.Append("&#xA;"); break;
                    case '\r': text.Append("&#xD;"); break;
                    default:
                        if (c < ' ' || c == '\uFFFE' || c == '\uFFFF') return false;
                        if (char.IsSurrogate(c))
                        {
                            if (!char.IsSurrogatePair(value, i)) return false;
                            text.Append(c).Append(value[++i]);
                        }
                        else text.Append(c);
                        break;
                }
                if (text.Length > MaxBytes) return false;
            }
            return true;
        }
    }
}
