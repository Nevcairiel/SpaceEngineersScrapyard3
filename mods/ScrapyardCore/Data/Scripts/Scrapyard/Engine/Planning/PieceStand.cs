using System;
using System.Globalization;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Engine.Planning
{
    /// <summary>How a piece stands at a spot, and whether the ground there allows it.</summary>
    public struct Standing
    {
        /// <summary>From the piece frame to the world.</summary>
        public MatrixD World;

        /// <summary>The ground it covers on the map.</summary>
        public MapRect Footprint;

        /// <summary>
        /// The lowest and highest ground under it, from the ground at its pivot: along
        /// gravity's up for a piece with a static grid, along its own up for one that lies
        /// on the slope.
        /// </summary>
        public double Low, High;

        /// <summary>The tilt of the ground under it, in degrees.</summary>
        public double Slope;

        /// <summary>Where the bottom of its box is, measured like <see cref="Low"/>.</summary>
        public double Bottom;

        /// <summary>Why it can't stand here, such as "slope 14.2° over MaxSlope 8°"; null when it can.</summary>
        public string Failure;

        /// <summary>How many terrain samples it took.</summary>
        public int Samples;
    }

    /// <summary>Stands one piece on the terrain.</summary>
    /// <remarks>
    /// A piece with a static grid stands upright by gravity and is sunk: the highest ground
    /// under it is buried by its ground offset at least, and it goes down further until its
    /// bottom is <see cref="ContentValidator.StaticBurial"/> under the lowest ground, so
    /// that no edge hangs in the air. A fully dynamic piece is laid on the slope instead,
    /// on the plane that fits the ground best, and raised until its bottom clears the
    /// highest ground, by its ground offset more if that is above 0.
    /// </remarks>
    public static class PieceStand
    {
        public const string Unreadable = "the ground could not be read";

        /// <param name="quickLook">Five samples under the box instead of the grid, and no look at small grids.</param>
        public static Standing At(ITerrain terrain, MapFrame frame, StructureDef structure, Vector2D spot, double heading, bool quickLook)
        {
            PieceMeasure piece = structure.Piece;
            BoundingBox box = piece.Box;
            var standing = new Standing { Footprint = FootprintAt(structure, spot, heading) };

            // A footprint written with a wrong number must not take the server's memory.
            long needed = quickLook ? 5 : GroundSamples.Needed(box, terrain.SampleStep);
            if (needed > GroundSamples.MostForOnePiece)
            {
                standing.Failure = "the ground under it would take " + needed.ToString(CultureInfo.InvariantCulture) + " terrain samples, more than the "
                    + GroundSamples.MostForOnePiece.ToString(CultureInfo.InvariantCulture) + " one piece may take";
                return standing;
            }

            Vector3D ground = terrain.SurfaceAt(frame.ToWorld(spot));
            Vector3D up = terrain.UpAt(ground);

            // The heading is level at the site; here the ground may face another way.
            Vector3D level = frame.DirectionToWorld(heading);
            Vector3D forward = Vector3D.Normalize(level - up * Vector3D.Dot(level, up));
            Vector3D right = Vector3D.Cross(forward, up);

            GroundFit fit = GroundSamples.Under(terrain, ground, right, forward, up,
                new Vector2D(box.Min.X, box.Min.Z), new Vector2D(box.Max.X, box.Max.Z), quickLook);
            standing.Samples = 1 + fit.Samples;
            standing.Slope = fit.Slope;

            Vector3D pieceUp = up;
            if (piece.HasStatic)
            {
                standing.Low = fit.Low;
                standing.High = fit.High;
            }
            else
            {
                // Tipped up or down onto the slope, so that seen from above it still looks
                // along its heading.
                pieceUp = fit.Normal;
                forward = Vector3D.Normalize(forward - up * (Vector3D.Dot(forward, pieceUp) / Vector3D.Dot(up, pieceUp)));
                standing.Low = fit.TiltedLow;
                standing.High = fit.TiltedHigh;
            }

            Vector3D pieceRight = Vector3D.Cross(forward, pieceUp);

            // The ground at the pivot is one more sample, where the pivot is under the piece.
            if (box.Min.X <= 0 && box.Max.X >= 0 && box.Min.Z <= 0 && box.Max.Z >= 0)
            {
                standing.Low = Math.Min(standing.Low, 0);
                standing.High = Math.Max(standing.High, 0);
            }

            // An offset above 0 never lifts a static piece: the burial is the lower of the two then.
            standing.Bottom = piece.HasStatic
                ? Math.Min(standing.High + structure.GroundOffset, standing.Low - ContentValidator.StaticBurial)
                : standing.High + Math.Max(structure.GroundOffset, 0);
            double lift = standing.Bottom - box.Min.Y;
            standing.World = MatrixD.CreateWorld(ground + pieceUp * lift, forward, pieceUp);

            // A piece on a slope leans out of the rectangle it covers when level: its
            // footprint is the rectangle around its box as it stands, seen from above.
            if (!piece.HasStatic)
            {
                Vector3D levelForward = Vector3D.Cross(up, right);
                var min = new Vector2D(double.MaxValue);
                var max = new Vector2D(double.MinValue);
                foreach (Vector3 corner in box.Corners)
                {
                    Vector3D offset = pieceRight * corner.X + pieceUp * (corner.Y + lift) - forward * corner.Z;
                    var seen = new Vector2D(Vector3D.Dot(offset, right), -Vector3D.Dot(offset, levelForward));
                    min = Vector2D.Min(min, seen);
                    max = Vector2D.Max(max, seen);
                }

                standing.Footprint = MapRect.Around(spot, min, max, heading);
            }

            // Every limit is written so that a value that is no number fails it.
            double variation = standing.High - standing.Low;
            if (double.IsNaN(variation) || double.IsNaN(standing.Slope) || double.IsNaN(standing.Bottom) || !standing.World.IsValid())
                standing.Failure = Unreadable;
            else if (!(variation <= structure.MaxHeightVariation))
                standing.Failure = "height variation " + Text(variation, "0.0") + " m over MaxHeightVariation " + Text(structure.MaxHeightVariation, "0.##") + " m";
            else if (!(standing.Slope <= structure.MaxSlope))
                standing.Failure = "slope " + Text(standing.Slope, "0.0") + "° over MaxSlope " + Text(structure.MaxSlope, "0.##") + "°";
            else if (piece.HasStatic && !quickLook)
                CheckSmallGrids(terrain, piece, ground, right, forward, up, ref standing);
            else if (!piece.HasStatic && !(standing.Footprint.Reach(spot) <= ReachOf(structure)))
                standing.Failure = "it lies " + Text(standing.Footprint.Reach(spot) - ReachOf(structure), "0.00") + " m further from its pivot than its limits allow";

            return standing;
        }

        /// <summary>
        /// The ground a piece covers on the map when it stands level with its pivot at a spot.
        /// A piece without a static grid lies on the slope and covers what
        /// <see cref="Standing.Footprint"/> says, which is known once it stands.
        /// </summary>
        public static MapRect FootprintAt(StructureDef structure, Vector2D spot, double heading)
        {
            BoundingBox box = structure.Piece.Box;
            return MapRect.Around(spot, new Vector2D(box.Min.X, box.Min.Z), new Vector2D(box.Max.X, box.Max.Z), heading);
        }

        /// <summary>
        /// How far from its pivot a piece can reach on the map at most, wherever it stands.
        /// </summary>
        /// <remarks>
        /// With a static grid that is its level footprint's farthest corner. A piece without
        /// one lies on the slope and leans out of that rectangle, by the sine of its tilt for
        /// every metre a corner is above the ground at its pivot. With the pivot under the
        /// piece its limits bound that; with the pivot beside it they don't, and
        /// <see cref="At"/> fails a spot where it reaches further. The room for rounding
        /// that it is given there is part of this number, so that the radius bound holds.
        /// </remarks>
        public static double ReachOf(StructureDef structure)
        {
            PieceMeasure piece = structure.Piece;
            double level = FootprintAt(structure, Vector2D.Zero, 0).Reach(Vector2D.Zero);
            if (piece.HasStatic)
                return level;

            double height = (double)piece.Box.Max.Y - piece.Box.Min.Y + structure.MaxHeightVariation + Math.Max(structure.GroundOffset, 0);
            return level + Math.Sin(Math.Min(structure.MaxSlope, 90.0) * Math.PI / 180) * height + MapRect.Tolerance;
        }

        // A small grid can't be static, and the ground pushes a dynamic grid out: a static
        // piece can't stand where one of its small grids would start in the ground. Each is
        // looked at under its own box, which may lie outside a narrowed footprint.
        private static void CheckSmallGrids(ITerrain terrain, PieceMeasure piece, Vector3D ground, Vector3D right, Vector3D forward, Vector3D up,
            ref Standing standing)
        {
            double pivot = standing.Bottom - piece.Box.Min.Y;
            foreach (GridMeasure grid in piece.Grids)
            {
                if (grid.Large || grid.Blocks == 0 || grid.Box == null)
                    continue;

                BoundingBox box = grid.Box.Value;
                if (GroundSamples.Needed(box, terrain.SampleStep) > GroundSamples.MostForOnePiece)
                {
                    standing.Failure = "the ground under one of its small grids would take more terrain samples than one piece may take";
                    return;
                }

                GroundFit under = GroundSamples.Under(terrain, ground, right, forward, up,
                    new Vector2D(box.Min.X, box.Min.Z), new Vector2D(box.Max.X, box.Max.Z), false);
                standing.Samples += under.Samples;

                // With the same little room as the check on flat ground at load.
                double depth = under.High - (pivot + grid.Lowest);
                if (!(depth <= ContentValidator.SmallGridInGround + 0.0001))
                {
                    standing.Failure = double.IsNaN(depth) ? Unreadable : "a small grid reaches " + Text(depth, "0.00") + " m into the ground";
                    return;
                }
            }
        }

        private static string Text(double value, string format)
        {
            return value.ToString(format, CultureInfo.InvariantCulture);
        }
    }
}
