using System;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;

namespace Scrapyard.Engine.Loot
{
    /// <summary>A rule matches once even if several selectors include the block.</summary>
    public static class LootEligibility
    {
        public static bool Matches(LootRule rule, LootBlock block)
        {
            foreach (BlockMatch match in rule.Blocks)
            {
                if (string.Equals(block.Type, BlockRemoval.TypeName(match.Type), StringComparison.Ordinal)
                    && (match.Subtype == null || string.Equals(block.Subtype, match.Subtype, StringComparison.Ordinal)))
                    return true;
            }

            return false;
        }
    }
}
