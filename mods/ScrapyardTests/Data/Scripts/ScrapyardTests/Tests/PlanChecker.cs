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

                string wrong = Stands(piece, terrain, frame, tolerance);
                if (wrong != null)
                    return name + ": " + wrong;

                for (int j = 0; j < i; j++)
                {
                    wrong = Room(piece, plan.Pieces[j]);
                    if (wrong != null)
                        return name + " and piece " + j + " (" + plan.Pieces[j].Structure.Id + "): " + wrong;
                }

                if (piece.Kind == PieceKind.Scatter)
                {
                    wrong = ScatterGap(piece, plan.Pieces[piece.Parent]);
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

        // What must lie between a piece and one placed before it.
        private static string Room(PlannedPiece later, PlannedPiece earlier)
        {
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
        private static string ScatterGap(PlannedPiece piece, PlannedPiece parent)
        {
            FloatRange distance = ((ScatterPlacement)piece.Slot.Placement).Distance;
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
