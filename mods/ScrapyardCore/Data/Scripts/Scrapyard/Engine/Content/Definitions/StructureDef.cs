using System.Collections.Generic;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Engine.Content.Definitions
{
    /// <summary>One placeable piece: a prefab and how to put it on the ground.</summary>
    public sealed class StructureDef : Definition
    {
        public override string Kind
        {
            get { return Kinds.Structure; }
        }
        internal Profile<StructureValues> Profile;
        internal bool PoolProfile, ExplicitStatic;
        internal string InlineIn, EntryParent;

        public string Prefab;

        public ValueOrigins Origins { get; internal set; }

        /// <summary>Makes the prefab's base grid static.</summary>
        public bool ForceStatic;

        /// <summary>The footprint box written on the structure. Null: measured from the prefab.</summary>
        public BoxOverride Footprint;

        /// <summary>
        /// Unit vectors in the block axes of the prefab's main grid, in place of the facing the
        /// prefab gives. Null: taken from the prefab.
        /// </summary>
        public Vector3? Up;
        public Vector3? Forward;

        /// <summary>
        /// Turns the front of the piece clockwise about its up from the facing the prefab gives, in degrees.
        /// Null: not turned. Never set together with Up and Forward.
        /// </summary>
        public float? Yaw;

        /// <summary>An offset from the computed pivot. Null: the computed pivot.</summary>
        public Vector3? Pivot;

        /// <summary>
        /// An adjustment to the structure's height, in metres, counted from the highest ground
        /// under its footprint. Negative sinks a piece with a static grid, positive lifts one
        /// without; the other way round it has no effect.
        /// </summary>
        public float GroundOffset;

        /// <summary>The offset is written on the structure itself and not taken from a profile or the defaults.</summary>
        public bool GroundOffsetIsOwn;

        /// <summary>
        /// The steepest ground it may stand on, in degrees: the tilt of the plane that fits
        /// the ground under it best. 90 means any slope.
        /// </summary>
        public float MaxSlope;

        /// <summary>The largest height difference of the ground under it, in metres.</summary>
        public float MaxHeightVariation;

        /// <summary>Processing rule set ids. Empty: none.</summary>
        public List<string> Processing = new List<string>();

        /// <summary>Where Processing and Loot were taken from, for messages. Null when the structure states them itself.</summary>
        public Where? ProcessingFrom, LootFrom;

        /// <summary>
        /// The structure's own loot rule set or its profile's. Null: it takes the loot of the
        /// theme it is spawned in, or without a theme that of its anchor's DefaultLoot. Empty:
        /// it never has loot. See ValueResolver.LootFor.
        /// </summary>
        public string Loot;

        /// <summary>
        /// The loot rule set of the Defaults of the structure's own mod. Null: none, also when
        /// the Defaults name a set that isn't there. Read only when the structure is the
        /// anchor of a cluster spawned without a theme. See ValueResolver.LootFor.
        /// </summary>
        public string DefaultLoot;

        /// <summary>The shape of the prefab as it will spawn. Set when the content is validated.</summary>
        public PieceMeasure Piece;

        // World policy at measurement time. Used by the planner for this same piece.
        internal float MinimumBurial = ContentValidator.StaticBurial;

        /// <summary>The slots that always go with this structure.</summary>
        public List<SlotDef> Slots = new List<SlotDef>();

        /// <summary>
        /// The ways it can lie, one of which a piece draws. Empty: as built. This definition
        /// itself is the structure as built, also when none of its poses is.
        /// </summary>
        public List<PoseDef> Poses = new List<PoseDef>();

        /// <summary>
        /// The pose that this definition is the structure in. Null for the structure as built,
        /// which is the one in the registry.
        /// </summary>
        public PoseDef Pose;

        /// <summary>What a message or report says after its id: ", pose 2", or nothing for the structure as built.</summary>
        public string PoseText
        {
            get { return Pose == null ? "" : ", pose " + Pose.Number; }
        }

        /// <summary>Its key and <see cref="PoseText"/>: how a message about one of its pieces names it.</summary>
        public string PieceName
        {
            get { return Key + PoseText; }
        }

        /// <summary>Whether a piece of it can stand otherwise than as built.</summary>
        public bool HasTurnedPose
        {
            get { return Poses.Exists(pose => pose.Turned); }
        }

        // The structure in a pose, not measured yet. All the rest is the same, and the lists are
        // shared: what the validator takes out of them later goes for every pose.
        internal StructureDef Posed(PoseDef pose)
        {
            var posed = (StructureDef)MemberwiseClone();
            posed.Pose = pose;
            posed.Poses = new List<PoseDef>();
            posed.Piece = null;
            return posed;
        }
    }

    /// <summary>A box in a piece's orientation, by two corners relative to the default pivot.</summary>
    public sealed class BoxOverride
    {
        public Vector3 Min;
        public Vector3 Max;
    }
}
