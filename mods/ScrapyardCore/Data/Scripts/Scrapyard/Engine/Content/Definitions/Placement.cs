using System.Collections.Generic;
using VRageMath;

namespace Scrapyard.Engine.Content.Definitions
{
    /// <summary>How a slot's pieces are placed relative to the parent.</summary>
    public abstract class Placement
    {
        internal bool HasFaceParent, HasDirection, HasGap, HasOnGround, HasYaw;
    }

    /// <summary>A random spot in a ring around the parent.</summary>
    public sealed class ScatterPlacement : Placement
    {
        /// <summary>The open ground between parent and piece, in metres.</summary>
        public FloatRange Distance;

        /// <summary>
        /// Degrees clockwise from above, from the parent's heading, or with <see cref="FaceParent"/>
        /// from the direction towards the parent. Null: random, or with FaceParent straight at the parent.
        /// </summary>
        public float? Yaw;

        /// <summary>Each piece draws one of these, all as likely, in place of the Yaw, which is the first of them. Null: fewer than two are written.</summary>
        public List<float> Yaws;

        /// <summary>Turns the piece so that its forward points at the parent, and then by its Yaw if it has one.</summary>
        public bool FaceParent;
    }

    /// <summary>An exact spot in the parent's frame, or with OnGround a spot beside it on the terrain.</summary>
    public sealed class PinnedPlacement : Placement
    {
        /// <summary>In the parent's piece frame. With OnGround only X and Z are used.</summary>
        public Vector3 Offset;

        /// <summary>Unit vectors in the parent's frame. Null: the piece faces the way its parent does.</summary>
        public Vector3? Forward;
        public Vector3? Up;

        public bool OnGround;

        /// <summary>Clockwise degrees from the parent's heading on ground. Fixed yaw is expanded into axes at load.</summary>
        public float Yaw;

        /// <summary>The piece draws one of these, all as likely, in place of the Yaw, which is the first of them. Null: fewer than two are written.</summary>
        public List<float> Yaws;
    }

    /// <summary>A row of pieces running in one direction from a first piece.</summary>
    public sealed class LinePlacement : Placement
    {
        /// <summary>The first piece in a ring around the parent. Null when it has an Offset, or on an anchor.</summary>
        public FloatRange? Distance;

        /// <summary>The first piece at a fixed spot; only X and Z are used. Null when it has a Distance, or on an anchor.</summary>
        public Vector3? Offset;

        /// <summary>
        /// The first piece's heading, in degrees clockwise from its parent's heading, or with
        /// <see cref="FaceParent"/> from the direction towards its parent. Null: random, or
        /// with FaceParent straight at the parent.
        /// </summary>
        public float? Yaw;

        public bool FaceParent;

        /// <summary>Degrees in the first piece's frame, clockwise from its forward seen from above.</summary>
        public float Direction;

        /// <summary>Between one piece's footprint and the next, in metres.</summary>
        public FloatRange Gap;
    }
}
