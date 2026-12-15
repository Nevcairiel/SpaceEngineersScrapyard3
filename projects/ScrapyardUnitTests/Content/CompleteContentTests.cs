using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Xml.Linq;
using Scrapyard.Engine;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Content.Schema;
using Scrapyard.Engine.Content.Xml;
using Scrapyard.Engine.Prefabs;
using Scrapyard.UnitTests.Prefabs;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    /// <summary>
    /// Compares the registry and the sources of resolved values for both sets of valid
    /// content. Complete also has to use every schema name and give every definition
    /// field a value somewhere.
    /// </summary>
    public class CompleteContentTests
    {
        private static readonly string Content = Path.Combine(RepositoryPaths.Root, "projects", "ScrapyardUnitTests", "Content");
        private static readonly string Folder = Path.Combine(Content, "Complete");
        private static readonly string Examples = Path.Combine(Content, "SchemaExamples");
        private static readonly string[] ModFolders = { "Complete", "CompleteAddOn" };

        // Known names that no content can use without a message: an anchor is a slot, but
        // the only placement it may state is a line, and Required says nothing on it.
        private static readonly string[] NeverValid = { "Anchor/Scatter", "Anchor/Pinned", "Anchor/Required" };

        // Fields that are only set when something is wrong with the content.
        private static readonly string[] OnlySetOnMistakes = { "PoolDef.LostEntries" };

        internal static ContentRegistry Load()
        {
            var files = new FolderContentFiles();
            foreach (string mod in ModFolders)
                files.AddMod(Path.Combine(Folder, mod));
            return ContentLoader.Load(files, Prefabs());
        }

        internal static ContentRegistry LoadSchemaExamples()
        {
            var files = new FolderContentFiles();
            files.AddMod(Examples);
            return ContentLoader.Load(files, FakeGameData.For(
                File.ReadAllText(Path.Combine(Examples, ContentFileReader.ManifestPath)),
                File.ReadAllText(Path.Combine(Examples, "Scrapyard", "More.xml"))));
        }

        // Three prefabs built by hand, so that every part of a measure has a value somewhere;
        // every other name gives one dynamic large grid with the blocks the loot rules name.
        private static FakeGameData Prefabs()
        {
            string[] xml = Directory.GetFiles(Folder, "*.xml", SearchOption.AllDirectories).Select(File.ReadAllText).ToArray();
            return FakeGameData.For(xml)
                // One dynamic grid, which ForceStatic makes static; one block goes with StripA.
                // The reactor is what its own loot fills.
                .With(new PrefabBuilder("Hangar Prefab")
                    .Grid().Armor(0, 0, 0).Block("Reactor", "LargeReactor", 1, 0, 0).Armor(0, 0, 1)
                    .Block("CargoContainer", "Small", 0, 1, 0, b => b.Name = "DeleteMe")
                    .Build())
                // A static grid that loses its Remote Control and one named block, keeps a
                // block with a computer, and holds a small grid 10 m up. The oxygen generator
                // and the locker are what its loot fills.
                .With(new PrefabBuilder("Silo Prefab")
                    .Grid(isStatic: true).Block("OxygenGenerator", "", 0, 0, 0)
                    .Remote(1, 0, 0, b => b.Subtype = "SmallRemote")
                    .Block("CargoContainer", "Small", 2, 0, 0, b => b.Name = "DeleteMe")
                    .Block("Locker", "", 0, 1, 0, b => b.HasComputer = true)
                    .Grid(large: false, saved: MatrixD.CreateTranslation(0, 10, 0)).Armor(0, 0, 0)
                    .Link(0, 1, new Vector3I(0, 2, 0), new Vector3I(0, 1, 0))
                    .Build())
                // Its orientation is that of a Remote Control that StripB removes. The main grid
                // is the second in the file; the first is one small block inside the tank.
                .With(new PrefabBuilder("Tank Prefab")
                    .Grid(large: false).Armor(0, 0, 0)
                    .Grid().Armor(0, 0, 0).Armor(0, 0, 1)
                    .Remote(0, 1, 0, b => { b.Subtype = "SmallRemote"; b.Name = "Front"; b.Forward = Base6Directions.Direction.Right; })
                    .Build());
        }

        [Fact]
        public void TheRegistryHoldsWhatTheFilesSay()
        {
            Compare(Folder, "Expected", new Dump().Of(Load()));
        }

        [Fact]
        public void TheRegistryHoldsWhatTheSchemaExamplesSay()
        {
            Compare(Examples, "Expected", new Dump().Of(LoadSchemaExamples()));
        }

        [Fact]
        public void CompleteValuesKeepTheirSources()
        {
            Compare(Folder, "Origins", OriginsOf(Load()));
        }

        [Fact]
        public void SchemaExampleValuesKeepTheirSources()
        {
            Compare(Examples, "Origins", OriginsOf(LoadSchemaExamples()));
        }

        private static void Compare(string folder, string name, string actual)
        {
            string expectedPath = Path.Combine(folder, name + ".txt");
            string expected = File.Exists(expectedPath) ? File.ReadAllText(expectedPath).Replace("\r\n", "\n") : null;
            if (expected == actual)
                return;

            string actualPath = Path.Combine(AppContext.BaseDirectory, Path.GetFileName(folder) + "." + name + ".Actual.txt");
            File.WriteAllText(actualPath, actual);
            if (expected == null)
                Assert.Fail("Missing " + expectedPath + ". Check the actual text in " + actualPath + " against the content files.");

            string[] expectedLines = expected.Split('\n');
            string[] actualLines = actual.Split('\n');
            int line = 0;
            while (line < expectedLines.Length && line < actualLines.Length && expectedLines[line] == actualLines[line])
                line++;
            Assert.Fail(expectedPath + " differs at line " + (line + 1) + ":\n  expected: "
                + (line < expectedLines.Length ? expectedLines[line] : "(end)") + "\n  actual:   " + (line < actualLines.Length ? actualLines[line] : "(end)")
                + "\nThe whole actual text is in " + actualPath + ". Check every changed line against the content files before copying it over the expected text.");
        }

        [Fact]
        public void TheContentLoadsWithoutErrors()
        {
            ContentRegistry registry = Load();

            Assert.Empty(registry.Log.Messages);
            Assert.Equal(0, registry.Disabled);
        }

        [Fact]
        public void TheContentUsesEveryNameOfTheSchema()
        {
            var attributes = new HashSet<string>();
            var children = new HashSet<string>();
            var withText = new HashSet<string>();
            foreach (string file in Directory.GetFiles(Folder, "*.xml", SearchOption.AllDirectories))
            {
                foreach (XElement element in XDocument.Load(file).Descendants())
                {
                    string name = element.Name.LocalName;
                    foreach (XAttribute attribute in element.Attributes())
                        attributes.Add(name + "/" + attribute.Name.LocalName);
                    foreach (XElement child in element.Elements())
                        children.Add(name + "/" + child.Name.LocalName);
                    if (!element.HasElements && element.Value.Trim().Length > 0)
                        withText.Add(name);
                }
            }

            var known = KnownNames.Names.ToDictionary(name => name, KnownNames.Find);
            var unused = new List<string>();
            foreach (var element in known)
            {
                unused.AddRange(element.Value.Attributes.Select(a => element.Key + "/" + a).Where(n => !attributes.Contains(n) && !NeverValid.Contains(n)).Select(n => "attribute " + n));
                unused.AddRange(element.Value.Children.Select(c => element.Key + "/" + c).Where(n => !children.Contains(n) && !NeverValid.Contains(n)).Select(n => "element " + n));
                if (element.Value.HasText && !withText.Contains(element.Key))
                    unused.Add("text of " + element.Key);
            }

            Assert.Empty(unused);
        }

        [Fact]
        public void SchemaExamplesLoadWithHintsAndResolveTheDocumentedOverrides()
        {
            var registry = LoadSchemaExamples();
            Assert.Empty(registry.Log.Messages.Select(m => m.ToString()));
            Assert.Equal(0, registry.Disabled);
            var yard = registry.Themes["Workshop/Yard"];
            Assert.Equal(AtmosphereRule.Required, yard.Conditions.Atmosphere);
            Assert.False(Assert.IsType<LinePlacement>(yard.Anchor.Placement).FaceParent);
            Assert.Equal(0xAB12CD, yard.Signal.Colour);
            Assert.Equal(OriginKind.Direct, yard.Origins["Signal.Colour"].Kind);
            Assert.Equal(OriginKind.BuiltIn, yard.Origins["Signal.Label"].Kind);
            Assert.Contains(yard.Signal.Label, ContentSchema.Find("Theme", "Signal").Attribute("Label").Omission);
            var station = registry.Structures["Workshop/Station"];
            Assert.Equal(20, station.MaxSlope);
            Assert.Equal(OriginKind.Direct, station.Origins["MaxSlope"].Kind);
            Assert.Equal(3f, station.MaxHeightVariation);
            Assert.Equal(OriginKind.Direct, station.Origins["MaxHeightVariation"].Kind);
            Assert.Equal(OriginKind.Direct, station.Origins["Processing"].Kind);
            var bay = registry.Structures["Workshop/Bay"];
            Assert.Equal(OriginKind.Profile, bay.Origins["Processing"].Kind);
            Assert.Equal(station.Processing, bay.Processing);
            var bench = station.Slots.Single();
            Assert.Equal(0.7f, bench.Chance);
            Assert.Equal(OriginKind.Direct, bench.Origins["Placement"].Kind);
            Assert.Equal(OriginKind.Profile, registry.Themes["Workshop/Depot"].Slots.Single().Origins["Placement"].Kind);
        }

        [Fact]
        public void CompleteExamplesDistinguishDeclaredFallbacksFromActualSources()
        {
            var registry = Load();
            var farm = registry.Themes["Complete/Farm"];
            Assert.Equal(OriginKind.Extension, farm.Slots.Last().Origins.Declaration.Kind);
            Assert.Equal(OriginKind.Direct, farm.Origins["Signal.Label"].Kind);
            Assert.Equal(OriginKind.ModDefaults, farm.Origins["Signal.Colour"].Kind);
            Assert.Equal(OriginKind.ModDefaults, registry.Structures["Complete/Hangar"].Origins["DefaultLoot"].Kind);
            Assert.Equal(OriginKind.PoolProfile, registry.Structures["Complete/Tank"].Origins["MaxSlope"].Kind);
            Assert.Equal(0.6f, registry.Structures["Complete/Hangar"].Slots[1].Chance);
            Assert.Contains("Defaults.Signal", ContentSchema.Find("Theme", "Signal").Attribute("Colour").Omission);
            Assert.Contains("profile", ContentSchema.Find("Pool", "Entry").Attribute("MaxSlope").Omission);
        }

        [Fact]
        public void EveryFieldOfTheDefinitionsGetsAValueFromTheContent()
        {
            var dump = new Dump();
            dump.Of(Load());

            Assert.Empty(dump.Fields.Where(f => !f.Value && !OnlySetOnMistakes.Contains(f.Key)).Select(f => f.Key).OrderBy(n => n, StringComparer.Ordinal));
        }

        // Origins are properties, outside the field dump. Check each choice made in
        // ValueResolver, including explicit values equal to the inherited ones.
        private static string OriginsOf(ContentRegistry registry)
        {
            var text = new StringBuilder();
            foreach (var pair in registry.Structures.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                string path = "Structure " + pair.Key;
                Write(path, pair.Value.Origins, "GroundOffset", "MaxSlope", "MaxHeightVariation", "Processing", "Loot", "DefaultLoot");
                WriteSlots(path, pair.Value.Slots);
            }
            foreach (var pair in registry.Themes.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                string path = "Theme " + pair.Key;
                Write(path, pair.Value.Origins, "Owner", "Conditions", "Signal.Enabled", "Signal.Label", "Signal.Colour", "Loot");
                WriteSlot(path + ".Anchor", pair.Value.Anchor);
                WriteSlots(path, pair.Value.Slots);
            }
            return text.ToString();

            void WriteSlots(string path, List<SlotDef> slots)
            {
                for (int i = 0; i < slots.Count; i++)
                    WriteSlot(path + ".Slots[" + i + "]", slots[i]);
            }

            void WriteSlot(string path, SlotDef slot)
            {
                Write(path, slot.Origins, "Required", "Count", "Chance", "Spacing", "Placement");
            }

            void Write(string path, ValueOrigins origins, params string[] fields)
            {
                Assert.True(origins != null, "Missing origins for " + path);
                Row(path + ".Declaration", origins.Declaration);
                foreach (string field in fields)
                {
                    try
                    {
                        Row(path + "." + field, origins[field]);
                    }
                    catch (KeyNotFoundException)
                    {
                        Assert.Fail("Missing origin for " + path + "." + field);
                    }
                }
            }

            void Row(string path, ValueOrigin origin)
            {
                text.Append(path).Append(" = ").Append(origin.Kind);
                if (origin.Location is Where at)
                    text.Append(" at ").Append(Quoted(at.Mod)).Append(' ').Append(Quoted(at.File))
                        .Append(' ').Append(Quoted(at.Kind)).Append(' ').Append(Quoted(at.Id));
                else
                    text.Append(" at (null)");
                text.Append('\n');
            }

            string Quoted(string value) => value == null ? "(null)" : "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        // Writes out every public field of everything in the registry, and notes for each
        // field whether it held anything but its type's empty value at least once.
        private sealed class Dump
        {
            public readonly SortedDictionary<string, bool> Fields = new SortedDictionary<string, bool>(StringComparer.Ordinal);
            private readonly StringBuilder _text = new StringBuilder();

            public string Of(ContentRegistry registry)
            {
                _text.Append(registry.Summary).Append('\n');
                foreach (ContentMessage message in registry.Log.Messages)
                    _text.Append(message).Append('\n');

                All("Structure", registry.Structures);
                All("Pool", registry.Pools);
                All("Theme", registry.Themes);
                All("LootRules", registry.LootRuleSets);
                All("DatapadSet", registry.DatapadSets);
                All("ProcessingRules", registry.ProcessingRuleSets);
                return _text.ToString();
            }

            private void All<T>(string kind, Dictionary<string, T> definitions)
            {
                foreach (var pair in definitions.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    _text.Append('\n').Append(kind).Append(' ').Append(pair.Key).Append('\n');
                    Members(pair.Value, 1);
                }
            }

            private void Members(object item, int depth)
            {
                foreach (FieldInfo field in item.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance).OrderBy(f => f.MetadataToken))
                {
                    object value = field.GetValue(item);
                    string name = field.DeclaringType.Name + "." + field.Name;
                    bool before;
                    Fields.TryGetValue(name, out before);
                    Fields[name] = before || !IsEmpty(value);

                    _text.Append(' ', depth * 2).Append(field.Name).Append(':');
                    Value(value, field.Name, depth);
                }
            }

            private void Value(object value, string name, int depth)
            {
                string simple = Simple(value);
                if (simple != null)
                {
                    _text.Append(' ').Append(simple).Append('\n');
                }
                else if (value is PoolDef && name == "OwnPool")
                {
                    // It is in the registry, and written out there.
                    _text.Append(" -> ").Append(((PoolDef)value).Key).Append('\n');
                }
                else if (value is IList)
                {
                    var list = (IList)value;
                    _text.Append(list.Count == 0 ? " (none)\n" : "\n");
                    foreach (object element in list)
                    {
                        _text.Append(' ', depth * 2 + 2).Append('-');
                        Value(element, null, depth + 2);
                    }
                }
                else
                {
                    _text.Append(' ').Append(value.GetType().Name).Append('\n');
                    Members(value, depth + 1);
                }
            }

            private static string Simple(object value)
            {
                if (value == null)
                    return "(null)";
                if (value is string)
                    return "\"" + ((string)value).Replace("\n", "\\n") + "\"";
                if (value is bool || value is Enum)
                    return value.ToString();
                if (value is IFormattable && value.GetType().IsPrimitive)
                    return ((IFormattable)value).ToString(null, CultureInfo.InvariantCulture);
                if (value is Vector3)
                {
                    var vector = (Vector3)value;
                    return "(" + Simple(vector.X) + ", " + Simple(vector.Y) + ", " + Simple(vector.Z) + ")";
                }
                if (value is Vector3D)
                {
                    var vector = (Vector3D)value;
                    return "(" + Rounded(vector.X) + ", " + Rounded(vector.Y) + ", " + Rounded(vector.Z) + ")";
                }
                if (value is BoundingBox)
                    return Simple((Vector3D)((BoundingBox)value).Min) + " to " + Simple((Vector3D)((BoundingBox)value).Max);
                if (value is MatrixD)
                {
                    var matrix = (MatrixD)value;
                    return "forward " + Simple(matrix.Forward) + " up " + Simple(matrix.Up) + " at " + Simple(matrix.Translation);
                }
                if (value is IntRange)
                    return Simple(((IntRange)value).Min) + " to " + Simple(((IntRange)value).Max);
                if (value is FloatRange)
                    return Simple(((FloatRange)value).Min) + " to " + Simple(((FloatRange)value).Max);
                if (value is Where)
                {
                    var where = (Where)value;
                    return "at " + where.Mod + ": " + where.File + ": " + where.Kind + " '" + where.Id + "'";
                }
                return null;
            }

            // Three decimals: what is worked out differs in the last digits from one machine to another.
            private static string Rounded(double value)
            {
                return (Math.Round(value, 3) + 0.0).ToString("0.###", CultureInfo.InvariantCulture);
            }

            private static bool IsEmpty(object value)
            {
                if (value is BoundingBox || value is MatrixD)
                    return value.Equals(Activator.CreateInstance(value.GetType()));
                if (value == null || "".Equals(value) || false.Equals(value))
                    return true;
                if (value is IList)
                    return ((IList)value).Count == 0;
                if (value is Enum)
                    return Convert.ToInt32(value) == 0;
                return value.GetType().IsPrimitive && Convert.ToDouble(value) == 0;
            }
        }
    }
}
