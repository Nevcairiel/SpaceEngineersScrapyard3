using System.Collections.Generic;
using System.Xml.Serialization;

namespace Scrapyard.Engine.Content.Xml
{
    public class PoolXml
    {
        [XmlAttribute] public string Id;
        [XmlAttribute] public string Profile;
        [XmlAttribute] public string NothingWeight;
        [XmlAttribute] public string Mode;

        [XmlElement("Entry")] public List<EntryXml> Entries = new List<EntryXml>();
    }

    /// <summary>
    /// An entry of a pool or of a slot: a reference (<c>Ref</c>), or a structure written on
    /// the spot (<c>Prefab</c> and any structure setting).
    /// </summary>
    public class EntryXml : StructureXml
    {
        [XmlAttribute] public string Ref;
        [XmlAttribute] public string Weight;

        [XmlElement("Conditions")] public ConditionsXml Conditions;
    }
}
