using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Xml.Serialization;
using Scrapyard.Engine.Content.Schema;
using Scrapyard.Engine.Content.Xml;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    /// <summary>
    /// The scanner builds its name index from the catalogue. Tests can use reflection
    /// outside the game to compare both against the XML classes.
    /// </summary>
    public class KnownNamesTests
    {
        private sealed class Declared
        {
            public readonly SortedSet<string> Attributes = new SortedSet<string>();
            public readonly SortedSet<string> Children = new SortedSet<string>();
            public readonly SortedSet<string> Repeatable = new SortedSet<string>();
            public bool HasText;

            public override string ToString()
            {
                return "attributes [" + string.Join(", ", Attributes) + "] children [" + string.Join(", ", Children)
                    + "] repeatable [" + string.Join(", ", Repeatable) + "] text " + HasText;
            }
        }

        // Every element name reachable from the two roots, with what its class declares.
        private static Dictionary<string, Declared> FromClasses()
        {
            var result = new Dictionary<string, Declared>();
            foreach (Type root in Roots)
                Walk(root.GetCustomAttribute<XmlRootAttribute>().ElementName, root, result);
            return result;
        }

        private static void Walk(string element, Type type, Dictionary<string, Declared> result)
        {
            var declared = new Declared();
            var children = new List<KeyValuePair<string, Type>>();

            if (type == typeof(string))
            {
                declared.HasText = true;
            }
            else
            {
                foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
                {
                    var attribute = field.GetCustomAttribute<XmlAttributeAttribute>();
                    var child = field.GetCustomAttribute<XmlElementAttribute>();
                    Assert.True(attribute != null || child != null || field.GetCustomAttribute<XmlTextAttribute>() != null,
                        type.Name + "." + field.Name + " has no XML attribute; the serializer would invent a name for it");

                    if (attribute != null)
                    {
                        Assert.Equal(typeof(string), field.FieldType);
                        Assert.True(declared.Attributes.Add(string.IsNullOrEmpty(attribute.AttributeName) ? field.Name : attribute.AttributeName));
                    }
                    else if (child != null)
                    {
                        Assert.False(string.IsNullOrEmpty(child.ElementName), type.Name + "." + field.Name + " must name its element");
                        Type childType = field.FieldType;
                        if (childType.IsGenericType && childType.GetGenericTypeDefinition() == typeof(List<>))
                        {
                            childType = childType.GetGenericArguments()[0];
                            declared.Repeatable.Add(child.ElementName);
                        }
                        Assert.True(declared.Children.Add(child.ElementName));
                        children.Add(new KeyValuePair<string, Type>(child.ElementName, childType));
                    }
                    else
                    {
                        Assert.False(declared.HasText);
                        Assert.Equal(typeof(string), field.FieldType);
                        declared.HasText = true;
                    }
                }
            }

            Declared earlier;
            if (result.TryGetValue(element, out earlier))
            {
                // The table goes by element name alone, so one name must mean one thing.
                Assert.Equal(earlier.ToString(), declared.ToString());
                return;
            }

            result[element] = declared;
            foreach (var child in children)
                Walk(child.Key, child.Value, result);
        }

        [Fact]
        public void TableMatchesTheClasses()
        {
            var declared = FromClasses();
            Assert.Equal(declared.Keys.OrderBy(n => n), KnownNames.Names.OrderBy(n => n));
            foreach (var pair in declared)
            {
                KnownElement known = KnownNames.Find(pair.Key);
                Assert.True(known != null, "<" + pair.Key + "> is missing from KnownNames");

                var table = new Declared { HasText = known.HasText };
                table.Attributes.UnionWith(known.Attributes);
                table.Children.UnionWith(known.Children);
                table.Repeatable.UnionWith(known.Repeatable);

                Assert.True(pair.Value.ToString() == table.ToString(),
                    "<" + pair.Key + ">\n  classes: " + pair.Value + "\n  table:   " + table);
            }
        }

        [Fact]
        public void TableMentionsNoChildTheClassesDoNotHave()
        {
            var fromClasses = FromClasses();
            var mentioned = new HashSet<string>();
            foreach (string name in fromClasses.Keys)
                mentioned.UnionWith(KnownNames.Find(name).Children);

            Assert.DoesNotContain(mentioned, name => !fromClasses.ContainsKey(name));
        }

        [Fact]
        public void TableListsNoNameTwice()
        {
            foreach (string name in FromClasses().Keys)
            {
                KnownElement known = KnownNames.Find(name);
                Assert.Equal(known.Attributes.Length, known.Attributes.Distinct().Count());
                Assert.Equal(known.Children.Length, known.Children.Distinct().Count());
                Assert.Equal(known.Repeatable.Length, known.Repeatable.Distinct().Count());
            }
        }

        private static readonly Type[] Roots = { typeof(ManifestXml), typeof(ContentXml) };

        // A direct edge is a context, even when its child type has already been visited.
        // Compare sorted sequences (including duplicates), never just a set of names.
        private static IEnumerable<string> DeclaredRows()
        {
            var classes = FromClasses();
            IEnumerable<string> Rows(string key, string name, bool repeatable)
            {
                var shape = classes[name];
                yield return key + (repeatable ? "*" : "");
                foreach (string a in shape.Attributes) yield return key + "/@" + a;
                if (shape.HasText) yield return key + "/text()";
            }
            foreach (var root in Roots)
            {
                string name = root.GetCustomAttribute<XmlRootAttribute>().ElementName;
                foreach (string row in Rows(name, name, false)) yield return row;
            }
            foreach (var parent in classes)
                foreach (var child in parent.Value.Children)
                    foreach (string row in Rows(parent.Key + "/" + child, child, parent.Value.Repeatable.Contains(child)))
                        yield return row;
        }

        private static IEnumerable<string> CatalogueRows()
        {
            foreach (var e in ContentSchema.All)
            {
                Assert.Same(e, ContentSchema.Find(e.Parent, e.Name));
                Assert.False(string.IsNullOrWhiteSpace(e.Purpose) || string.IsNullOrWhiteSpace(e.Omission) ||
                    string.IsNullOrWhiteSpace(e.Invalid));
                Assert.Equal(KnownNames.Find(e.Name).Children, e.Children.Select(child => child.Name));
                yield return e.ExampleKey + (e.Repeatable ? "*" : "");
                foreach (var field in e.Attributes.Concat(e.Text == null ? Array.Empty<SchemaValue>() : new[] { e.Text }))
                {
                    Assert.False(string.IsNullOrWhiteSpace(field.Purpose) || string.IsNullOrWhiteSpace(field.Omission) ||
                        string.IsNullOrWhiteSpace(field.Invalid));
                    if (field.Name != null) Assert.Same(field, e.Attribute(field.Name));
                    yield return field.ExampleKey;
                }
            }
        }

        private static bool Matches(IEnumerable<string> expected, IEnumerable<string> actual) =>
            expected.OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(actual.OrderBy(x => x, StringComparer.Ordinal));

        [Fact]
        public void CatalogueMatchesEveryDeclaredContextAndRejectsBrokenCoverage()
        {
            var expected = DeclaredRows().ToArray();
            var rows = CatalogueRows().ToArray();
            Assert.True(Matches(expected, rows), "Missing " + string.Join(", ", expected.Except(rows))
                + " extra " + string.Join(", ", rows.Except(expected)));
            Assert.False(Matches(expected, rows.Skip(1)));
            Assert.False(Matches(expected, rows.Append("Theme/Unknown")));
            Assert.False(Matches(expected, rows.Append(rows[0])));
            Assert.False(Matches(expected, rows.Select(x => x == "Pool/Entry*" ? "Theme/Entry*" : x)));
            Assert.False(Matches(expected, rows.Select(x => x == "Pool/Entry*" ? "Pool/Entry" : x)));
            Assert.Null(ContentSchema.Find("theme", "Anchor"));
            Assert.Null(ContentSchema.Find(null, "Theme"));
            Assert.Null(ContentSchema.Find("Theme", "Anchor").Attribute("ref"));
        }

        [Fact]
        public void UnknownNameIsNotFound()
        {
            Assert.Null(KnownNames.Find("Nope"));
            Assert.Null(KnownNames.Find(null));
        }
    }
}
