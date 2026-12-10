using System;
using Scrapyard.Engine.Content.Definitions;
using VRageMath;

namespace Scrapyard.Engine.Planning
{
    public sealed partial class PlanJob
    {
        // Whether a piece with this footprint and spacing has the room it needs from every
        // placed piece: no overlap, and a gap of the larger of the two spacings. Null when
        // it has, else what is in the way.
        //
        // A later piece of a line only must not overlap the pieces of its own line, nor
        // the parent of a line that the author started at an offset. Standing level the
        // pieces of a line are clear of each other by the way their places are counted;
        // one without a static grid lies on its own ground and can lean into a neighbour.
        private string Crowded(MapRect footprint, float spacing, int line = -1, int overlapOnly = -1)
        {
            for (int i = 0; i < _plan.Pieces.Count; i++)
            {
                PlannedPiece placed = _plan.Pieces[i];
                double gap = Math.Max(spacing, placed.Spacing);
                bool noSpacing = i == overlapOnly || line >= 0 && placed.Line == line;
                if (noSpacing ? !MapRect.Overlap(footprint, placed.Footprint) : MapRect.KeepsGap(footprint, placed.Footprint, gap))
                    continue;

                return MapRect.Overlap(footprint, placed.Footprint)
                    ? "it overlaps " + placed.Structure.Id
                    : "it is " + Text(MapRect.Gap(footprint, placed.Footprint)) + " m from " + placed.Structure.Id + ", closer than the spacing of " + Text(gap) + " m";
            }

            return null;
        }

        // Whether a pinned piece is clear of every placed piece but the one it is pinned
        // to: it stands where its author put it and only must not overlap. A plain pinned
        // piece (one with a box) may also overlap what its parent may, up the pinned
        // pieces, and is held against another that hangs on the same standing piece as
        // boxes in 3D, so that pieces can be pinned above each other.
        private string PinnedCrowded(int parentIndex, MapRect footprint, StructureDef plain, int standing, MatrixD local)
        {
            MyOrientedBoundingBoxD box = plain != null ? Shrunk(plain, local) : default(MyOrientedBoundingBoxD);
            for (int i = 0; i < _plan.Pieces.Count; i++)
            {
                if (i == parentIndex || plain != null && Exempt(parentIndex, i))
                    continue;

                PlannedPiece placed = _plan.Pieces[i];
                bool overlap;
                if (plain != null && placed.Kind == PieceKind.Pinned && _standing[i] == standing)
                {
                    MyOrientedBoundingBoxD other = Shrunk(placed.Structure, _local[i]);
                    overlap = box.Intersects(ref other);
                }
                else
                {
                    overlap = MapRect.Overlap(footprint, placed.Footprint);
                }

                if (overlap)
                    return "it overlaps " + placed.Structure.Id;
            }

            return null;
        }

        // Whether a piece is one that a pinned piece may overlap as it may its own parent:
        // a plain pinned piece its parent and what that may, a piece pinned to ground and
        // the first piece of a line started at an offset its parent only.
        private bool Exempt(int pinned, int piece)
        {
            while (true)
            {
                PlannedPiece placed = _plan.Pieces[pinned];
                bool onGround = placed.Kind == PieceKind.PinnedToGround || placed.Kind == PieceKind.LineFirst && placed.LineByOffset;
                if (placed.Kind != PieceKind.Pinned && !onGround)
                    return false;

                pinned = placed.Parent;
                if (pinned == piece)
                    return true;
                if (onGround)
                    return false;
            }
        }
    }
}
