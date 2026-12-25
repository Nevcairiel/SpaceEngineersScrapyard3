using System.Collections.Generic;
using System.Xml.Serialization;

namespace Scrapyard.Engine.Content.Xml
{
    /// <summary>The slot settings a profile can also give.</summary>
    public class SlotValuesXml
    {
        [XmlAttribute] public string Count;
        [XmlAttribute] public string Chance;
        [XmlAttribute] public string Spacing;
        [XmlAttribute] public string Required;
        [XmlAttribute] public string Poses;

        [XmlElement("Scatter")] public ScatterXml Scatter;
        [XmlElement("Pinned")] public PinnedXml Pinned;
        [XmlElement("Line")] public LineXml Line;
    }

    /// <summary>A slot of a theme or a structure, or a theme's anchor.</summary>
    public class SlotXml : SlotValuesXml
    {
        [XmlAttribute] public string Ref;
        [XmlAttribute] public string Profile;

        [XmlElement("Entry")] public List<EntryXml> Entries = new List<EntryXml>();
        [XmlElement("Conditions")] public ConditionsXml Conditions;
    }

    public class ScatterXml
    {
        /// <summary>The open ground to the parent, in metres: a number or a range such as 5-10.</summary>
        [XmlAttribute] public string Distance;
        [XmlAttribute] public string Yaw;
        [XmlAttribute] public string FaceParent;
    }

    public class PinnedXml
    {
        [XmlAttribute] public string OnGround;
        [XmlAttribute] public string Yaw;

        [XmlElement("Offset")] public VectorXml Offset;
        [XmlElement("Forward")] public VectorXml Forward;
        [XmlElement("Up")] public VectorXml Up;
    }

    public class LineXml
    {
        /// <summary>The open ground to the parent, in metres: a number or a range such as 5-10.</summary>
        [XmlAttribute] public string Distance;
        [XmlAttribute] public string Yaw;
        [XmlAttribute] public string FaceParent;
        [XmlAttribute] public string Direction;
        [XmlAttribute] public string Gap;

        [XmlElement("Offset")] public VectorXml Offset;
    }
}
