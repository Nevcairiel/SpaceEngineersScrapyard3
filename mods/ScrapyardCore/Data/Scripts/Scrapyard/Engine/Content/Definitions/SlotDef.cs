using Scrapyard.Engine.Content.Schema;

namespace Scrapyard.Engine.Content.Definitions
{
    /// <summary>Something to place relative to a parent: a theme's anchor, or the structure that owns the slot.</summary>
    public sealed class SlotDef
    {
        internal Profile<SlotValues> Profile;

        /// <summary>The manifest id of the mod that wrote the slot.</summary>
        public string Mod;

        public ValueOrigins Origins { get; internal set; }

        /// <summary>The file the slot is written in.</summary>
        public string File;

        /// <summary>The key of a pool or a structure. Entries written in the slot become a pool of their own.</summary>
        public string Ref;

        /// <summary>
        /// Null for a slot of the theme's own mod. For one another mod added with a
        /// Mode="Extend" theme: a name the slots of that one extension share.
        /// </summary>
        public string Extension;

        /// <summary>The pool made from entries written in the slot itself; Ref is its id. Null when the slot names a pool or structure.</summary>
        public PoolDef OwnPool;

        public IntRange Count = ContentDefaults.SinglePiece;

        /// <summary>The chance the slot is used at all, 0 to 1.</summary>
        public float Chance = ContentDefaults.Chance;

        /// <summary>
        /// When the slot can't be placed, the piece that owns it can't stand where it was
        /// put. A slot of the theme or of the anchor rejects the cluster's site.
        /// </summary>
        public bool Required = ContentDefaults.Required;

        /// <summary>
        /// Whether each of its pieces draws one of its structure's poses. False: they come as
        /// built. The slots that these pieces have themselves say it for their own.
        /// </summary>
        public bool Poses = ContentDefaults.Poses;

        /// <summary>Minimum open ground to the cluster's other pieces, in metres.</summary>
        public float Spacing = ContentDefaults.Spacing;

        /// <summary>Null: the slot is used wherever its owner is.</summary>
        public ConditionSet Conditions;

        /// <summary>Null on an anchor that isn't a line.</summary>
        public Placement Placement;
    }
}
