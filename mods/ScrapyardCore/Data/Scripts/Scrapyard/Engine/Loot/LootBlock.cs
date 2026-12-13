using VRageMath;

namespace Scrapyard.Engine.Loot
{
    /// <summary>
    /// A block of a spawned piece that has an inventory, as the game listed it: what a loot
    /// rule matches, and what finds the block again when its turn comes.
    /// </summary>
    public sealed class LootBlock
    {
        /// <summary>The block's type without "MyObjectBuilder_", such as "CargoContainer".</summary>
        public readonly string Type;

        /// <summary>The block's subtype; "" for the game's empty one.</summary>
        public readonly string Subtype;

        /// <summary>The entity id of the grid the block was listed on.</summary>
        public readonly long Grid;

        /// <summary>The block's place in its grid.</summary>
        public readonly Vector3I Min;

        /// <summary>The entity id of the block's fat block, so that a block put at the same place again is not taken for it.</summary>
        public readonly long Block;

        public LootBlock(string type, string subtype, long grid, Vector3I min, long block)
        {
            Type = type;
            Subtype = subtype;
            Grid = grid;
            Min = min;
            Block = block;
        }
    }
}
