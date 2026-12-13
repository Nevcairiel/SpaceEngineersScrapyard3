using System.Collections.Generic;
using System.Xml.Serialization;

namespace Scrapyard.Engine.Content.Xml
{
    public class ProcessingRulesXml
    {
        [XmlAttribute] public string Id;

        [XmlElement("RemoveBlocks")] public List<RemoveBlocksXml> RemoveBlocks = new List<RemoveBlocksXml>();
        [XmlElement("ClearInventories")] public List<ClearInventoriesXml> ClearInventories = new List<ClearInventoriesXml>();
    }

    public class RemoveBlocksXml
    {
        [XmlAttribute] public string Name;
        [XmlAttribute] public string Type;
        [XmlAttribute] public string Subtype;
    }

    public class ClearInventoriesXml
    {
        [XmlAttribute] public string Name;
        [XmlAttribute] public string Type;
        [XmlAttribute] public string Subtype;
    }
}
