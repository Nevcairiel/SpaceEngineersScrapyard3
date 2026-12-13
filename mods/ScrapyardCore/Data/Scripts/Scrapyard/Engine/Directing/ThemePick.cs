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

            themes.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            return themes[Draw(themes, random)];
        }

        /// <summary>
        /// One draw by weight among <paramref name="themes"/>, which are in ordinal key order
        /// and not empty: the index of the theme drawn.
        /// </summary>
        internal static int Draw(List<ThemeDef> themes, Random random)
        {
            // Summed in key order too: a sum of doubles in another order can round to another
            // total, and the draw would then fall elsewhere.
            double total = 0;
            foreach (ThemeDef theme in themes)
                total += theme.Weight;

            double drawn = random.NextDouble() * total;
            double passed = 0;
            for (int i = 0; i < themes.Count - 1; i++)
            {
                passed += themes[i].Weight;
                if (drawn < passed)
                    return i;
            }

            // The last theme takes the rest of the range, also a draw that rounding brings to
            // its top.
            return themes.Count - 1;
        }
    }

    /// <summary>
    /// The themes one placement job may still pick, gathered and put in order once: each
    /// <see cref="Next"/> draws as <see cref="ThemePick.From"/> does with the keys of the
    /// themes taken out so far as its <c>without</c>, and gives the same theme for the same
    /// numbers drawn. A theme whose content can't be rolled is taken out with
    /// <see cref="Drop"/>. What the registry holds after the gathering does not change the
    /// themes left.
    /// </summary>
    public sealed class ThemeDraw
    {
        private readonly List<ThemeDef> _themes = new List<ThemeDef>();

        /// <summary>The themes whose conditions hold on the planet and whose weight is above 0, in ordinal key order.</summary>
        public ThemeDraw(ContentRegistry content, PlanetInfo planet)
        {
            foreach (ThemeDef theme in content.Themes.Values)
            {
                // Written so that a weight that is no number is passed over.
                if (theme.Weight > 0 && Conditions.Hold(theme.Conditions, planet))
                    _themes.Add(theme);
            }

            _themes.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
        }

        /// <summary>The themes left to pick.</summary>
        public int Count
        {
            get { return _themes.Count; }
        }

        /// <summary>A theme drawn by weight among those left, with one number drawn. Null, and nothing drawn: none is left.</summary>
        public ThemeDef Next(Random random)
        {
            if (_themes.Count == 0)
                return null;

            return _themes[ThemePick.Draw(_themes, random)];
        }

        /// <summary>Takes the theme out of those left. Nothing happens for one that is not there.</summary>
        public void Drop(ThemeDef theme)
        {
            _themes.Remove(theme);
        }
    }
}
