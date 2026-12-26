using System.Collections.Generic;
using System.Linq;
using Scrapyard.Authoring;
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
    }
}
