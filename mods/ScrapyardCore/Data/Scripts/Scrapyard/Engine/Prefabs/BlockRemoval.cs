using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Content;

namespace Scrapyard.Engine.Prefabs
{
    /// <summary>Which blocks of a prefab a structure's processing rules remove, or clear: both kinds match alike.</summary>
    public static class BlockRemoval
    {
        internal static List<BlockSelector> RulesOf(ContentRegistry registry, StructureDef structure,
            Func<ProcessingRuleSet, IEnumerable<BlockSelector>> kind)
        {
            var rules = new List<BlockSelector>();
            foreach (string id in structure.Processing)
                rules.AddRange(kind(registry.ProcessingRuleSets[id]));
            return rules;
        }

        /// <summary>The removal rules of all loaded content that ask for a block's name.</summary>
        public static List<BlockSelector> Named(ContentRegistry registry)
        {
            var named = new List<BlockSelector>();
            if (registry == null)
                return named;

            foreach (ProcessingRuleSet set in registry.ProcessingRuleSets.Values)
            {
                foreach (BlockSelector rule in set.RemoveBlocks)
                {
                    if (rule.Name != null)
                        named.Add(rule);
                }
            }

            return named;
        }

        private const string BuilderPrefix = "MyObjectBuilder_";

        /// <summary>
        /// For every grid the indexes of the blocks that at least one rule matches. A block
        /// the game doesn't know can be matched like any other.
        /// </summary>
        public static List<ICollection<int>> For(PrefabData prefab, IEnumerable<BlockSelector> rules)
        {
            var removed = new List<ICollection<int>>();
            foreach (GridData grid in prefab.Grids)
            {
                var gone = new HashSet<int>();
                for (int b = 0; b < grid.Blocks.Count; b++)
                {
                    if (MatchesAny(rules, grid.Blocks[b]))
                        gone.Add(b);
                }

                removed.Add(gone);
            }

            return removed;
        }

        public static bool MatchesAny(IEnumerable<BlockSelector> rules, BlockData block)
        {
            foreach (BlockSelector rule in rules)
            {
                if (Matches(rule, block))
                    return true;
            }

            return false;
        }

        /// <summary>Every part of the rule that is set must be the block's, letter for letter. A rule with none set matches every block.</summary>
        public static bool Matches(BlockSelector rule, BlockData block)
        {
            if (rule.Name != null && !string.Equals(rule.Name, block.Name, StringComparison.Ordinal))
                return false;
            if (rule.Subtype != null && !string.Equals(rule.Subtype, block.Subtype, StringComparison.Ordinal))
                return false;
            if (rule.Type == null)
                return true;

            return string.Equals(TypeName(rule.Type), block.Type, StringComparison.Ordinal);
        }

        /// <summary>A block type as the plain data has it: content may write it as the prefab file does, with "MyObjectBuilder_" in front.</summary>
        public static string TypeName(string type)
        {
            return type.StartsWith(BuilderPrefix, StringComparison.Ordinal) ? type.Substring(BuilderPrefix.Length) : type;
        }
    }
}
