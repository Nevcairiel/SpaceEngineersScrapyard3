using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.UnitTests.Content;
using Scrapyard.UnitTests.Prefabs;
using Xunit;

namespace Scrapyard.UnitTests.Wiki
{
    /// <summary>
    /// Every XML example of the written pages loads without an error and without a warning, and fits
    /// the schema. An example is seldom a whole file, so the test adds what has to stand around it,
    /// and only that, as anything unused would give warnings of its own.
    /// </summary>
    public class WikiExampleTests
    {
        private const string ContentPath = "Scrapyard/Farm.xml";

        // The examples of this one are loaded by CompleteContentTests and EditorSchemaTests.
        private const string Generated = "Content-elements";

        private static readonly string[] Definitions =
            { "Structure", "Pool", "Theme", "StructureProfile", "SlotProfile", "LootRules", "DatapadSet", "ProcessingRules" };

        // It has a GroundOffset below 0, which only a static grid can have.
        private static readonly string[] StaticPrefabs = { "My Hangar" };

        private static List<string> Blocks(string page) =>
            new WikiPage(page).Sections.SelectMany(s => s.Blocks).Where(b => b.Key == "xml").Select(b => b.Value).ToList();

        public static IEnumerable<object[]> Examples => WikiPage.All.Where(p => p != Generated)
            .SelectMany(p => Enumerable.Range(1, Blocks(p).Count).Select(i => new object[] { p, i }));

        [Fact]
        public void NoExampleIsPassedOver()
        {
            var pages = WikiPage.All.Where(p => p != Generated).Select(p => new WikiPage(p)).ToList();
            Assert.Equal(pages.Sum(p => Regex.Matches(p.Text, "```xml").Count), Examples.Count());
            Assert.InRange(Examples.Count(), 26, int.MaxValue);
            Assert.DoesNotContain(pages.SelectMany(p => p.Sections).SelectMany(s => s.Blocks), b => b.Key != "xml" && b.Value.TrimStart().StartsWith("<", StringComparison.Ordinal));
        }

        [Theory]
        [MemberData(nameof(Examples))]
        public void ExampleLoads(string page, int number)
        {
            var blocks = Blocks(page);
            string text = blocks[number - 1].Trim();
            string first = Regex.Match(text, @"^(?:<\?xml.*?\?>\s*)?<(\w+)").Groups[1].Value;
            // The game reads these, not Scrapyard.
            if (first == "Definitions") { XDocument.Parse(text); return; }

            if (first == "ScrapyardManifest" || first == "ScrapyardContent")
            {
                // An opening tag alone shows what an editor needs.
                if (!text.Contains("</" + first)) text += "</" + first + ">";
                bool manifest = first == "ScrapyardManifest";
                // The manifest and the file it lists stand one behind the other and are one mod.
                string beside = manifest ? blocks.ElementAtOrDefault(number) : number > 1 ? blocks[number - 2] : null;
                bool pair = (manifest ? text : beside)?.Contains("<File>" + ContentPath + "</File>") == true;
                if (manifest) AssertLoads(text, pair ? beside.Trim() : null);
                else AssertLoads(pair ? beside.Trim() : Manifest("MyMod", true), text);
                return;
            }

            var root = XElement.Parse("<r>" + text + "</r>");
            Assert.Empty(root.Nodes().OfType<XText>());
            var elements = root.Elements().ToList();
            // Definitions stand side by side in a file. Two slots or pins are two ways to write one thing.
            if (Definitions.Contains(first)) AssertLoads(Manifest("MyMod", true), Surround(elements).ToString());
            else foreach (var element in elements) AssertLoads(Manifest("MyMod", true), Surround(new List<XElement> { element }).ToString());
        }

        private static string Manifest(string id, bool file) => new XElement("ScrapyardManifest", new XAttribute("SchemaVersion", "1"), new XAttribute("Id", id),
            file ? new XElement("File", ContentPath) : null, new XElement("Defaults", new XAttribute("Owner", "SCRAP"))).ToString();

