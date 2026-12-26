using System.Text;

namespace Scrapyard.Engine.Settings
{
    public static class SettingsTemplate
    {
        public static string Active(Setting field, WorldSettings values)
        {
            return Element(field, field.Format(values));
        }

        public static string Example(Setting field)
        {
            return "<!-- " + Element(field, field.Default) + " -->";
        }

        private static string Element(Setting field, string value)
        {
            return "<" + field.Name + ">" + value + "</" + field.Name + ">";
        }

        internal static string Documentation(Setting field, string newline, string indent)
        {
            var text = new StringBuilder("<!-- ").Append(field.Description).Append(newline).Append(indent).Append("     Default ").Append(field.Default);
            if (field.Units.Length != 0) text.Append(' ').Append(field.Units);
            if (field.DefaultTime != null) text.Append(" (").Append(field.DefaultTime).Append(')');
            text.Append(". Accepts ").Append(field.Allowed).Append('.');
            if (field.RelatedKey != null) text.Append(" Goes together with ").Append(field.RelatedKey).Append('.');
            text.Append(" A change in chat counts ").Append(field.Timing == SettingTiming.Immediate ? "at once"
                : field.Timing == SettingTiming.NextScan ? "within about 2 seconds" : "from the next load of the world");
            return text.Append(". -->").ToString();
        }

        public static string Render()
        {
            var text = new StringBuilder("<ScrapyardSettings Version=\"1\">\n");
            text.Append("  <!-- Stop the world before you change this file. What you change counts from the next load.\n")
                .Append("       To change a setting, take its example out of the comment and write your value.\n")
                .Append("       What stays a comment has its default.\n")
                .Append("       Keep a copy of this file yourself. Save As and the backups of the game leave it out.\n")
                .Append("       A tick is 1/60 of a second at full simulation speed: 60 ticks are a second, 3600 a minute. -->\n");
            string group = null;
            foreach (Setting field in SettingsCatalogue.All)
            {
                if (group != field.Group)
                {
                    if (group != null) text.Append("  </").Append(group).Append(">\n\n");
                    group = field.Group;
                    text.Append("  <").Append(group).Append(">\n");
                }
                else text.Append('\n');

                text.Append("    ").Append(Documentation(field, "\n", "    ")).Append("\n    ").Append(Example(field)).Append('\n');
            }
            return text.Append("  </").Append(group).Append(">\n</ScrapyardSettings>\n").ToString();
        }
    }
}
