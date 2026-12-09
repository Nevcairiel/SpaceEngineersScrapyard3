using System.Collections.Generic;

namespace Scrapyard.Engine.Content.Definitions
{
    /// <summary>One kind of cluster, such as a farm.</summary>
    public sealed class ThemeDef
    {
        /// <summary>The id within its mod, as written.</summary>
        public string Id;

        /// <summary>"ModId/Id": what the registry and every reference know it by.</summary>
        public string Key { get { return ContentIds.Key(Mod, Id); } }

        /// <summary>The manifest id of the mod that defines it.</summary>
        public string Mod;

        public string File;

        /// <summary>Relative chance among the themes that may appear at a site.</summary>
        public float Weight = 1;

        /// <summary>The central piece. It has no parent.</summary>
        public SlotDef Anchor;

        /// <summary>The cluster's other slots, relative to the anchor.</summary>
        public List<SlotDef> Slots = new List<SlotDef>();

        /// <summary>Where the theme may appear. Null: anywhere.</summary>
        public ConditionSet Conditions;

        /// <summary>The tag of the faction that owns the cluster's grids. Null: nobody.</summary>
        public string Owner;

        /// <summary>The loot rule set for structures that name none. Null: none.</summary>
        public string Loot;

        /// <summary>Where Loot was taken from, for messages: null when the theme states it itself.</summary>
        public ValueSource LootFrom;
    }
}
