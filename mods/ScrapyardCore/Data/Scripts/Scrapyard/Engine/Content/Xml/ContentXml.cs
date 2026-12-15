using System.Collections.Generic;
using System.Xml.Serialization;

namespace Scrapyard.Engine.Content.Xml
{
    // The classes in this folder mirror the content files as written. Every attribute is
    // text, null when it is absent; nothing is parsed or checked here. The scanner takes its names
    // from ContentSchema. Unit tests compare every declaration with these serializer bindings.

    /// <summary>A content file. Also the part a manifest shares with it.</summary>
    [XmlRoot("ScrapyardContent")]
    public class ContentXml
    {
        [XmlElement("Structure")] public List<StructureXml> Structures = new List<StructureXml>();
        [XmlElement("Pool")] public List<PoolXml> Pools = new List<PoolXml>();
        [XmlElement("Theme")] public List<ThemeXml> Themes = new List<ThemeXml>();
        [XmlElement("LootRules")] public List<LootRulesXml> LootRules = new List<LootRulesXml>();
        [XmlElement("DatapadSet")] public List<DatapadSetXml> DatapadSets = new List<DatapadSetXml>();
        [XmlElement("ProcessingRules")] public List<ProcessingRulesXml> ProcessingRules = new List<ProcessingRulesXml>();
        [XmlElement("StructureProfile")] public List<StructureProfileXml> StructureProfiles = new List<StructureProfileXml>();
        [XmlElement("SlotProfile")] public List<SlotProfileXml> SlotProfiles = new List<SlotProfileXml>();
    }
}
