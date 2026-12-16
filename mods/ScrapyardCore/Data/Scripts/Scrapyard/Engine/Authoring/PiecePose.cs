using System;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    /// <summary>A grid pose paired with its index in the authored or live measure.</summary>
    public sealed class PiecePose
    {
        public readonly PieceMeasure Measure;
        public readonly int Reference;
        public readonly MatrixD GridWorld;
        public readonly bool RequiresGround;

        public PiecePose(PieceMeasure measure, int reference, MatrixD gridWorld, bool requiresGround = false)
        {
            Measure = measure;
            Reference = reference;
            GridWorld = gridWorld;
            RequiresGround = requiresGround || (measure != null && measure.HasStatic);
        }

        internal static string Recover(PiecePose pose, string name, out MatrixD world)
        {
            world = default(MatrixD);
            if (pose == null || pose.Measure == null || pose.Measure.Grids == null)
                return name + " has no piece measure.";
            var grids = pose.Measure.Grids;
            if (pose.Reference < 0 || pose.Reference >= grids.Count)
                return name + " has no matching reference grid.";
            GridMeasure grid = grids[pose.Reference];
            if (grid == null || grid.Blocks <= 0)
                return name + " reference grid is missing or empty.";

            return Recover(grid.ToPiece, pose.GridWorld, name, out world);
        }

        internal static string Recover(MatrixD local, MatrixD current, string name, out MatrixD world)
        {
            world = default(MatrixD);
            MatrixD toPiece, gridWorld;
            if (!Rigid(local, out toPiece))
                return name + " reference has an invalid transform into its piece.";
            if (!Rigid(current, out gridWorld))
                return name + " reference has an invalid world transform.";

            // gridWorld = toPiece * world. Rotate the small pivot offset before subtracting.
            world = MatrixD.Transpose(toPiece.GetOrientation()) * gridWorld.GetOrientation();
            world.Translation = gridWorld.Translation - Vector3D.TransformNormal(toPiece.Translation, world);
            return world.IsValid() ? null : name + " pivot is outside the supported range.";
        }

        internal static MatrixD Relative(MatrixD parent, MatrixD child)
        {
            MatrixD inverse = MatrixD.Transpose(parent.GetOrientation());
            MatrixD local = child.GetOrientation() * inverse;
            local.Translation = Vector3D.TransformNormal(child.Translation - parent.Translation, inverse);
            return local;
        }

        private const double Tolerance = 1e-5;

        internal static bool Unit(Vector3D axis)
        {
            return Math.Abs(axis.Length() - 1) <= Tolerance;
        }

        // Check the whole basis before repairing small drift. CreateWorld alone would
        // discard a reflected Right and silently accept scaled or skewed frames.
        internal static bool Rigid(MatrixD value, out MatrixD frame)
        {
            frame = default(MatrixD);
            if (!value.IsValid() || value.M14 != 0 || value.M24 != 0 || value.M34 != 0 || value.M44 != 1)
                return false;
            Vector3D r = value.Right, u = value.Up, f = value.Forward;
            if (!Unit(r) || !Unit(u) || !Unit(f)
                || Math.Abs(Vector3D.Dot(r, u)) > Tolerance || Math.Abs(Vector3D.Dot(r, f)) > Tolerance
                || Math.Abs(Vector3D.Dot(u, f)) > Tolerance || (r - Vector3D.Cross(f, u)).Length() > Tolerance)
                return false;
            u = Vector3D.Normalize(u);
            frame = MatrixD.CreateWorld(value.Translation, f - u * Vector3D.Dot(f, u), u);
            return frame.IsValid();
        }
    }
}
