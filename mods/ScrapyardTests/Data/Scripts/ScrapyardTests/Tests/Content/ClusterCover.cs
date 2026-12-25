using System.Collections.Generic;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;

namespace Scrapyard.Tests.Content
{
    /// <summary>Works out which clusters show every theme, and every structure in each of its poses at least once.</summary>
    /// <remarks>
    /// First come three clusters of each theme. Then, for each structure that has not stood
    /// by then, the next seed that rolls it, in the first theme that has one. Each cluster
    /// is worked out from what stood before it, so <see cref="Stood"/> has to be told of one
    /// before the next is asked for.
    /// </remarks>
    public sealed class ClusterCover
    {
        private const int OfEachTheme = 3;

        /// <summary>The seeds that are looked at for one structure, and the clusters made for it.</summary>
        private const int MostSeeds = 20000, MostTries = 10;

        private readonly ContentRegistry _registry;
        private readonly IList<ThemeDef> _themes;
        private readonly IList<StructureDef> _structures;
        private readonly PlanetInfo _planet;
        private readonly Dictionary<ThemeDef, HashSet<StructureDef>> _given = new Dictionary<ThemeDef, HashSet<StructureDef>>();
        private readonly HashSet<StructureDef> _stood = new HashSet<StructureDef>();
        private readonly HashSet<string> _made = new HashSet<string>();
        private int _first, _structure, _theme, _seed = OfEachTheme, _tries;

        /// <param name="structures">Those that are to stand, each in the pose it is to stand in.</param>
        public ClusterCover(ContentRegistry registry, IList<ThemeDef> themes, IList<StructureDef> structures, PlanetInfo planet)
        {
            _registry = registry;
            _themes = themes;
            _structures = structures;
            _planet = planet;
            foreach (ThemeDef theme in themes)
                _given.Add(theme, Given(registry, theme));
        }

        /// <summary>Those that did not stand in any plan so far.</summary>
        public IList<StructureDef> Never
        {
            get
            {
                var never = new List<StructureDef>();
                foreach (StructureDef structure in _structures)
                {
                    if (!_stood.Contains(structure))
                        never.Add(structure);
                }

                return never;
            }
        }

        /// <summary>Every structure a theme can give, with those in the slots of its structures, in each pose. Chances and conditions are not asked.</summary>
        public static HashSet<StructureDef> Given(ContentRegistry registry, ThemeDef theme)
        {
            var found = new HashSet<StructureDef>();
            Collect(registry, theme.Anchor, found);
            foreach (SlotDef slot in theme.Slots)
                Collect(registry, slot, found);
            return found;
        }

        /// <summary>The next cluster to stand. False: there is none.</summary>
        public bool Next(out ThemeDef theme, out int seed)
        {
            while (_first < _themes.Count * OfEachTheme)
            {
                theme = _themes[_first / OfEachTheme];
                seed = _first++ % OfEachTheme;
                if (Roll(theme, seed) != null)
                    return Made(theme, seed);
            }

            for (; _structure < _structures.Count; _structure++, _theme = 0, _seed = OfEachTheme, _tries = 0)
            {
                StructureDef wanted = _structures[_structure];
                if (_stood.Contains(wanted))
                    continue;

                // A theme can name it where it never comes, as in a slot for another planet: the next one is asked then.
                for (; _theme < _themes.Count && _tries < MostTries; _theme++, _seed = OfEachTheme)
                {
                    theme = _themes[_theme];
                    if (!_given[theme].Contains(wanted) || Roll(theme, 0) == null)
                        continue;

                    while (_tries < MostTries && _seed < OfEachTheme + MostSeeds)
                    {
                        seed = _seed++;
                        if (_made.Contains(NameOf(theme, seed)) || !Has(Roll(theme, seed), wanted))
                            continue;

                        _tries++;
                        return Made(theme, seed);
                    }
                }
            }

            theme = null;
            seed = 0;
            return false;
        }

        /// <summary>A cluster that was made has this plan.</summary>
        public void Stood(ClusterPlan plan)
        {
            foreach (PlannedPiece piece in plan.Pieces)
                _stood.Add(piece.Structure);
        }

        private static void Collect(ContentRegistry registry, SlotDef slot, HashSet<StructureDef> found)
        {
            foreach (StructureDef structure in CheckJobs.Candidates(registry, slot))
            {
                if (!found.Add(structure))
                    continue;
                foreach (SlotDef own in structure.Slots)
                    Collect(registry, own, found);
            }
        }

        private static string NameOf(ThemeDef theme, int seed)
        {
            return theme.Key + "|" + seed;
        }

        private static bool Has(RolledCluster rolled, StructureDef structure)
        {
            return rolled != null && (Has(rolled.Anchor, structure) || Has(rolled.Slots, structure));
        }

        private static bool Has(List<RolledSlot> slots, StructureDef structure)
        {
            foreach (RolledSlot slot in slots)
            {
                if (Has(slot, structure))
                    return true;
            }

            return false;
        }

        private static bool Has(RolledSlot slot, StructureDef structure)
        {
            foreach (RolledPiece piece in slot.Pieces)
            {
                if (piece.Structure == structure || Has(piece.Slots, structure))
                    return true;
            }

            return false;
        }

        private bool Made(ThemeDef theme, int seed)
        {
            _made.Add(NameOf(theme, seed));
            return true;
        }

        private RolledCluster Roll(ThemeDef theme, int seed)
        {
            return theme.Weight > 0 ? ClusterRoll.Roll(_registry, theme, _planet, seed) : null;
        }
    }
}
