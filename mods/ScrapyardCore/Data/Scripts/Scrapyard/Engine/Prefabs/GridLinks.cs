using System.Collections.Generic;

namespace Scrapyard.Engine.Prefabs
{
    /// <summary>Which grid of a prefab hangs from which, through rotors, hinges, pistons and wheels.</summary>
    public static class GridLinks
    {
        /// <summary>
        /// For every grid the index of the grid that holds it, or -1. A link to a block that
        /// is not in the prefab, or on the holder's own grid, is ignored, and so is one from
        /// or to a block the game doesn't know. When two grids hold
        /// one, the first link in the file counts; a link that would close a ring is ignored.
        /// </summary>
        public static int[] Parents(PrefabData prefab)
        {
            var gridOf = new Dictionary<long, int>();
            for (int g = 0; g < prefab.Grids.Count; g++)
            {
                // Most blocks have no id of their own; the file gives them 0.
                foreach (BlockData block in prefab.Grids[g].Blocks)
                {
                    if (block.Known && block.EntityId != 0 && !gridOf.ContainsKey(block.EntityId))
                        gridOf[block.EntityId] = g;
                }
            }

            var parents = new int[prefab.Grids.Count];
            for (int g = 0; g < parents.Length; g++)
                parents[g] = -1;

            for (int holder = 0; holder < prefab.Grids.Count; holder++)
            {
                foreach (BlockData block in prefab.Grids[holder].Blocks)
                {
                    int held;
                    if (!block.Known || block.TopBlockId == null || !gridOf.TryGetValue(block.TopBlockId.Value, out held))
                        continue;
                    if (held == holder || parents[held] != -1 || HangsFrom(parents, holder, held))
                        continue;

                    parents[held] = holder;
                }
            }

            return parents;
        }

        /// <summary>
        /// The grid all others hang from: the only one that no grid holds. -1 when there are
        /// several, as in a prefab of grids that are not joined.
        /// </summary>
        public static int Base(PrefabData prefab)
        {
            int[] parents = Parents(prefab);
            int found = -1;
            for (int g = 0; g < parents.Length; g++)
            {
                if (parents[g] != -1)
                    continue;
                if (found != -1)
                    return -1;
                found = g;
            }

            return found;
        }

        // Whether `grid` hangs from `from`, directly or through other grids.
        private static bool HangsFrom(int[] parents, int grid, int from)
        {
            for (int g = parents[grid]; g != -1; g = parents[g])
            {
                if (g == from)
                    return true;
            }

            return false;
        }
    }
}
