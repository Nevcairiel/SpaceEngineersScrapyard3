using System.Collections.Generic;
using VRageMath;

namespace Scrapyard.Engine.Prefabs
{
    /// <summary>What a block can do for the orientation of its prefab.</summary>
    public enum BlockRole
    {
        None,

        /// <summary>A cockpit, a seat, a bed or a cryo chamber.</summary>
        Cockpit,
        RemoteControl,
        FlightMovement
    }

    /// <summary>One block of a prefab, as its file holds it.</summary>
    public sealed class BlockData
    {
        /// <summary>The block's type without "MyObjectBuilder_", such as "CargoContainer".</summary>
        public string Type;

        /// <summary>Empty when the block has none.</summary>
        public string Subtype = "";

        /// <summary>
        /// The name an author gave the block, or null. A block of a live grid has it only
        /// if it is a Remote Control or a removal rule asks for that name.
        /// </summary>
        public string Name;

        /// <summary>
        /// False for a block the game has no definition for, or whose definition is for the
        /// other grid size. The game leaves such a block out of the grid, but for a few old
        /// block names that it replaces while loading; those are left out here all the same.
        /// </summary>
        public bool Known = true;

        /// <summary>The block's lowest cell.</summary>
        public Vector3I Min;

        /// <summary>The block's size in cells before it is turned, from its definition.</summary>
        public Vector3I Size = Vector3I.One;

        public Base6Directions.Direction Forward = Base6Directions.Direction.Forward;
        public Base6Directions.Direction Up = Base6Directions.Direction.Up;

        public BlockRole Role;

        /// <summary>Built far enough to work, by the game's own test.</summary>
        public bool Functional = true;

        /// <summary>Marked as the main cockpit or the main Remote Control.</summary>
        public bool Main;

        /// <summary>A cockpit a grid can be steered from; false for a plain seat.</summary>
        public bool ShipControl;

        /// <summary>Has a Computer component, so it can have an owner.</summary>
        public bool HasComputer;

        public long EntityId;

        /// <summary>
        /// On a rotor, hinge, piston or wheel suspension: the <see cref="EntityId"/> of the
        /// part on the other grid that it holds. Null when it holds none.
        /// </summary>
        public long? TopBlockId;
    }

    /// <summary>One grid of a prefab.</summary>
    public sealed class GridData
    {
        public bool Large;
        public bool Static;

        /// <summary>The position and orientation the grid was saved with.</summary>
        public MatrixD Saved = MatrixD.Identity;

        public List<BlockData> Blocks = new List<BlockData>();
    }

    /// <summary>What the engine reads of a prefab. Holds no game type.</summary>
    public sealed class PrefabData
    {
        public string Name;
        public List<GridData> Grids = new List<GridData>();
    }
}
