using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using VRageMath;

namespace Scrapyard.Engine.Planning
{
    /// <summary>How far from its site a rolled cluster can reach at most, wherever it is planned.</summary>
    /// <remarks>
    /// Down the rolled tree it adds the largest distance a piece's pivot can have from its
    /// parent's pivot to how far the piece and what hangs on it reach from its own pivot.
    /// </remarks>
    public static class RadiusBound
    {
        /// <summary>
        /// How far over the gap asked for a scattered piece may come to lie, in metres: the
        /// search for its spot ends that close to it.
        /// </summary>
        public const double ScatterSlack = 0.02;

        public static double Of(RolledCluster rolled)
        {
            double bound = Far(rolled.Anchor, 0);
            double anchor = Own(rolled.Anchor.Pieces[0].Structure, rolled.Anchor.Slot);
            foreach (RolledSlot slot in rolled.Slots)
                bound = Math.Max(bound, Far(slot, anchor));
            return bound;
        }

        // How far anything of a slot can lie from the pivot of the slot's parent.
        private static double Far(RolledSlot rolled, double parentOwn)
        {
            SlotDef slot = rolled.Slot;
            var line = slot.Placement as LinePlacement;
            if (line != null)
                return FarOfLine(rolled, line, parentOwn);

            double far = 0;
            foreach (RolledPiece piece in rolled.Pieces)
            {
                double own = Own(piece.Structure, slot);
                far = Math.Max(far, PivotDistance(slot.Placement, parentOwn, own) + Reach(piece, own));
            }

            return far;
        }

        // Every position, a gap too, takes the room of the line's longest piece at most, and
        // what a piece carries is counted from the last position.
        private static double FarOfLine(RolledSlot rolled, LinePlacement line, double parentOwn)
        {
            double longest = 0, reach = 0;
            foreach (RolledPiece piece in rolled.Pieces)
            {
                if (piece.Structure == null)
                    continue;
                double own = Own(piece.Structure, rolled.Slot);
                longest = Math.Max(longest, own);
                reach = Math.Max(reach, Reach(piece, own));
            }

            double first = 0;
            if (line.Distance != null)
                first = parentOwn + line.Distance.Value.Max + ScatterSlack + Own(rolled.Pieces[0].Structure, rolled.Slot);
            else if (line.Offset != null)
                first = Level(line.Offset.Value);

            return first + (rolled.Pieces.Count - 1) * (2 * longest + line.Gap.Max) + reach;
        }

        // How far a piece and what hangs on it reach from its pivot.
        private static double Reach(RolledPiece piece, double own)
        {
            double reach = own;
            foreach (RolledSlot slot in piece.Slots)
                reach = Math.Max(reach, Far(slot, own));
            return reach;
        }

        private static double PivotDistance(Placement placement, double parentOwn, double own)
        {
            var scatter = placement as ScatterPlacement;
            if (scatter != null)
                return parentOwn + scatter.Distance.Max + ScatterSlack + own;

            var pinned = placement as PinnedPlacement;
            if (pinned != null)
                return pinned.OnGround ? Level(pinned.Offset) : pinned.Offset.Length();

            // An anchor stands on the site.
            return 0;
        }

        // How far the piece itself reaches from its pivot. A plain pinned piece may lie
        // turned any way, so its farthest corner counts in all three directions; and its
        // footprint is a rectangle around what is seen of it from above, whose corner can
        // lie the square root of 2 further out than any corner of the piece.
        private static double Own(StructureDef structure, SlotDef slot)
        {
            var pinned = slot.Placement as PinnedPlacement;
            if (pinned == null || pinned.OnGround)
                return PieceStand.ReachOf(structure);

            BoundingBox box = structure.Piece.Box;
            return Math.Sqrt(2) * Vector3D.Max(Vector3D.Abs(box.Min), Vector3D.Abs(box.Max)).Length();
        }

        private static double Level(Vector3 offset)
        {
            return new Vector2D(offset.X, offset.Z).Length();
        }
    }
}
