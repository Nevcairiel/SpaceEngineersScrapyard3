using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Scrapyard.Engine.Content.Schema;

namespace Scrapyard.Authoring
{
    /// <summary>
    /// The elements of the content, by name. Where a name means different things in different
    /// places, each gets a part of its own that is complete, so nothing is said for two.
    /// </summary>
    internal sealed class ElementPage
    {
        private sealed class Part
        {
            public string Heading;
            public readonly List<SchemaElement> Places = new List<SchemaElement>();
            public SchemaElement First => Places[0];
            public string Link => "[`" + First.Name + "`](#" + WikiText.Anchor(Heading) + ")";
        }

        private readonly SchemaExamples _examples;
        private readonly List<List<Part>> _names = new List<List<Part>>();

        public ElementPage(SchemaExamples examples)
        {
            _examples = examples;
            foreach (var name in ContentSchema.All.Where(e => e.Use != Presence.Forbidden).GroupBy(e => e.Name))
            {
                var parts = new List<Part>();
                foreach (var element in name)
                {
                    string facts = Facts(element);
                    var part = parts.Find(p => Facts(p.First) == facts);
                    if (part == null) parts.Add(part = new Part());
                    part.Places.Add(element);
                }
                foreach (var part in parts)
                    part.Heading = parts.Count == 1 ? name.Key : name.Key + " in " + Words(part.Places.Select(p => p.Parent), "and");
                _names.Add(parts);
            }
        }

        public string Render()
        {
            var page = new WikiText("Content elements", "the schema of the content");
            page.Paragraph("Every element that you can write in a content file, with its attributes. This page is for looking things up. To begin, read [Start a content mod](Start-a-content-mod.md). The [glossary](Home.md#glossary) explains words such as *slot* and *parent*. [Structures](Structures.md) explains [the *box* and the *pivot*](Structures.md#the-pivot-and-the-box) of a grid, and [static and dynamic grids](Structures.md#static-and-dynamic-grids).");
            page.Paragraph("Your XML editor can show the same texts while you write: see [Connect an editor](Start-a-content-mod.md#connect-an-editor).");
            page.Paragraph("What is said under *If it has a mistake* is also true for a mistake in one of the attributes, unless that attribute says something else.");
            page.Table(new[] { "Element", "What it is" }, _names.SelectMany(parts => parts).Select(p => new[]
            {
                p.Link + (p.Heading == p.First.Name ? "" : p.Heading.Substring(p.First.Name.Length)), WikiText.Prose(p.First.Purpose)
            }));
            foreach (var parts in _names)
            {
                page.Line("").Line("## " + parts[0].First.Name);
                foreach (var part in parts)
                {
                    if (parts.Count > 1) page.Line("").Line("### " + part.Heading);
                    Write(page, part);
                }
            }
            return page.ToString();
        }

        private void Write(WikiText page, Part part)
        {
            var e = part.First;
            page.Paragraph(WikiText.Prose(e.Purpose));
            page.List(Lines(part).Where(l => l != null));
            var attributes = Allowed(e).ToList();
            if (attributes.Count != 0)
                page.Table(new[] { "Attribute", "What it does", "Value", "If left out" }, attributes.Select(a => new[]
                {
                    "`" + a.Name + "`", About(e, a), Value(a), WikiText.Prose(a.Omission)
                }));
            page.Block("xml", Example(e));
        }

        private IEnumerable<string> Lines(Part part)
        {
            var e = part.First;
            if (e.Parent != null)
                yield return "**Goes into:** " + Words(part.Places.Select(p => LinkTo(p.Parent)), "or")
                    + "." + (e.Repeatable ? " " + SchemaText.Repeatable : "");
            if (!string.IsNullOrEmpty(e.Constraints)) yield return "**Keep in mind:** " + WikiText.Prose(e.Constraints);
            yield return "**If left out:** " + WikiText.Prose(e.Omission);
            yield return "**If it has a mistake:** " + WikiText.Prose(e.Invalid);
            if (e.Text != null)
                yield return "**Its text:** " + SchemaText.Join(About(e, e.Text), WikiText.Prose(SchemaText.Limit(e.Text) ?? ""),
                    SchemaText.SaysRequired(e.Text.Omission) ? "It can't be empty." : "**If left out:** " + WikiText.Prose(e.Text.Omission));
            var children = e.Children.Where(c => e.ChildUse(c) != Presence.Forbidden).Select(LinkTo).ToList();
            if (children.Count != 0)
                yield return (e.ExclusiveChildren ? "**Contains one of:** " : "**Can contain:** ") + string.Join(", ", children) + ".";
        }

        private static IEnumerable<SchemaValue> Allowed(SchemaElement e) => e.Attributes.Where(a => a.Use != Presence.Forbidden);

        private static string About(SchemaElement e, SchemaValue v) => SchemaText.Join(
            v.Use == Presence.Ineffective ? "**Ignored here.**" : null, WikiText.Prose(SchemaText.Join(v.Purpose, v.Constraints)),
            v.Invalid == e.Invalid ? null : "**If it has a mistake:** " + WikiText.Prose(v.Invalid));

        // No capital in front: true and false are written in lower case.
        private static string Value(SchemaValue v) => WikiText.Prose(SchemaText.Join(SchemaText.Value(v), SchemaText.Limit(v)));

        private IEnumerable<string> Example(SchemaElement e)
        {
            string sample = _examples[e.ExampleKey];
            // A whole file would be too long. Its opening tag has what the element itself takes.
            return e.Parent == null ? new[] { sample.Substring(0, sample.IndexOf('>') + 1) }
                : XElement.Parse(sample).ToString().Replace("\r", "").Split('\n');
        }

        private string LinkTo(SchemaElement e) => _names.SelectMany(p => p).First(p => p.Places.Contains(e)).Link;

        // Several elements can have this name, such as Slot. The section with all of them is right for each.
        private string LinkTo(string name) => "[`" + name + "`](#" + WikiText.Anchor(name) + ")";

        private static string Words(IEnumerable<string> items, string last)
        {
            var all = items.ToList();
            return all.Count == 1 ? all[0] : string.Join(", ", all.Take(all.Count - 1)) + " " + last + " " + all[all.Count - 1];
        }

        /// <summary>All that a part says, besides its places and its example.</summary>
        private static string Facts(SchemaElement e) => string.Join("\n", new[]
            {
                e.Purpose, e.Constraints, e.Omission, e.Invalid, e.Use.ToString(), e.Repeatable.ToString(), e.ExclusiveChildren.ToString(),
                e.Text == null ? "" : Facts(e, e.Text)
            }
            .Concat(Allowed(e).Select(a => Facts(e, a)))
            .Concat(e.Children.Where(c => e.ChildUse(c) != Presence.Forbidden).Select(c => c.Name)));

        private static string Facts(SchemaElement e, SchemaValue v) =>
            string.Join("\t", v.Name, About(e, v), Value(v), v.Omission, v.Invalid);
    }
}
