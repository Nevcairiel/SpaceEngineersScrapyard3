using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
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
        // Wider than XML allows: a name the scan can't read would be taken for text, and
        // everything after it in the file would be judged in the wrong place.
        private const string Name = @"[^\s=<>/""']+";

        // Comments, CDATA, declarations and processing instructions come first, so a tag
        // written inside them is never taken for a real one.
        private static readonly Regex Token = new Regex(
            @"<!--.*?-->|<!\[CDATA\[.*?\]\]>|<\?.*?\?>|<![^>]*>|" +
            @"<(?<close>/?)(?<name>" + Name + @")(?<attributes>(?:\s+" + Name + @"\s*=\s*(?:""[^""]*""|'[^']*'))*)\s*(?<empty>/?)>",
            RegexOptions.Singleline);

        private static readonly Regex Attribute = new Regex(
            @"(?<name>" + Name + @")\s*=\s*(?:""(?<value>[^""]*)""|'(?<value>[^']*)')",
            RegexOptions.Singleline);

        // The attributes of the XML schema instance namespace. Any other name with its prefix
        // is dropped by the serializer like any unknown name: Type written as xsi:Type would
        // leave a rule without the selector the author meant.
        private static readonly string[] SchemaInstance = { "xsi:type", "xsi:nil", "xsi:schemaLocation", "xsi:noNamespaceSchemaLocation" };

        private const string CDataStart = "<![CDATA[";
        private const string CDataEnd = "]]>";

        /// <summary>Said after a message about a problem in a definition itself.</summary>
        public const string NotUsed = ". The definition it is written in is not used";

        /// <summary>The path that marks a problem directly in the root, which no definition holds.</summary>
        public const string InRoot = "/";

        /// <summary>
        /// The parts of a definition that are left out on their own when something in them
        /// is wrong: the definition they are written in stays. A duplicate Signal
        /// inherits all fields. Other mistakes inside Signal leave its path unmarked.
        /// </summary>
        public static readonly string[] LeftOutOnTheirOwn = { "Entry", "Slot", "Anchor", "Rule", "Datapads", "Datapad", "Signal" };

        /// <summary>
        /// What a problem at this path costs, as the end of its message: the smallest part
        /// that can be left out on its own.
        /// </summary>
        public static string Cost(string path)
        {
            string[] parts = path.Split('/');
            for (int i = parts.Length - 1; i >= 0; i--)
            {
                switch (parts[i].Substring(0, parts[i].IndexOf('[')))
                {
                    // The conditions are the entry's: a structure written in it stays defined.
                    case "Entry": return i + 1 < parts.Length && parts[i + 1].StartsWith("Conditions[") ? ". The entry is left out" : ". The entry is left out, with the structure if it defines one";
                    case "Slot": return ". The slot is left out";
                    case "Anchor": return ". The anchor is not used, and a theme can't do without it";
                    case "Rule": return ". The rule is left out";
                    case "RemoveBlocks":
                    case "ClearInventories": return ". The whole rule set is not used";
                    case "Datapads": return ". The rule drops no datapads";
                    case "Datapad": return ". The datapad is left out";
                    case "File": return ". The file is not read";
                    case "Defaults": return ". None of this mod's content is used";
                }
            }

            return NotUsed;
        }

        /// <summary>Scans with the schema's own table.</summary>
        public static HashSet<string> Run(string xml, string mod, string file, ContentLog log)
        {
            return Run(xml, KnownNames.Find, mod, file, log);
        }

        /// <summary>
        /// Reports each unknown element once, skipping everything inside it, each unknown
        /// attribute of a known element, an element written twice where one is allowed, and
        /// text where none is read. Never throws on text that isn't well-formed XML; saying
        /// so is the serializer's job.
        /// <para>
        /// Returns where the problems are, so that what holds them can be left out: the path
        /// of each element with a problem, from below the root, such as "Pool[2]/Entry[0]".
        /// The number counts the elements of that name in their parent, from 0, which is the
        /// element's place in the list the serializer fills.
        /// </para>
        /// </summary>
        public static HashSet<string> Run(string xml, Func<string, KnownElement> known, string mod, string file, ContentLog log)
        {
            var bad = new HashSet<string>();
            if (string.IsNullOrEmpty(xml))
                return bad;

            var open = new Stack<Open>();
            int skipped = 0; // how deep inside an unknown element

            int textFrom = 0;
            foreach (Match tag in Token.Matches(xml))
            {
                // Text between two tags, in an element that takes none: the serializer
                // drops it without a word, and the author meant something by it.
                Open around = open.Count > 0 ? open.Peek() : null;
                bool textBefore = xml.Substring(textFrom, tag.Index - textFrom).Trim().Length > 0;
                // A CDATA section is text too.
                bool section = tag.Value.StartsWith(CDataStart, StringComparison.Ordinal);
                bool cdata = section && tag.Length > CDataStart.Length + CDataEnd.Length;
                if (skipped == 0 && around != null && !around.TextReported && (textBefore || cdata))
                {
                    string textProblem = null;
                    if (!around.Element.HasText)
                    {
                        textProblem = "text is written in <" + around.Name + ">, which takes none";
                    }
                    else if (around.TextEnded)
                    {
                        // The serializer reads only the last piece of a text that a comment
                        // splits, and drops the rest without a word.
                        textProblem = "the text in <" + around.Name + "> is split by a comment, and only its last piece would be read. Write the text in one piece";
                    }
                    else
                    {
                        around.HasText = true;
                    }

                    if (textProblem != null)
                    {
                        around.TextReported = true;
                        int line = LineAt(xml, textBefore ? textFrom + IndexOfText(xml, textFrom) : tag.Index);
                        if (around.IsSignal)
                            log.Warning(mod, file, around.DefName, around.DefId, textProblem + ". The text is ignored", line);
                        else
                        {
                            if (around.Path != null)
                                bad.Add(around.Path);
                            log.Error(mod, file, around.DefName, around.DefId, textProblem + (around.Path != null ? Cost(around.Path) : ""), line);
                        }
                    }
                }
                textFrom = tag.Index + tag.Length;

                // The serializer joins a CDATA section with the text beside it. Anything else
                // ends the piece.
                if (skipped == 0 && around != null && around.HasText && !section)
                    around.TextEnded = true;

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
                Open parent = open.Count > 0 ? open.Peek() : null;

                // The root itself is no definition, so nothing is left out for a name on it.
                bool inRoot = parent != null && parent.Path == null;
                // Messages name the definition: the element directly below the root.
                string parentKind = parent == null || inRoot ? null : parent.DefName;
                string parentId = parent == null || inRoot ? null : parent.DefId;

                // A signal only reads attributes. Ignore a whole unexpected subtree,
                // including a child with its own namespace, without losing the attributes.
                if (parent != null && parent.IsSignal)
                {
                    log.Warning(mod, file, parentKind, parentId, "<" + name + "> in <Signal> is ignored", LineAt(xml, tag.Index));
                    if (!empty)
                        skipped = 1;
                    continue;
                }
                bool signal = name == "Signal" && parent != null && (parent.Name == "Theme" || parent.Name == "Defaults")
                    && Array.IndexOf(parent.Element.Children, name) >= 0;

                // This old placeholder never supplied values. A direct block must not
                // mark InRoot and cause an otherwise valid mod to lose its defaults.
                if (inRoot && parent.Name == "ScrapyardManifest" && name == "Settings")
                {
                    log.Error(mod, file, name, null, "World settings are admin-only. Remove <Settings> and configure ScrapyardSettings.xml in world storage instead.", LineAt(xml, tag.Index));
                    if (!empty) skipped = 1;
                    continue;
                }

                // The game's reader takes an element with a namespace of its own for something
                // else and leaves it out, so it has no place among its siblings either.
                if (parent != null && HasNamespace(tag.Groups["attributes"].Value))
                {
                    if (signal)
                        log.Warning(mod, file, parentKind, parentId, "<Signal> has an xmlns of its own and is ignored", LineAt(xml, tag.Index));
                    else
                    {
                        bad.Add(inRoot ? InRoot : parent.Path);
                        log.Error(mod, file, parentKind, parentId, "<" + name + "> has an xmlns of its own, so it is not read; take the xmlns away" + (inRoot ? "" : Cost(parent.Path)),
                            LineAt(xml, tag.Index));
                    }
                    if (!empty)
                        skipped = 1;
                    continue;
                }

                string problem = null;
                string path = null;
                if (parent == null)
                {
                    if (element == null)
                        problem = "unknown element <" + name + ">";
                }
                else if (Array.IndexOf(parent.Element.Children, name) < 0)
                {
                    problem = (element == null ? "unknown element <" + name + "> in <" : "element <" + name + "> is not allowed in <")
                        + parent.Name + ">";
                }
                else
                {
                    int place;
                    parent.Counts.TryGetValue(name, out place);
                    parent.Counts[name] = place + 1;
                    path = (inRoot ? "" : parent.Path + "/") + name + "[" + place + "]";

                    if (place > 0 && Array.IndexOf(parent.Element.Repeatable, name) < 0)
                    {
                        // The serializer reads one of the two, so neither can be relied on.
                        // The element is still checked below.
                        bad.Add((inRoot ? "" : parent.Path + "/") + name + "[0]");
                        string repeated = "element <" + name + "> appears more than once in <" + parent.Name + ">";
                        if (signal)
                        {
                            if (place == 1)
                                log.Warning(mod, file, parentKind, parentId, repeated
                                    + ". All copies are ignored. On a definition the signal fields are inherited", LineAt(xml, tag.Index));
                        }
                        else
                            log.Error(mod, file, parentKind, parentId, repeated
                                + (inRoot ? ". Neither can be relied on" : Cost(parent.Path + "/" + name + "[0]")), LineAt(xml, tag.Index));
                    }
                }

                if (problem != null)
                {
                    if (parent != null)
                        bad.Add(inRoot ? InRoot : parent.Path);
                    log.Error(mod, file, parentKind, parentId, problem + (!inRoot && parent != null ? Cost(parent.Path) : ""), LineAt(xml, tag.Index));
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
                string prefab = null;
                foreach (Match attribute in Attribute.Matches(attributes.Value))
                {
                    string attributeName = attribute.Groups["name"].Value;
                    if (attributeName == "Id")
                        id = Decoded(attribute.Groups["value"].Value);
                    if (attributeName == "Prefab")
                        prefab = Decoded(attribute.Groups["value"].Value);
                    if (attributeName == "xmlns" || attributeName.StartsWith("xmlns:") || Array.IndexOf(SchemaInstance, attributeName) >= 0)
                        continue;
                    if (Array.IndexOf(element.Attributes, attributeName) < 0)
                        unknown.Add(attribute);
                }

                // A definition is known by its Id; a structure without one by its Prefab.
                bool isDefinition = parent == null || inRoot;
                string defName = isDefinition ? name : parent.DefName;
                string defId = isDefinition ? id ?? prefab : parent.DefId;

                foreach (Match attribute in unknown)
                {
                    if (signal)
                    {
                        log.Warning(mod, file, defName, defId, "<Signal>: unknown attribute '" + attribute.Groups["name"].Value
                            + "' is ignored", LineAt(xml, attributes.Index + attribute.Index));
                        continue;
                    }
                    if (path != null)
                        bad.Add(path);
                    log.Error(mod, file, defName, defId, (isDefinition ? "" : "<" + name + ">: ") + "unknown attribute '" + attribute.Groups["name"].Value + "'"
                        + (path != null ? Cost(path) : ""), LineAt(xml, attributes.Index + attribute.Index));
                }

                if (!empty)
                    open.Push(new Open { Name = name, Element = element, Path = path, DefName = defName, DefId = defId, IsSignal = signal });
            }

            return bad;
        }

        // An attribute value as the serializer reads it, with the five predefined entities
        // and character references decoded, so that the messages name the definition the
        // way every other message does. The serializer has accepted the file, so any other
        // '&' can't be in it; one that isn't understood here stays as written.
        private static string Decoded(string value)
        {
            if (value.IndexOf('&') < 0)
                return value;

            var text = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                int end = value[i] == '&' ? value.IndexOf(';', i) : -1;
                string character = end < 0 ? null : Character(value.Substring(i + 1, end - i - 1));
                if (character == null)
                {
                    text.Append(value[i]);
                    continue;
                }

                text.Append(character);
                i = end;
            }

            return text.ToString();
        }

        // What a reference between '&' and ';' stands for; null for one that isn't known.
        private static string Character(string reference)
        {
            switch (reference)
            {
                case "amp": return "&";
                case "lt": return "<";
                case "gt": return ">";
                case "quot": return "\"";
                case "apos": return "'";
            }

            if (!reference.StartsWith("#", StringComparison.Ordinal))
                return null;
            bool hex = reference.StartsWith("#x", StringComparison.Ordinal);
            int code;
            if (!int.TryParse(reference.Substring(hex ? 2 : 1), hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None,
                CultureInfo.InvariantCulture, out code) || code > 0x10FFFF || (code >= 0xD800 && code <= 0xDFFF))
                return null;
            return char.ConvertFromUtf32(code);
        }

        // An element whose end tag hasn't come yet.
        private sealed class Open
        {
            public string Name;
            public KnownElement Element;

            /// <summary>Null for the root.</summary>
            public string Path;

            /// <summary>The definition the element is in, or is: the element below the root.</summary>
            public string DefName, DefId;

            public bool TextReported;
            public bool IsSignal;

            /// <summary>Whether text has come so far, in an element that takes text, and whether something ended it.</summary>
            public bool HasText, TextEnded;

            /// <summary>How many children of each name have come so far.</summary>
            public readonly Dictionary<string, int> Counts = new Dictionary<string, int>();
        }

        private static bool HasNamespace(string attributes)
        {
            foreach (Match attribute in Attribute.Matches(attributes))
            {
                // An empty one puts the element in no namespace, where it already is.
                if (attribute.Groups["name"].Value == "xmlns" && attribute.Groups["value"].Value.Length > 0)
                    return true;
            }
            return false;
        }

        private static int IndexOfText(string text, int from)
        {
            int i = from;
            while (i < text.Length && char.IsWhiteSpace(text[i]))
                i++;
            return i - from;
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
