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
            if (field.Timing != SettingTiming.WorldLoad) text.Append(" A change in chat counts ").Append(field.Counts).Append('.');
            return text.Append(" -->").ToString();
        }

        public static string Render()
        {
            var text = new StringBuilder("<ScrapyardSettings Version=\"1\">\n");
            text.Append("  <!-- A cluster is one place that Scrapyard has made, such as a farm or a wreck, with all its buildings and vehicles.\n")
                .Append("       Clusters never disappear by themselves.\n\n")
                .Append("       It is easiest to change settings in chat, as an admin. For example: /sy settings Director.Enabled false\n")
                .Append("       This is saved in this file. A change counts from the next load of the world, unless the setting says otherwise.\n\n")
                .Append("       To change this file, stop the world first. A setting that is inside a comment has its default. To change it,\n")
                .Append("       remove the comment marks around its line, but not those around the text above it. Then write your value.\n")
                .Append("       Make your own backup of this file. Save As and the backups of the game don't include it.\n\n")
                .Append("       The first settings of Director and those of Signals are for everybody. The others are mostly for servers that lag\n")
                .Append("       and for special cases.\n")
                .Append("       A tick is 1/60 of a second at full simulation speed: 60 ticks are a second, 3600 a minute.\n")
                .Append("       More help: https://github.com/Nevcairiel/SpaceEngineersScrapyard3/wiki/Settings -->\n");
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
