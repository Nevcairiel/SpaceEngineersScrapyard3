using System.Collections.Generic;
using System.Xml.Serialization;

namespace Scrapyard.Engine.Content.Xml
{
    /// <summary>Values for a whole mod, written once in its manifest.</summary>
    public class DefaultsXml : StructureValuesXml
    {
        [XmlAttribute] public string Owner;
        [XmlAttribute] public string Spacing;

        [XmlElement("Conditions")] public ConditionsXml Conditions;
        [XmlElement("Signal")] public SignalXml Signal;
    }

    public class StructureProfileXml : StructureValuesXml
    {
        [XmlAttribute] public string Id;

        [XmlElement("Pose")] public List<PoseXml> Poses = new List<PoseXml>();
    }

    public class SlotProfileXml : SlotValuesXml
    {
        [XmlAttribute] public string Id;
    }
}
