using VRageMath;

namespace Scrapyard.Engine.Content.Definitions
{
    /// <summary>One placeable piece: a prefab and how to put it on the ground.</summary>
    public sealed class StructureDef
    {
        public string Id;

        /// <summary>The manifest id of the mod that defines it.</summary>
        public string Mod;

        public string File;
        public string Prefab;

        /// <summary>Makes the prefab's base grid static.</summary>
        public bool ForceStatic;

        /// <summary>The footprint box written on the structure. Null: measured from the prefab.</summary>
        public BoxOverride Footprint;

        /// <summary>Unit vectors in the block axes of the prefab's largest grid. Null: taken from the prefab.</summary>
        public Vector3? Up;
        public Vector3? Forward;

        /// <summary>An offset from the computed pivot. Null: the computed pivot.</summary>
        public Vector3? Pivot;
    }

    /// <summary>A box in a piece's orientation, by two corners relative to the default pivot.</summary>
    public sealed class BoxOverride
    {
        public Vector3 Min;
        public Vector3 Max;
    }
}
