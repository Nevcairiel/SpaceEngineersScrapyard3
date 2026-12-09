using System.Collections.Generic;

namespace Scrapyard.Engine.Content.Definitions
{
    /// <summary>One kind of cluster, such as a farm.</summary>
    public sealed class ThemeDef
    {
        public string Id;

        /// <summary>The manifest id of the mod that defines it.</summary>
        public string Mod;

        public string File;

        /// <summary>Relative chance among the themes that may appear at a site.</summary>
        public float Weight = 1;

        /// <summary>The central piece. It has no parent.</summary>
        public SlotDef Anchor;

        /// <summary>The cluster's other slots, relative to the anchor.</summary>
        public List<SlotDef> Slots = new List<SlotDef>();
    }
}
