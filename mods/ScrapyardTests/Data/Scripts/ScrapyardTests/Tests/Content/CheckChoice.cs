using System.Collections.Generic;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Tests.Content
{
    /// <summary>The structures and themes of the mod under check that a request asks for.</summary>
    public sealed class CheckChoice
    {
        private CheckChoice()
        {
            Structures = new List<StructureDef>();
            Themes = new List<ThemeDef>();
        }

        /// <summary>In the order of their ids.</summary>
        public List<StructureDef> Structures { get; private set; }

        /// <summary>In the order of the registry.</summary>
        public List<ThemeDef> Themes { get; private set; }

        /// <summary>
        /// Null when the mod has nothing to check, or no structure or theme of an id that is
        /// asked for, with the reason. Either list can be empty.
        /// </summary>
        public static CheckChoice Of(ContentRegistry registry, ContentRequest request, out string problem)
        {
            var choice = new CheckChoice();
            var unknown = new List<string>(request.Only);
            foreach (StructureDef structure in registry.Structures.Values)
            {
                if (structure.Mod != request.Mod || !request.Wants(structure.Id))
                    continue;
                choice.Structures.Add(structure);
                unknown.Remove(structure.Id);
            }

            foreach (ThemeDef theme in registry.Themes.Values)
            {
                if (theme.Mod != request.Mod || !request.Wants(theme.Id))
                    continue;
                choice.Themes.Add(theme);
                unknown.Remove(theme.Id);
            }

            problem = null;
            if (unknown.Count > 0)
            {
                unknown.Sort(string.CompareOrdinal);
                problem = "the mod '" + request.Mod + "' has no structure or theme '" + string.Join("', '", unknown) + "'";
            }
            else if (choice.Structures.Count + choice.Themes.Count == 0)
            {
                problem = "the mod '" + request.Mod + "' has no structure or theme to check";
            }

            if (problem != null)
                return null;

            choice.Structures.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            return choice;
        }
    }
}
