using System;
using System.Collections.Generic;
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
    /// <remarks>
    /// What a plan alone does not show is not checked: the heading of a piece placed in a
    /// ring that faces its parent (the point its ray started from is not in the plan),
    /// how long a hole in a line may be (rolled gaps leave no trace), the order of pieces
    /// beyond a parent coming before its children, and the radius bound's own value.
    /// </remarks>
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

            if (!IsNumber(plan.Site) || !IsNumber(plan.Centre) || !IsNumber(plan.Up) || !IsNumber(plan.Radius) || !IsNumber(plan.RadiusBound))
                return "the plan holds a value that is no number";

            var seeds = new Random(Seeds.Mix(plan.Seed));
            if (plan.PlanSeed != seeds.Next() || plan.LootSeed != seeds.Next())
                return "PlanSeed and LootSeed are not the first two draws from the seed";

            var frame = new MapFrame(terrain, plan.Site);
            if (!IsNumber(frame.Origin) || !IsNumber(frame.Up))
                return "the ground at the site could not be read";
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
                if (!piece.World.IsValid() || !IsNumber(piece.Spot) || !IsNumber(piece.Heading) || !IsNumber(piece.Footprint.Centre)
                    || !IsNumber(piece.Footprint.Half) || !IsNumber(piece.Footprint.Heading) || piece.Kind != PieceKind.Pinned && !IsNumber(piece.Bottom))
                    return name + ": it holds a value that is no number";
                if (Placed(plan, i) > piece.Slot.Count.Max)
                    return name + ": its slot has more pieces than its Count of " + piece.Slot.Count.Max;

                if (piece.Kind != KindOf(piece, i))
                    return name + ": Kind is " + piece.Kind + ", which is not how its slot places";

                List<float> yaws = (piece.Slot.Placement as ScatterPlacement)?.Yaws ?? (piece.Slot.Placement as PinnedPlacement)?.Yaws;
                if (yaws == null ? piece.Yaw != null : piece.Yaw == null || !yaws.Contains(piece.Yaw.Value))
                    return name + ": Yaw is not one its slot has to draw from";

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
                    var scatter = piece.Slot.Placement as ScatterPlacement;
                    FloatRange distance = line != null ? line.Distance.Value : scatter.Distance;
                    wrong = ScatterGap(piece, plan.Pieces[piece.Parent], distance);
                    if (wrong != null)
                        return name + ": " + wrong;

                    // Facing its parent it looks back along a ray the plan does not hold.
                    float? yaw = line != null ? line.Yaw : piece.Yaw ?? scatter.Yaw;
                    bool faces = line != null ? line.FaceParent : scatter.FaceParent;
                    if (yaw != null && !faces && Math.Abs(piece.Heading - (plan.Pieces[piece.Parent].Heading + Headings.FromDegrees(yaw.Value))) > 1e-9)
                        return name + ": Heading is not its parent's turned by its Yaw";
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
                if (dropped.Parent == 0 && plan.Theme != null)
                    owned |= plan.Theme.Slots.Contains(dropped.Slot) || plan.Theme.Anchor == dropped.Slot;
                if (!owned)
                    return "a dropped " + dropped.Structure.Id + " has Parent " + dropped.Parent + ", which does not own its slot";

                // A piece whose required slot got no piece is taken back, and a site rejected.
                if (dropped.Slot.Required && !HasPiece(plan, dropped.Parent, dropped.Slot))
                    return "the required slot " + dropped.Slot.Ref + " has no piece, yet piece " + dropped.Parent + " that owns it stands";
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
            if (!IsNumber(ground) || !IsNumber(up))
                return "the ground under it could not be read";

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

            GroundFit fit = GroundSamples.Under(terrain, ground, right, forward, up, new Vector2D(box.Min.X, box.Min.Z), new Vector2D(box.Max.X, box.Max.Z), false);
            if (!IsNumber(low) || !IsNumber(high) || !IsNumber(fit.Slope) || !IsNumber(fit.Normal))
                return "the ground under it could not be read";

            if (high - low > structure.MaxHeightVariation + tolerance)
                return "the ground under it differs by " + Text(high - low) + " m, over MaxHeightVariation " + Text(structure.MaxHeightVariation);
            if (fit.Slope > structure.MaxSlope + 1e-4)
                return "the ground slopes by " + Text(fit.Slope) + "°, over MaxSlope " + Text(structure.MaxSlope);

            if (measure.HasStatic)
            {
                double sunk = Math.Max(-structure.GroundOffset, 0);
                if (low < structure.MinimumBurial - tolerance)
                    return "its bottom is only " + Text(low) + " m under the lowest ground";
                if (low > structure.MinimumBurial + tolerance && high > sunk + tolerance)
                    return "it is sunk deeper than the rule says: " + Text(low) + " m under the lowest ground and " + Text(high) + " m under the highest";
                if (high < sunk - tolerance)
                    return "the highest ground is only " + Text(high) + " m over its bottom, less than its GroundOffset asks";

                MapRect footprint = PieceStand.FootprintAt(structure, piece.Spot, piece.Heading);
                if (Vector2D.Distance(footprint.Centre, piece.Footprint.Centre) > 1e-9 || Vector2D.Distance(footprint.Half, piece.Footprint.Half) > 1e-9
                    || footprint.Heading != piece.Footprint.Heading)
                    return "its footprint is not the rectangle under it";

                // No small grid starts in the ground: each is looked at under its own box,
                // where the planner samples it.
                double pivot = piece.Bottom - box.Min.Y;
                foreach (GridMeasure grid in measure.Grids)
                {
                    if (grid.Large || grid.Blocks == 0 || grid.Box == null)
                        continue;

                    BoundingBox own = grid.Box.Value;
                    GroundFit under = GroundSamples.Under(terrain, ground, right, forward, up, new Vector2D(own.Min.X, own.Min.Z), new Vector2D(own.Max.X, own.Max.Z), false);
                    double depth = under.High - (pivot + own.Min.Y);
                    if (!(depth <= ContentValidator.DynamicGridInGround + tolerance))
                        return "a small grid of it starts " + Text(depth) + " m in the ground";
                }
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

                // Its footprint is the rectangle around its box as it lies, seen from above:
                // every corner is inside, and every side has one on it.
                if (piece.Footprint.Heading != piece.Heading)
                    return "its footprint is not turned to its heading";
                Vector2D least = new Vector2D(double.MaxValue), most = new Vector2D(double.MinValue);
                foreach (Vector3 corner in box.Corners)
                {
                    Vector3D world = Vector3D.Transform((Vector3D)corner, piece.World) - ground;
                    var onMap = piece.Spot + Headings.Turn(new Vector2D(Vector3D.Dot(world, right), -Vector3D.Dot(world, Vector3D.Cross(up, right))), piece.Heading);
                    Vector2D inRect = Headings.Turn(onMap - piece.Footprint.Centre, -piece.Footprint.Heading);
                    least = Vector2D.Min(least, inRect);
                    most = Vector2D.Max(most, inRect);
                }

                if (Vector2D.Distance(most, piece.Footprint.Half) > 1e-6 || Vector2D.Distance(least, -piece.Footprint.Half) > 1e-6)
                    return "its footprint is not the rectangle around its box as it lies";

                if (piece.Footprint.Reach(piece.Spot) > PieceStand.ReachOf(structure) + 1e-9)
                    return "it reaches further from its pivot than its limits allow";
            }

            return null;
        }

        // The piece whose slot placed this one: its parent; the anchor stands for itself,
        // so that it counts with the pieces of its own line.
        private static int Owner(ClusterPlan plan, int index)
        {
            return index == 0 ? 0 : plan.Pieces[index].Parent;
        }

        // How many pieces the slot of this piece has under the same owner.
        private static int Placed(ClusterPlan plan, int index)
        {
            int count = 0;
            for (int i = 0; i < plan.Pieces.Count; i++)
            {
                if (plan.Pieces[i].Slot == plan.Pieces[index].Slot && Owner(plan, i) == Owner(plan, index))
                    count++;
            }

            return count;
        }

        private static bool HasPiece(ClusterPlan plan, int owner, SlotDef slot)
        {
            for (int i = 0; i < plan.Pieces.Count; i++)
            {
                if (plan.Pieces[i].Slot == slot && Owner(plan, i) == owner)
                    return true;
            }

            return false;
        }

        private static bool IsNumber(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool IsNumber(Vector2D value)
        {
            return IsNumber(value.X) && IsNumber(value.Y);
        }

        private static bool IsNumber(Vector3D value)
        {
            return IsNumber(value.X) && IsNumber(value.Y) && IsNumber(value.Z);
        }

        // The kind a slot's placement gives its piece.
        private static PieceKind KindOf(PlannedPiece piece, int index)
        {
            if (index == 0)
                return PieceKind.Anchor;

            var pinned = piece.Slot.Placement as PinnedPlacement;
            if (pinned != null)
                return pinned.OnGround ? PieceKind.PinnedToGround : PieceKind.Pinned;
            var line = piece.Slot.Placement as LinePlacement;
            if (line != null)
            {
                // The first that stands of a line at an offset can be a later one: see WithoutItsFirst.
                bool later = piece.Line != index || line.Offset != null && piece.Kind == PieceKind.LineNext;
                return later ? PieceKind.LineNext : PieceKind.LineFirst;
            }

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
        // Only a line that has every piece its Count allows has no hole, and then no gap
        // is over the largest either.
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
                return piece.Kind == PieceKind.LineNext ? WithoutItsFirst(plan, index, line) : null;

            if (piece.Parent != (piece.Line == 0 ? 0 : first.Parent))
                return "its parent is not its line's";
            if (piece.Heading != first.Heading)
                return "it does not look the way its line's first piece does";

            Vector2D along = Headings.Direction(first.Heading + Headings.FromDegrees(line.Direction));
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
            if (Placed(plan, index) == piece.Slot.Count.Max && gap > line.Gap.Max + 1e-6)
                return "it is " + Text(gap) + " m behind the piece before it, more than its line's largest Gap of " + Text(line.Gap.Max)
                    + ", though no piece of the line is missing";

            return null;
        }

        // Whether a piece that is the first to stand of a line at an offset, but not the one
        // the line starts with, is where the line goes: straight ahead of the offset. How far
        // ahead the plan does not say, as the length of the missing first is not in it.
        private static string WithoutItsFirst(ClusterPlan plan, int index, LinePlacement line)
        {
            PlannedPiece piece = plan.Pieces[index];
            for (int i = 0; i < index; i++)
            {
                if (plan.Pieces[i].Slot == piece.Slot && plan.Pieces[i].Parent == piece.Parent)
                    return "it begins a line of its own, though piece " + i + " stands in the same line before it";
            }

            if (!plan.Dropped.Exists(dropped => dropped.Slot == piece.Slot && dropped.Parent == piece.Parent))
                return "it is the first of its line that stands, though no piece of the line was dropped";

            PlannedPiece parent = plan.Pieces[piece.Parent];
            Vector2D start = AtOffset(parent, line);
            Vector2D along = Headings.Direction(piece.Heading + Headings.FromDegrees(line.Direction));
            Vector2D from = piece.Spot - start;
            if (Math.Abs(from.X * along.Y - from.Y * along.X) > 1e-6)
                return "its pivot is not on the line from its line's offset";
            if (!(Vector2D.Dot(from, along) > 0))
                return "its pivot is not ahead of its line's offset";
            return LineFaces(piece, start, parent, line);
        }

        // A line's first piece at an Offset has its pivot there, on the map, and looks as its slot says.
        private static string LineFirstAt(PlannedPiece piece, PlannedPiece parent, LinePlacement line)
        {
            if (Vector2D.Distance(piece.Spot, AtOffset(parent, line)) > 1e-9)
                return "Spot is not at its line's offset from its parent";
            return LineFaces(piece, piece.Spot, parent, line);
        }

        private static Vector2D AtOffset(PlannedPiece parent, LinePlacement line)
        {
            Vector3 offset = line.Offset.Value;
            return parent.Spot + Headings.Turn(new Vector2D(offset.X, offset.Z), parent.Heading);
        }

        // Whether a piece looks as its line's slot says of the first, which stands or would have stood at the start.
        private static string LineFaces(PlannedPiece piece, Vector2D start, PlannedPiece parent, LinePlacement line)
        {
            double yaw = line.Yaw != null ? Headings.FromDegrees(line.Yaw.Value) : 0;
            if (line.Yaw != null && !line.FaceParent && Math.Abs(piece.Heading - (parent.Heading + yaw)) > 1e-9)
                return "Heading is not its parent's turned by its Yaw";

            // With a Yaw it faces its parent and is turned by the yaw from there. At its
            // parent's own pivot there is no way to face, and it looks as its parent does.
            Vector2D towards = parent.Spot - start;
            Vector2D facing = towards.Length() > 1e-9 ? towards / towards.Length() : Headings.Direction(parent.Heading);
            if (line.FaceParent && Vector2D.Distance(Headings.Direction(piece.Heading - yaw), facing) > 1e-9)
                return "it does not face its parent" + (line.Yaw != null ? ", turned by its Yaw" : "");
            return null;
        }

        // A plain pinned piece's frame in its parent's: up as its slot says, forward squared
        // against it. A yaw drawn from several gives the forward, rounded as at load.
        private static MatrixD FrameOf(PlannedPiece piece)
        {
            var pinned = (PinnedPlacement)piece.Slot.Placement;
            Vector3D up = Vector3D.Normalize(pinned.Up ?? new Vector3(0, 1, 0));
            Vector3D forward = pinned.Forward ?? new Vector3(0, 0, -1);
            if (piece.Yaw != null)
                forward = OrientationPick.YawForward(piece.Yaw.Value);
            Vector3D right = Vector3D.Normalize(Vector3D.Cross(forward, up));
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

            return FrameOf(piece) * Local(plan, piece.Parent, out standing);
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
            foreach (Vector3 corner in box.Corners)
            {
                Vector3D inStanding = Vector3D.Transform((Vector3D)corner, local);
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
            if (Math.Abs(piece.Heading - (parent.Heading + Headings.FromDegrees(piece.Yaw ?? pinned.Yaw))) > 1e-9)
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

        // Whether two pieces overlap: their footprints do, seen from above. Two that both
        // lie on the terrain without a static grid overlap only when their boxes reach
        // into each other as they lie: on one slope their tops lean the same way, and the
        // footprint of the upper reaches over the lower though they don't touch.
        private static bool Overlap(PlannedPiece later, PlannedPiece earlier)
        {
            if (!MapRect.Overlap(later.Footprint, earlier.Footprint))
                return false;

            bool bothLie = later.Kind != PieceKind.Pinned && earlier.Kind != PieceKind.Pinned
                && !later.Structure.Piece.HasStatic && !earlier.Structure.Piece.HasStatic;
            return !bothLie || BoxesOverlap(later.Structure.Piece.Box, later.World, earlier.Structure.Piece.Box, earlier.World);
        }

        // What must lie between a piece and one placed before it.
        private static string Room(ClusterPlan plan, int laterIndex, int earlierIndex)
        {
            PlannedPiece later = plan.Pieces[laterIndex], earlier = plan.Pieces[earlierIndex];

            // The pieces of one line stand as the line puts them, short of overlapping:
            // one without a static grid lies on its own ground and could lean into a neighbour.
            if (later.Line >= 0 && later.Line == earlier.Line)
                return Overlap(later, earlier) ? "they overlap, though in one line" : null;

            // A later piece of a line that its author started at an offset may come as
            // close to the line's parent as it does, short of overlapping it.
            if (later.Kind == PieceKind.LineNext && later.LineByOffset && earlierIndex == later.Parent)
                return Overlap(later, earlier) ? "they overlap" : null;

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

                return Overlap(later, earlier) ? "they overlap" : null;
            }

            if (Overlap(later, earlier))
                return "they overlap";

            double spacing = Math.Max(later.Slot.Spacing, earlier.Slot.Spacing);
            if (MapRect.Gap(later.Footprint, earlier.Footprint) < spacing - MapRect.Tolerance)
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
            double least = Math.Min(Math.Max(distance.Min, Math.Max(piece.Slot.Spacing, parent.Slot.Spacing)), distance.Max);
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
