using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Planning
{
    /// <summary>One piece a cluster is to have, with what goes with it.</summary>
    public sealed class RolledPiece
    {
        /// <summary>In the pose that was drawn for it, if that turns it: a definition of its own. Null: a gap in a line.</summary>
        public StructureDef Structure;
        /// <summary>The yaw drawn for it, in degrees, where its slot has several. It stands for the slot's Yaw. Null: that one.</summary>
        public float? Yaw;
        /// <summary>The structure's own slots that are used, each with its pieces.</summary>
        public List<RolledSlot> Slots = new List<RolledSlot>();
    }

    /// <summary>A slot that is used, with the pieces rolled for it.</summary>
    public sealed class RolledSlot
    {
        public SlotDef Slot;
        /// <summary>Never empty. In a line the first is a piece and the others may be gaps.</summary>
        public List<RolledPiece> Pieces = new List<RolledPiece>();
    }

    /// <summary>What a cluster consists of, before any of it has a place.</summary>
    public sealed class RolledCluster
    {
        public ThemeDef Theme;
        public int Seed;
        /// <summary>Drawn from the seed before anything else: what every plan of this content starts from.</summary>
        public int PlanSeed;
        /// <summary>Drawn from the seed straight after: for what is rolled once the cluster is planned.</summary>
        public int LootSeed;
        /// <summary>Its first piece is the anchor.</summary>
        public RolledSlot Anchor;
        /// <summary>The theme's slots that are used.</summary>
        public List<RolledSlot> Slots = new List<RolledSlot>();
        /// <summary>No plan of this content reaches further from its site, in metres.</summary>
        public double RadiusBound;
    }
}
