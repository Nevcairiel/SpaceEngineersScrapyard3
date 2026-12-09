using System.Xml.Serialization;

namespace Scrapyard.Engine.Content.Xml
{
    /// <summary>A position or direction in the game's own format: x, y and z attributes.</summary>
    public class VectorXml
    {
        [XmlAttribute] public string x;
        [XmlAttribute] public string y;
        [XmlAttribute] public string z;
    }

    /// <summary>A box given by two corners.</summary>
    public class FootprintXml
    {
        [XmlElement("Min")] public VectorXml Min;
        [XmlElement("Max")] public VectorXml Max;
    }
}
