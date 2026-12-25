using System.Collections.Generic;
using System.Xml.Serialization;

namespace Scrapyard.Engine.Content.Xml
{
    /// <summary>The structure settings a profile can also give.</summary>
    public class StructureValuesXml
    {
        [XmlAttribute] public string GroundOffset;
        [XmlAttribute] public string MaxSlope;
        [XmlAttribute] public string MaxHeightVariation;
        [XmlAttribute] public string Processing;
        [XmlAttribute] public string Loot;
    }

    public class StructureXml : StructureValuesXml
    {
        [XmlAttribute] public string Prefab;
        [XmlAttribute] public string Id;
        [XmlAttribute] public string Profile;
        [XmlAttribute] public string ForceStatic;
        [XmlAttribute] public string Yaw;

        [XmlElement("Footprint")] public FootprintXml Footprint;
        [XmlElement("Up")] public VectorXml Up;
        [XmlElement("Forward")] public VectorXml Forward;
        [XmlElement("Pivot")] public VectorXml Pivot;
        [XmlElement("Pose")] public List<PoseXml> Poses = new List<PoseXml>();
        [XmlElement("Slot")] public List<SlotXml> Slots = new List<SlotXml>();
    }

    /// <summary>One way a structure can lie.</summary>
    public class PoseXml
    {
        [XmlAttribute] public string Roll;
        [XmlAttribute] public string Pitch;
        [XmlAttribute] public string Yaw;
        [XmlAttribute] public string Weight;
    }
}
