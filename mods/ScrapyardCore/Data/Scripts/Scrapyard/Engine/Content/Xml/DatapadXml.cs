using System.Collections.Generic;
using System.Xml.Serialization;

namespace Scrapyard.Engine.Content.Xml
{
    public class DatapadSetXml
    {
        [XmlAttribute] public string Id;

        [XmlElement("Datapad")] public List<DatapadXml> Datapads = new List<DatapadXml>();
    }

    public class DatapadXml
    {
        [XmlAttribute] public string Title;
        [XmlAttribute] public string Weight;

        /// <summary>The text between the tags, with its line breaks and indentation as written.</summary>
        [XmlText] public string Body;
    }
}
