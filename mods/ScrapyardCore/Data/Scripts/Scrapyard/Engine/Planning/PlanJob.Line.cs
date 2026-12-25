using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using VRageMath;

namespace Scrapyard.Engine.Planning
{
    public sealed partial class PlanJob
    {
        public const string LineNotStarted = "its line was not started";

        // The pieces of one line that stand so far.
        private sealed class StandingLine
        {
            // The index of the first of them, which all name as their Line. -1: none stands yet.
            public int First = -1;
            public readonly List<int> Indexes = new List<int>();
            public readonly List<RolledPiece> Pieces = new List<RolledPiece>();
            // Why the piece the line starts with is not there. Null when it is.
            public string FirstReason;
        }

        // A line under a parent: its first piece, the pieces after it, and only then the
        // own slots of each, in the line's order. Something pinned at a panel's end would
        // otherwise take the next panel's place before that panel is there. Afterwards
        // pieces of the line are in the plan, or none is and _reason says why its first
        // piece is not. Without its first piece a line that starts at an offset goes on:
        // where the others belong is known. One in a ring is not there without it.
        private IEnumerator<int> Line(int parentIndex, RolledSlot rolled)
        {
            SlotDef slot = rolled.Slot;
            var line = (LinePlacement)slot.Placement;
            StructureDef structure = rolled.Pieces[0].Structure;
            int dropped = _plan.Dropped.Count;
            int first = _plan.Pieces.Count;
            var standing = new StandingLine();
            Vector2D spot;
            double heading;

            if (line.Offset != null)
            {
                PlannedPiece parent = _plan.Pieces[parentIndex];
                spot = Beside(parent, line.Offset.Value);

                // At its parent's own pivot there is no way to face: it looks as its parent does.
                double towardsParent = spot == parent.Spot ? parent.Heading : Headings.Of(parent.Spot - spot);
                heading = HeadingBy(line.FaceParent, line.Yaw, towardsParent, parent.Heading);
                LineFirstAt(parentIndex, slot, structure, spot, heading);
                yield return Spent();
            }
            else
            {
                IEnumerator<int> tries = Scatter(parentIndex, slot, rolled.Pieces[0], line.Distance.Value, line.Yaw, line.FaceParent, true);
                while (tries.MoveNext())
                    yield return tries.Current;

                if (_plan.Pieces.Count == first)
                {
                    DropLine(rolled, parentIndex, _reason);
                    yield break;
                }

                spot = _plan.Pieces[first].Spot;
                heading = _plan.Pieces[first].Heading;
            }

            if (_plan.Pieces.Count > first)
            {
                standing.First = first;
                standing.Indexes.Add(first);
                standing.Pieces.Add(rolled.Pieces[0]);
            }
            else
            {
                standing.FirstReason = _reason;
                Drop(rolled.Pieces[0], slot, parentIndex, _reason);
            }

            IEnumerator<int> rest = LineRest(structure, spot, heading, parentIndex, rolled, standing);
            while (rest.MoveNext())
                yield return rest.Current;

            IEnumerator<int> own = LineSlots(parentIndex, rolled, standing, line.Distance != null, dropped);
            while (own.MoveNext())
                yield return own.Current;

            if (_plan.Pieces.Count == first)
                _reason = standing.FirstReason;
        }

        // A line's first piece at a fixed spot beside its parent, like a piece pinned to
        // ground: one try, and it only must not overlap what is there.
        private void LineFirstAt(int parentIndex, SlotDef slot, StructureDef structure, Vector2D spot, double heading)
        {
            Standing standing = StandClear(structure, spot, heading, PieceStand.FootprintAt(structure, spot, heading), Room.AtItsSpot(parentIndex));
            if (_reason != null)
                return;

            int index = Add(structure, slot, PieceKind.LineFirst, parentIndex, spot, heading, standing);
            _plan.Pieces[index].Line = index;
            _plan.Pieces[index].LineByOffset = true;
        }

