using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Scrapyard.Authoring;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Settings;
using Xunit;

namespace Scrapyard.UnitTests.Wiki
{
    /// <summary>What holds for every page, written or generated.</summary>
    public class WikiPageTests
    {
        // The catalogues have none of these today, so no page would show the fault.
        [Fact]
        public void TheGeneratorProtectsWhatMarkdownWouldTake()
        {
            string text = "a < b & c, *all* of [x](y) | <Pool Id=\"P|Q\" /> my_name \\ Loot=\"\" <id>";
            string page = new WikiText("T", "a test").Table(new[] { "One", "Two" }, new[] { new[] { WikiText.Prose(text), "2" } }).ToString();
            var read = new WikiPage("T", page);
            Assert.Equal(new[] { text, "2" }, read.Sections[0].Rows[2].Select(WikiPage.Shown));
            Assert.DoesNotContain("<", read.WithoutCode());
            Assert.DoesNotContain("*all", read.WithoutCode());
        }

        public static IEnumerable<object[]> Pages => WikiPage.All.Select(name => new object[] { name });

        [Theory]
        [MemberData(nameof(Pages))]
        public void TablesKeepTheirColumns(string name)
        {
            foreach (var section in new WikiPage(name).Sections.Where(s => s.Rows.Count != 0))
            {
                // Several tables can stand under one heading. Each begins two rows above its dashes.
                int columns = 0;
                for (int i = 0; i < section.Rows.Count; i++)
                {
                    if (i + 1 < section.Rows.Count && section.Rows[i + 1].All(c => c == "---")) columns = section.Rows[i].Length;
                    Assert.True(section.Rows[i].Length == columns, name + ", " + section.Heading + ": " + string.Join(" | ", section.Rows[i]));
                }
            }
        }

        // GitHub takes it for a tag and shows nothing.
        [Theory]
        [MemberData(nameof(Pages))]
        public void NoTextLooksLikeATag(string name) => Assert.DoesNotContain("<", new WikiPage(name).WithoutCode());

        // A value for each placeholder of the pages, so that the words around it are read too.
        private static readonly string[][] Values =
        {
            new[] { @"<x> <y> <z>|<place>", "1 2 3" }, new[] { @"<number>|<n>|<cluster id>|<metres>|\[metres\]", "1" }, new[] { @"<id>|<structure>", "Farm" },
            new[] { @"<group>|\[group\]", "Director" }, new[] { "<key>", "Director.Enabled" }, new[] { "<value>", "true" },
            // Of a choice the first, and what can be left out is there.
            new[] { @"\((\w+) \|[^)]*\)", "$1" }, new[] { @"\[([^|\]]*)[^\]]*\]", "$1" }
        };

        // A command alone, such as /sy theme, only names it.
        [Fact]
        public void EveryCommandExists()
        {
            var wrong = new List<string>();
            int read = 0;
            foreach (var page in WikiPage.All.Select(name => new WikiPage(name)))
                foreach (string code in page.Code().Where(c => Regex.IsMatch(c, "^/sy", RegexOptions.IgnoreCase)))
                {
                    string command = Values.Aggregate(code, (text, value) => Regex.Replace(text, value[0], value[1])).Trim();
                    // The place is pasted behind the word.
                    if (command.EndsWith(" at", StringComparison.Ordinal)) command += " 1 2 3";
                    string[] words = command.Split(' ');
                    AdminCommand result;
                    string error = null;
                    read++;
                    if (words[0] != CommandCatalogue.Prefix || command.Contains("<") || !(words.Length == 2 && CommandCatalogue.Default.Find(words[1]) != null)
                        && !AdminCommands.TryParse(command, out result, out error)) wrong.Add(page.Name + ": " + code + " (" + error + ")");
                }
            Assert.Empty(wrong);
            Assert.InRange(read, 180, int.MaxValue);
        }

        [Fact]
        public void TheTableOfCommandsHasThemAll()
        {
            var table = new WikiPage("Commands").Sections[0].Rows.Skip(2).SelectMany(r => Regex.Matches(r[0], "/sy (\\w+)").Cast<Match>()).Select(m => m.Groups[1].Value);
            Assert.Equal(CommandCatalogue.Default.All.Where(c => c.Kind != CommandKind.Help).Select(c => c.Name).OrderBy(n => n), table.OrderBy(n => n));
        }

        [Fact]
        public void EverySettingExists()
        {
            string groups = string.Join("|", SettingsCatalogue.All.Select(s => s.Group).Distinct());
            var named = WikiPage.All.SelectMany(name => Regex.Matches(new WikiPage(name).Text, @"\b(" + groups + @")\.(?!md\b)\w+").Cast<Match>()
                .Select(m => new { Page = name, Key = m.Value })).ToList();
            Assert.DoesNotContain(named, n => SettingsCatalogue.Find(n.Key) == null);
            Assert.InRange(named.Count(n => n.Page != "All-settings"), 40, int.MaxValue);
        }
    }
}
