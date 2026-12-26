using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Scrapyard.Authoring;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Content.Schema;
using Scrapyard.Engine.Content.Xml;
using Scrapyard.Engine.Settings;
using Xunit;

namespace Scrapyard.UnitTests.Wiki
{
    /// <summary>
    /// The pages made from the code. They are read back from the finished files and held to the
    /// catalogues, so a fault in the generator shows here too.
    /// </summary>
    public class WikiReferenceTests
    {
        private static readonly WikiPage Elements = new WikiPage("Content-elements");
        private static readonly SchemaExamples Examples = new SchemaExamples(RepositoryPaths.Root);

        /// <summary>The rows of the only table of a section, as a reader sees them, when its head is right.</summary>
        private static IEnumerable<string[]> Table(WikiPage.Section section, params string[] head)
        {
            if (section.Rows.Count == 0) return new string[0][];
            Assert.Equal(head, section.Rows[0]);
            return section.Rows.Skip(2).Select(r => r.Select(WikiPage.Shown).ToArray());
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("de-DE")]
        public void TheFilesAreWhatTheGeneratorMakes(string culture)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo(culture);
                var pages = WikiPages.Render(new SchemaExamples(RepositoryPaths.Root));
                Assert.Equal(3, pages.Count);
                foreach (var page in pages)
                {
                    Assert.DoesNotContain((byte)13, page.Value);
                    Assert.Equal(page.Value, File.ReadAllBytes(Path.Combine(RepositoryPaths.Root, page.Key)));
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Fact]
        public void EveryKnownNameHasASection()
        {
            var sections = Elements.Sections.Where(s => s.Level == 2).Select(s => s.Heading).ToList();
            var allowed = ContentSchema.All.Where(e => e.Use != Presence.Forbidden).Select(e => e.Name).Distinct();
            Assert.Equal(KnownNames.Names.Intersect(allowed).OrderBy(n => n), sections.OrderBy(n => n));
        }

        // A part is a section with facts. It names the places it holds for.
        private static List<KeyValuePair<string, WikiPage.Section>> Parts()
        {
            var parts = new List<KeyValuePair<string, WikiPage.Section>>();
            string name = null;
            foreach (var section in Elements.Sections)
            {
                if (section.Level == 2) name = section.Heading;
                if (section.Labelled("If left out") != null)
                    parts.Add(new KeyValuePair<string, WikiPage.Section>(name, section));
            }
            return parts;
        }

        private static List<string> Names(string text) =>
            text == null ? new List<string>() : Regex.Matches(text, @"\[`(\w+)`\]").Cast<Match>().Select(m => m.Groups[1].Value).ToList();

        private static string Joined(params string[] texts) => string.Join(" ", texts.Where(t => !string.IsNullOrEmpty(t)));

        [Fact]
        public void EachPlaceOfAnElementHasItsOwnFacts()
        {
            var parts = Parts();
            // Each allowed place in one part only, and a forbidden one in none.
            var named = parts.SelectMany(p =>
            {
                var places = Names(p.Value.Labelled("Stands in"));
                return places.Count == 0 ? new[] { "/" + p.Key } : places.Select(place => place + "/" + p.Key);
            });
            Assert.Equal(ContentSchema.All.Where(e => e.Use != Presence.Forbidden).Select(e => e.Parent + "/" + e.Name).OrderBy(k => k),
                named.OrderBy(k => k));

            foreach (var e in ContentSchema.All.Where(e => e.Use != Presence.Forbidden))
            {
                var part = PartOf(parts, e);
                Assert.Equal(e.Purpose, WikiPage.Shown(part.Lines[0]));
                Assert.Equal(string.IsNullOrEmpty(e.Constraints) ? null : e.Constraints, WikiPage.Shown(part.Labelled("Limits")));
                Assert.Equal(e.Omission, WikiPage.Shown(part.Labelled("If left out")));
                Assert.Equal(e.Invalid, WikiPage.Shown(part.Labelled("If wrong")));
                Assert.Equal(e.Repeatable, part.Labelled("Stands in")?.EndsWith("Can be there several times.") ?? false);
                Assert.Equal(e.Text == null ? null : Joined(About(e, e.Text), SchemaText.Takes(e.Text), SchemaText.Limit(e.Text),
                        e.Text.Omission == "Required." ? "It can't be empty." : "If left out: " + e.Text.Omission),
                    WikiPage.Shown(part.Labelled("Its text")));

                var children = e.Children.Where(c => e.ChildUse(c) != Presence.Forbidden).ToList();
                string contains = part.Labelled(e.ExclusiveChildren ? "Contains one of" : "Can contain");
                Assert.Equal(children.Select(c => c.Name), Names(contains));
                Assert.Null(part.Labelled(e.ExclusiveChildren ? "Can contain" : "Contains one of"));
                foreach (var child in children)
                    Assert.Contains("[`" + child.Name + "`](#" + Anchor(PartOf(parts, child).Heading) + ")", contains);

                var attributes = e.Attributes.Where(a => a.Use != Presence.Forbidden).Select(a => new[]
                {
                    a.Name, About(e, a), Regex.Replace(Joined(SchemaText.Takes(a), SchemaText.Limit(a)), "^Takes ", ""), a.Omission
                }).ToList();
                // The schema has no text for a number that the game reads itself.
                foreach (var row in attributes.Where(r => new[] { "x", "y", "z" }.Contains(r[0])))
                    row[2] = row[2] == "" ? "A number." : row[2].Replace("In ", "A number, in ");
                Assert.Equal(attributes, Table(part, "Attribute", "What it is", "Takes", "If left out"));

                // A whole file is shown by its opening tag, everything else in full.
                string example = Assert.Single(part.Blocks).Value;
                var samples = e.Parent == null ? new[] { Examples[e.ExampleKey] }
                    : ContentSchema.All.Where(o => o.Use != Presence.Forbidden && PartOf(parts, o) == part).Select(o => Examples[o.ExampleKey]);
                Assert.Contains(samples, sample => e.Parent == null ? sample.StartsWith(example) && example.EndsWith(">")
                    : XNode.DeepEquals(XElement.Parse(sample), XElement.Parse(example)));
            }
        }

