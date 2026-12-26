using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

namespace Scrapyard.UnitTests.Wiki
{
    /// <summary>A page as it stands in the folder wiki, read back from its Markdown.</summary>
    internal sealed class WikiPage
    {
        /// <summary>What stands between two headings.</summary>
        public sealed class Section
        {
            public string Heading;
            public int Level;
            /// <summary>The lines outside of code blocks and tables that aren't empty.</summary>
            public readonly List<string> Lines = new List<string>();
            public readonly List<string[]> Rows = new List<string[]>();
            /// <summary>The code blocks, with the language in front.</summary>
            public readonly List<KeyValuePair<string, string>> Blocks = new List<KeyValuePair<string, string>>();

            /// <summary>What follows the label of a line such as "- **Limits:** …", or null.</summary>
            public string Labelled(string label)
            {
                string start = "- **" + label + ":** ";
                return Lines.SingleOrDefault(l => l.StartsWith(start, StringComparison.Ordinal))?.Substring(start.Length);
            }
        }

        public static readonly string Folder = Path.Combine(RepositoryPaths.Root, "wiki");

        public static IEnumerable<string> All => Directory.GetFiles(Folder, "*.md").Select(Path.GetFileNameWithoutExtension);

        public readonly string Name, Text;
        public readonly List<Section> Sections = new List<Section>();

        public WikiPage(string name, string text = null)
        {
            Name = name;
            Text = text ?? File.ReadAllText(Path.Combine(Folder, name + ".md"));
            Section section = null;
            string fence = null;
            var block = new List<string>();
            foreach (string line in Text.Split('\n'))
            {
                string trimmed = line.Trim();
                if (fence != null)
                {
                    if (trimmed != "```") { block.Add(line); continue; }
                    section.Blocks.Add(new KeyValuePair<string, string>(fence, string.Join("\n", block)));
                    fence = null;
                    block.Clear();
                }
                else if (trimmed.StartsWith("```", StringComparison.Ordinal)) fence = trimmed.Substring(3);
                else if (Regex.Match(line, "^(#+) (.*)$") is Match heading && heading.Success)
                    Sections.Add(section = new Section { Level = heading.Groups[1].Length, Heading = heading.Groups[2].Value });
                else if (trimmed.StartsWith("|", StringComparison.Ordinal)) section?.Rows.Add(Cells(trimmed));
                else if (trimmed.Length != 0 && section != null) section.Lines.Add(line);
            }
            if (fence != null) throw new InvalidDataException(name + " has a code block without an end");
        }

        /// <summary>GitHub splits a row before it reads the code in it, so only a backslash protects a border.</summary>
        private static string[] Cells(string row)
        {
            var cells = Regex.Split(row, @"(?<!\\)\|").Select(c => c.Trim().Replace("\\|", "|")).ToList();
            return cells.GetRange(1, cells.Count - 2).ToArray();
        }

        /// <summary>The characters a reader sees.</summary>
        public static string Shown(string markdown)
        {
            if (markdown == null) return null;
            markdown = Regex.Replace(markdown, @"(?<!\\)\[(`[^`]*`|[^\]`]*)\]\([^)]*\)", "$1");
            // Outside of code a backslash protects a character. In code every character counts.
            return string.Concat(Regex.Split(markdown, "(`[^`]*`)").Select((part, i) => i % 2 == 1 ? part.Trim('`')
                : WebUtility.HtmlDecode(Regex.Replace(part.Replace("**", ""), @"\\(\W|_)", "$1"))));
        }

        /// <summary>Every code in the text, also one that wraps, and every line of the code blocks.</summary>
        public IEnumerable<string> Code()
        {
            foreach (string line in Sections.SelectMany(s => s.Blocks).SelectMany(b => b.Value.Split('\n'))) yield return line.Trim();
            foreach (Match code in Regex.Matches(Regex.Replace(Text, "```.*?```", "", RegexOptions.Singleline), "`([^`]*)`"))
                yield return Regex.Replace(code.Groups[1].Value, @"\s+", " ");
        }

        /// <summary>The text without its code, comments and escaped characters.</summary>
        public string WithoutCode() =>
            Regex.Replace(Regex.Replace(Text, "```.*?```|`[^`]*`|<!--.*?-->", "", RegexOptions.Singleline), @"\\.", "");
    }
}
