using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Xml.Serialization;

namespace Scrapyard.Engine.Settings
{
    // Only the XML well-formedness check goes through the game serializer.
    [XmlRoot("ScrapyardSettings")]
    public sealed class SettingsRoot
    {
    }

    /// <summary>Reads supplied text. Never opens, creates or repairs the world file.</summary>
    public static class WorldSettingsReader
    {
        private const string Root = "ScrapyardSettings";
        // Match only at the next '<'. A malformed opener must never start a
        // new search through the rest of the file at each successive '<'.
        private static readonly Regex Token = new Regex(
            @"\G(?:<!--.*?-->|<!\[CDATA\[.*?\]\]>|<\?.*?\?>|" +
            @"<(?<close>/?)(?<name>(?>[^\s<>/!?]+))(?<attributes>(?:[^""'<>/]|""[^""]*""|'[^']*')*)(?<empty>/?)>)",
            RegexOptions.Singleline);
        private static readonly Regex EncodingName = new Regex(@"\bencoding\s*=\s*['""](?<encoding>[^'""]+)['""]");
        private static readonly Regex Version = new Regex(@"\A\s*Version\s*=\s*(?:""1""|'1')\s*\z");

        public static SettingsResolution Read(string xml, Func<string, SettingsRoot> deserialize)
        {
            if (xml == null) return new SettingsResolution { Missing = true };
            if (xml.IndexOf("<!DOCTYPE", StringComparison.Ordinal) >= 0)
                return Unreadable("Remove the DOCTYPE declaration.");
            if (string.IsNullOrWhiteSpace(xml))
                return Unreadable("Empty file. Restore a backup or remove the empty file while stopped to regenerate on next load.");
            if (xml.StartsWith("<?xml", StringComparison.Ordinal) && xml.Length > 5 && char.IsWhiteSpace(xml[5]))
            {
                int end = xml.IndexOf("?>", StringComparison.Ordinal);
                if (end < 0) return Unreadable("Unfinished XML declaration.");
                Match declaration = EncodingName.Match(xml.Substring(0, end));
                if (declaration.Success && !string.Equals(declaration.Groups["encoding"].Value, "utf-8", StringComparison.OrdinalIgnoreCase))
                    return Unreadable("Save as UTF-8 and correct the XML encoding declaration.");
            }
            if (!HasRoot(xml))
                return Unreadable("Use <ScrapyardSettings> as the root.");
            try
            {
                if (deserialize(xml) == null)
                    return Unreadable("No XML root was read. Check the file format.");
            }
            catch (Exception)
            {
                return Unreadable("Malformed XML. Correct the document or restore it from backup.");
            }

            Node root = Scan(xml);
            if (root == null || root.Name != Root)
                return Unreadable("Use one complete <ScrapyardSettings> document without trailing data.");
            if (!Version.IsMatch(root.Attributes))
                return Unreadable("Expected only Version=\"1\" on the root. Found '" + root.Attributes.Trim() + "'.", true);
            var result = new SettingsResolution { Complete = true };
            if (root.BadText) result.Error(Root, "Remove text outside the setting groups.");
            foreach (Node group in UniqueChildren(root, result, null))
                ReadGroup(group, result);
            result.Resolve();
            return result;
        }

        private static SettingsResolution Unreadable(string reason, bool complete = false)
        {
            var result = new SettingsResolution { CanWrite = false, Complete = complete };
            result.Error(Root, reason + " Using built-in defaults. File writes are blocked.");
            return result;
        }

        private static IEnumerable<Node> UniqueChildren(Node parent, SettingsResolution result, string group)
        {
            var seen = new HashSet<string>();
            var repeated = new HashSet<string>();
            foreach (Node child in parent.Children)
                if (!seen.Add(child.Name)) repeated.Add(child.Name);
            foreach (Node child in parent.Children)
            {
                if (!repeated.Contains(child.Name))
                    yield return child;
                else if (seen.Remove(child.Name))
                {
                    string key = group == null ? child.Name : group + "." + child.Name;
                    Setting field = group == null ? null : SettingsCatalogue.Find(key);
                    if (field != null) result.Invalid(field);
                    result.CanWrite = false;
                    result.Error(key, "Duplicate element. Keep only one copy. All copies ignored.");
                }
            }
        }