        private static string About(SchemaElement e, SchemaValue v) => Joined(v.Use == Presence.Ineffective ? "Ignored here." : null,
            v.Purpose, v.Constraints, v.Invalid == e.Invalid ? null : "If wrong: " + v.Invalid);

        private static WikiPage.Section PartOf(List<KeyValuePair<string, WikiPage.Section>> parts, SchemaElement e) =>
            parts.Single(p => p.Key == e.Name && (e.Parent == null || Names(p.Value.Labelled("Stands in")).Contains(e.Parent))).Value;

        private static string Anchor(string heading) => heading.ToLowerInvariant().Replace(",", "").Replace(' ', '-');

        [Fact]
        public void AnAnchorLineHasNoOffsetAndTakesOnlyOneFaceParent()
        {
            var line = Parts().Single(p => p.Key == "Line" && Names(p.Value.Labelled("Stands in")).Contains("Anchor")).Value;
            Assert.Null(line.Labelled("Can contain"));
            Assert.Equal("false.", line.Rows.Single(r => r[0] == "`FaceParent`")[2]);
            Assert.DoesNotContain(line.Rows, r => r[0] == "`Distance`" || r[0] == "`Yaw`");
        }

        [Fact]
        public void TheOverviewListsEveryPartWithItsPurpose()
        {
            Assert.Equal(Parts().Select(p => p.Value.Heading + ": " + WikiPage.Shown(p.Value.Lines[0])),
                Table(Elements.Sections[0], "Element", "What it is").Select(r => r[0] + ": " + r[1]));
        }

        [Fact]
        public void EverySettingHasARow()
        {
            var page = new WikiPage("All-settings");
            Assert.Equal(SettingsCatalogue.All.Select(s => s.Group).Distinct(), page.Sections.Skip(1).Select(s => s.Heading));
            foreach (var group in page.Sections.Skip(1))
                Assert.Equal(SettingsCatalogue.All.Where(s => s.Group == group.Heading).Select(s => new[]
                {
                    s.Key, Joined(s.Description, s.RelatedKey == null ? null : "Goes together with " + s.RelatedKey + "."),
                    Joined(s.Default, s.Units, s.DefaultTime == null ? null : "(" + s.DefaultTime + ")"), s.Allowed, s.Counts
                }), Table(group, "Setting", "What it does", "Default", "Accepts", "A change in chat counts"));
        }

        [Fact]
        public void EveryCommandHasASectionWithAllItsForms()
        {
            var page = new WikiPage("All-commands");
            var commands = CommandCatalogue.Default.All.OrderBy(c => c.HelpRank).ToList();
            Assert.Equal(commands.Select(c => "/sy " + c.Name), page.Sections.Skip(1).Select(s => s.Heading));
            string rules = WikiPage.Shown(string.Join("\n", page.Sections[0].Lines));
            foreach (string rule in new[] { CommandCatalogue.LexicalRules, CommandCatalogue.Coordinates, CommandCatalogue.Gps })
                Assert.Contains(rule, rules);
            for (int i = 0; i < commands.Count; i++)
            {
                var command = commands[i];
                var section = page.Sections[i + 1];
                Assert.StartsWith(command.Purpose == command.Effect ? command.Purpose : command.Purpose + " " + command.Effect,
                    WikiPage.Shown(section.Lines[0]));
                Assert.Equal(command.ForAuthors, section.Lines[0].EndsWith("For authors of content."));
                Assert.Equal(new[] { string.Join("\n", command.Forms.Select(command.Syntax)), string.Join("\n", command.Examples) },
                    section.Blocks.Select(b => b.Value));
                var words = command.Forms.SelectMany(f => f.Groups).SelectMany(g => g.Choices.Select(c =>
                    c.Syntax + "\t" + c.Description + "\t" + (g.Optional ? g.Default + "." : "It is needed.")));
                Assert.Equal(words.Distinct(), Table(section, "Word or value", "What it does", "If left out").Select(r => string.Join("\t", r)));
                bool all = command.Forms.All(f => f.Copy);
                string copies = section.Lines.SingleOrDefault(l => l.Contains("your clipboard"));
                Assert.Equal(all ? "- The answer goes into your clipboard." : command.Forms.Any(f => f.Copy)
                    ? "- Into your clipboard goes what these give: " + string.Join(", ", command.Forms.Where(f => f.Copy).Select(command.Syntax)) + "." : null,
                    WikiPage.Shown(copies));
                Assert.Equal(command.Alias != null, section.Lines.Contains("- `/sy " + command.Alias + "` does the same."));
            }
        }
    }
}
