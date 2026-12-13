using System.Collections.Generic;
using System.Xml.Serialization;

namespace Scrapyard.Engine.Content.Xml
{
    public class ThemeXml
    {
        [XmlAttribute] public string Id;
        [XmlAttribute] public string Weight;
        [XmlAttribute] public string Mode;
        [XmlAttribute] public string Owner;
        [XmlAttribute] public string Loot;

        [XmlElement("Anchor")] public SlotXml Anchor;
        [XmlElement("Slot")] public List<SlotXml> Slots = new List<SlotXml>();
        [XmlElement("Conditions")] public ConditionsXml Conditions;
        [XmlElement("Signal")] public SignalXml Signal;
    }

    /// <summary>Signal values a theme or its mod can supply.</summary>
    public class SignalXml
    {
        [XmlAttribute] public string Enabled;
        [XmlAttribute] public string Label;
        [XmlAttribute] public string Colour;
    }
}
