using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using Scrapyard.Engine.Content.Schema;

namespace Scrapyard.Authoring
{
    /// <summary>Standalone XSD 1.0. The game remains responsible for resolution and semantic validation.</summary>
    public sealed class EditorSchema
    {
        private static readonly XNamespace Xs = XmlSchema.Namespace;
        private readonly SchemaExamples _examples;

        public EditorSchema(SchemaExamples examples) => _examples = examples;

        public byte[] Render()
        {
            var elements = ContentSchema.All.Where(e => e.Use != Presence.Forbidden).ToList();
            var schema = new XElement(Xs + "schema", new XAttribute(XNamespace.Xmlns + "xs", Xs.NamespaceName),
                new XComment(" The elements and attributes of Scrapyard content. For your XML editor only: name it in the first element of your files, and never list it in a File element. "),
                elements.Where(e => e.Parent == null).Select(e => Declaration(e, true)),
                elements.Where(e => e.Text != null).Select(e => new XElement(Xs + "simpleType",
                    new XAttribute("name", TypeName(e) + "Text"), Documentation(e.Text), Restriction(e.Text))),
                elements.Select(TypeFor));
            using var stream = new MemoryStream();
            using (var writer = XmlWriter.Create(stream, new XmlWriterSettings
            {
                Encoding = new UTF8Encoding(false), Indent = true, NewLineChars = "\n", NewLineHandling = NewLineHandling.Replace
            }))
                schema.Save(writer);
            stream.WriteByte(10);
            // Keep the XML 1.0 next-line character out of literal attribute text.
            // Editors may otherwise normalize it to a newline and change the Atmosphere pattern.
            string xml = Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
            return Encoding.UTF8.GetBytes(xml.Replace("\u0085", "&#x85;"));
        }

        private static string TypeName(SchemaElement e) => e.ExampleKey.Replace('/', '_') + "Type";

        private static XElement Note(params string[] parts) =>
            new XElement(Xs + "annotation", new XElement(Xs + "documentation",
                string.Join(" ", parts.Where(s => !string.IsNullOrEmpty(s)))));

        private XElement Declaration(SchemaElement e, bool inChoice)
        {
            string sample = _examples[e.ExampleKey];
            // A whole manifest may span pages. Show its actual opening tag in the editor.
            string example = e.Parent == null ? "Example opening tag " + sample.Substring(0, sample.IndexOf('>') + 1)
                : "Example " + sample;
            var node = new XElement(Xs + "element", new XAttribute("name", e.Name), new XAttribute("type", TypeName(e)),
                Note(e.Purpose, e.Constraints, e.Repeatable ? "Can be there several times." : null,
                    Omitted(e.Omission), "If wrong: " + e.Invalid,
                    example));
            if (!inChoice)
            {
                if (e.Use != Presence.Required) node.SetAttributeValue("minOccurs", 0);
                if (e.Repeatable) node.SetAttributeValue("maxOccurs", "unbounded");
            }
            return node;
        }

        private XElement TypeFor(SchemaElement e)
        {
            var children = e.Children.Where(c => e.ChildUse(c) != Presence.Forbidden).ToList();
            var type = new XElement(Xs + "complexType", new XAttribute("name", TypeName(e)));
            var attributes = e.Attributes.Where(a => a.Use != Presence.Forbidden).Select(AttributeFor);
            if (e.Text != null)
            {
                // A named scalar type lets a Datapad carry both text and attributes.
                type.Add(new XElement(Xs + "simpleContent",
                    new XElement(Xs + "extension", new XAttribute("base", TypeName(e) + "Text"), attributes)));
            }
            else
            {
                if (e.ExclusiveChildren)
                    type.Add(new XElement(Xs + "choice", new XAttribute("minOccurs", 0),
                        children.Select(c => Declaration(c, true))));
                else if (children.Count > 1 && children.Any(c => c.Repeatable))
                {
                    // XSD 1.0 cannot mix repeatable and singleton children in xs:all.
                    type.Add(new XElement(Xs + "choice", new XAttribute("minOccurs", children.Any(c => c.Use == Presence.Required) ? 1 : 0),
                        new XAttribute("maxOccurs", "unbounded"), children.Select(c => Declaration(c, true))));
                }
                else if (children.Count != 0)
                    type.Add(new XElement(Xs + (children[0].Repeatable ? "sequence" : "all"),
                        children.Select(c => Declaration(c, false))));
                type.Add(attributes);
            }
            return type;
        }

