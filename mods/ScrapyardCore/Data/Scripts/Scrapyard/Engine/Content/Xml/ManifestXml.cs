using System.Collections.Generic;
using System.Xml.Serialization;

namespace Scrapyard.Engine.Content.Xml
{
    /// <summary>A mod's Scrapyard/Manifest.xml. It can hold content itself and list further files.</summary>
    [XmlRoot("ScrapyardManifest")]
    public class ManifestXml : ContentXml
    {
        [XmlAttribute] public string SchemaVersion;
        [XmlAttribute] public string Id;

        /// <summary>Further content files, with paths relative to the mod's folder.</summary>
        [XmlElement("File")] public List<string> Files = new List<string>();

        [XmlElement("Defaults")] public DefaultsXml Defaults;
    }
}
