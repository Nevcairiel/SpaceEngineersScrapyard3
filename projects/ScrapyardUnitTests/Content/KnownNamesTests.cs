using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Xml.Serialization;
using Scrapyard.Engine.Content.Xml;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    /// <summary>
    /// The names table is written by hand, because mods can't use reflection. These tests
    /// can, and keep it equal to what the XML classes declare.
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
            Walk("ScrapyardManifest", typeof(ManifestXml), result);
            Walk("ScrapyardContent", typeof(ContentXml), result);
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
                        declared.Attributes.Add(string.IsNullOrEmpty(attribute.AttributeName) ? field.Name : attribute.AttributeName);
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
                        declared.Children.Add(child.ElementName);
                        children.Add(new KeyValuePair<string, Type>(child.ElementName, childType));
                    }
                    else
                    {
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
            foreach (var pair in FromClasses())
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
            }
        }

        [Fact]
        public void UnknownNameIsNotFound()
        {
            Assert.Null(KnownNames.Find("Nope"));
            Assert.Null(KnownNames.Find(null));
        }
    }
}
