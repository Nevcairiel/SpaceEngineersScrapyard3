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
    ///
    /// The weight of an entry may be a sum over the pool it names. It is worked out at the
    /// draw, as it depends on the planet and on whether a piece must be given. Nothing is
    /// kept of it: pools are only a few levels deep, and cycles are gone by now.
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
            var weights = new List<double>();
            double total = 0;
            foreach (PoolEntry entry in pool.Entries)
            {
                double weight = WeightOf(registry, entry, planet, mustGive);
                if (weight > 0)
                {
                    entries.Add(entry);
                    weights.Add(weight);
                    total += weight;
                }
            }

            if (entries.Count == 0)
                return null;

            double nothing = mustGive || !(pool.NothingWeight > 0) ? 0 : pool.NothingWeight;
            double drawn = random.NextDouble() * (total + nothing);
            double passed = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                passed += weights[i];
                if (drawn < passed)
                    return From(registry, entries[i].Ref, planet, random, mustGive);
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
                if (WeightOf(registry, entry, planet, true) > 0)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// What the entry weighs in a draw from its pool; 0 when it can't be drawn. An entry
        /// without a Weight that names a pool weighs what is in that pool, so that its pieces
        /// come as often as if they stood in the outer list.
        /// </summary>
        /// <param name="planet">Null: every condition counts as held.</param>
        /// <param name="mustGive">Whether a structure must come of the draw. The "nothing" of the inner pools then doesn't count.</param>
        public static double WeightOf(ContentRegistry registry, PoolEntry entry, PlanetInfo planet, bool mustGive)
        {
            if (!(entry.Weight > 0) || (planet != null && !Conditions.Hold(entry.Conditions, planet)))
                return 0;

            // An entry that names a pool with nothing to give is passed over like one whose
            // conditions fail: a pool of "nothing" only is no way to add to the share of nothing.
            PoolDef pool;
            if (entry.ExplicitWeight || !registry.Pools.TryGetValue(entry.Ref, out pool))
                return CanGive(registry, entry.Ref, planet) ? entry.Weight : 0;

            double sum = 0;
            foreach (PoolEntry inner in pool.Entries)
                sum += WeightOf(registry, inner, planet, mustGive);

            return sum > 0 && !mustGive && pool.NothingWeight > 0 ? sum + pool.NothingWeight : sum;
        }
    }
}
