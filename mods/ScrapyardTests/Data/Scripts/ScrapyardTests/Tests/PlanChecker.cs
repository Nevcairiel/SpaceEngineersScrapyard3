using System;
using System.Globalization;
using Scrapyard.Engine;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Tests
{
    /// <summary>
    /// Looks over a finished cluster plan for anything the rules don't allow. It uses engine
    /// types only, so the unit tests hold it against fake terrains and the in-game test
    /// against the real planet.
    /// </summary>
    public static class PlanChecker
    {
        /// <summary>What is wrong with the plan, or null.</summary>
        /// <param name="tolerance">
        /// How far a height may be off, in metres: 0.001 on exact terrains, 0.02 on a planet,
        /// whose heights carry the noise of single-precision positions.
        /// </param>
        public static string Check(ClusterPlan plan, ITerrain terrain, double tolerance)
        {
            if (plan.Pieces.Count == 0)
                return "the plan has no piece";

            var frame = new MapFrame(terrain, plan.Site);
            if (Vector3D.Distance(plan.Centre, frame.Origin) > tolerance)
                return "Centre is not the ground at the site";
            if (Vector3D.Distance(plan.Up, frame.Up) > 1e-6)
                return "Up is not the terrain's at the site";

            double radius = 0;
            for (int i = 0; i < plan.Pieces.Count; i++)
            {
                PlannedPiece piece = plan.Pieces[i];
                string name = "piece " + i + " (" + piece.Structure.Id + ")";

                if (i == 0 ? piece.Parent != -1 : piece.Parent < 0 || piece.Parent >= i)
                    return name + ": Parent is " + piece.Parent;
                if ((piece.Kind == PieceKind.Anchor) != (i == 0))
                    return name + ": Kind is " + piece.Kind;
                if (i == 0 && piece.Spot != Vector2D.Zero)
                    return name + ": the anchor is not at the site";
                if (piece.Spacing != piece.Slot.Spacing)
                    return name + ": Spacing is not its slot's";

                if (piece.Kind != KindOf(piece, i))
                    return name + ": Kind is " + piece.Kind + ", which is not how its slot places";

                string wrong = piece.Kind == PieceKind.Pinned ? Hangs(plan, i) : Stands(piece, terrain, frame, tolerance);
                if (wrong != null)
                    return name + ": " + wrong;

                if (piece.Kind == PieceKind.PinnedToGround)
                {
                    wrong = PinnedToGround(piece, plan.Pieces[piece.Parent]);
                    if (wrong != null)
                        return name + ": " + wrong;
                }

                for (int j = 0; j < i; j++)
                {
                    wrong = Room(plan, i, j);
                    if (wrong != null)
                        return name + " and piece " + j + " (" + plan.Pieces[j].Structure.Id + "): " + wrong;
                }

                wrong = InLine(plan, i);
                if (wrong != null)
                    return name + ": " + wrong;

                var line = piece.Slot.Placement as LinePlacement;
                if (piece.Kind == PieceKind.Scatter || piece.Kind == PieceKind.LineFirst && !piece.LineByOffset)
                {
                    FloatRange distance = line != null ? line.Distance.Value : ((ScatterPlacement)piece.Slot.Placement).Distance;
                    wrong = ScatterGap(piece, plan.Pieces[piece.Parent], distance);
                    if (wrong != null)
                        return name + ": " + wrong;
                }
                else if (piece.Kind == PieceKind.LineFirst)
                {
                    wrong = LineFirstAt(piece, plan.Pieces[piece.Parent], line);
                    if (wrong != null)
                        return name + ": " + wrong;
                }

                radius = Math.Max(radius, piece.Footprint.Reach(Vector2D.Zero));
            }

            foreach (DroppedPiece dropped in plan.Dropped)
            {
                if (dropped.Parent < 0 || dropped.Parent >= plan.Pieces.Count)
                    return "a dropped " + dropped.Structure.Id + " has Parent " + dropped.Parent;
                if (string.IsNullOrEmpty(dropped.Reason))
                    return "a dropped " + dropped.Structure.Id + " has no reason";

                // Its slot is one of the piece it would have stood by, or the theme's, or the anchor's own line.
                bool owned = plan.Pieces[dropped.Parent].Structure.Slots.Contains(dropped.Slot);
                if (dropped.Parent == 0)
                    owned |= plan.Theme.Slots.Contains(dropped.Slot) || plan.Theme.Anchor == dropped.Slot;
                if (!owned)
                    return "a dropped " + dropped.Structure.Id + " has Parent " + dropped.Parent + ", which does not own its slot";
            }

            if (Math.Abs(plan.Radius - radius) > 1e-9)
                return "Radius is " + Text(plan.Radius) + ", the farthest footprint corner is at " + Text(radius);
            if (plan.Radius > plan.RadiusBound + 1e-9)
                return "Radius " + Text(plan.Radius) + " is over RadiusBound " + Text(plan.RadiusBound);

            return null;
        }

        // Whether a piece that stands on the terrain stands as the rules say. The ground is
        // sampled where the planner samples it: a finer look would find ground above a
        // bottom by what the planner accepts to miss between samples.
        private static string Stands(PlannedPiece piece, ITerrain terrain, MapFrame frame, double tolerance)
        {
            StructureDef structure = piece.Structure;
            PieceMeasure measure = structure.Piece;
            BoundingBox box = measure.Box;

            Vector3D ground = terrain.SurfaceAt(frame.ToWorld(piece.Spot));
            Vector3D up = terrain.UpAt(ground);
            Vector3D level = frame.DirectionToWorld(piece.Heading);
            Vector3D forward = Vector3D.Normalize(level - up * Vector3D.Dot(level, up));
            Vector3D right = Vector3D.Cross(forward, up);

            // A frame: three unit directions at right angles, right-handed.
            Vector3D pieceUp = piece.World.Up;
            if (Math.Abs(pieceUp.Length() - 1) > 1e-9 || Math.Abs(piece.World.Forward.Length() - 1) > 1e-9
                || Vector3D.Distance(piece.World.Right, Vector3D.Cross(piece.World.Forward, pieceUp)) > 1e-9)
                return "World is not a frame";
            double tilt = Math.Acos(Math.Min(1, Vector3D.Dot(pieceUp, up))) * 180 / Math.PI;
            if (measure.HasStatic && tilt > 1e-4)
                return "it is not upright";
            if (!measure.HasStatic && tilt > structure.MaxSlope + 1e-4)
                return "it is tilted by " + Text(tilt) + "°, over MaxSlope " + Text(structure.MaxSlope);

            // Seen from above it looks along its heading.
            Vector3D ahead = piece.World.Forward - up * Vector3D.Dot(piece.World.Forward, up);
            if (Vector3D.Distance(Vector3D.Normalize(ahead), forward) > 1e-6)
                return "it does not look along its heading";

            // Its pivot is straight along its own up from the ground at its spot.
            Vector3D lifted = piece.World.Translation - ground;
            if (Vector3D.Distance(lifted, pieceUp * Vector3D.Dot(lifted, pieceUp)) > tolerance)
                return "its pivot is not over its spot";
            if (Math.Abs(Vector3D.Dot(lifted, pieceUp) - (piece.Bottom - box.Min.Y)) > tolerance)
                return "Bottom does not say where its bottom is";

            // How high the ground lies over the plane of its bottom, at the lowest and the highest sample.
            // The lengths as doubles, as the planner has them: single-precision ones can
            // differ in the last bit and give another number of samples.
            int across = GroundSamples.Count((double)box.Max.X - box.Min.X, terrain.SampleStep);
            int along = GroundSamples.Count((double)box.Max.Z - box.Min.Z, terrain.SampleStep);
            double low = double.MaxValue, high = double.MinValue;
            for (int i = 0; i < across; i++)
            {
                for (int j = 0; j < along; j++)
                {
                    double x = i == across - 1 ? box.Max.X : box.Min.X + (box.Max.X - (double)box.Min.X) * i / (across - 1);
                    double z = j == along - 1 ? box.Max.Z : box.Min.Z + (box.Max.Z - (double)box.Min.Z) * j / (along - 1);
                    double over = Vector3D.Dot(terrain.SurfaceAt(ground + right * x - forward * z) - ground, pieceUp) - piece.Bottom;
                    low = Math.Min(low, over);
                    high = Math.Max(high, over);
                }
            }

            if (box.Min.X <= 0 && box.Max.X >= 0 && box.Min.Z <= 0 && box.Max.Z >= 0)
            {
                low = Math.Min(low, -piece.Bottom);
                high = Math.Max(high, -piece.Bottom);
            }

            if (high - low > structure.MaxHeightVariation + tolerance)
                return "the ground under it differs by " + Text(high - low) + " m, over MaxHeightVariation " + Text(structure.MaxHeightVariation);

            GroundFit fit = GroundSamples.Under(terrain, ground, right, forward, up, new Vector2D(box.Min.X, box.Min.Z), new Vector2D(box.Max.X, box.Max.Z), false);
            if (fit.Slope > structure.MaxSlope + 1e-4)
                return "the ground slopes by " + Text(fit.Slope) + "°, over MaxSlope " + Text(structure.MaxSlope);

            if (measure.HasStatic)
            {
                double sunk = Math.Max(-structure.GroundOffset, 0);
                if (low < ContentValidator.StaticBurial - tolerance)
                    return "its bottom is only " + Text(low) + " m under the lowest ground";
                if (low > ContentValidator.StaticBurial + tolerance && high > sunk + tolerance)
                    return "it is sunk deeper than the rule says: " + Text(low) + " m under the lowest ground and " + Text(high) + " m under the highest";
                if (high < sunk - tolerance)
                    return "the highest ground is only " + Text(high) + " m over its bottom, less than its GroundOffset asks";

                MapRect footprint = PieceStand.FootprintAt(structure, piece.Spot, piece.Heading);
                if (Vector2D.Distance(footprint.Centre, piece.Footprint.Centre) > 1e-9 || Vector2D.Distance(footprint.Half, piece.Footprint.Half) > 1e-9
                    || footprint.Heading != piece.Footprint.Heading)
                    return "its footprint is not the rectangle under it";
            }
            else
            {
                // It lies on the plane that fits the ground under it.
                if (Vector3D.Distance(pieceUp, fit.Normal) > 1e-6)
                    return "it does not lie on the slope";

                double lift = Math.Max(structure.GroundOffset, 0);
                if (high > -lift + tolerance)
                    return "ground reaches " + Text(high + lift) + " m over where its bottom may be";
                if (high < -lift - tolerance)
                    return "it floats " + Text(-high - lift) + " m higher than the rule says";

                // Its footprint holds its box as it lies, seen from above.
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3D((i & 1) == 0 ? box.Min.X : box.Max.X, (i & 2) == 0 ? box.Min.Y : box.Max.Y, (i & 4) == 0 ? box.Min.Z : box.Max.Z);
                    Vector3D world = Vector3D.Transform(corner, piece.World) - ground;
                    var onMap = piece.Spot + Headings.Turn(new Vector2D(Vector3D.Dot(world, right), -Vector3D.Dot(world, Vector3D.Cross(up, right))), piece.Heading);
                    Vector2D inRect = Headings.Turn(onMap - piece.Footprint.Centre, -piece.Footprint.Heading);
                    if (Math.Abs(inRect.X) > piece.Footprint.Half.X + 1e-6 || Math.Abs(inRect.Y) > piece.Footprint.Half.Y + 1e-6)
                        return "a corner of it lies outside its footprint";
                }

                if (piece.Footprint.Reach(piece.Spot) > PieceStand.ReachOf(structure) + MapRect.Tolerance)
                    return "it reaches further from its pivot than its limits allow";
            }

            return null;
        }

        // The kind a slot's placement gives its piece.
        private static PieceKind KindOf(PlannedPiece piece, int index)
        {
            if (index == 0)
                return PieceKind.Anchor;

            var pinned = piece.Slot.Placement as PinnedPlacement;
            if (pinned != null)
                return pinned.OnGround ? PieceKind.PinnedToGround : PieceKind.Pinned;
            if (piece.Slot.Placement is LinePlacement)
                return piece.Line == index ? PieceKind.LineFirst : PieceKind.LineNext;
            return PieceKind.Scatter;
        }

        // How far a piece standing level reaches from its pivot along a direction on the map.
        private static double Along(PlannedPiece piece, Vector2D direction)
        {
            return PieceStand.FootprintAt(piece.Structure, Vector2D.Zero, piece.Heading).Extent(Vector2D.Zero, direction);
        }

        // Whether a piece of a line is in its line as the rules say: after the first, on
        // the straight line through the first pivot, looking the way the first does, and no
        // closer behind the piece before it than the smallest gap. How long a hole may be
        // the plan does not say: pieces that found no ground and rolled gaps leave them.
        private static string InLine(ClusterPlan plan, int index)
        {
            PlannedPiece piece = plan.Pieces[index];
            var line = piece.Slot.Placement as LinePlacement;
            if (line == null)
                return piece.Line != -1 || piece.LineByOffset ? "it is in a line though its slot places none" : null;

            if (piece.Line < 0 || piece.Line > index)
                return "Line is " + piece.Line;
            PlannedPiece first = plan.Pieces[piece.Line];
            if (first.Line != piece.Line || first.Slot != piece.Slot)
                return "Line does not name the first piece of its line";
            if (piece.LineByOffset != (line.Offset != null))
                return "LineByOffset is not what its slot says";
            if (piece.Line == index)
                return null;

            if (piece.Parent != (piece.Line == 0 ? 0 : first.Parent))
                return "its parent is not its line's";
            if (piece.Heading != first.Heading)
                return "it does not look the way its line's first piece does";

            Vector2D along = Headings.Direction(first.Heading + line.Direction * Math.PI / 180);
            Vector2D from = piece.Spot - first.Spot;
            if (Math.Abs(from.X * along.Y - from.Y * along.X) > 1e-6)
                return "its pivot is not on its line";

            int before = index - 1;
            while (plan.Pieces[before].Line != piece.Line)
                before--;
            PlannedPiece earlier = plan.Pieces[before];
            double gap = Vector2D.Dot(from, along) - Along(piece, -along) - (Vector2D.Dot(earlier.Spot - first.Spot, along) + Along(earlier, along));
            if (gap < line.Gap.Min - 1e-6)
                return "it is " + Text(gap) + " m behind the piece before it, less than its line's smallest Gap of " + Text(line.Gap.Min);

            return null;
        }

        // A line's first piece at an Offset has its pivot there, on the map, and looks as its slot says.
        private static string LineFirstAt(PlannedPiece piece, PlannedPiece parent, LinePlacement line)
        {
            Vector3 offset = line.Offset.Value;
            if (Vector2D.Distance(piece.Spot, parent.Spot + Headings.Turn(new Vector2D(offset.X, offset.Z), parent.Heading)) > 1e-9)
                return "Spot is not at its line's offset from its parent";
            double yaw = line.Yaw != null ? line.Yaw.Value * Math.PI / 180 : 0;
            if (line.Yaw != null && !line.FaceParent && Math.Abs(piece.Heading - (parent.Heading + yaw)) > 1e-9)
                return "Heading is not its parent's turned by its Yaw";

            // With a Yaw it faces its parent and is turned by the yaw from there. At its
            // parent's own pivot there is no way to face, and it looks as its parent does.
            Vector2D towards = parent.Spot - piece.Spot;
            Vector2D facing = towards.Length() > 1e-9 ? towards / towards.Length() : Headings.Direction(parent.Heading);
            if (line.FaceParent && Vector2D.Distance(Headings.Direction(piece.Heading - yaw), facing) > 1e-9)
                return "it does not face its parent" + (line.Yaw != null ? ", turned by its Yaw" : "");
            return null;
        }

        // A plain pinned slot's frame in its parent's: up as written, forward squared against it.
        private static MatrixD FrameOf(PinnedPlacement pinned)
        {
            Vector3D up = Vector3D.Normalize(pinned.Up ?? new Vector3(0, 1, 0));
            Vector3D right = Vector3D.Normalize(Vector3D.Cross(pinned.Forward ?? new Vector3(0, 0, -1), up));
            Vector3D back = Vector3D.Cross(right, up);
            Vector3 at = pinned.Offset;
            return new MatrixD(right.X, right.Y, right.Z, 0, up.X, up.Y, up.Z, 0, back.X, back.Y, back.Z, 0, at.X, at.Y, at.Z, 1);
        }

        // The frame of a piece in that of the nearest piece that stands on the terrain,
        // from itself up its parents: a plain pinned piece hangs on another.
        private static MatrixD Local(ClusterPlan plan, int index, out int standing)
        {
            PlannedPiece piece = plan.Pieces[index];
            if (piece.Kind != PieceKind.Pinned)
            {
                standing = index;
                return MatrixD.Identity;
            }

            return FrameOf((PinnedPlacement)piece.Slot.Placement) * Local(plan, piece.Parent, out standing);
        }

        // Whether a plain pinned piece is where its slot says, in its parent's frame, and
        // its place on the map is the one worked out from the piece it hangs on.
        private static string Hangs(ClusterPlan plan, int index)
        {
            PlannedPiece piece = plan.Pieces[index];
            int standingIndex;
            MatrixD local = Local(plan, index, out standingIndex);
            PlannedPiece standing = plan.Pieces[standingIndex];

            MatrixD world = local * standing.World;
            if (Vector3D.Distance(world.Translation, piece.World.Translation) > 1e-6 || Vector3D.Distance(world.Forward, piece.World.Forward) > 1e-9
                || Vector3D.Distance(world.Up, piece.World.Up) > 1e-9 || Vector3D.Distance(world.Right, piece.World.Right) > 1e-9)
                return "it is not where its slot pins it in its parent's frame";
            if (!double.IsNaN(piece.Bottom))
                return "Bottom is a number, though it stands on no ground";

            Vector3D origin = local.Translation;
            if (Vector2D.Distance(piece.Spot, standing.Spot + Headings.Turn(new Vector2D(origin.X, origin.Z), standing.Heading)) > 1e-9)
                return "Spot is not under its pivot";

            var ahead = new Vector2D(local.Forward.X, local.Forward.Z);
            if (ahead.Length() < PlanJob.NoHeadingLength)
                ahead = new Vector2D(local.Up.X, local.Up.Z);
            if (Vector2D.Distance(Headings.Direction(piece.Heading - standing.Heading), ahead / ahead.Length()) > 1e-9)
                return "Heading is not the way it looks seen from above";
            if (piece.Footprint.Heading != piece.Heading)
                return "its footprint is not turned to its heading";

            // Its footprint is the rectangle around its box seen from above: every corner
            // is inside, and every side has one on it.
            BoundingBox box = piece.Structure.Piece.Box;
            Vector2D least = new Vector2D(double.MaxValue), most = new Vector2D(double.MinValue);
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3D((i & 1) == 0 ? box.Min.X : box.Max.X, (i & 2) == 0 ? box.Min.Y : box.Max.Y, (i & 4) == 0 ? box.Min.Z : box.Max.Z);
                Vector3D inStanding = Vector3D.Transform(corner, local);
                Vector2D onMap = standing.Spot + Headings.Turn(new Vector2D(inStanding.X, inStanding.Z), standing.Heading);
                Vector2D inRect = Headings.Turn(onMap - piece.Footprint.Centre, -piece.Footprint.Heading);
                least = Vector2D.Min(least, inRect);
                most = Vector2D.Max(most, inRect);
            }

            if (Vector2D.Distance(most, piece.Footprint.Half) > 1e-6 || Vector2D.Distance(least, -piece.Footprint.Half) > 1e-6)
                return "its footprint is not the rectangle around its box seen from above";

            return null;
        }

        // A piece pinned to ground has its pivot at its slot's offset from its parent's, on the map.
        private static string PinnedToGround(PlannedPiece piece, PlannedPiece parent)
        {
            var pinned = (PinnedPlacement)piece.Slot.Placement;
            if (Vector2D.Distance(piece.Spot, parent.Spot + Headings.Turn(new Vector2D(pinned.Offset.X, pinned.Offset.Z), parent.Heading)) > 1e-9)
                return "Spot is not at its slot's offset from its parent";
            if (Math.Abs(piece.Heading - (parent.Heading + pinned.Yaw * Math.PI / 180)) > 1e-9)
                return "Heading is not its parent's turned by its Yaw";
            return null;
        }

        // Whether a pinned piece may overlap this earlier piece as it may its own parent:
        // a plain pinned piece its parent and what that may, one pinned to ground its parent only.
        private static bool MayOverlap(ClusterPlan plan, int pinned, int earlier)
        {
            PlannedPiece piece = plan.Pieces[pinned];
            if (piece.Parent == earlier)
                return true;
            if (piece.Kind != PieceKind.Pinned)
                return false;

            PlannedPiece parent = plan.Pieces[piece.Parent];
            if (parent.Kind == PieceKind.Pinned)
                return MayOverlap(plan, piece.Parent, earlier);
            return (parent.Kind == PieceKind.PinnedToGround || parent.Kind == PieceKind.LineFirst && parent.LineByOffset) && parent.Parent == earlier;
        }

        // Whether two boxes reach more than 2 mm into each other: no direction among the
        // boxes' sides and the crossings of their edges holds them that close to apart.
        // The planner takes half a millimetre off every side, which a slanted direction
        // sees as up to 1.8 mm for the pair.
        private static bool BoxesOverlap(BoundingBox a, MatrixD aLocal, BoundingBox b, MatrixD bLocal)
        {
            var aAxes = new[] { aLocal.Right, aLocal.Up, aLocal.Backward };
            var bAxes = new[] { bLocal.Right, bLocal.Up, bLocal.Backward };
            Vector3D aHalf = ((Vector3D)a.Max - a.Min) / 2, bHalf = ((Vector3D)b.Max - b.Min) / 2;
            Vector3D between = Vector3D.Transform(((Vector3D)b.Max + b.Min) / 2, bLocal) - Vector3D.Transform(((Vector3D)a.Max + a.Min) / 2, aLocal);

            for (int i = 0; i < 15; i++)
            {
                Vector3D axis = i < 3 ? aAxes[i] : i < 6 ? bAxes[i - 3] : Vector3D.Cross(aAxes[(i - 6) / 3], bAxes[(i - 6) % 3]);
                if (axis.Length() < 1e-6)
                    continue;

                axis /= axis.Length();
                double reach = 0;
                for (int k = 0; k < 3; k++)
                    reach += aHalf.GetDim(k) * Math.Abs(Vector3D.Dot(aAxes[k], axis)) + bHalf.GetDim(k) * Math.Abs(Vector3D.Dot(bAxes[k], axis));
                if (Math.Abs(Vector3D.Dot(between, axis)) - reach > -0.002)
                    return false;
            }

            return true;
        }

        // What must lie between a piece and one placed before it.
        private static string Room(ClusterPlan plan, int laterIndex, int earlierIndex)
        {
            PlannedPiece later = plan.Pieces[laterIndex], earlier = plan.Pieces[earlierIndex];

            // The pieces of one line stand as the line puts them, short of overlapping:
            // one without a static grid lies on its own ground and could lean into a neighbour.
            if (later.Line >= 0 && later.Line == earlier.Line)
                return MapRect.Overlap(later.Footprint, earlier.Footprint) ? "they overlap, though in one line" : null;

            // A later piece of a line that its author started at an offset may come as
            // close to the line's parent as it does, short of overlapping it.
            if (later.Kind == PieceKind.LineNext && later.LineByOffset && earlierIndex == later.Parent)
                return MapRect.Overlap(later.Footprint, earlier.Footprint) ? "they overlap" : null;

            if (later.Kind == PieceKind.Pinned || later.Kind == PieceKind.PinnedToGround || later.Kind == PieceKind.LineFirst && later.LineByOffset)
            {
                // It stands where its author put it, and only must not overlap.
                if (MayOverlap(plan, laterIndex, earlierIndex))
                    return null;

                if (later.Kind == PieceKind.Pinned && earlier.Kind == PieceKind.Pinned)
                {
                    int on, earlierOn;
                    MatrixD local = Local(plan, laterIndex, out on), earlierLocal = Local(plan, earlierIndex, out earlierOn);
                    if (on == earlierOn)
                        return BoxesOverlap(later.Structure.Piece.Box, local, earlier.Structure.Piece.Box, earlierLocal) ? "their boxes overlap" : null;
                }

                return MapRect.Overlap(later.Footprint, earlier.Footprint) ? "they overlap" : null;
            }

            if (MapRect.Overlap(later.Footprint, earlier.Footprint))
                return "they overlap";

            double spacing = Math.Max(later.Spacing, earlier.Spacing);
            if (!MapRect.KeepsGap(later.Footprint, earlier.Footprint, spacing))
                return "they are " + Text(MapRect.Gap(later.Footprint, earlier.Footprint)) + " m apart, closer than the spacing of " + Text(spacing) + " m";

            return null;
        }

        // A scattered piece's gap to its parent is one its slot's Distance allows, counted
        // for the piece standing level: one without a static grid was put there level, and
        // lying on a slope its outline is another. That it keeps the spacing as it lies is
        // Room's matter.
        private static string ScatterGap(PlannedPiece piece, PlannedPiece parent, FloatRange distance)
        {
            double gap = MapRect.Gap(PieceStand.FootprintAt(piece.Structure, piece.Spot, piece.Heading), parent.Footprint);
            double least = Math.Min(Math.Max(distance.Min, Math.Max(piece.Spacing, parent.Spacing)), distance.Max);
            if (gap < least - MapRect.Tolerance || gap > distance.Max + RadiusBound.ScatterSlack + MapRect.Tolerance)
                return "its gap to its parent is " + Text(gap) + " m, outside its Distance of " + Text(distance.Min) + " to " + Text(distance.Max);

            return null;
        }

        private static string Text(double value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }
    }
}
