using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Content
{
    // Values as one place states them. Null means "not stated here", so the next place in
    // line is asked: the item, its profile, the mod defaults, the built-in default.

    /// <summary>Where a value was taken from when the item doesn't state it itself: a profile or the mod's Defaults.</summary>
    public sealed class ValueSource
    {
        public string Mod, File, Kind;

        /// <summary>Null for the Defaults.</summary>
        public string Id;
    }

    /// <summary>The structure settings a structure, a structure profile or the mod defaults can state.</summary>
    public sealed class StructureValues
    {
        public float? GroundOffset;
        public float? MaxSlope;
        public float? MaxHeightVariation;

        /// <summary>Processing rule set ids. An empty list states "none".</summary>
        public List<string> Processing;

        /// <summary>A loot rule set id. An empty text states "none".</summary>
        public string Loot;
    }

    /// <summary>The slot settings a slot or a slot profile can state.</summary>
    public sealed class SlotValues
    {
        public IntRange? Count;
        public float? Chance;
        public float? Spacing;
        public bool? Required;
        public Placement Placement;
    }

    /// <summary>A mod's Defaults element.</summary>
    public sealed class ModDefaults
    {
        public StructureValues Structure = new StructureValues();

        /// <summary>A faction tag for themes.</summary>
        public string Owner;

        /// <summary>For slots.</summary>
        public float? Spacing;

        /// <summary>For themes. Null: not stated.</summary>
        public ConditionSet Conditions;
    }
}
