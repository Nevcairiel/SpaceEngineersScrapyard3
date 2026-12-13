using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Loot
{
    /// <summary>What the loot roll does with a listed block.</summary>
    public enum LootAction
    {
        /// <summary>No rule matches it: it keeps what the prefab has.</summary>
        Untouched,
        /// <summary>A rule matches it and no rule picked it: it is emptied and stays empty.</summary>
        Emptied,
        /// <summary>A rule picked it: it is emptied and filled from the rule's container type.</summary>
        Filled,
    }

    /// <summary>The roll's answer for one listed block.</summary>
    public sealed class BlockLoot
    {
        public LootBlock Block;

        public LootAction Action;

        /// <summary>The container type it is filled from. Null unless it is filled.</summary>
        public string Container;

        /// <summary>The story of the datapad that goes into it, as loaded. Null: none; only a filled block can have one.</summary>
        public DatapadEntry Datapad;
    }

    /// <summary>The loot rolled for one piece: one answer for each block listed, in the order listed.</summary>
    public sealed class PieceLoot
    {
        public List<BlockLoot> Blocks = new List<BlockLoot>();
    }
}
