using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace Scrapyard.Authoring
{
    /// <summary>Index actual loader fixtures by the same immediate contexts as the catalogue.</summary>
    public sealed class SchemaExamples
    {
        public static readonly string[] Documents =
        {
            "Complete/Complete/Scrapyard/Manifest.xml",
            "Complete/Complete/Scrapyard/More.xml",
            "Complete/CompleteAddOn/Scrapyard/Manifest.xml",
            "SchemaExamples/Scrapyard/Manifest.xml",
            "SchemaExamples/Scrapyard/More.xml"
        };

        private readonly Dictionary<string, string> _samples = new Dictionary<string, string>();

        public SchemaExamples(string root)
        {
            string folder = Path.Combine(root, "projects/ScrapyardUnitTests/Content");
            foreach (string file in Documents)
                Index(XDocument.Load(Path.Combine(folder, file)));
            Index(XDocument.Load(Path.Combine(folder, "SchemaExamples/Restricted.xml")), true);
        }

        public string this[string key] => _samples.TryGetValue(key, out string sample) ? sample :
            throw new InvalidDataException("Missing XML example for " + key);

        private void Index(XDocument doc, bool restricted = false)
        {
            foreach (XElement element in doc.Descendants())
            {
                string key = (element.Parent == null ? "" : element.Parent.Name.LocalName + "/") + element.Name.LocalName;
                string sample = element.ToString(SaveOptions.DisableFormatting);
                if (!_samples.TryGetValue(key, out string old) || (!restricted && sample.Length < old.Length))
                    _samples[key] = sample;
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
