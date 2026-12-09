using System.Collections.Generic;
using VRageMath;

namespace Scrapyard.Engine.Content.Definitions
{
    /// <summary>One placeable piece: a prefab and how to put it on the ground.</summary>
    public sealed class StructureDef
    {
        /// <summary>The id within its mod, as written.</summary>
        public string Id;

        /// <summary>"ModId/Id": what the registry and every reference know it by.</summary>
        public string Key { get { return ContentIds.Key(Mod, Id); } }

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

        /// <summary>An adjustment to the height at the pivot, in metres. Negative sinks the structure.</summary>
        public float GroundOffset;

        /// <summary>The offset is written on the structure itself and not taken from a profile or the defaults.</summary>
        public bool GroundOffsetIsOwn;

        /// <summary>The steepest ground it may stand on, in degrees.</summary>
        public float MaxSlope;

        /// <summary>The largest height difference of the ground under it, in metres.</summary>
        public float MaxHeightVariation;

        /// <summary>Processing rule set ids. Empty: none.</summary>
        public List<string> Processing = new List<string>();

        /// <summary>Where Processing and Loot were taken from, for messages. Null when the structure states them itself.</summary>
        public ValueSource ProcessingFrom, LootFrom;

        /// <summary>
        /// The structure's own loot rule set or its profile's. Null: it takes the loot of the
        /// theme it is spawned in. Empty: it never has loot. See ValueResolver.LootFor.
        /// </summary>
        public string Loot;

        /// <summary>The slots that always go with this structure.</summary>
        public List<SlotDef> Slots = new List<SlotDef>();
    }

    /// <summary>A box in a piece's orientation, by two corners relative to the default pivot.</summary>
    public sealed class BoxOverride
    {
        public Vector3 Min;
        public Vector3 Max;
    }
}
