using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;

namespace Scrapyard.Engine.Directing
{
    /// <summary>The director's pick of a theme for a planet.</summary>
    public static class ThemePick
    {
        /// <summary>
        /// A theme drawn by weight among those whose conditions hold on the planet, whose
        /// weight is above 0 and whose key is not in <paramref name="without"/>. They are gone
        /// over in ordinal key order, whatever the order of the registry, so a generator gives
        /// the same theme from the same content. One number is drawn, also when one theme is
        /// left, and none when nothing is left. Null: nothing is left.
        /// </summary>
        /// <param name="without">The keys of themes not to pick. Null: none.</param>
        public static ThemeDef From(ContentRegistry content, PlanetInfo planet, Random random, ICollection<string> without)
        {
            var themes = new List<ThemeDef>();
            foreach (ThemeDef theme in content.Themes.Values)
            {
                // Written so that a weight that is no number is passed over.
                if (theme.Weight > 0 && (without == null || !without.Contains(theme.Key)) && Conditions.Hold(theme.Conditions, planet))
                    themes.Add(theme);
            }

            if (themes.Count == 0)
                return null;

            // Summed in key order too: a sum of doubles in another order can round to another
            // total, and the draw would then fall elsewhere.
            themes.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            double total = 0;
            foreach (ThemeDef theme in themes)
                total += theme.Weight;

            double drawn = random.NextDouble() * total;
            double passed = 0;
            for (int i = 0; i < themes.Count - 1; i++)
            {
                passed += themes[i].Weight;
                if (drawn < passed)
                    return themes[i];
            }

            // The last theme takes the rest of the range, also a draw that rounding brings to
            // its top.
            return themes[themes.Count - 1];
        }
    }
}
