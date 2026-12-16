using Scrapyard.Engine.Content.Definitions;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    /// <summary>Numeric result before XML rounding. Fixed uses axes, ground uses yaw.</summary>
    public sealed class Measurement
    {
        public readonly PinMode Mode;
        public readonly Vector3D OffsetMetres;
        private readonly MatrixD _local;
        public Vector3D Forward => _local.Forward;
        public Vector3D Up => _local.Up;
        public readonly double YawRadians;
        public readonly string Note;

        internal Measurement(MatrixD local)
        {
            Mode = PinMode.Fixed;
            OffsetMetres = local.Translation;
            _local = local;
        }

        internal Measurement(Vector3D offset, double yaw, string note)
        {
            Mode = PinMode.Ground;
            OffsetMetres = offset;
            YawRadians = yaw;
            Note = note;
        }

        internal static string Ground(MatrixD parent, MatrixD child, GroundMap map, out Measurement value)
        {
            value = null;
            return map == null ? "Ground placement needs a shared ground map and gravity." : map.Measure(parent, child, out value);
        }

        internal MeasuredPin Export(MatrixD? parentLocal = null)
        {
            return Mode == PinMode.Fixed ? PinXml.Fixed(_local, parentLocal)
                : PinXml.Ground(OffsetMetres, YawRadians, Note);
        }
    }

    /// <summary>A complete placement and its pasteable text, or a failure with neither.</summary>
    public sealed class MeasuredPin
    {
        public readonly PinnedPlacement Placement;
        public readonly string Xml;
        public readonly string Note;
        public readonly string Failure;

        internal MeasuredPin(PinnedPlacement placement, string xml, string note)
        {
            Placement = placement;
            Xml = xml;
            Note = note;
        }

        private MeasuredPin(string failure)
        {
            Failure = failure;
        }

        internal static MeasuredPin Fail(string failure)
        {
            return new MeasuredPin(failure);
        }

        /// <summary>Supply the nearest standing ancestor of the parent when known, including the parent itself.</summary>
        public static MeasuredPin Fixed(PiecePose parent, PiecePose child, PiecePose standingAncestor = null)
        {
            MatrixD from, to;
            string error = PiecePose.Recover(parent, "Parent", out from);
            if (error != null) return Fail(error);
            error = PiecePose.Recover(child, "Child", out to);
            if (error != null) return Fail(error);
            if (child.RequiresGround)
                return Fail("This child requires ground placement because it includes or requires a static grid.");

            MatrixD? parentLocal = null;
            if (standingAncestor != null)
            {
                MatrixD standing;
                error = PiecePose.Recover(standingAncestor, "Standing ancestor", out standing);
                if (error != null) return Fail(error);
                parentLocal = parent == standingAncestor ? MatrixD.Identity : PiecePose.Relative(standing, from);
            }
            return new Measurement(PiecePose.Relative(from, to)).Export(parentLocal);
        }

        public static MeasuredPin Ground(PiecePose parent, PiecePose child, GroundMap map)
        {
            if (map == null) return Fail("Ground placement needs a shared ground map and gravity.");
            MatrixD from, to;
            string error = PiecePose.Recover(parent, "Parent", out from);
            if (error != null) return Fail(error);
            error = PiecePose.Recover(child, "Child", out to);
            if (error != null) return Fail(error);
            Measurement value;
            if (map.IsCurrent)
            {
                from = GroundMap.CurrentPose(parent, from);
                to = GroundMap.CurrentPose(child, to);
            }
            error = Measurement.Ground(from, to, map, out value);
            return error == null ? value.Export() : Fail(error);
        }
    }
}
