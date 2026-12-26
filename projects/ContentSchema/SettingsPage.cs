using System.Linq;
using Scrapyard.Engine.Settings;

namespace Scrapyard.Authoring
{
    /// <summary>The settings of a world, as the settings file describes them.</summary>
    internal static class SettingsPage
    {
        public static string Render()
        {
            var page = new WikiText("All settings", "the catalogue of the settings");
            page.Paragraph("Every setting of a world, in the order of the settings file. In chat, `/sy settings <key>` shows one with the same description.");
            page.Paragraph("A tick is 1/60 of a second at full simulation speed: 60 ticks are a second, 3600 a minute.");
            foreach (var group in SettingsCatalogue.All.GroupBy(s => s.Group))
            {
                page.Line("").Line("## " + group.Key);
                page.Table(new[] { "Setting", "What it does", "Default", "Accepts", "A change in chat counts" }, group.Select(s => new[]
                {
                    "`" + s.Key + "`",
                    WikiText.Prose(s.Description) + (s.RelatedKey == null ? "" : " Goes together with `" + s.RelatedKey + "`."),
                    Default(s), WikiText.Prose(s.Allowed), s.Counts
                }));
            }
            return page.ToString();
        }

        private static string Default(Setting s) => "`" + s.Default + "`" + (s.Units.Length == 0 ? "" : " " + s.Units)
            + (s.DefaultTime == null ? "" : " (" + s.DefaultTime + ")");
    }
}
