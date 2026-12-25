using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using VRageMath;

namespace Scrapyard.Engine.Planning
{
    /// <summary>How a planned piece came to its place.</summary>
    public enum PieceKind
    {
        Anchor,
        Scatter,
        Pinned,
        PinnedToGround,
        /// <summary>The piece a line starts with.</summary>
        LineFirst,
        /// <summary>One at a later place of its line, also when the first is missing.</summary>
        LineNext,
    }

    /// <summary>One piece of a cluster with its place.</summary>
    public sealed class PlannedPiece
    {
        public StructureDef Structure;
        public SlotDef Slot;
        public PieceKind Kind;
        /// <summary>Its parent's index in the plan's pieces, always lower than its own. -1: the anchor.</summary>
        public int Parent = -1;
        /// <summary>For a line's pieces: the index of the line's first piece that stands. -1: not in a line.</summary>
        public int Line = -1;
        /// <summary>For a line's pieces: the line starts at an Offset. Its first piece may be missing then.</summary>
        public bool LineByOffset;
        /// <summary>From the piece frame to the world.</summary>
        public MatrixD World;
        /// <summary>Where its pivot is on the map.</summary>
        public Vector2D Spot;
        public double Heading;
        /// <summary>See <see cref="RolledPiece.Yaw"/>.</summary>
        public float? Yaw;
        public MapRect Footprint;
        /// <summary>See <see cref="Standing.Bottom"/>. No number for a plain pinned piece.</summary>
        public double Bottom;
    }

    /// <summary>A piece that was rolled and found no place.</summary>
    public struct DroppedPiece
    {
        public StructureDef Structure;
        public SlotDef Slot;
        /// <summary>The index of the piece it would have been placed by.</summary>
        public int Parent;
        /// <summary>Why, in words for the log: what was wrong at the last spot tried.</summary>
        public string Reason;
    }

    /// <summary>A cluster with a place for every piece, ready to be spawned.</summary>
    public sealed class ClusterPlan
    {
        public ThemeDef Theme;
        public int Seed;
        public int PlanSeed;
        public int LootSeed;
        /// <summary>As given to the job, unchanged: planning again from it gives the same plan.</summary>
        public Vector3D Site;
        /// <summary>The ground at the site.</summary>
        public Vector3D Centre;
        public Vector3D Up;
        /// <summary>From the site to the farthest corner of any piece's footprint, on the map.</summary>
        public double Radius;
        public double RadiusBound;
        /// <summary>In the order they were placed; the first is the anchor.</summary>
        public List<PlannedPiece> Pieces = new List<PlannedPiece>();
        public List<DroppedPiece> Dropped = new List<DroppedPiece>();
    }
}