        // The pieces after a line's first, each with one try at its place: on the straight
        // line through the first pivot, with the first piece's heading. A place is counted
        // out with the pieces standing level, whether the one before it was placed or not,
        // so a piece that finds no ground leaves a hole and the line goes on behind it.
        // That holds for the first piece of a line at an offset too, so where and what
        // it is comes from the caller.
        //
        // Draws one gap for every position, in their order.
        private IEnumerator<int> LineRest(StructureDef first, Vector2D firstSpot, double heading, int parentIndex, RolledSlot rolled, StandingLine standingLine)
        {
            SlotDef slot = rolled.Slot;
            var line = (LinePlacement)slot.Placement;
            bool byOffset = line.Offset != null;
            Vector2D along = Headings.Direction(heading + Headings.FromDegrees(line.Direction));

            // How far along the line the last position reached, and how long the last real piece rolled is.
            MapRect firstLevel = PieceStand.FootprintAt(first, Vector2D.Zero, heading);
            double end = firstLevel.Extent(Vector2D.Zero, along);
            double length = end + firstLevel.Extent(Vector2D.Zero, -along);

            for (int i = 1; i < rolled.Pieces.Count; i++)
            {
                double gap = line.Gap.Roll(_random);
                StructureDef structure = rolled.Pieces[i].Structure;
                if (structure == null)
                {
                    end += gap + length;
                    continue;
                }

                MapRect own = PieceStand.FootprintAt(structure, Vector2D.Zero, heading);
                double back = own.Extent(Vector2D.Zero, -along);
                double front = own.Extent(Vector2D.Zero, along);
                Vector2D spot = firstSpot + along * (end + gap + back);
                length = back + front;
                end += gap + length;

                Standing standing = StandClear(structure, spot, heading, own.Moved(spot),
                    Room.InLine(slot.Spacing, standingLine.First, byOffset ? parentIndex : -1));
                if (_reason == null)
                {
                    int index = Add(structure, slot, PieceKind.LineNext, parentIndex, spot, heading, standing);
                    if (standingLine.First < 0)
                        standingLine.First = index;
                    _plan.Pieces[index].Line = standingLine.First;
                    _plan.Pieces[index].LineByOffset = byOffset;
                    standingLine.Indexes.Add(index);
                    standingLine.Pieces.Add(rolled.Pieces[i]);
                }
                else
                {
                    Drop(rolled.Pieces[i], slot, parentIndex, _reason);
                }

                yield return Spent();
            }
        }

        // The own slots of a line's pieces, in the line's order. A piece whose required
        // slot fails is taken out alone with what was placed under it; the others stay.
        // Only if it is the first piece of a line in a ring the whole line goes with it.
        // An anchor's line comes without its first piece: the anchor's slots are the site's.
        private IEnumerator<int> LineSlots(int parentIndex, RolledSlot rolled, StandingLine line, bool goesWithFirst, int droppedBefore)
        {
            List<int> indexes = line.Indexes;
            List<RolledPiece> pieces = line.Pieces;
            for (int i = 0; i < indexes.Count; i++)
            {
                if (State == PlanState.Rejected)
                    continue;

                int index = indexes[i];
                int under = _plan.Pieces.Count;
                int dropped = _plan.Dropped.Count;
                IEnumerator<int> own = PlaceSlots(index, pieces[i].Slots, false);
                while (own.MoveNext())
                    yield return own.Current;

                if (_blocked == null)
                    continue;

                string reason = _blocked;
                _blocked = null;
                TakeBack(under, dropped);
                if (pieces[i] == rolled.Pieces[0])
                    line.FirstReason = reason;
                if (goesWithFirst && i == 0)
                {
                    // Nothing stands under the other pieces yet: the line is the end of the list.
                    TakeBack(index, droppedBefore);
                    DropLine(rolled, parentIndex, reason);
                    yield break;
                }

                TakeOut(index);
                Drop(pieces[i], rolled.Slot, parentIndex, reason);
                for (int later = i + 1; later < indexes.Count; later++)
                    indexes[later]--;
            }
        }

        // Takes one piece from the middle of the plan, under which nothing stands any
        // more, and sets right every index that pointed past it. A Line that named the piece
        // itself is right as it is: the next piece of the line stood right behind it, as
        // nothing stands under any of them yet, and has its index now.
        private void TakeOut(int index)
        {
            _plan.Pieces.RemoveAt(index);
            _standing.RemoveAt(index);
            _local.RemoveAt(index);
            for (int i = index; i < _plan.Pieces.Count; i++)
            {
                PlannedPiece piece = _plan.Pieces[i];
                if (piece.Parent > index)
                    piece.Parent--;
                if (piece.Line > index)
                    piece.Line--;
                if (_standing[i] > index)
                    _standing[i]--;
            }

            for (int i = 0; i < _plan.Dropped.Count; i++)
            {
                DroppedPiece dropped = _plan.Dropped[i];
                if (dropped.Parent > index)
                {
                    dropped.Parent--;
                    _plan.Dropped[i] = dropped;
                }
            }
        }

        // A line in a ring without its first piece: every piece rolled for it is left out.
        private void DropLine(RolledSlot rolled, int parentIndex, string reason)
        {
            Drop(rolled.Pieces[0], rolled.Slot, parentIndex, reason);
            for (int i = 1; i < rolled.Pieces.Count; i++)
                Drop(rolled.Pieces[i], rolled.Slot, parentIndex, LineNotStarted);
        }
    }
}
