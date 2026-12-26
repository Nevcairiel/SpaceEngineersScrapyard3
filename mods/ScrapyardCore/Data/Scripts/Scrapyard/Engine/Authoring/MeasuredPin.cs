using System;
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

        /// <summary>The largest <see cref="TiltDegrees"/> that the copied pin leaves out, in degrees.</summary>
        internal const double MostLevelled = 1;

        /// <summary>The angle between the Up of the two pieces, so pitch and roll together. 0 for a ground pin.</summary>
        internal double TiltDegrees => Mode == PinMode.Ground ? 0
            : Math.Atan2(new Vector2D(Up.X, Up.Z).Length(), Up.Y) * 180 / Math.PI;

        /// <summary>A fixed pin that is copied with a Yaw in place of its axes.</summary>
        internal bool Levelled => Mode == PinMode.Fixed && TiltDegrees <= MostLevelled;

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
            return map == null ? MeasureDetail.NoGroundMap : map.Measure(parent, child, out value);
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
                return Fail(MeasureDetail.RequiresGround);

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
            if (map == null) return Fail(MeasureDetail.NoGroundMap);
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
