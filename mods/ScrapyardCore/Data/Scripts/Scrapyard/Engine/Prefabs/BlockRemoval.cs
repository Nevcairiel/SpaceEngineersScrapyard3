using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Prefabs
{
    /// <summary>Which blocks of a prefab a structure's processing rules remove.</summary>
    public static class BlockRemoval
    {
        private const string BuilderPrefix = "MyObjectBuilder_";

        /// <summary>
        /// For every grid the indexes of the blocks that at least one rule matches. A block
        /// the game doesn't know can be matched like any other.
        /// </summary>
        public static List<ICollection<int>> For(PrefabData prefab, IEnumerable<RemoveBlocksRule> rules)
        {
            var removed = new List<ICollection<int>>();
            foreach (GridData grid in prefab.Grids)
            {
                var gone = new HashSet<int>();
                for (int b = 0; b < grid.Blocks.Count; b++)
                {
                    foreach (RemoveBlocksRule rule in rules)
                    {
                        if (Matches(rule, grid.Blocks[b]))
                        {
                            gone.Add(b);
                            break;
                        }
                    }
                }

                removed.Add(gone);
            }

            return removed;
        }

        /// <summary>Every part of the rule that is set must be the block's, letter for letter.</summary>
        public static bool Matches(RemoveBlocksRule rule, BlockData block)
        {
            if (rule.Name != null && !string.Equals(rule.Name, block.Name, StringComparison.Ordinal))
                return false;
            if (rule.Subtype != null && !string.Equals(rule.Subtype, block.Subtype, StringComparison.Ordinal))
                return false;
            if (rule.Type == null)
                return true;

            string type = rule.Type.StartsWith(BuilderPrefix, StringComparison.Ordinal) ? rule.Type.Substring(BuilderPrefix.Length) : rule.Type;
            return string.Equals(type, block.Type, StringComparison.Ordinal);
        }
    }
}
