using System.Collections.Generic;
using VRageMath;

namespace Scrapyard.Engine.Tracking
{
    /// <summary>A grid in the world that belongs to a cluster.</summary>
    public sealed class TrackedGrid
    {
        public long EntityId;

        /// <summary>The piece's index in its plan.</summary>
        public int Piece;

        /// <summary>The grid's index in its prefab. -1: a part that came loose from one.</summary>
        public int Grid;

        /// <summary>The key of the piece's structure.</summary>
        public string Structure;

        /// <summary>It has a block that can have an owner, and has not been stripped of its owners.</summary>
        public bool Ownable;

        /// <summary>A player owns a block of it. Not saved: the world says it again at load.</summary>
        public bool Claimed;

        /// <summary>It has been seen with an owner, of whichever kind, in this session. Not saved.</summary>
        public bool Owned;
    }

    /// <summary>A cluster in the world and the grids that are left of it.</summary>
    public sealed class ClusterRecord
    {
        /// <summary>Never given twice in a world.</summary>
        public long Id;

        /// <summary>The theme's key. Null for a structure that was spawned alone.</summary>
        public string Theme;

        /// <summary>The key of the anchor's structure.</summary>
        public string Structure;

        public int Seed;

        /// <summary>As it was given to the planner: planning again from it gives the same plan.</summary>
        public Vector3D Site;

        public Vector3D Centre;
        public double Radius;

        /// <summary>The table's tick when it was opened, which is when its anchor arrived.</summary>
        public long Spawned;

        /// <summary>Its job still runs, so it is not looked at for its end. Not saved.</summary>
        public bool Placing;

        /// <summary>
        /// No grid with a block that can have an owner was ever part of it. Every grid of
        /// such a cluster counts, as there is nothing a player could take.
        /// </summary>
        public bool OnlyUnownable;

        /// <summary>Once any player discovers this cluster, it stays discovered across saves.</summary>
        public bool Discovered;

        public List<TrackedGrid> Grids = new List<TrackedGrid>();
    }

    /// <summary>Where a cluster was that has ended, and when it ended.</summary>
    public struct EndedCluster
    {
        public Vector3D Centre;
        public double Radius;

        /// <summary>The table's tick.</summary>
        public long Ended;
    }
}
