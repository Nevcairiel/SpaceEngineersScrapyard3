namespace Scrapyard.Engine.Content.Xml
{
    /// <summary>The attribute and child element names one element may have.</summary>
    public sealed class KnownElement
    {
        public static readonly string[] None = new string[0];

        public string[] Attributes = None;
        public string[] Children = None;

        /// <summary>Whether the element holds text, such as a file path.</summary>
        public bool HasText;
    }

    /// <summary>
    /// Every element name of the content schema with what it may contain. The game's
    /// serializer ignores names it doesn't know, so <see cref="UnknownNameScan"/> uses this
    /// table to report them. A unit test keeps it equal to the XML classes; mods can't use
    /// reflection to build it.
    /// </summary>
    public static class KnownNames
    {
        /// <summary>Null when no element has this name.</summary>
        public static KnownElement Find(string element)
        {
            switch (element)
            {
                case "ScrapyardManifest":
                    return new KnownElement { Attributes = new[] { "SchemaVersion", "Id" }, Children = new[] { "File" } };
                case "ScrapyardContent":
                    return new KnownElement();
                case "File":
                    return new KnownElement { HasText = true };
                default:
                    return null;
            }
        }
    }
}
