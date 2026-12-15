using System.Collections.Generic;

namespace Scrapyard.Engine.Prefabs
{
    /// <summary>Which grid of a prefab hangs from which, through rotors, hinges, pistons and wheels.</summary>
    public static class GridLinks
    {
        /// <summary>
        /// For every grid the index of the grid that holds it, or -1. A link to a block that
        /// is not in the prefab, or on the holder's own grid, is ignored, and so is one from
        /// or to a block the game doesn't know or that is removed. When two grids hold
        /// one, the first link in the file counts; a link that would close a ring is ignored.
        /// <paramref name="removed"/> holds, with one entry for every grid, the indexes of
        /// the blocks processing removes; null when it removes none.
        /// </summary>
        public static int[] Parents(PrefabData prefab, IList<ICollection<int>> removed = null)
        {
            var gridOf = new Dictionary<long, int>();
            for (int g = 0; g < prefab.Grids.Count; g++)
            {
                // Most blocks have no id of their own; the file gives them 0.
                List<BlockData> blocks = prefab.Grids[g].Blocks;
                for (int b = 0; b < blocks.Count; b++)
                {
                    if (Stays(blocks[b], b, removed, g) && blocks[b].EntityId != 0 && !gridOf.ContainsKey(blocks[b].EntityId))
                        gridOf[blocks[b].EntityId] = g;
                }
            }

            var parents = new int[prefab.Grids.Count];
            for (int g = 0; g < parents.Length; g++)
                parents[g] = -1;

            for (int holder = 0; holder < prefab.Grids.Count; holder++)
            {
                List<BlockData> blocks = prefab.Grids[holder].Blocks;
                for (int b = 0; b < blocks.Count; b++)
                {
                    BlockData block = blocks[b];
                    int held;
                    if (!Stays(block, b, removed, holder) || block.TopBlockId == null || !gridOf.TryGetValue(block.TopBlockId.Value, out held))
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
        /// several, as in a prefab of grids that are not joined. A grid with no block left
        /// is not counted.
        /// </summary>
        public static int Base(PrefabData prefab, IList<ICollection<int>> removed = null)
        {
            int[] parents = Parents(prefab, removed);
            int found = -1;
            for (int g = 0; g < parents.Length; g++)
            {
                if (parents[g] != -1 || !HasBlockLeft(prefab.Grids[g], removed, g))
                    continue;
                if (found != -1)
                    return -1;
                found = g;
            }

            return found;
        }

        // A parent tree deliberately drops extra holders. For authoring we need
        // every surviving edge, even if it would close a ring in that tree.
        internal static int[] Components(PrefabData prefab, IList<ICollection<int>> removed)
        {
            var endpoints = new Dictionary<long, int>();
            var components = new int[prefab.Grids.Count];
            for (int g = 0; g < components.Length; g++)
            {
                components[g] = g;
                var blocks = prefab.Grids[g].Blocks;
                for (int b = 0; b < blocks.Count; b++)
                {
                    long id = blocks[b].EntityId;
                    if (id == 0) continue;
                    if (endpoints.ContainsKey(id)) return null;
                    // Distinguish a known removal from an unresolvable endpoint.
                    endpoints.Add(id, Stays(blocks[b], b, removed, g) ? g : -1);
                }
            }

            for (int g = 0; g < components.Length; g++)
            {
                var blocks = prefab.Grids[g].Blocks;
                for (int b = 0; b < blocks.Count; b++)
                {
                    var block = blocks[b];
                    long top = block.TopBlockId.GetValueOrDefault();
                    if (top == 0 || !Stays(block, b, removed, g)) continue;
                    int held;
                    if (!endpoints.TryGetValue(top, out held)) return null;
                    if (held < 0) continue;
                    int first = Root(components, g), second = Root(components, held);
                    if (first < second) components[second] = first;
                    else components[first] = second;
                }
            }
            for (int g = 0; g < components.Length; g++) components[g] = Root(components, g);
            return components;
        }

        private static int Root(int[] components, int g)
        {
            while (components[g] != g)
            {
                components[g] = components[components[g]];
                g = components[g];
            }
            return g;
        }

        private static bool Stays(BlockData block, int index, IList<ICollection<int>> removed, int grid)
        {
            return block.Known && (removed == null || !removed[grid].Contains(index));
        }

        private static bool HasBlockLeft(GridData grid, IList<ICollection<int>> removed, int index)
        {
            for (int b = 0; b < grid.Blocks.Count; b++)
            {
                if (Stays(grid.Blocks[b], b, removed, index))
                    return true;
            }

            return false;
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
