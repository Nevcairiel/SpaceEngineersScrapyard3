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
        private string Crowded(MapRect footprint, float spacing)
        {
            foreach (PlannedPiece placed in _plan.Pieces)
            {
                double gap = Math.Max(spacing, placed.Spacing);
                if (MapRect.KeepsGap(footprint, placed.Footprint, gap))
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
        // a plain pinned piece its parent and what that may, a piece pinned to ground its
        // parent only.
        private bool Exempt(int pinned, int piece)
        {
            while (true)
            {
                PieceKind kind = _plan.Pieces[pinned].Kind;
                if (kind != PieceKind.Pinned && kind != PieceKind.PinnedToGround)
                    return false;

                pinned = _plan.Pieces[pinned].Parent;
                if (pinned == piece)
                    return true;
                if (kind == PieceKind.PinnedToGround)
                    return false;
            }
        }
    }
}
