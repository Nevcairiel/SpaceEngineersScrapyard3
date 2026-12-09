using System.Xml.Serialization;

namespace Scrapyard.Engine.Content.Xml
{
    /// <summary>Where something may appear. Present but empty means "no conditions here".</summary>
    public class ConditionsXml
    {
        [XmlElement("Atmosphere")] public string Atmosphere;
        [XmlElement("Planets")] public PlanetsXml Planets;
    }

    public class PlanetsXml
    {
        [XmlAttribute] public string Allowed;
        [XmlAttribute] public string Blocked;
    }
}
