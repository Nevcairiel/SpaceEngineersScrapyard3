using System.Collections.Generic;

namespace Scrapyard.Engine.Loot
{
    /// <summary>What came of filling one block.</summary>
    public enum LootOutcome
    {
        /// <summary>
        /// The summed amount of the inventory's stacks is larger after the game's generation
        /// than before it. A handler of another mod that adds or removes items during the
        /// fill shifts that sum.
        /// </summary>
        Done,

        /// <summary>
        /// The summed amount of the inventory's stacks is the same after the game's generation
        /// as before it. A handler of another mod that adds or removes items during the fill
        /// shifts that sum.
        /// </summary>
        NothingGenerated,

        /// <summary>The block or its grid is gone, closing, or not the one listed. Nothing was touched.</summary>
        Gone,

        /// <summary>A player owns a block of the grid. Nothing was touched.</summary>
        Claimed,

        /// <summary>The game has no usable container type of that name. Nothing was touched.</summary>
        NoContainerType,

        /// <summary>Something went wrong on the way; the inventory may have been changed. <see cref="LootResult.Error"/> says what.</summary>
        Failed,
    }

    /// <summary>The world's answer to filling a block.</summary>
    public struct LootResult
    {
        public readonly LootOutcome Outcome;

        /// <summary>What went wrong, for <see cref="LootOutcome.Failed"/>.</summary>
        public readonly string Error;

        public LootResult(LootOutcome outcome, string error = null)
        {
            Outcome = outcome;
            Error = error;
        }
    }

    /// <summary>
    /// The game's side of the loot: lists the blocks of a grid that have an inventory, and
    /// fills one of them. Nothing is ever taken out of an inventory. Called on the game
    /// thread only.
    /// </summary>
    public interface ILootWorld
    {
        /// <summary>
        /// Adds the blocks of the grid that have an inventory to <paramref name="into"/>,
        /// sorted by <see cref="LootBlock.Min"/>; nothing for a grid that is gone, closing or
        /// claimed.
        /// </summary>
        void Blocks(long grid, List<LootBlock> into);

        /// <summary>Fills the block's first inventory from the container type, on top of what it holds.</summary>
        LootResult Fill(LootBlock block, string containerType);

        /// <summary>Adds a datapad to the block's first inventory. True only when it was seen to be there afterwards.</summary>
        bool AddDatapad(LootBlock block, string title, string body);
    }
}
