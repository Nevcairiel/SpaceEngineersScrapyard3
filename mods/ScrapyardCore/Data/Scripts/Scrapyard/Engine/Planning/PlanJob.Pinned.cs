using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Engine.Planning
{
    public sealed partial class PlanJob
    {
        /// <summary>
        /// How much smaller on every side a piece's box is taken when two are compared in
        /// 3D, in metres: boxes that touch don't overlap.
        /// </summary>
        private const double BoxShrink = 0.0005;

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
            int index = pinned.OnGround ? PinToGround(parentIndex, slot, pinned, rolled) : PinPlain(parentIndex, slot, pinned, rolled);
            yield return Spent();
            if (index < 0)
                yield break;

            _plan.Pieces[index].Yaw = rolled.Yaw;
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
        private int PinPlain(int parentIndex, SlotDef slot, PinnedPlacement pinned, RolledPiece rolled)
        {
            StructureDef structure = rolled.Structure;
            MatrixD local = Local(pinned, rolled.Yaw);
            int standingIndex = _standing[parentIndex];
            if (standingIndex != parentIndex)
                local = local * _local[parentIndex];

            PlannedPiece standing = _plan.Pieces[standingIndex];
            Vector2D spot = Beside(standing, local.Translation);

            double turned = PinnedTurn(local);
            double heading = standing.Heading + turned;

            // The rectangle with that heading around its box's corners, seen from above.
            BoundingBox box = structure.Piece.Box;
            Vector2D min = new Vector2D(double.MaxValue), max = new Vector2D(double.MinValue);
            foreach (Vector3 corner in box.Corners)
            {
                Vector3D inStanding = Vector3D.Transform((Vector3D)corner, local);
                Vector2D inOwn = Headings.Turn(new Vector2D(inStanding.X, inStanding.Z), -turned);
                min = Vector2D.Min(min, inOwn);
                max = Vector2D.Max(max, inOwn);
            }

            MapRect footprint = MapRect.Around(standing.Spot, min, max, heading);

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
        private int PinToGround(int parentIndex, SlotDef slot, PinnedPlacement pinned, RolledPiece rolled)
        {
            StructureDef structure = rolled.Structure;
            PlannedPiece parent = _plan.Pieces[parentIndex];
            Vector2D spot = Beside(parent, pinned.Offset);
            double heading = parent.Heading + Headings.FromDegrees(rolled.Yaw ?? pinned.Yaw);

            Standing standing = StandClear(structure, spot, heading, PieceStand.FootprintAt(structure, spot, heading), Room.AtItsSpot(parentIndex));
            return _reason != null ? -1 : Add(structure, slot, PieceKind.PinnedToGround, parentIndex, spot, heading, standing);
        }

        // A fixed piece seen from above in its nearest standing ancestor's frame.
        // Measurement also checks this turn after the axes pass through content floats.
        internal static double PinnedTurn(MatrixD local)
        {
            var ahead = new Vector2D(local.Forward.X, local.Forward.Z);
            if (ahead.Length() < NoHeadingLength)
                ahead = new Vector2D(local.Up.X, local.Up.Z);
            return Headings.Of(ahead);
        }

        // A pinned slot's frame in its parent's. Up stays as written and forward gives way
        // where the two are not quite square; CreateWorld would keep forward and bend up. A yaw
        // drawn from several turns the piece level in that frame, as a single one does.
        internal static MatrixD Local(PinnedPlacement pinned, float? yaw = null)
        {
            Vector3D up = Vector3D.Normalize(pinned.Up ?? Vector3.Up);
            Vector3D forward = yaw != null ? OrientationPick.YawForward(yaw.Value) : pinned.Forward ?? Vector3.Forward;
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
