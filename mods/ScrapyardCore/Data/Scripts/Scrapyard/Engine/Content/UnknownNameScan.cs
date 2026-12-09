using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Scrapyard.Engine.Content.Xml;

namespace Scrapyard.Engine.Content
{
    /// <summary>
    /// Finds element and attribute names the schema doesn't have, such as a mistyped
    /// <c>Wieght="5"</c>. The game's serializer drops those without a word, and mods may not
    /// use an XML reader, so this goes over the file text itself.
    /// </summary>
    public static class UnknownNameScan
    {
        private const string Name = @"[\w:.\-]+";

        // Comments, CDATA, declarations and processing instructions come first, so a tag
        // written inside them is never taken for a real one.
        private static readonly Regex Token = new Regex(
            @"<!--.*?-->|<!\[CDATA\[.*?\]\]>|<\?.*?\?>|<![^>]*>|" +
            @"<(?<close>/?)(?<name>" + Name + @")(?<attributes>(?:\s+" + Name + @"\s*=\s*(?:""[^""]*""|'[^']*'))*)\s*(?<empty>/?)>",
            RegexOptions.Singleline);

        private static readonly Regex Attribute = new Regex(
            @"(?<name>" + Name + @")\s*=\s*(?:""(?<value>[^""]*)""|'(?<value>[^']*)')",
            RegexOptions.Singleline);

        /// <summary>Scans with the schema's own table.</summary>
        public static void Run(string xml, string mod, string file, ContentLog log)
        {
            Run(xml, KnownNames.Find, mod, file, log);
        }

        /// <summary>
        /// Reports each unknown element once, skipping everything inside it, each unknown
        /// attribute of a known element, and an element written twice where one is allowed. Never throws on text that isn't well-formed XML;
        /// saying so is the serializer's job.
        /// </summary>
        public static void Run(string xml, Func<string, KnownElement> known, string mod, string file, ContentLog log)
        {
            if (string.IsNullOrEmpty(xml))
                return;

            var open = new Stack<Open>();
            int skipped = 0; // how deep inside an unknown element

            foreach (Match tag in Token.Matches(xml))
            {
                if (!tag.Groups["name"].Success)
                    continue;

                string name = tag.Groups["name"].Value;
                bool empty = tag.Groups["empty"].Value == "/";

                if (tag.Groups["close"].Value == "/")
                {
                    if (skipped > 0)
                        skipped--;
                    else if (open.Count > 0)
                        open.Pop();
                    continue;
                }

                if (skipped > 0)
                {
                    if (!empty)
                        skipped++;
                    continue;
                }

                KnownElement element = known(name);
                string problem = null;
                if (open.Count == 0)
                {
                    if (element == null)
                        problem = "unknown element <" + name + ">";
                }
                else if (Array.IndexOf(open.Peek().Element.Children, name) < 0)
                {
                    problem = (element == null ? "unknown element <" + name + "> in <" : "element <" + name + "> is not allowed in <")
                        + open.Peek().Name + ">";
                }
                else if (!open.Peek().Seen.Add(name) && Array.IndexOf(open.Peek().Element.Repeatable, name) < 0)
                {
                    // Still checked below: the serializer reads one of the two.
                    log.Error(mod, file, null, null, "element <" + name + "> appears more than once in <" + open.Peek().Name + ">",
                        LineAt(xml, tag.Index));
                }

                if (problem != null)
                {
                    log.Error(mod, file, null, null, problem, LineAt(xml, tag.Index));
                    if (!empty)
                        skipped = 1;
                    continue;
                }

                // Listed as a child but without an entry of its own: nothing to check it against.
                if (element == null)
                    element = new KnownElement();

                Group attributes = tag.Groups["attributes"];
                string id = null;
                var unknown = new List<Match>();
                foreach (Match attribute in Attribute.Matches(attributes.Value))
                {
                    string attributeName = attribute.Groups["name"].Value;
                    if (attributeName == "Id")
                        id = attribute.Groups["value"].Value;
                    if (attributeName == "xmlns" || attributeName.StartsWith("xmlns:") || attributeName.StartsWith("xsi:"))
                        continue;
                    if (Array.IndexOf(element.Attributes, attributeName) < 0)
                        unknown.Add(attribute);
                }

                foreach (Match attribute in unknown)
                {
                    log.Error(mod, file, name, id, "unknown attribute '" + attribute.Groups["name"].Value + "'",
                        LineAt(xml, attributes.Index + attribute.Index));
                }

                if (!empty)
                    open.Push(new Open { Name = name, Element = element });
            }
        }

        // An element whose end tag hasn't come yet.
        private sealed class Open
        {
            public string Name;
            public KnownElement Element;
            public readonly HashSet<string> Seen = new HashSet<string>();
        }

        private static int LineAt(string text, int index)
        {
            int line = 1;
            for (int i = 0; i < index && i < text.Length; i++)
            {
                if (text[i] == '\n')
                    line++;
            }
            return line;
        }
    }
}
