using System.Xml.Serialization;

namespace Scrapyard.Engine.Content.Xml
{
    /// <summary>Values for a whole mod, written once in its manifest.</summary>
    public class DefaultsXml
    {
        [XmlAttribute] public string Owner;
        [XmlAttribute] public string Loot;
        [XmlAttribute] public string Processing;
        [XmlAttribute] public string GroundOffset;
        [XmlAttribute] public string MaxSlope;
        [XmlAttribute] public string MaxHeightVariation;
        [XmlAttribute] public string Spacing;

        [XmlElement("Conditions")] public ConditionsXml Conditions;
        [XmlElement("Signal")] public SignalXml Signal;
    }

    public class StructureProfileXml : StructureValuesXml
    {
        [XmlAttribute] public string Id;
    }

    public class SlotProfileXml : SlotValuesXml
    {
        [XmlAttribute] public string Id;
    }
}
