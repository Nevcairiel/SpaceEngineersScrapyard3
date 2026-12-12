using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Engine.Directing
{
    /// <summary>How far a plan reaches in the world.</summary>
    public static class PlanExtent
    {
        /// <summary>
        /// The distance from the plan's centre to the farthest corner of any piece's box in
        /// the world, in metres, and at least the plan's <see cref="ClusterPlan.Radius"/>. A
        /// piece's box is the one around every block it keeps
        /// (<see cref="PieceMeasure.MeasuredBox"/>), not its footprint, which can be narrower;
        /// so a piece that overhangs its footprint, or stands high and leans on a tilted
        /// parent, is counted. A piece without a structure or a measure adds nothing, and a
        /// corner whose distance is not a number is passed over. A plan without pieces gives
        /// its Radius; a Radius that is not a number gives one that is not either.
        /// </summary>
        public static double Of(ClusterPlan plan)
        {
            double extent = plan.Radius;
            foreach (PlannedPiece piece in plan.Pieces)
            {
                if (piece.Structure == null || piece.Structure.Piece == null)
                    continue;

                BoundingBox box = piece.Structure.Piece.MeasuredBox;
                for (int corner = 0; corner < 8; corner++)
                {
                    var local = new Vector3D(
                        (corner & 1) == 0 ? box.Min.X : box.Max.X,
                        (corner & 2) == 0 ? box.Min.Y : box.Max.Y,
                        (corner & 4) == 0 ? box.Min.Z : box.Max.Z);
                    double distance = Vector3D.Distance(Vector3D.Transform(local, piece.World), plan.Centre);
                    if (distance > extent)
                        extent = distance;
                }
            }
            return extent;
        }
    }
}
