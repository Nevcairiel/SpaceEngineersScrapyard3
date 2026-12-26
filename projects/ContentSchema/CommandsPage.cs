using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Commands;

namespace Scrapyard.Authoring
{
    /// <summary>The commands in the order of /sy help.</summary>
    internal static class CommandsPage
    {
        public static string Render()
        {
            var page = new WikiText("All commands", "the catalogue of the commands");
            page.Paragraph("Every command with all its words, in the order of `/sy help`. Only admins can use them.");
            page.List(new[]
            {
                "What stands in `[ ]` can be left out. Of what stands between `|` you choose one. Leave out the `( )`, they only hold a choice together. Replace what stands in `< >`, and also a word in `[ ]` that the table below shows in `< >`.",
                WikiText.Prose(CommandCatalogue.LexicalRules),
                "**A place as numbers:** " + WikiText.Prose(CommandCatalogue.Coordinates),
                "**A place as a GPS entry:** " + WikiText.Prose(CommandCatalogue.Gps)
            });
            foreach (var command in CommandCatalogue.Default.All.OrderBy(c => c.HelpRank))
                Write(page, command);
            return page.ToString();
        }

        private static void Write(WikiText page, CommandDefinition command)
        {
            page.Line("").Line("## " + CommandCatalogue.Prefix + " " + command.Name);
            page.Paragraph(WikiText.Prose(command.Purpose == command.Effect ? command.Purpose : command.Purpose + " " + command.Effect)
                + (command.ForAuthors ? " For authors of content." : ""));
            page.Block("text", command.Forms.Select(command.Syntax));
            var notes = new List<string>();
            if (command.Alias != null) notes.Add("`" + CommandCatalogue.Prefix + " " + command.Alias + "` does the same.");
            if (command.AnyOptionOrder) notes.Add("What follows the first value can stand in any order.");
            var copies = command.Forms.Where(f => f.Copy).Select(f => "`" + command.Syntax(f) + "`").ToList();
            if (copies.Count == command.Forms.Count()) notes.Add("The answer goes into your clipboard.");
            else if (copies.Count != 0) notes.Add("Into your clipboard goes what these give: " + string.Join(", ", copies) + ".");
            if (notes.Count != 0) page.List(notes);

            var rows = command.Forms.SelectMany(f => f.Groups).SelectMany(g => g.Choices.Select(c => new[]
            {
                "`" + c.Syntax + "`", WikiText.Prose(c.Description), g.Optional ? WikiText.Prose(g.Default) + "." : "It is needed."
            })).GroupBy(r => string.Join("\n", r)).Select(r => r.First()).ToList();
            if (rows.Count != 0) page.Table(new[] { "Word or value", "What it does", "If left out" }, rows);
            page.Paragraph("Examples:").Block("text", command.Examples);
        }
    }
}
