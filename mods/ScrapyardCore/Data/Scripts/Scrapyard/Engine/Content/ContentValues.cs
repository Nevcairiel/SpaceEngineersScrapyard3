using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Content
{
    // Values as one place states them. Null means "not stated here", so the next place in
    // line is asked: the item, its profile, the mod defaults, the built-in default.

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

        /// <summary>The ways to lie, never empty. The mod defaults can't state any.</summary>
        public List<PoseDef> Poses;
    }

    /// <summary>The slot settings a slot or a slot profile can state.</summary>
    public sealed class SlotValues
    {
        public IntRange? Count;
        public float? Chance;
        public float? Spacing;
        public bool? Required;
        public bool? Poses;
        public Placement Placement;
    }

    /// <summary>Each omitted or invalid signal field inherits independently.</summary>
    public struct SignalValues
    {
        internal List<ContentMessage> Issues;

        internal void DescribeFallback(SignalDef signal, ValueOrigins origins)
        {
            if (Issues == null) return;
            foreach (var issue in Issues)
            {
                string value = issue.Field == "Enabled" ? (signal.Enabled ? "true" : "false") :
                    issue.Field == "Colour" ? "#" + signal.Colour.ToString("X6") : signal.Label;
                var source = origins == null ? OriginKind.BuiltIn : origins["Signal." + issue.Field].Kind;
                issue.Explanation = issue.Text + ". Using " + value + " (" + source + ").";
            }
        }

        public bool? Enabled;
        public string Label;
        public int? Colour;
    }

    /// <summary>A mod's Defaults element.</summary>
    public sealed class ModDefaults
    {
        public StructureValues Structure = new StructureValues();
        public SignalValues Signal;

        /// <summary>A faction tag for themes.</summary>
        public string Owner;

        /// <summary>For slots.</summary>
        public float? Spacing;

        /// <summary>For themes. Null: not stated.</summary>
        public ConditionSet Conditions;
    }
}
