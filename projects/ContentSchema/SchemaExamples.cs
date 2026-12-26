using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace Scrapyard.Authoring
{
    /// <summary>
    /// The examples an author sees in the editor, by the same immediate contexts as the catalogue.
    /// The first of each counts. The unit tests load these files as real content.
    /// </summary>
    public sealed class SchemaExamples
    {
        public static readonly string[] Documents =
        {
            "SchemaExamples/MyMod/Scrapyard/Manifest.xml",
            "SchemaExamples/OtherMod/Scrapyard/Manifest.xml",
            "SchemaExamples/OtherMod/Scrapyard/Farm.xml"
        };

        private readonly Dictionary<string, string> _samples = new Dictionary<string, string>();

        public SchemaExamples(string root)
        {
            string folder = Path.Combine(root, "projects/ScrapyardUnitTests/Content");
            foreach (string file in Documents)
                Index(XDocument.Load(Path.Combine(folder, file)));
            Index(XDocument.Load(Path.Combine(folder, "SchemaExamples/Restricted.xml")));
        }

        public string this[string key] => _samples.TryGetValue(key, out string sample) ? sample :
            throw new InvalidDataException("Missing XML example for " + key);

        private void Index(XDocument doc)
        {
            foreach (XElement element in doc.Descendants())
            {
                string key = (element.Parent == null ? "" : element.Parent.Name.LocalName + "/") + element.Name.LocalName;
                if (!_samples.ContainsKey(key)) _samples[key] = element.ToString(SaveOptions.DisableFormatting);
                foreach (var a in element.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.Namespace == XNamespace.None))
                {
                    string field = key + "/@" + a.Name.LocalName;
                    if (!_samples.ContainsKey(field)) _samples[field] = a.Value;
                }
                if (!element.HasElements && !string.IsNullOrWhiteSpace(element.Value) && !_samples.ContainsKey(key + "/text()"))
                    _samples[key + "/text()"] = element.Value.Trim();
            }
        }
    }
}
