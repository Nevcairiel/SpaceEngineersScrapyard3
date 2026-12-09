using System.Collections.Generic;
using VRageMath;

namespace Scrapyard.Engine.Prefabs
{
    /// <summary>The box around a grid's blocks, worked out as the game does it.</summary>
    public static class GridBoxes
    {
        public const float LargeCell = 2.5f;
        public const float SmallCell = 0.5f;

        /// <summary>
        /// The box in the grid's own coordinates, in metres, around the blocks that are known
        /// and whose index is not in <paramref name="removed"/> (which may be null). Null
        /// when no block is left. Cell (0,0,0) is centred on the grid's origin.
        /// </summary>
        public static BoundingBox? Of(GridData grid, ICollection<int> removed)
        {
            BoundingBox box = BoundingBox.CreateInvalid();
            bool any = false;

            for (int i = 0; i < grid.Blocks.Count; i++)
            {
                BlockData block = grid.Blocks[i];
                if (!block.Known || (removed != null && removed.Contains(i)))
                    continue;

                box.Include(OfBlock(grid, block));
                any = true;
            }

            return any ? box : (BoundingBox?)null;
        }

        /// <summary>The box of one block in its grid's own coordinates, in metres.</summary>
        public static BoundingBox OfBlock(GridData grid, BlockData block)
        {
            float cell = grid.Large ? LargeCell : SmallCell;
            Vector3 min = new Vector3(block.Min) * cell - new Vector3(cell / 2);
            return new BoundingBox(min, min + new Vector3(CellsAsTurned(block)) * cell);
        }

        /// <summary>
        /// The block's size along the grid's axes. A block's own up is +y and its forward -z;
        /// turning it only swaps which grid axis each side lies along. The result is a size,
        /// so every part of it is positive whichever way the block faces.
        /// </summary>
        public static Vector3I CellsAsTurned(BlockData block)
        {
            Vector3I up = Vector3I.Abs(Base6Directions.GetIntVector(block.Up));
            Vector3I forward = Vector3I.Abs(Base6Directions.GetIntVector(block.Forward));

            // A broken file: up and forward along one axis is no orientation. Taken as not turned.
            if (up == forward)
                return block.Size;

            Vector3I side = Vector3I.One - up - forward;
            return side * block.Size.X + up * block.Size.Y + forward * block.Size.Z;
        }
    }
}
