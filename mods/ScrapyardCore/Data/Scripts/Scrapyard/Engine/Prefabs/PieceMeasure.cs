using System.Collections.Generic;
using VRageMath;

namespace Scrapyard.Engine.Prefabs
{
    /// <summary>One grid of a measured piece.</summary>
    public sealed class GridMeasure
    {
        public bool Large;

        /// <summary>As the grid will spawn: the prefab's own flag, or set by ForceStatic.</summary>
        public bool Static;

        /// <summary>The grid this one hangs from through a rotor, hinge, piston or wheel, or -1. After processing.</summary>
        public int Parent = -1;

        /// <summary>
        /// From the grid's own coordinates to the piece frame. A grid spawns at this matrix
        /// times the piece's planned world matrix.
        /// </summary>
        public MatrixD ToPiece;

        /// <summary>
        /// The box around its blocks in its own coordinates; null when no block is left. The
        /// piece's box and <see cref="Lowest"/> are not taken from this one but from each
        /// block's corners: turned into the piece frame, this box reaches further than the
        /// blocks do wherever the grid is tilted.
        /// </summary>
        public BoundingBox? LocalBox;

        /// <summary>
        /// The box around its blocks in the piece frame, by each block's corners; null when
        /// no block is left. Seen from above it is the ground the grid covers.
        /// </summary>
        public BoundingBox? Box;

        /// <summary>Blocks left after processing. With none left the grid is not spawned.</summary>
        public int Blocks;

        /// <summary>
        /// How many blocks the grid has in the prefab, known or not. <see cref="Removed"/>
        /// only fits a prefab that still has as many.
        /// </summary>
        public int BlocksInFile;

        /// <summary>Has a block that can have an owner.</summary>
        public bool Ownable;

        /// <summary>How far its lowest point lies above the pivot; negative when below. 0 when no block is left.</summary>
        public float Lowest
        {
            get { return Box == null ? 0 : Box.Value.Min.Y; }
        }

        /// <summary>
        /// The blocks processing removes, as indexes into the grid's blocks in the prefab.
        /// All of them when the grid is left with no block.
        /// </summary>
        public List<int> Removed = new List<int>();

        /// <summary>
        /// The blocks whose inventories processing empties, as indexes into the grid's blocks
        /// in the prefab, ascending, each once. None that is removed; the blocks the game
        /// doesn't know among them. Empty when the grid is not spawned.
        /// </summary>
        public List<int> Cleared = new List<int>();

        // As far as a measure can tell, both are the same grid.
        internal bool Matches(GridMeasure other)
        {
            return Blocks != 0 && Blocks == other.Blocks && Large == other.Large && LocalBox == other.LocalBox;
        }
    }

    /// <summary>
    /// The shape of a structure's prefab as it will spawn. All of it is in the piece frame:
    /// the pivot is the origin, +y is up and -z is forward.
    /// </summary>
    public sealed class PieceMeasure
    {
        public OrientationSource Source;

        /// <summary>The grid whose axes or whose block the orientation is taken from.</summary>
        public int SourceGrid;

        /// <summary>The block the orientation is taken from, such as "RemoteControl/LargeBlockRemoteControl 'Remote Control'"; else null.</summary>
        public string SourceBlock;

        // Processing removes that block, so a copy of the spawned piece does not have it.
        internal bool FacingRemoved;

        /// <summary>The footprint: the structure's Footprint if it has one, else <see cref="MeasuredBox"/>.</summary>
        public BoundingBox Box;

        /// <summary>The box around every block left, over all grids.</summary>
        public BoundingBox MeasuredBox;

        // Difference between the two bottom centres in piece axes. Keep the
        // live support survey's original gravity query independent of wheel roll correction.
        internal Vector3D PivotShift;

        public List<GridMeasure> Grids = new List<GridMeasure>();

        /// <summary>Blocks left after processing, over all grids.</summary>
        public int Blocks;

        public bool HasStatic;

        /// <summary>Lowest original grid index in each surviving mechanical group.
        /// Null for live snapshots or when the prefab cannot prove separation.</summary>
        public int[] Components;

        // Original main grid and surviving groups for comparing a manual build with this file.
        internal int FileMain = -1;
        internal int FileGroups;

        /// <summary>"Type/Subtype" of the blocks left after processing, each once, in ordinal order.</summary>
        public List<string> BlockTypes = new List<string>();
    }

    public enum FrameProblem : byte { None, Controls, Pivot, Other }

    /// <summary>Something wrong with a structure's prefab. An error means it can't be measured.</summary>
    public struct PieceProblem
    {
        public bool IsError;
        public FrameProblem Frame;
        public string Text;
    }
}
