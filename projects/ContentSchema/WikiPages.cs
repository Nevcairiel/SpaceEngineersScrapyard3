using System.Collections.Generic;
using System.Text;

namespace Scrapyard.Authoring
{
    /// <summary>The pages in the folder wiki that are made from the code.</summary>
    public static class WikiPages
    {
        /// <summary>The bytes of each page by its path from the root of the repository.</summary>
        public static Dictionary<string, byte[]> Render(SchemaExamples examples)
        {
            var utf8 = new UTF8Encoding(false);
            return new Dictionary<string, byte[]>
            {
                { "wiki/Content-elements.md", utf8.GetBytes(new ElementPage(examples).Render()) },
                { "wiki/All-settings.md", utf8.GetBytes(SettingsPage.Render()) },
                { "wiki/All-commands.md", utf8.GetBytes(CommandsPage.Render()) }
            };
        }
    }
}
