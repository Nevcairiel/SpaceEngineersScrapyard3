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
            text.Append(". Accepts ").Append(field.Allowed).Append('.');
            if (field.RelatedKey != null) text.Append(" See ").Append(field.RelatedKey).Append('.');
            if (field.ChatWritable)
                text.Append(" Chat changes apply ").Append(field.Timing == SettingTiming.Immediate ? "immediately"
                    : field.Timing == SettingTiming.NextScan ? "on the next scan" : "on next world load");
            else
                text.Append(" Edit XML while stopped and reload the world");
            return text.Append(". -->").ToString();
        }

        public static string Render()
        {
            var text = new StringBuilder("<ScrapyardSettings Version=\"1\">\n");
            text.Append("  <!-- Manual edits apply on world load. Only active elements override built-in defaults.\n")
                .Append("       Back up this file separately. Save As and world backups omit it.\n")
                .Append("       Increasing discovery range can permanently discover sites. -->\n");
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
