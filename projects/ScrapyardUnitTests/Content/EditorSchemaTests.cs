using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using Scrapyard.Authoring;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Schema;
using Scrapyard.UnitTests.Prefabs;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    public class EditorSchemaTests
    {
        private static readonly string Root = RepositoryPaths.Root;
        private static readonly string Fixtures = Path.Combine(Root, "projects/ScrapyardUnitTests/Content");
        private static readonly string Restricted = Path.Combine(Fixtures, "SchemaExamples/Restricted.xml");
        private static readonly SchemaExamples Examples = new SchemaExamples(Root);
        private static readonly byte[] Bytes = new EditorSchema(Examples).Render();
        private static readonly XmlSchemaSet Schema = Compile();

        private static XmlSchemaSet Compile()
        {
            var set = new XmlSchemaSet { XmlResolver = null };
            using (var reader = XmlReader.Create(new MemoryStream(Bytes))) set.Add(null, reader);
            set.Compile();
            return set;
        }

        internal static List<string> Errors(XDocument doc)
        {
            var errors = new List<string>();
            doc.Validate(Schema, (s, e) => errors.Add(e.Message));
            return errors;
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("de-DE")]
        public void BothPublishedFilesMatchTheRenderer(string culture)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo(culture);
                var actual = new EditorSchema(new SchemaExamples(Root)).Render();
                Assert.DoesNotContain((byte)13, actual);
                Assert.Equal((byte)'<', actual[0]);
                foreach (var mod in new[] { "ScrapyardCore", "ScrapyardExample" })
                    Assert.Equal(File.ReadAllBytes(Path.Combine(Root, "mods", mod, "Scrapyard/Scrapyard.xsd")), actual);
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Fact]
        public void EditorAnnotatesBothRootsAndEveryLocalDeclaration()
        {
            XNamespace xs = XmlSchema.Namespace;
            var schema = XDocument.Load(new MemoryStream(Bytes)).Root;
            Assert.Equal(new[] { "ScrapyardManifest", "ScrapyardContent" }, schema.Elements(xs + "element").Select(x => (string)x.Attribute("name")));
            foreach (var declaration in schema.Descendants().Where(x => x.Name == xs + "attribute" || x.Name == xs + "element"))
            {
                var paragraphs = declaration.Element(xs + "annotation").Elements(xs + "documentation").Select(x => x.Value).ToList();
                Assert.DoesNotContain(paragraphs, string.IsNullOrWhiteSpace);
                Assert.InRange(paragraphs.Count, 4, 6);
                Assert.Contains("example", paragraphs.Last(), StringComparison.OrdinalIgnoreCase);
                // The editor takes them for HTML: a tag would vanish.
                Assert.DoesNotContain(paragraphs, p => p.Contains("<"));
                if (declaration.Name == xs + "element")
                    Assert.Contains(": <" + (string)declaration.Attribute("name"), WebUtility.HtmlDecode(paragraphs.Last()));
                Assert.Null(declaration.Attribute("default"));
                Assert.Null(declaration.Attribute("fixed"));
            }
            foreach (var context in ContentSchema.All.Where(e => e.Use != Presence.Forbidden))
            {
                var type = schema.Elements(xs + "complexType").Single(t => (string)t.Attribute("name") == context.ExampleKey.Replace('/', '_') + "Type");
                Assert.Equal(context.Attributes.Where(a => a.Use != Presence.Forbidden).Select(a => a.Name),
                    type.Descendants(xs + "attribute").Select(a => (string)a.Attribute("name")));
                foreach (var a in type.Descendants(xs + "attribute"))
                {
                    var value = context.Attribute((string)a.Attribute("name"));
                    Assert.Equal(value.Use == Presence.Required, (string)a.Attribute("use") == "required");
                    Assert.Equal(value.Choices, a.Descendants(xs + "enumeration").Select(x => (string)x.Attribute("value")));
                }
                Assert.Equal(context.Children.Where(c => context.ChildUse(c) != Presence.Forbidden).Select(c => c.Name),
                    type.Descendants(xs + "element").Select(c => (string)c.Attribute("name")));
            }
        }

        [Fact]
        public void RemovingEachRequiredAttributeFromAValidDocumentFailsAtThatAttribute()
        {
            var tested = new HashSet<string>();
            foreach (string file in SchemaExamples.Documents)
            {
                var document = XDocument.Load(Path.Combine(Fixtures, file));
                Assert.Empty(Errors(document));
                foreach (var node in document.Descendants())
                {
                    var context = ContentSchema.Find(node.Parent?.Name.LocalName, node.Name.LocalName);
                    foreach (var field in context.Attributes.Where(a => a.Use == Presence.Required))
                    {
                        if (!tested.Add(field.ExampleKey)) continue;
                        var attribute = node.Attribute(field.Name);
                        Assert.NotNull(attribute);
                        attribute.Remove();
                        Assert.Contains(field.Name, Assert.Single(Errors(document)));
                        node.Add(attribute);
                    }
                }
            }
            Assert.Contains("Rule/Datapads/@From", tested);
            var expected = ContentSchema.All.Where(e => e.Use != Presence.Forbidden).SelectMany(e => e.Attributes)
                .Where(a => a.Use == Presence.Required).Select(a => a.ExampleKey);
            Assert.Equal(expected.OrderBy(k => k), tested.OrderBy(k => k));
        }

        [Fact]
        public void ChildGroupsKeepCardinalitiesAndPlacementAlternatives()
        {
            XNamespace xs = XmlSchema.Namespace;
            var schema = XDocument.Load(new MemoryStream(Bytes)).Root;
            foreach (var e in ContentSchema.All.Where(e => e.Use != Presence.Forbidden))
            {
                var children = e.Children.Where(c => e.ChildUse(c) != Presence.Forbidden).ToArray();
                if (children.Length == 0) continue;
                var type = schema.Elements(xs + "complexType").Single(t => (string)t.Attribute("name") == e.ExampleKey.Replace('/', '_') + "Type");
                var group = type.Elements().First();
                if (e.Name == "SlotProfile")
                {
                    Assert.Equal(xs + "choice", group.Name);
                    Assert.Equal("0", (string)group.Attribute("minOccurs"));
                    Assert.Equal("1", (string)group.Attribute("maxOccurs") ?? "1");
                }
                else if (children.Length > 1 && children.Any(c => c.Repeatable))
                {
                    Assert.Equal(xs + "choice", group.Name);
                    Assert.Equal(e.Name == "Rule" ? "1" : "0", (string)group.Attribute("minOccurs"));
                    Assert.Equal("unbounded", (string)group.Attribute("maxOccurs"));
                }
                else Assert.Equal(xs + (children[0].Repeatable ? "sequence" : "all"), group.Name);

                foreach (var node in group.Elements(xs + "element"))
                {
                    var child = children.Single(c => c.Name == (string)node.Attribute("name"));
                    bool choice = group.Name == xs + "choice";
                    Assert.Equal(choice || child.Use == Presence.Required ? "1" : "0", (string)node.Attribute("minOccurs") ?? "1");
                    Assert.Equal(!choice && child.Repeatable ? "unbounded" : "1", (string)node.Attribute("maxOccurs") ?? "1");
                }
            }
        }

        [Fact]
        public void PositiveDocumentsCoverEveryUsableExampleInContext()
        {
            var positive = new HashSet<string>();
            foreach (string file in SchemaExamples.Documents)
            {
                var doc = XDocument.Load(Path.Combine(Fixtures, file));
                Assert.Empty(Errors(doc));
                foreach (var element in doc.Descendants())
                {
                    var e = ContentSchema.Find(element.Parent?.Name.LocalName, element.Name.LocalName);
                    if (Examples[e.ExampleKey] == element.ToString(SaveOptions.DisableFormatting)) positive.Add(e.ExampleKey);
                    foreach (var a in e.Attributes)
                        if ((string)element.Attribute(a.Name) == Examples[a.ExampleKey]) positive.Add(a.ExampleKey);
                    if (e.Text != null && element.Value.Trim() == Examples[e.Text.ExampleKey]) positive.Add(e.Text.ExampleKey);
                }
            }
            foreach (var e in ContentSchema.All)
            {
                Assert.Equal(e.Use != Presence.Forbidden, positive.Contains(e.ExampleKey));
                if (e.Text != null) Assert.Contains(e.Text.ExampleKey, positive);
                foreach (var a in e.Attributes)
                {
                    bool restricted = e.Use == Presence.Forbidden || a.Use == Presence.Forbidden || a.Use == Presence.Ineffective;
                    Assert.True(restricted != positive.Contains(a.ExampleKey), a.ExampleKey);
                }
            }
        }

        [Theory]
        [InlineData("Complete")]
        [InlineData("Workshop")]
        public void TheValidContentOfTheOtherTestsIsAccepted(string folder)
        {
            var files = Directory.GetFiles(Path.Combine(Fixtures, folder), "*.xml", SearchOption.AllDirectories);
            Assert.NotEmpty(files);
            foreach (string file in files) Assert.Empty(Errors(XDocument.Load(file)));
        }

        [Fact]
        public void ShippedContentAndArbitraryOrderAreAccepted()
        {
            foreach (string mod in new[] { "ScrapyardExample", "ScrapyardExampleAddOn" })
            {
                var files = Directory.GetFiles(Path.Combine(Root, "mods", mod, "Scrapyard"), "*.xml", SearchOption.AllDirectories);
                Assert.NotEmpty(files);
                foreach (string file in files) Assert.Empty(Errors(XDocument.Load(file)));
            }
            Assert.Empty(Errors(XDocument.Parse("<ScrapyardContent><Structure Prefab='P'><Slot Ref='A'/><Footprint>" +
                "<Max x='1' y='1' z='1'/><Min x='0' y='0' z='0'/></Footprint><Slot Ref='B'/></Structure></ScrapyardContent>")));
        }

        [Theory]
        [InlineData("<Theme Id='T'/>", "Theme")]
        [InlineData("<ScrapyardManifest SchemaVersion='2' Id='X'/>", "SchemaVersion")]
        [InlineData("<ScrapyardManifest SchemaVersion='1' Id='X'><Settings/></ScrapyardManifest>", "Settings")]
        [InlineData("<ScrapyardManifest Id='X'/>", "SchemaVersion")]
        [InlineData("<ScrapyardContent><Structure Id='X'/></ScrapyardContent>", "Prefab")]
        [InlineData("<ScrapyardContent><Pool Id='P' Mode='Merge'/></ScrapyardContent>", "Mode")]
        [InlineData("<ScrapyardContent><Pool Id='P' Wieght='2'/></ScrapyardContent>", "Wieght")]
        [InlineData("<ScrapyardContent><Pool Id='P'><Slot/></Pool></ScrapyardContent>", "Slot")]
        [InlineData("<ScrapyardContent><Theme Id='T'><Signal Enabled='1'/></Theme></ScrapyardContent>", "Enabled")]
        [InlineData("<ScrapyardContent><Theme Id='T'><Signal Colour='red'/></Theme></ScrapyardContent>", "Colour")]
        [InlineData("<ScrapyardContent><Theme Id='T'><Conditions><Atmosphere>Maybe</Atmosphere></Conditions></Theme></ScrapyardContent>", "Atmosphere")]
        [InlineData("<ScrapyardContent><Theme Id='T'><Anchor><Line><Offset x='1' z='0'/></Line></Anchor></Theme></ScrapyardContent>", "Offset")]
        [InlineData("<ScrapyardContent><SlotProfile Id='P' Chance='true'/></ScrapyardContent>", "Chance")]
        [InlineData("<ScrapyardContent><SlotProfile Id='P' Count='2.5'/></ScrapyardContent>", "Count")]
        [InlineData("<ScrapyardContent><SlotProfile Id='P'><Scatter Distance='2 - 5'/></SlotProfile></ScrapyardContent>", "Distance")]
        [InlineData("<ScrapyardManifest Id='A.B' SchemaVersion='1'/>", "Id")]
        [InlineData("<ScrapyardContent><Structure Prefab=''/></ScrapyardContent>", "Prefab")]
        [InlineData("<ScrapyardContent><Structure Prefab='P' Id=''/></ScrapyardContent>", "Id")]
        [InlineData("<ScrapyardContent><Pool Id='P'><Entry Ref=''/></Pool></ScrapyardContent>", "Ref")]
        [InlineData("<ScrapyardContent><LootRules Id='L'><Rule Container='C' Count='1'><Block Type='T'/><Datapads/></Rule></LootRules></ScrapyardContent>", "From")]
        [InlineData("<ScrapyardContent><SlotProfile Id='P'><Scatter Distance='2'/><Line/></SlotProfile></ScrapyardContent>", "Line")]
        [InlineData("<ScrapyardContent><SlotProfile Id='P'><Scatter Distance='2'/><Pinned><Offset x='1' y='0' z='0'/></Pinned></SlotProfile></ScrapyardContent>", "Pinned")]
        [InlineData("<ScrapyardContent><Structure Prefab='P'><Pivot x='0' z='0'/></Structure></ScrapyardContent>", "y")]
        public void EditorRejectsBadNamesTypesAndPlacements(string xml, string offendingName)
        {
            string message = Assert.Single(Errors(XDocument.Parse(xml)));
            Assert.Contains("'" + offendingName + "'", message);
        }

        private static ContentRegistry Load(string manifest)
        {
            var files = new FakeContentFiles();
            files.AddFile(files.AddMod("Limits"), ContentFileReader.ManifestPath, manifest);
            return ContentLoader.Load(files, FakeGameData.For(manifest));
        }

        [Theory]
        [InlineData("true", false)]
        [InlineData("false", true)]
        public void OnlyDirectAnchorLinesCanRestrictFaceParentInTheEditor(string flag, bool anchorValid)
        {
            foreach (bool anchor in new[] { true, false })
            foreach (bool profile in new[] { true, false })
            {
                string line = "<Line FaceParent='" + flag + "'" + (anchor ? "" : " Distance='2'") + "/>";
                string tag = anchor ? "Anchor" : "Slot";
                string xml = "<ScrapyardManifest Id='M' SchemaVersion='1'><Structure Prefab='P'/>" +
                    (profile ? "<SlotProfile Id='L'>" + line + "</SlotProfile>" : "") +
                    "<Theme Id='T' Owner='A'>" + (anchor ? "" : "<Anchor Ref='P'/>") +
                    "<" + tag + " Ref='P'" + (profile ? " Profile='L'>" : ">" + line) +
                    "</" + tag + "></Theme></ScrapyardManifest>";
                var errors = Errors(XDocument.Parse(xml));
                if (!profile && anchor && !anchorValid) Assert.Contains("FaceParent", Assert.Single(errors));
                else Assert.Empty(errors);
                var registry = Load(xml);
                if (anchor && !anchorValid)
                {
                    Assert.Empty(registry.Themes);
                    Assert.Contains(registry.Log.Messages, m => m.Text.Contains("no Yaw and no FaceParent"));
                }
                else
                {
                    Assert.Single(registry.Themes);
                    Assert.Empty(registry.Log.Messages);
                }
            }
        }

        [Fact]
        public void ValidSpellingsLoadAndValidateInCombination()
        {
            string schema = System.Text.Encoding.UTF8.GetString(Bytes);
            Assert.Contains("&#x85;", schema);
            Assert.DoesNotContain("\u0085", schema);
            foreach (string air in new[] { "Any", " Required ", "\u00a0Forbidden\u00a0", "&#x85;Any&#x85;" })
            foreach (string amount in new[] { "1", "01-2", "2-2" })
            foreach (string distance in new[] { "0", ".5-2.", "0.5", "10-10" })
            foreach (string number in new[] { "-0", "+.5", "0.01", "1." })
            {
                string xml = "<ScrapyardManifest SchemaVersion='1' Id='Valid_1-a'>" +
                    "<Structure Prefab='P' GroundOffset='" + number + "' Processing='' Loot=''/>" +
                    "<Theme Id='Theme' Owner='TAG' Weight='1.'>" +
                    "<Conditions><Atmosphere>" + air + "</Atmosphere></Conditions>" +
                    "<Signal Enabled='true' Label='Épave' Colour='#a1B2c3'/>" +
                    "<Anchor Ref='P'/><Slot Ref='P' Required='false' Count='" + amount + "' Chance='+.5'>" +
                    "<Scatter FaceParent='true' Yaw='-360' Distance='" + distance + "'/>" +
                    "</Slot></Theme></ScrapyardManifest>";
                var registry = Load(xml);
                Assert.Empty(registry.Log.Messages.Select(m => xml + " " + m));
                Assert.Single(Assert.Single(registry.Themes).Value.Slots);
                Assert.Empty(Errors(XDocument.Parse(xml)).Select(e => xml + " " + e));
            }
        }

        [Theory]
        [InlineData("0 180", true)]
        [InlineData("0   -22.5 +.5 1.", true)]
        [InlineData("90", true)]
        [InlineData("0,180", false)]
        [InlineData(" 90", false)]
        [InlineData("90 ", false)]
        [InlineData("90 x", false)]
        [InlineData("0-180", false)]
        [InlineData("", false)]
        public void AListOfYawsIsReadAlikeByBothReaders(string yaws, bool valid)
        {
            foreach (string placement in new[] { "<Scatter Distance='1' Yaw='{0}'/>", "<Pinned Yaw='{0}'><Offset x='1' y='2' z='3'/></Pinned>" })
            {
                string xml = "<ScrapyardManifest Id='V' SchemaVersion='1'><SlotProfile Id='Test'>" + string.Format(placement, yaws) +
                    "</SlotProfile></ScrapyardManifest>";
                Assert.Equal(valid, Errors(XDocument.Parse(xml)).Count == 0);
                Assert.Equal(valid, Load(xml).Log.ErrorCount == 0);
            }

            string line = "<ScrapyardManifest Id='V' SchemaVersion='1'><SlotProfile Id='Test'><Line Yaw='" + yaws + "'/></SlotProfile></ScrapyardManifest>";
            Assert.Equal(yaws == "90", Errors(XDocument.Parse(line)).Count == 0);
            Assert.Equal(yaws == "90", Load(line).Log.ErrorCount == 0);
        }

        [Fact]
        public void OnlyOneProfilePlacementIsAllowedAndAnEmptyProfileIsLegal()
        {
            foreach (string body in new[] { "", "<Scatter Distance='1'/>", "<Line/>",
                "<Pinned><Offset x='1' y='2' z='3'/></Pinned>" })
            {
                string xml = "<ScrapyardManifest Id='V' SchemaVersion='1'><SlotProfile Id='Test'>" + body +
                    "</SlotProfile></ScrapyardManifest>";
                Assert.Empty(Errors(XDocument.Parse(xml)));
                Assert.Equal(0, Load(xml).Log.ErrorCount);
            }
            const string two = "<ScrapyardManifest Id='V' SchemaVersion='1'><SlotProfile Id='Test'>" +
                "<Line/><Scatter Distance='1'/></SlotProfile></ScrapyardManifest>";
            Assert.Contains(Load(two).Log.Messages, m => m.Text.Contains("more than one placement"));
            Assert.Contains("Scatter", Assert.Single(Errors(XDocument.Parse(two))));
        }

        [Fact]
        public void FormsWithOptionalDigitsAreAcceptedByBothReaders()
        {
            const string xml = "<ScrapyardManifest Id='Limits' SchemaVersion='1'><Structure Prefab='P' GroundOffset='+.5'/>" +
                "<Theme Id='T' Owner='SCRAP'><Anchor Ref='P'/><Slot Ref='P' Count='01-2' Chance='1.'>" +
                "<Scatter Distance='.5-2.'/></Slot></Theme></ScrapyardManifest>";
            Assert.Empty(Errors(XDocument.Parse(xml)));
            Assert.Empty(Load(xml).Log.Messages);
        }

        [Fact]
        public void AnchorWarningsAndForbiddenExamplesHaveDifferentConsequences()
        {
            var doc = XDocument.Load(Restricted);
            var registry = Load(doc.ToString());
            Assert.Equal(5, registry.Log.ErrorCount);
            Assert.Equal(1, registry.Log.WarningCount);
            Assert.Contains(registry.Log.Messages, m => m.Text.Contains("Required has no effect"));
            Assert.Equal("Limits/Warning", Assert.Single(registry.Themes).Key);
            Assert.Equal(Presence.Ineffective, ContentSchema.Find("Theme", "Anchor").Attribute("Required").Use);
            foreach (var theme in doc.Root.Elements("Theme"))
            {
                var single = new XDocument(new XElement("ScrapyardContent", theme));
                Assert.Equal((string)theme.Attribute("Id") == "Warning", Errors(single).Count == 0);
            }
        }

        [Fact]
        public void EditorExplainsFailuresThatDependOnTheResolvedContent()
        {
            XNamespace xs = XmlSchema.Namespace;
            var schema = XDocument.Load(new MemoryStream(Bytes)).Root;
            string Help(string type, string field) => schema.Elements(xs + "complexType")
                .Single(t => (string)t.Attribute("name") == type + "Type")
                .Descendants().Single(n => (string)n.Attribute("name") == field)
                .Element(xs + "annotation").Value;

            Assert.DoesNotContain("true or false", Help("Anchor_Line", "FaceParent"));
            Assert.Contains("Value: a number from 0 to 90, in degrees.", Help("ScrapyardContent_Structure", "MaxSlope"));
            Assert.Contains("Value: true or false.", Help("Theme_Signal", "Enabled"));
            Assert.Contains("At least 1, also when it comes from the SlotProfile.", Help("Theme_Anchor", "Chance"));
            Assert.Contains("Value: an id, or ModId/Id", Help("ScrapyardContent_Structure", "Processing"));
            Assert.Contains("put commas between them", Help("ScrapyardContent_Structure", "Processing"));
            Assert.Contains("with commas between them", Help("Conditions_Planets", "Allowed"));
            Assert.Contains("If left out: false.", Help("Slot_Pinned", "OnGround"));
            Assert.Contains("If left out: false.", Help("Slot_Scatter", "FaceParent"));
            Assert.Contains("can't have a NothingWeight", Help("Theme_Anchor", "Ref"));
            Assert.Contains("Otherwise the theme isn't used", Help("Theme_Anchor", "Ref"));
            Assert.Contains("a pool inside that pool", Help("ScrapyardContent_Pool", "NothingWeight"));
            Assert.Contains("its first grid always spawns", Help("ScrapyardManifest_Pool", "NothingWeight"));
            Assert.Contains("an entry that another mod added", Help("Theme_Anchor", "Ref"));
            Assert.Contains("exactly one large grid", Help("Pool_Entry", "ForceStatic"));
            foreach (var parent in new[] { "Slot", "Anchor", "Pool" })
                foreach (var name in new[] { "Profile", "ForceStatic", "GroundOffset", "MaxSlope", "MaxHeightVariation", "Processing", "Loot" })
                    Assert.Contains("Only together with Prefab", Help(parent + "_Entry", name));
            foreach (var type in new[] { "Rule_Block", "ProcessingRules_RemoveBlocks", "ProcessingRules_ClearInventories" })
                foreach (var field in new[] { "Type", "Subtype" })
                    Assert.Contains("gives a warning and matches nothing", Help(type, field));
            Assert.Contains("That is also so if the container type has no items", Help("LootRules_Rule", "Container"));
            Assert.Contains("only for dynamic grids", Help("Structure_Slot", "Pinned"));
            Assert.Contains("With 0 nothing spawns, and you get a warning", Help("Theme_Slot", "Count"));
            Assert.Contains("warning", Help("Structure_Slot", "Chance"));
            Assert.DoesNotContain("With 0", Help("Theme_Anchor", "Chance"));
            Assert.Contains("If you add slots to another mod's theme and a required one has a mistake", Help("Theme_Slot", "Required"));
            Assert.Contains("neither is its parent, unless the slot itself has Required=\"false\"", Help("Entry_Slot", "Profile"));
            Assert.Contains("A structure and a pool can't have the same Id either", Help("Pool_Entry", "Id"));
            Assert.Contains("For a pool, the Weight of all its entries together, plus its NothingWeight", Help("Pool_Entry", "Weight"));
            Assert.Contains("A structure and a pool can't have the same Id either", Help("ScrapyardManifest_Pool", "Id"));
            string profile = Help("ScrapyardContent_Pool", "Profile");
            Assert.Contains("If this isn't a valid id, the pool isn't used", profile);
            Assert.Contains("no profile with this id, only these structures aren't used", profile);
        }

        [Theory]
        [InlineData("Missing", true)]
        [InlineData("bad/name/extra", false)]
        public void PoolSurvivalDependsOnWhetherTheProfileNameCanBeParsed(string profile, bool survives)
        {
            var registry = Load("<ScrapyardManifest Id='Limits' SchemaVersion='1'><Structure Prefab='Bench'/>" +
                "<Pool Id='Choices' Profile='" + profile + "'><Entry Ref='Bench'/><Entry Prefab='Shed'/></Pool></ScrapyardManifest>");
            Assert.True(registry.Log.ErrorCount > 0);
            Assert.Equal(survives, registry.Pools.ContainsKey("Limits/Choices"));
            Assert.False(registry.Structures.ContainsKey("Limits/Shed"));
            Assert.True(registry.Structures.ContainsKey("Limits/Bench"));
        }

        [Fact]
        public void ResolutionAndCrossFieldChecksStillBelongToTheLoader()
        {
            const string xml = "<ScrapyardManifest Id='Limits' SchemaVersion='1'><Theme Id='T' Owner='SCRAP'>" +
                "<Anchor Ref='Missing'/></Theme></ScrapyardManifest>";
            Assert.Empty(Errors(XDocument.Parse(xml)));
            var registry = Load(xml);
            Assert.Empty(registry.Themes);
            Assert.Contains(registry.Log.Messages, m => m.Text.Contains("Missing"));
        }

        [Fact]
        public void ProbabilityIsCheckedAgainstTheReaderIndependentlyOfXmlStorageType()
        {
            var chance = ContentSchema.Find("ScrapyardManifest", "SlotProfile").Attribute("Chance");
            string sample = Examples[chance.ExampleKey];
            var log = new ContentLog();
            Assert.True(Fields.SlotChance.TryRead(sample, default, log, out float? value));
            Assert.Equal(0.7f, value);
            Assert.Same(ContentRules.Probability, chance.Rule);
            Assert.Equal(ValueKind.Probability, chance.Kind);
            Assert.Equal(0f, chance.Minimum);
            Assert.Equal(1f, chance.Maximum);
        }
    }
}
