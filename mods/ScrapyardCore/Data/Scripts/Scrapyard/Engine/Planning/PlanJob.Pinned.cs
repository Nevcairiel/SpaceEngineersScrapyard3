using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using VRageMath;

namespace Scrapyard.Engine.Planning
{
    public sealed partial class PlanJob
    {
        /// <summary>
        /// How much smaller on every side a plain pinned piece's box is taken when two are
        /// compared in 3D, in metres: boxes that touch don't overlap.
        /// </summary>
        public const double BoxShrink = 0.0005;

        /// <summary>
        /// Under this length a pinned piece's forward, seen from above, gives no heading; its
        /// up does. A forward written straight up keeps up to 0.02 of a level part where it
        /// is not quite square to its up, which must not turn the piece.
        /// </summary>
        public const double NoHeadingLength = 0.05;

        // One pinned piece at the one spot its slot says, then its own slots. It is in the
        // plan afterwards with what goes with it, or _reason says why not.
        private IEnumerator<int> Pin(int parentIndex, SlotDef slot, RolledPiece rolled)
        {
            var pinned = (PinnedPlacement)slot.Placement;
            int dropped = _plan.Dropped.Count;
            int index = pinned.OnGround ? PinToGround(parentIndex, slot, pinned, rolled.Structure) : PinPlain(parentIndex, slot, pinned, rolled.Structure);
            yield return Spent();
            if (index < 0)
                yield break;

            IEnumerator<int> own = PlaceSlots(index, rolled.Slots, false);
            while (own.MoveNext())
                yield return own.Current;

            if (_blocked == null)
                yield break;

            TakeBack(index, dropped);
            _reason = _blocked;
            _blocked = null;
        }

        // A piece held at an offset in its parent's piece frame. No terrain is asked. Its
        // place on the map is worked out in the frame of the nearest piece above it that
        // stands on the terrain, not through the world: where the ground is higher than at
        // the site, the world would shift it against its parent on the map.
        private int PinPlain(int parentIndex, SlotDef slot, PinnedPlacement pinned, StructureDef structure)
        {
            MatrixD local = Local(pinned);
            int standingIndex = _standing[parentIndex];
            if (standingIndex != parentIndex)
                local = local * _local[parentIndex];

            PlannedPiece standing = _plan.Pieces[standingIndex];
            Vector3D origin = local.Translation;
            Vector2D spot = standing.Spot + Headings.Turn(new Vector2D(origin.X, origin.Z), standing.Heading);

            // Its forward seen from above; its up where forward points straight up or down.
            var ahead = new Vector2D(local.Forward.X, local.Forward.Z);
            if (ahead.Length() < NoHeadingLength)
                ahead = new Vector2D(local.Up.X, local.Up.Z);
            double turned = Headings.Of(ahead);
            double heading = standing.Heading + turned;

            // The rectangle with that heading around its box's corners, seen from above.
            BoundingBox box = structure.Piece.Box;
            Vector2D min = new Vector2D(double.MaxValue), max = new Vector2D(double.MinValue);
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3D((i & 1) == 0 ? box.Min.X : box.Max.X, (i & 2) == 0 ? box.Min.Y : box.Max.Y, (i & 4) == 0 ? box.Min.Z : box.Max.Z);
                Vector3D inStanding = Vector3D.Transform(corner, local);
                Vector2D inOwn = Headings.Turn(new Vector2D(inStanding.X, inStanding.Z), -turned);
                min = Vector2D.Min(min, inOwn);
                max = Vector2D.Max(max, inOwn);
            }

            var footprint = new MapRect(standing.Spot + Headings.Turn((min + max) / 2, heading), (max - min) / 2, heading);

            _reason = PinnedCrowded(parentIndex, footprint, structure, standingIndex, local);
            if (_reason != null)
                return -1;

            int index = Add(structure, slot, PieceKind.Pinned, parentIndex, spot, heading, local * standing.World, footprint, double.NaN);
            _local[index] = local;
            _standing[index] = standingIndex;
            return index;
        }

        // A piece at an offset on the map from its parent's pivot, standing on the terrain
        // of its own spot like any other.
        private int PinToGround(int parentIndex, SlotDef slot, PinnedPlacement pinned, StructureDef structure)
        {
            PlannedPiece parent = _plan.Pieces[parentIndex];
            Vector2D spot = parent.Spot + Headings.Turn(new Vector2D(pinned.Offset.X, pinned.Offset.Z), parent.Heading);
            double heading = parent.Heading + Headings.FromDegrees(pinned.Yaw);

            _reason = PinnedCrowded(parentIndex, PieceStand.FootprintAt(structure, spot, heading), null, -1, MatrixD.Identity);
            if (_reason != null)
                return -1;

            Standing standing = Stand(structure, spot, heading, false);
            _reason = standing.Failure;

            // A piece without a static grid lies on the slope and covers other ground than when level.
            if (_reason == null && !structure.Piece.HasStatic)
                _reason = PinnedCrowded(parentIndex, standing.Footprint, null, -1, MatrixD.Identity);

            return _reason != null ? -1 : Add(structure, slot, PieceKind.PinnedToGround, parentIndex, spot, heading, standing);
        }

        // A pinned slot's frame in its parent's. Up stays as written and forward gives way
        // where the two are not quite square; CreateWorld would keep forward and bend up.
        private static MatrixD Local(PinnedPlacement pinned)
        {
            Vector3D up = Vector3D.Normalize(pinned.Up ?? Vector3.Up);
            Vector3D forward = pinned.Forward ?? Vector3.Forward;
            forward = Vector3D.Normalize(forward - up * Vector3D.Dot(forward, up));
            return MatrixD.CreateWorld(pinned.Offset, forward, up);
        }

        private static MyOrientedBoundingBoxD Shrunk(StructureDef structure, MatrixD local)
        {
            BoundingBox box = structure.Piece.Box;
            var shrink = new Vector3D(BoxShrink);
            return new MyOrientedBoundingBoxD(new BoundingBoxD(box.Min + shrink, box.Max - shrink), local);
        }
    }
}
