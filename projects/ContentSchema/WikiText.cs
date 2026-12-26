using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Scrapyard.Authoring
{
    /// <summary>Writes the Markdown of a generated page. Lines end with a line feed only.</summary>
    internal sealed class WikiText
    {
        // These read better as code: an attribute with its value, a tag, a command. :x: alone is an emoji.
        private static readonly Regex Code = new Regex("<[^<>]+>|GPS:name:x:y:z:|\\b\\w+=\"[^\"]*\"|(?<![\\w/])/sy(?: \\w+)?\\b");
        private static readonly Regex Special = new Regex(@"[\\`*_\[\]|]");

        private readonly StringBuilder _text = new StringBuilder();

        public WikiText(string title, string source)
        {
            Line("# " + title);
            Line("");
            Line("<!-- Made from " + source + " by projects/ContentSchema. Don't edit it here. -->");
        }

        public WikiText Line(string text)
        {
            _text.Append(text).Append('\n');
            return this;
        }

        public WikiText Paragraph(string text) => Line("").Line(text);

        public WikiText List(IEnumerable<string> items)
        {
            Line("");
            foreach (string item in items) Line("- " + item);
            return this;
        }

        public WikiText Block(string language, IEnumerable<string> lines)
        {
            Line("").Line("```" + language);
            foreach (string line in lines) Line(line);
            return Line("```");
        }

        /// <summary>The cells come as Markdown. A border inside of one is escaped here, also in code.</summary>
        public WikiText Table(string[] head, IEnumerable<string[]> rows)
        {
            Line("").Row(head).Row(head.Select(h => "---"));
            foreach (var row in rows) Row(row.Select(c => c.Replace("|", "\\|")));
            return this;
        }

        private WikiText Row(IEnumerable<string> cells) => Line("| " + string.Join(" | ", cells) + " |");

        public override string ToString() => _text.ToString();

        /// <summary>A text of the catalogues as Markdown that shows the same characters.</summary>
        public static string Prose(string text)
        {
            var result = new StringBuilder();
            int done = 0;
            foreach (Match code in Code.Matches(text))
            {
                result.Append(Escape(text.Substring(done, code.Index - done))).Append('`').Append(code.Value).Append('`');
                done = code.Index + code.Length;
            }
            return result.Append(Escape(text.Substring(done))).ToString();
        }

        // A border is escaped by the table, as that is needed there only.
        private static string Escape(string text) =>
            Special.Replace(text, m => m.Value == "|" ? m.Value : "\\" + m.Value).Replace("&", "&amp;").Replace("<", "&lt;");

        /// <summary>The anchor GitHub makes for a heading of plain words.</summary>
        public static string Anchor(string heading) =>
            Regex.Replace(heading.ToLowerInvariant(), @"[^\w\- ]", "").Replace(' ', '-');
    }
}
