using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Engine.Spawning
{
    /// <summary>
    /// Which trees are in the way of a piece: those with their foot under one of its grids,
    /// seen from above in the piece frame, or close beside it.
    /// </summary>
    public static class ClearedGround
    {
        /// <summary>
        /// Metres around each grid's box, for the branches, and above and below it: on a slope,
        /// or beside a low piece or one that stands on another, the foot is not level with the box.
        /// </summary>
        public const double Margin = 2.5, Height = 10;

        /// <summary>Whether a tree with its foot here in the world is in the piece's way.</summary>
        public static bool Takes(PlannedPiece piece, Vector3D foot)
        {
            Vector3D local = Vector3D.TransformNormal(foot - piece.World.Translation, MatrixD.Transpose(piece.World));
            foreach (GridMeasure grid in piece.Structure.Piece.Grids)
            {
                if (grid.Box != null && Cleared(grid.Box.Value).Contains(local) != ContainmentType.Disjoint)
                    return true;
            }

            return false;
        }

        /// <summary>The box along the world's axes around all that the piece clears; null when no grid has a box.</summary>
        public static BoundingBoxD? Around(PlannedPiece piece)
        {
            BoundingBoxD? around = null;
            foreach (GridMeasure grid in piece.Structure.Piece.Grids)
            {
                if (grid.Box == null)
                    continue;

                BoundingBoxD box = Cleared(grid.Box.Value).TransformFast(piece.World);
                around = around == null ? box : BoundingBoxD.CreateMerged(around.Value, box);
            }

            return around;
        }

        // What a grid with this box clears, in the piece frame.
        private static BoundingBoxD Cleared(BoundingBox box)
        {
            var more = new Vector3D(Margin, Height, Margin);
            return new BoundingBoxD(box.Min - more, box.Max + more);
        }
    }
}
