using System.Collections.Generic;
using Scrapyard.Engine.Content.Schema;

namespace Scrapyard.Engine.Content.Definitions
{
    /// <summary>One kind of cluster, such as a farm.</summary>
    public sealed class ThemeDef : Definition
    {
        public override string Kind
        {
            get { return Kinds.Theme; }
        }

        internal bool ExplicitWeight;

        /// <summary>Relative chance among the themes that may appear at a site.</summary>
        public float Weight = ContentDefaults.Weight;

        public ValueOrigins Origins { get; internal set; }

        /// <summary>The central piece. It has no parent.</summary>
        public SlotDef Anchor;

        /// <summary>The cluster's other slots, relative to the anchor.</summary>
        public List<SlotDef> Slots = new List<SlotDef>();

        /// <summary>Where the theme may appear. Null: anywhere.</summary>
        public ConditionSet Conditions;

        /// <summary>The tag of the faction that owns the cluster's grids. Never null in a loaded theme.</summary>
        public string Owner;

        /// <summary>The loot rule set for structures that name none. Null: none.</summary>
        public string Loot;

        /// <summary>Where Loot was taken from, for messages: null when the theme states it itself.</summary>
        public Where? LootFrom;

        /// <summary>The theme's signal, independent of the world's signal switch.</summary>
        public SignalDef Signal = new SignalDef();
    }

    public sealed class SignalDef
    {
        public bool Enabled = true;
        public string Label = "Salvage";

        /// <summary>RGB packed as 0xRRGGBB.</summary>
        public int Colour = 0xFFC341;
    }
}
