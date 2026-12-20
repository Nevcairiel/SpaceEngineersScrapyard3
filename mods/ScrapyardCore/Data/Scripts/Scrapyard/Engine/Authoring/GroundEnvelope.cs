using Scrapyard.Engine.Planning;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    // Collected from the same client reads that validate a new binding.
    // Once published, this remains in the original piece frame even if
    // Copy returns a slightly different pose for the effective footprint.
    internal sealed class GroundEnvelope
    {
        internal readonly MatrixD Frame;
        private BoundingBoxD _bounds = BoundingBoxD.CreateInvalid();
        internal bool Complete { get; private set; } = true;

        internal GroundEnvelope(MatrixD frame) { Frame = frame; }

        internal void Include(GroundBody body, bool wheel)
        {
            BoundingBox? cells = wheel ? body.Cells : body.LocalBox;
            if (!cells.HasValue || !cells.Value.Min.IsValid() || !cells.Value.Max.IsValid() ||
                cells.Value.Size.X <= 0 || cells.Value.Size.Y <= 0 || cells.Value.Size.Z <= 0)
            {
                Complete = false;
                return;
            }
            _bounds.Include(GroundMotion.TransformBox(cells.Value, body.World, Frame));
        }

        internal Vector3D Corner(int index)
        {
            return Vector3D.Transform(new Vector3D(
                (index & 3) == 1 || (index & 3) == 2 ? _bounds.Max.X : _bounds.Min.X,
                index < 4 ? _bounds.Min.Y : _bounds.Max.Y,
                (index & 2) != 0 ? _bounds.Max.Z : _bounds.Min.Z), Frame);
        }

        internal static Vector3D Predicted(BoundingBox box, MatrixD pose, int index)
        {
            return Vector3D.Transform(new Vector3D(index == 1 || index == 2 ? box.Max.X : box.Min.X,
                box.Min.Y, index >= 2 ? box.Max.Z : box.Min.Z), pose);
        }

        internal bool Different(BoundingBox box)
        {
            return Vector3D.DistanceSquared(_bounds.Min, box.Min) > 1e-8 ||
                Vector3D.DistanceSquared(_bounds.Max, box.Max) > 1e-8;
        }

        internal bool Correspond(BoundingBox box, MatrixD pose, Vector3D up)
        {
            if (!PiecePose.Unit(up)) return false;
            for (int i = 0; i < 4; i++)
            {
                var delta = Corner(i) - Predicted(box, pose, i);
                if (!((delta - up * Vector3D.Dot(delta, up)).LengthSquared() <= 0.0004)) return false;
            }
            return true;
        }

        internal static double Shift(GroundAnchor anchor, Standing result, Vector3D up)
        {
            var box = anchor.Box;
            var centre = ((Vector3D)box.Min + box.Max) * .5;
            centre.Y = box.Min.Y;
            return Vector3D.Dot(Vector3D.Transform(centre, result.World) -
                Vector3D.Transform(centre, anchor.World), up);
        }
    }
}
