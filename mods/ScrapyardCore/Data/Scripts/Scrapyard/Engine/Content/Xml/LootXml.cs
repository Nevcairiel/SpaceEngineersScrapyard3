using System.Collections.Generic;
using System.Xml.Serialization;

namespace Scrapyard.Engine.Content.Xml
{
    public class LootRulesXml
    {
        [XmlAttribute] public string Id;

        [XmlElement("Rule")] public List<LootRuleXml> Rules = new List<LootRuleXml>();
    }

    public class LootRuleXml
    {
        [XmlAttribute] public string Container;
        [XmlAttribute] public string Count;
        [XmlAttribute] public string Fraction;

        [XmlElement("Block")] public List<BlockXml> Blocks = new List<BlockXml>();
        [XmlElement("Datapads")] public DatapadsXml Datapads;
    }

    public class BlockXml
    {
        [XmlAttribute] public string Type;
        [XmlAttribute] public string Subtype;
    }

    public class DatapadsXml
    {
        [XmlAttribute] public string From;
        [XmlAttribute] public string Chance;
        [XmlAttribute] public string Count;
    }
}
