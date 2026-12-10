using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Planning
{
    /// <summary>Draws a structure for what a slot or a pool entry names.</summary>
    /// <remarks>
    /// One number is drawn for each pool the pick passes through, also when only one entry
    /// is left, and none for a pool with nothing to draw from. The entries count in the
    /// order of the list, with "nothing" last. A recorded seed keeps its meaning only as
    /// long as that stays as it is.
    /// </remarks>
    public static class PoolPick
    {
        /// <summary>The structure drawn, or null for "nothing".</summary>
        /// <param name="key">The key of a structure or of a pool.</param>
        /// <param name="mustGive">Draws among structures only; null then only when <see cref="CanGive"/> is false.</param>
        public static StructureDef From(ContentRegistry registry, string key, PlanetInfo planet, Random random, bool mustGive)
        {
            StructureDef structure;
            if (registry.Structures.TryGetValue(key, out structure))
                return structure;

            PoolDef pool;
            if (!registry.Pools.TryGetValue(key, out pool))
                return null;

            var entries = new List<PoolEntry>();
            double total = 0;
            foreach (PoolEntry entry in pool.Entries)
            {
                if (MayBeDrawn(registry, entry, planet))
                {
                    entries.Add(entry);
                    total += entry.Weight;
                }
            }

            if (entries.Count == 0)
                return null;

            double nothing = mustGive || !(pool.NothingWeight > 0) ? 0 : pool.NothingWeight;
            double drawn = random.NextDouble() * (total + nothing);
            double passed = 0;
            foreach (PoolEntry entry in entries)
            {
                passed += entry.Weight;
                if (drawn < passed)
                    return From(registry, entry.Ref, planet, random, mustGive);
            }

            // Past the entries lies "nothing". Without it a draw under 1 never comes here;
            // the last entry stands for one that does.
            return nothing > 0 ? null : From(registry, entries[entries.Count - 1].Ref, planet, random, mustGive);
        }

        /// <summary>Whether a structure can come of it on this planet.</summary>
        public static bool CanGive(ContentRegistry registry, string key, PlanetInfo planet)
        {
            if (registry.Structures.ContainsKey(key))
                return true;

            PoolDef pool;
            if (!registry.Pools.TryGetValue(key, out pool))
                return false;

            foreach (PoolEntry entry in pool.Entries)
            {
                if (MayBeDrawn(registry, entry, planet))
                    return true;
            }

            return false;
        }

        // An entry that names a pool with nothing to give is passed over like one whose
        // conditions fail: a pool of "nothing" only is no way to add to the share of nothing.
        private static bool MayBeDrawn(ContentRegistry registry, PoolEntry entry, PlanetInfo planet)
        {
            return entry.Weight > 0 && Conditions.Hold(entry.Conditions, planet) && CanGive(registry, entry.Ref, planet);
        }
    }
}
