namespace Scrapyard.Engine.Content.Definitions
{
    /// <summary>Something to place relative to a parent: a theme's anchor, or the structure that owns the slot.</summary>
    public sealed class SlotDef
    {
        /// <summary>The manifest id of the mod that wrote the slot.</summary>
        public string Mod;

        /// <summary>The file the slot is written in.</summary>
        public string File;

        /// <summary>The id of a pool or a structure. Entries written in the slot become a pool of their own.</summary>
        public string Ref;

        public IntRange Count = new IntRange(1, 1);

        /// <summary>The chance the slot is used at all, 0 to 1.</summary>
        public float Chance = 1;

        /// <summary>The cluster's site is rejected when the slot can't be placed.</summary>
        public bool Required;

        /// <summary>Minimum open ground to the cluster's other pieces, in metres.</summary>
        public float Spacing;

        /// <summary>Null: the slot is used wherever its owner is.</summary>
        public ConditionSet Conditions;

        /// <summary>Null on an anchor that isn't a line.</summary>
        public Placement Placement;
    }
}
