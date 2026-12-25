using System;
using Scrapyard.Engine.Content.Definitions;
using VRageMath;

namespace Scrapyard.Engine.Planning
{
    public sealed partial class PlanJob
    {
        // What a piece that stands on the terrain has to keep clear of.
        private struct Room
        {
            // The spacing of its slot.
            public float Spacing;

            // A later piece of a line: the index of the line's first piece that stands.
            // It only must not overlap the pieces of its own line. Else -1, as when none stands.
            public int Line;

            // One piece it only must not overlap: the parent of a line that the author
            // started at an offset, for the line's later pieces. Else -1.
            public int OverlapOnly;

            // A piece put at a fixed spot (pinned to ground, or the first of a line at an
            // offset): the parent it is put beside, which it may overlap. It stands where
            // its author put it and only must not overlap the others. Else -1.
            public int PutBeside;

            public static Room Scattered(float spacing)
            {
                return new Room { Spacing = spacing, Line = -1, OverlapOnly = -1, PutBeside = -1 };
            }

            public static Room InLine(float spacing, int line, int overlapOnly)
            {
                return new Room { Spacing = spacing, Line = line, OverlapOnly = overlapOnly, PutBeside = -1 };
            }

            public static Room AtItsSpot(int beside)
            {
                return new Room { Line = -1, OverlapOnly = -1, PutBeside = beside };
            }
        }

        // Whether a piece that stands on the terrain has the room it needs from every placed
        // piece: no overlap, and a gap of the larger of the two spacings. Null when it has,
        // else what is in the way. Without a world it is asked for the piece's level
        // rectangle, before it stands; see StandClear.
        private string Crowded(StructureDef structure, MapRect footprint, MatrixD? world, Room room)
        {
            for (int i = 0; i < _plan.Pieces.Count; i++)
            {
                PlannedPiece placed = _plan.Pieces[i];
                if (i == room.PutBeside || world == null && BothLie(structure, placed))
                    continue;

                if (Overlaps(structure, footprint, world, placed))
                    return "it overlaps " + placed.Structure.PieceName;
                if (room.PutBeside >= 0 || i == room.OverlapOnly || room.Line >= 0 && placed.Line == room.Line)
                    continue;

                double gap = Math.Max(room.Spacing, placed.Slot.Spacing);
                if (!(MapRect.Gap(footprint, placed.Footprint) >= gap - MapRect.Tolerance))
                    return "it is " + Text(MapRect.Gap(footprint, placed.Footprint)) + " m from " + placed.Structure.PieceName + ", closer than the spacing of " + Text(gap) + " m";
            }

            return null;
        }

        // Two pieces without a static grid that both lie on the terrain.
        private static bool BothLie(StructureDef structure, PlannedPiece placed)
        {
            return !structure.Piece.HasStatic && !placed.Structure.Piece.HasStatic && placed.Kind != PieceKind.Pinned;
        }

        // Whether a piece that stands on the terrain overlaps a placed one: their
        // footprints do, seen from above. Two pieces that both lie on the terrain overlap
        // only when their boxes reach into each other as they lie. On one slope their tops
        // lean the same way, and the footprint of the upper reaches over the lower though
        // the two don't touch: a row of wrecks would lose every second one. Before the
        // piece lies (no world) such a pair is not judged.
        private static bool Overlaps(StructureDef structure, MapRect footprint, MatrixD? world, PlannedPiece placed)
        {
            bool bothLie = BothLie(structure, placed);
            if (bothLie && world == null || !MapRect.Overlap(footprint, placed.Footprint))
                return false;
            if (!bothLie)
                return true;

            MyOrientedBoundingBoxD box = Shrunk(structure, world.Value), other = Shrunk(placed.Structure, placed.World);
            return box.Intersects(ref other);
        }

        // Whether a plain pinned piece is clear of every placed piece but the one it is
        // pinned to: it is where its author put it and only must not overlap. It may also
        // overlap what its parent may, up the pinned pieces, and is held against another
        // that hangs on the same standing piece as boxes in 3D, so that pieces can be
        // pinned above each other.
        private string PinnedCrowded(int parentIndex, MapRect footprint, StructureDef plain, int standing, MatrixD local)
        {
            MyOrientedBoundingBoxD box = Shrunk(plain, local);
            for (int i = 0; i < _plan.Pieces.Count; i++)
            {
                if (i == parentIndex || Exempt(parentIndex, i))
                    continue;

                PlannedPiece placed = _plan.Pieces[i];
                bool overlap;
                if (placed.Kind == PieceKind.Pinned && _standing[i] == standing)
                {
                    MyOrientedBoundingBoxD other = Shrunk(placed.Structure, _local[i]);
                    overlap = box.Intersects(ref other);
                }
                else
                {
                    overlap = MapRect.Overlap(footprint, placed.Footprint);
                }

                if (overlap)
                    return "it overlaps " + placed.Structure.PieceName;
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
