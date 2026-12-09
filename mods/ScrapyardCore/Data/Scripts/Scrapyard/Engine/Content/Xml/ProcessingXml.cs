using System.Collections.Generic;
using System.Xml.Serialization;

namespace Scrapyard.Engine.Content.Xml
{
    public class ProcessingRulesXml
    {
        [XmlAttribute] public string Id;

        [XmlElement("RemoveBlocks")] public List<RemoveBlocksXml> RemoveBlocks = new List<RemoveBlocksXml>();
    }

    public class RemoveBlocksXml
    {
        [XmlAttribute] public string Name;
        [XmlAttribute] public string Type;
        [XmlAttribute] public string Subtype;
    }
}
