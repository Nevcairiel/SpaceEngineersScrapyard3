using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using VRageMath;

namespace Scrapyard.Engine.Planning
{
    public sealed partial class PlanJob
    {
        public const string LineNotStarted = "its line was not started";

        // A line under a parent: its first piece, the pieces after it, and only then the
        // own slots of each, in the line's order. Something pinned at a panel's end would
        // otherwise take the next panel's place before that panel is there. Afterwards the
        // line is in the plan, or it is not and _reason says why its first piece is not.
        private IEnumerator<int> Line(int parentIndex, RolledSlot rolled)
        {
            SlotDef slot = rolled.Slot;
            var line = (LinePlacement)slot.Placement;
            int dropped = _plan.Dropped.Count;
            int first = _plan.Pieces.Count;

            if (line.Offset != null)
            {
                LineFirstAt(parentIndex, slot, line, rolled.Pieces[0].Structure);
                yield return Spent();
            }
            else
            {
                IEnumerator<int> tries = Scatter(parentIndex, slot, rolled.Pieces[0], line.Distance.Value, line.Yaw, line.FaceParent, true);
                while (tries.MoveNext())
                    yield return tries.Current;
            }

            if (_plan.Pieces.Count == first)
            {
                DropLine(rolled, parentIndex, _reason);
                yield break;
            }

            var indexes = new List<int> { first };
            var pieces = new List<RolledPiece> { rolled.Pieces[0] };
            IEnumerator<int> rest = LineRest(first, parentIndex, rolled, indexes, pieces);
            while (rest.MoveNext())
                yield return rest.Current;

            IEnumerator<int> own = LineSlots(parentIndex, rolled, indexes, pieces, true, dropped);
            while (own.MoveNext())
                yield return own.Current;
        }

        // A line's first piece at a fixed spot beside its parent, like a piece pinned to
        // ground: one try, and it only must not overlap what is there.
        private void LineFirstAt(int parentIndex, SlotDef slot, LinePlacement line, StructureDef structure)
        {
            PlannedPiece parent = _plan.Pieces[parentIndex];
            Vector3 offset = line.Offset.Value;
            Vector2D spot = parent.Spot + Headings.Turn(new Vector2D(offset.X, offset.Z), parent.Heading);

            // At its parent's own pivot there is no way to face: it looks as its parent does.
            // A yaw turns it on from where it faces, or without FaceParent from its parent's heading.
            double yaw = line.Yaw != null ? Headings.FromDegrees(line.Yaw.Value) : 0;
            double heading;
            if (line.FaceParent)
                heading = (spot == parent.Spot ? parent.Heading : Headings.Of(parent.Spot - spot)) + yaw;
            else if (line.Yaw != null)
                heading = parent.Heading + yaw;
            else
                heading = 2 * Math.PI * _random.NextDouble();

            _reason = PinnedCrowded(parentIndex, PieceStand.FootprintAt(structure, spot, heading), null, -1, MatrixD.Identity);
            if (_reason != null)
                return;

            Standing standing = Stand(structure, spot, heading, false);
            _reason = standing.Failure;
            if (_reason == null && !structure.Piece.HasStatic)
                _reason = PinnedCrowded(parentIndex, standing.Footprint, null, -1, MatrixD.Identity);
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
        //
        // Draws one gap for every position, in their order.
        private IEnumerator<int> LineRest(int firstIndex, int parentIndex, RolledSlot rolled, List<int> indexes, List<RolledPiece> pieces)
        {
            SlotDef slot = rolled.Slot;
            var line = (LinePlacement)slot.Placement;
            PlannedPiece first = _plan.Pieces[firstIndex];
            double heading = first.Heading;
            Vector2D along = Headings.Direction(heading + Headings.FromDegrees(line.Direction));

            // How far along the line the last position reached, and how long the last real piece rolled is.
            double end = PieceStand.FootprintAt(first.Structure, Vector2D.Zero, heading).Extent(Vector2D.Zero, along);
            double length = end + PieceStand.FootprintAt(first.Structure, Vector2D.Zero, heading).Extent(Vector2D.Zero, -along);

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
                Vector2D spot = first.Spot + along * (end + gap + back);
                length = back + front;
                end += gap + length;

                _reason = Crowded(PieceStand.FootprintAt(structure, spot, heading), slot.Spacing, firstIndex, first.LineByOffset ? parentIndex : -1);
                if (_reason == null)
                {
                    Standing standing = Stand(structure, spot, heading, false);
                    _reason = standing.Failure;
                    if (_reason == null && !structure.Piece.HasStatic)
                        _reason = Crowded(standing.Footprint, slot.Spacing, firstIndex, first.LineByOffset ? parentIndex : -1);

                    if (_reason == null)
                    {
                        int index = Add(structure, slot, PieceKind.LineNext, parentIndex, spot, heading, standing);
                        _plan.Pieces[index].Line = firstIndex;
                        _plan.Pieces[index].LineByOffset = first.LineByOffset;
                        indexes.Add(index);
                        pieces.Add(rolled.Pieces[i]);
                    }
                }

                if (_reason != null)
                    Drop(rolled.Pieces[i], slot, parentIndex, _reason);
                yield return Spent();
            }
        }

        // The own slots of a line's pieces, in the line's order. A piece whose required
        // slot fails is taken out alone with what was placed under it; the others stay.
        // If it is the first piece the line goes with it, and the list of indexes is empty
        // afterwards. An anchor's line comes without its first piece: the anchor's slots
        // are the site's.
        private IEnumerator<int> LineSlots(int parentIndex, RolledSlot rolled, List<int> indexes, List<RolledPiece> pieces, bool withFirst,
            int droppedBefore)
        {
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
                if (withFirst && i == 0)
                {
                    // Nothing stands under the other pieces yet: the line is the end of the list.
                    TakeBack(index, droppedBefore);
                    DropLine(rolled, parentIndex, reason);
                    _reason = reason;
                    indexes.Clear();
                    yield break;
                }

                TakeOut(index);
                Drop(pieces[i], rolled.Slot, parentIndex, reason);
                for (int later = i + 1; later < indexes.Count; later++)
                    indexes[later]--;
            }
        }

        // Takes one piece from the middle of the plan, under which nothing stands any
        // more, and sets right every index that pointed past it.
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

        // A line without its first piece is no line: every piece rolled for it is left out.
        private void DropLine(RolledSlot rolled, int parentIndex, string reason)
        {
            Drop(rolled.Pieces[0], rolled.Slot, parentIndex, reason);
            for (int i = 1; i < rolled.Pieces.Count; i++)
                Drop(rolled.Pieces[i], rolled.Slot, parentIndex, LineNotStarted);
        }
    }
}