        /// <summary>A content file with the elements in their place, a use for each and what they name.</summary>
        private static XElement Surround(List<XElement> elements)
        {
            var theme = new XElement("Theme", new XAttribute("Id", "TestTheme"), new XElement("Anchor", new XAttribute("Ref", "TestAnchor")));
            var file = new XElement("ScrapyardContent");
            Action<string> use = id => theme.Add(new XElement("Slot", new XAttribute("Ref", id), new XElement("Scatter", new XAttribute("Distance", "5-10"))));
            Func<XElement, XElement> rules = rule => new XElement("LootRules", new XAttribute("Id", "TestLoot"),
                new XElement("Rule", new XAttribute("Container", "TestType"), new XAttribute("Count", "1"), rule));
            foreach (var element in elements)
            {
                string name = element.Name.LocalName, id = Id(element);
                if (Definitions.Contains(name)) file.Add(element);
                switch (name)
                {
                    case "Theme": break;
                    case "Structure": use(id); break;
                    // What is added to another mod's pool is used there.
                    case "Pool": if (!Extends(element)) use(id); break;
                    case "StructureProfile":
                        if (elements.Any(e => (string)e.Attribute("Profile") == id)) break;
                        file.Add(new XElement("Structure", new XAttribute("Prefab", "TestStructure"), new XAttribute("Profile", id)));
                        use("TestStructure");
                        break;
                    case "ProcessingRules":
                        file.Add(new XElement("Structure", new XAttribute("Prefab", "TestStructure"), new XAttribute("Processing", id)));
                        use("TestStructure");
                        break;
                    case "SlotProfile": theme.Add(new XElement("Slot", new XAttribute("Ref", "TestStructure"), new XAttribute("Profile", id))); break;
                    case "LootRules": theme.SetAttributeValue("Loot", id); break;
                    case "DatapadSet":
                        file.Add(rules(new XElement("Block", new XAttribute("Type", "CargoContainer"))));
                        file.Descendants("Rule").Single().Add(new XElement("Datapads", new XAttribute("From", id)));
                        theme.SetAttributeValue("Loot", "TestLoot");
                        break;
                    case "Block": file.Add(rules(element)); theme.SetAttributeValue("Loot", "TestLoot"); break;
                    case "Slot": theme.Add(element); break;
                    case "Pinned": theme.Add(new XElement("Slot", new XAttribute("Ref", "TestStructure"), element)); break;
                    case "Conditions":
                    case "Signal": theme.AddFirst(element); break;
                    default: throw new InvalidOperationException("No place is known for the example <" + name + ">.");
                }
            }
            if (elements.All(e => e.Name != "Theme")) file.Add(theme);

            // What is named and not there. Another mod's things come with that mod.
            foreach (string id in Missing(file, "Ref", "Structure", "Pool"))
                file.Add(new XElement("Structure", new XAttribute("Prefab", id)));
            // An example that brings a profile means that one, so another name in it is a mistake.
            foreach (string id in elements.Any(e => e.Name == "StructureProfile") ? new List<string>() : Missing(file, "Profile", "StructureProfile", "SlotProfile"))
                file.Add(new XElement("StructureProfile", new XAttribute("Id", id), new XAttribute("MaxSlope", "8")));
            foreach (string id in Missing(file, "From", "DatapadSet"))
                file.Add(new XElement("DatapadSet", new XAttribute("Id", id), new XElement("Datapad", new XAttribute("Title", "Test"), "Text")));
            return file;
        }

        private static string Id(XElement definition) => (string)definition.Attribute("Id") ?? (string)definition.Attribute("Prefab");

        private static bool Extends(XElement definition) => (string)definition.Attribute("Mode") == "Extend";

        private static List<string> Missing(XElement file, string attribute, params string[] kinds)
        {
            var there = new HashSet<string>(file.Descendants().Where(e => kinds.Contains(e.Name.LocalName) || e.Name == "Entry" && kinds.Contains("Structure")).Select(Id));
            return file.Descendants().Attributes(attribute).Select(a => a.Value).Distinct().Where(v => !there.Contains(v)).ToList();
        }

        private static void AssertLoads(string manifest, string content)
        {
            var files = new FakeContentFiles();
            var documents = new[] { manifest, content }.Where(d => d != null).Select(XDocument.Parse).ToList();
            foreach (var extended in documents.SelectMany(d => d.Descendants()).Where(Extends))
            {
                string[] id = Id(extended).Split('/');
                var other = files.AddMod(id[0]);
                files.AddFile(other, ContentFileReader.ManifestPath, Manifest(id[0], true));
                var entry = new XElement("Entry", new XAttribute("Prefab", "TestOther"));
                files.AddFile(other, ContentPath, Surround(new List<XElement> { new XElement(extended.Name, new XAttribute("Id", id[1]),
                    extended.Name == "Theme" ? new XElement("Anchor", entry) : entry) }).ToString());
            }
            var mod = files.AddMod("MyMod");
            files.AddFile(mod, ContentFileReader.ManifestPath, manifest);
            if (content != null) files.AddFile(mod, ContentPath, content);

            var game = new FakeGameData { AnyDefinition = true };
            var blocks = documents.SelectMany(d => d.Descendants("Block")).ToList();
            foreach (string name in documents.SelectMany(d => d.Descendants()).Attributes("Prefab").Select(a => a.Value).Concat(new[] { "TestOther" }).Distinct())
            {
                // So large that a pin of an example lies inside of its parent.
                var prefab = new PrefabBuilder(name).Grid(true, StaticPrefabs.Contains(name));
                for (int i = 0; i < 6; i++) prefab.Armor(i, i, i);
                for (int i = 0; i < blocks.Count; i++)
                    prefab.Block((string)blocks[i].Attribute("Type"), (string)blocks[i].Attribute("Subtype") ?? "", i, 0, 6);
                game.With(prefab.Build());
            }

            var problems = ContentLoader.Load(files, game).Log.Messages
                .Where(m => m.Severity == ContentSeverity.Error || m.Severity == ContentSeverity.Warning)
                .Select(m => m.Severity + ": " + m.Kind + " " + m.Id + ": " + m.Text)
                .Concat(documents.SelectMany(EditorSchemaTests.Errors).Select(e => "Schema: " + e));
            Assert.Empty(problems);
        }
    }
}