        private XElement AttributeFor(SchemaValue value)
        {
            var field = new XElement(Xs + "attribute", new XAttribute("name", value.Name),
                Documentation(value), new XElement(Xs + "simpleType", Restriction(value)));
            if (value.Use == Presence.Required) field.SetAttributeValue("use", "required");
            return field;
        }

        private static string Omitted(string text) =>
            text.StartsWith("Required", StringComparison.Ordinal) ? text : "If left out: " + text;

        private XElement Documentation(SchemaValue v)
        {
            string units = v.Units == null ? null : "in " + v.Units + ".";
            // The version says itself which one it takes.
            string input = v.Use == Presence.Forbidden || v.Kind == ValueKind.Version ? null
                : v.Binding == null ? units == null ? null : "In" + units.Substring(2)
                : (v.Kind == ValueKind.References ? "Each item is " : "Takes ") + (v.OnlyChoice ?? v.Binding.Expected)
                    + (units == null ? "." : ", " + units);
            // Number descriptions already contain the raw bounds. Call out stricter resolved bounds separately.
            string limit = null;
            if (v.Minimum != v.Rule.Minimum)
                limit = "At least " + v.Minimum.Value.ToString(CultureInfo.InvariantCulture) + ", also when it comes from the profile.";
            else if (v.Kind == ValueKind.Text && v.Maximum.HasValue)
                limit = "At most " + v.Maximum.Value.ToString(CultureInfo.InvariantCulture) + " characters.";
            string example = _examples[v.ExampleKey];
            return Note(v.Purpose, v.Constraints, input,
                limit, Omitted(v.Omission), "If wrong: " + v.Invalid,
                v.Use == Presence.Ineffective ? "Ignored example" : "Example",
                v.Name == null ? example.TrimEnd('.') + "." : v.Name + "=\"" + example + "\".");
        }

        private static XElement Restriction(SchemaValue v)
        {
            var rule = new XElement(Xs + "restriction", new XAttribute("base", "xs:string"));
            const string number = @"([0-9]+(\.[0-9]*)?|\.[0-9]+)";
            string pattern = null;
            switch (v.Kind)
            {
                case ValueKind.Colour: pattern = ContentRules.ColourPattern; break;
                case ValueKind.ModId: pattern = ContentRules.ModIdPattern; break;
                case ValueKind.Count: pattern = "[0-9]+(-[0-9]+)?"; break;
                case ValueKind.Distance: pattern = number + "(-" + number + ")?"; break;
                case ValueKind.Number:
                case ValueKind.Weight:
                case ValueKind.Probability:
                    // Avoid the finite decimal precision of some XSD processors.
                    pattern = "[+-]?" + number;
                    break;
                case ValueKind.Numbers: pattern = "[+-]?" + number + "( +[+-]?" + number + ")*"; break;
                case ValueKind.Atmosphere:
                    const string space = "[\\s\\p{Z}\u0085]*";
                    pattern = space + "(" + string.Join("|", v.Choices) + ")" + space;
                    break;
                default:
                    foreach (string choice in v.Choices)
                        rule.Add(new XElement(Xs + "enumeration", new XAttribute("value", choice)));
                    break;
            }
            // A Processing list may be empty even though its individual references cannot be.
            if (v.Rule is TextRule text && v.Kind != ValueKind.References && !text.Accepts(""))
                rule.Add(new XElement(Xs + "minLength", new XAttribute("value", 1)));
            if (pattern != null) rule.Add(new XElement(Xs + "pattern", new XAttribute("value", pattern)));
            return rule;
        }
    }
}