        private static void ReadGroup(Node group, SettingsResolution result)
        {
            bool known = false;
            foreach (Setting field in SettingsCatalogue.All)
                if (field.Group == group.Name) { known = true; break; }
            if (!known)
            {
                result.Error(group.Name, "Unknown group. Use groups from the world template. Themes and structures belong in content XML.");
                return;
            }
            if (group.BadText || group.Attributes.Trim().Length != 0)
            {
                result.Error(group.Name, "Use only setting elements here. Remove group attributes and stray text.");
                result.CanWrite = false;
                return;
            }

            foreach (Node child in UniqueChildren(group, result, group.Name))
            {
                string key = group.Name + "." + child.Name;
                Setting field = SettingsCatalogue.Find(key);
                if (field == null)
                {
                    result.Error(key, "Unknown setting. Use the spelling in the template. Content fields belong in content XML.");
                    continue;
                }
                if (child.BadText || child.Attributes.Trim().Length != 0)
                {
                    result.Error(key, "Use plain text only, without attributes, markup or entity references. Expected " + field.Allowed + ".");
                    result.Invalid(field);
                    result.CanWrite = false;
                    continue;
                }
                result.Supply(field, child.Text);
            }
        }

        // Retain only the three schema levels. A nested element invalidates the
        // scalar. Still consume its entire subtree and check the end of the file.
        internal sealed class Node
        {
            public string Name, Attributes, Text = "";
            public bool BadText;
            // UTF-16 offsets into the accepted text. End offsets are exclusive.
            public int Start, Content, Close, End;
            public readonly List<int> Comments = new List<int>();

            public Node Child(string name)
            {
                foreach (var child in Children)
                    if (child.Name == name) return child;
                return null;
            }

            public readonly List<Node> Children = new List<Node>();
        }

        private static bool HasRoot(string xml)
        {
            int pos = 0;
            while ((pos = xml.IndexOf('<', pos)) >= 0)
            {
                Match tag = Token.Match(xml, pos);
                if (!tag.Success) return false;
                if (tag.Groups["name"].Success)
                    return tag.Groups["close"].Length == 0 && tag.Groups["name"].Value == Root;
                pos += tag.Length;
            }
            return false;
        }

        // A serializer may stop at the root's closing tag. XML permits only
        // space, tab and line endings between the surrounding markup.
        private static bool XmlSpace(string text)
        {
            foreach (char c in text)
                if (c != ' ' && c != '\t' && c != '\r' && c != '\n') return false;
            return true;
        }

        internal static Node Scan(string xml)
        {
            Node root = null;
            var open = new Stack<Node>();
            int pos = 0;
            int next;
            while ((next = xml.IndexOf('<', pos)) >= 0)
            {
                Match tag = Token.Match(xml, next);
                if (!tag.Success) return null;
                Node parent = open.Count == 0 ? null : open.Peek();
                string text = xml.Substring(pos, tag.Index - pos);
                if (open.Count == 3)
                {
                    parent.Text = text;
                    if (text.IndexOf('&') >= 0) parent.BadText = true;
                }
                else if (!XmlSpace(text))
                {
                    if (parent == null) return null;
                    parent.BadText = true;
                }
                pos = tag.Index + tag.Length;

                if (!tag.Groups["name"].Success)
                {
                    if (open.Count == 2 && tag.Value.StartsWith("<!--", StringComparison.Ordinal))
                        parent.Comments.Add(next);
                    if (open.Count == 3 || tag.Value.StartsWith("<![CDATA[", StringComparison.Ordinal))
                    {
                        if (parent == null) return null;
                        parent.BadText = true;
                    }
                    continue;
                }
                string name = tag.Groups["name"].Value;
                string attrs = tag.Groups["attributes"].Value;
                bool empty = tag.Groups["empty"].Length > 0;
                if (tag.Groups["close"].Length > 0)
                {
                    if (parent == null || open.Pop().Name != name || empty || attrs.Trim().Length > 0) return null;
                    parent.Close = next;
                    parent.End = pos;
                    continue;
                }
                var node = new Node { Name = name, Attributes = attrs, Start = next, Content = pos, Close = pos, End = pos };
                if (parent == null)
                {
                    if (root != null) return null;
                    root = node;
                }
                else if (open.Count < 3) parent.Children.Add(node);
                else parent.BadText = true;
                if (!empty) open.Push(node);
            }
            return open.Count == 0 && XmlSpace(xml.Substring(pos)) ? root : null;
        }
    }
}
