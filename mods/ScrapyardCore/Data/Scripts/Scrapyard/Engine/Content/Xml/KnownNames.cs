using System.Collections.Generic;
using Scrapyard.Engine.Content.Schema;

namespace Scrapyard.Engine.Content.Xml
{
    /// <summary>The attribute and child element names one element may have.</summary>
    public sealed class KnownElement
    {
        public static readonly string[] None = new string[0];

        public string[] Attributes = None;
        public string[] Children = None;

        /// <summary>The children that may appear more than once.</summary>
        public string[] Repeatable = None;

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
        private static readonly Dictionary<string, KnownElement> Elements = Build();

        public static IEnumerable<string> Names => Elements.Keys;

        /// <summary>Null when no element has this name.</summary>
        public static KnownElement Find(string element)
        {
            KnownElement result;
            return element != null && Elements.TryGetValue(element, out result) ? result : null;
        }

        private static Dictionary<string, KnownElement> Build()
        {
            // The serializer recognizes the same shape wherever an element occurs.
            // Include semantically forbidden children so their own checks can explain them.
            var result = new Dictionary<string, KnownElement>();
            foreach (var e in ContentSchema.All)
            {
                if (result.ContainsKey(e.Name)) continue;
                var attributes = new List<string>();
                var children = new List<string>();
                var repeatable = new List<string>();
                foreach (var field in e.Attributes) attributes.Add(field.Name);
                foreach (var child in e.Children)
                {
                    children.Add(child.Name);
                    if (child.Repeatable) repeatable.Add(child.Name);
                }
                result.Add(e.Name, new KnownElement
                {
                    Attributes = attributes.ToArray(),
                    Children = children.ToArray(),
                    Repeatable = repeatable.ToArray(),
                    HasText = e.Text != null
                });
            }
            return result;
        }
    }
}
