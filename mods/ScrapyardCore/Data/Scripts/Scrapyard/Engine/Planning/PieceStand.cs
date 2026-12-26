using System;
using System.Globalization;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Engine.Planning
{
    public enum StandingFailure : byte { None, Unreadable, Oversized, Variation, Slope, Reach, SmallGrid, Budget }
    public enum StandingLimit : byte { Offset, Burial, StaticLift, DynamicSink }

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
        public StandingFailure Code;
        public StandingLimit Limit;

        // Eligible rectangles visited, including the first obstruction.
        public int CheckedGrids;

        /// <summary>How many terrain samples it took.</summary>
        public int Samples;
    }

    /// <summary>Stands one piece on the terrain.</summary>
    /// <remarks>
    /// A piece with a static grid stands upright by gravity and is sunk: the highest ground
    /// under it is buried by its ground offset at least, and it goes down further until its
    /// bottom is <see cref="StructureDef.MinimumBurial"/> under the lowest ground, so
    /// that no edge hangs in the air. A fully dynamic piece is laid on the slope instead,
    /// on the plane that fits the ground best, and raised until its bottom clears the
    /// highest ground, by its ground offset more if that is above 0.
    /// </remarks>
    public static class PieceStand
    {
        private const string Unreadable = "the ground could not be read";

        /// <param name="quickLook">Five samples under the box instead of the grid, and no look at small grids.</param>
        public static Standing At(ITerrain terrain, MapFrame frame, StructureDef structure, Vector2D spot, double heading, bool quickLook)
        {
            Standing standing;
            var traversal = new Traversal();
            if (Begin(terrain, structure, spot, heading, quickLook, out standing))
            {
                int calls = int.MaxValue, reductions = int.MaxValue;
                traversal.Advance(terrain, frame, structure, spot, heading, quickLook, null, null,
                    ref calls, ref reductions, ref standing);
            }
            return standing;
        }

        internal static bool Begin(ITerrain terrain, StructureDef structure, Vector2D spot, double heading,
            bool quickLook, out Standing standing)
        {
            PieceMeasure piece = structure.Piece;
            BoundingBox box = piece.Box;
            standing = new Standing { Footprint = FootprintAt(structure, spot, heading) };

            // A footprint written with a wrong number must not take the server's memory.
            long needed = quickLook ? 5 : GroundSamples.Needed(box, terrain.SampleStep);
            if (needed > GroundSamples.MostForOnePiece)
            {
                standing.Code = StandingFailure.Oversized;
                standing.Failure = "the ground under it would take " + needed.ToString(CultureInfo.InvariantCulture) + " terrain samples, more than the "
                    + GroundSamples.MostForOnePiece.ToString(CultureInfo.InvariantCulture) + " one piece may take";
                return false;
            }

            return true;
        }

        internal static bool IncludesPivot(BoundingBox box)
        {
            return box.Min.X <= 0 && box.Max.X >= 0 && box.Min.Z <= 0 && box.Max.Z >= 0;
        }

        internal struct Traversal
        {
            private GroundSamples.Cursor _samples;
            private Vector3D _ground, _up, _right, _forward;
            private int _grid;
            private bool _started;

            internal bool Advance(ITerrain terrain, MapFrame frame, StructureDef structure, Vector2D spot,
                double heading, bool quick, StandingTrace trace, Vector3D[] buffer,
                ref int calls, ref int reductions, ref Standing standing)
            {
                PieceMeasure piece = structure.Piece;
                if (!_started)
                {
                    if (calls <= 0) return false;
                    calls--;
                    _ground = terrain.SurfaceAt(frame.ToWorld(spot));
                    if (trace != null && !_ground.IsValid())
                    {
                        standing.Samples = 1;
                        standing.Code = StandingFailure.Unreadable;
                        standing.Failure = Unreadable;
                        return true;
                    }
                    _up = terrain.UpAt(_ground);
                    Vector3D level = frame.DirectionToWorld(heading);
                    _forward = Vector3D.Normalize(level - _up * Vector3D.Dot(level, _up));
                    _right = Vector3D.Cross(_forward, _up);
                    Start(terrain, piece.Box, quick, buffer);
                    _started = true;
                }

                while (_samples.Advance(terrain, _ground, _right, _forward, _up, ref calls, ref reductions))
                {
                    if (_grid == 0)
                    {
                        Finish(structure, spot, heading, _ground, _up, _forward, _right, _samples.Fit, ref standing, structure.GroundOffset);
                        if (trace != null && standing.Code == StandingFailure.Unreadable &&
                            trace.Grids != null && trace.Requested != structure.GroundOffset)
                            Finish(structure, spot, heading, _ground, _up, _forward, _right, _samples.Fit, ref standing, trace.Requested);
                        if (trace != null && standing.Code != StandingFailure.Unreadable)
                            trace.Capture(piece, _ground, _up, _right, _forward, ref _samples, ref standing);
                        if (!piece.HasStatic || quick || standing.Failure != null) return true;
                    }
                    else
                    {
                        standing.Samples += _samples.Fit.Samples;
                        float lowest;
                        if (trace != null && trace.Grids != null)
                        {
                            lowest = trace.Grids[_grid - 1].Box.Min.Y;
                            trace.Grids[_grid - 1].Record(_samples.Fit, _samples.Surface[_samples.High]);
                        }
                        else lowest = piece.Grids[_grid - 1].Lowest;
                        if (Small(piece.Box.Min.Y, _samples.Fit.High, lowest, ref standing))
                        {
                            if (trace != null)
                            {
                                if (standing.Code == StandingFailure.Unreadable && trace.Grids == null) trace.Count = 0;
                                else trace.Obstruction = _samples.Surface[_samples.High];
                            }
                            return true;
                        }
                    }

                    // A small grid can be outside the effective footprint. Check
                    // each separately, stopping at the first one in the ground.
                    BoundingBox box;
                    if (trace != null && trace.Grids != null)
                    {
                        if (_grid == trace.Grids.Length) return true;
                        box = trace.Grids[_grid++].Box;
                    }
                    else if (!NextSmall(piece, ref _grid, out box)) return true;
                    if (GroundSamples.Needed(box, terrain.SampleStep) > GroundSamples.MostForOnePiece)
                    {
                        standing.Code = StandingFailure.Oversized;
                        standing.Failure = "the ground under one of its small grids would take more terrain samples than one piece may take";
                        return true;
                    }
                    Start(terrain, box, false, buffer);
                }
                return false;
            }

            private void Start(ITerrain terrain, BoundingBox box, bool quick, Vector3D[] buffer)
            {
                _samples.Start(terrain, new Vector2D(box.Min.X, box.Min.Z),
                    new Vector2D(box.Max.X, box.Max.Z), quick, buffer);
            }
        }

        internal static bool NextSmall(PieceMeasure piece, ref int index, out BoundingBox box)
        {
            while (index < piece.Grids.Count)
            {
                GridMeasure grid = piece.Grids[index++];
                if (grid.Large || grid.Blocks == 0 || grid.Box == null) continue;
                box = grid.Box.Value;
                return true;
            }
            box = default(BoundingBox);
            return false;
        }

        internal static bool Small(float minY, double high, float lowest, ref Standing standing)
        {
            standing.CheckedGrids++;
            double pivot = standing.Bottom - minY;
            double depth = high - (pivot + lowest);
            if (depth <= ContentValidator.DynamicGridInGround + 0.0001) return false;
            bool unreadable = double.IsNaN(depth);
            standing.Code = unreadable ? StandingFailure.Unreadable : StandingFailure.SmallGrid;
            standing.Failure = unreadable ? Unreadable : "a small grid reaches " + Text(depth, "0.00") + " m into the ground";
            return true;
        }

        internal static void Finish(StructureDef structure, Vector2D spot, double heading, Vector3D ground,
            Vector3D up, Vector3D forward, Vector3D right, GroundFit fit, ref Standing standing, float groundOffset)
        {
            PieceMeasure piece = structure.Piece;
            BoundingBox box = piece.Box;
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
            if (IncludesPivot(box))
            {
                standing.Low = Math.Min(standing.Low, 0);
                standing.High = Math.Max(standing.High, 0);
            }

            // An offset above 0 never lifts a static piece: the burial is the lower of the two then.
            if (piece.HasStatic)
            {
                double requested = standing.High + groundOffset;
                double ceiling = standing.Low - structure.MinimumBurial;
                standing.Bottom = Math.Min(requested, ceiling);
                standing.Limit = groundOffset > 0 ? StandingLimit.StaticLift :
                    requested > ceiling ? StandingLimit.Burial : StandingLimit.Offset;
            }
            else
            {
                standing.Bottom = standing.High + Math.Max(groundOffset, 0);
                standing.Limit = groundOffset < 0 ? StandingLimit.DynamicSink : StandingLimit.Offset;
            }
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
            {
                standing.Code = StandingFailure.Unreadable;
                standing.Failure = Unreadable;
            }
            else if (!(variation <= structure.MaxHeightVariation))
            {
                standing.Code = StandingFailure.Variation;
                standing.Failure = "height variation " + Text(variation, "0.0") + " m over MaxHeightVariation " + Text(structure.MaxHeightVariation, "0.##") + " m";
            }
            else if (!(standing.Slope <= structure.MaxSlope))
            {
                standing.Code = StandingFailure.Slope;
                standing.Failure = "slope " + Text(standing.Slope, "0.0") + "° over MaxSlope " + Text(structure.MaxSlope, "0.##") + "°";
            }
            else if (!piece.HasStatic && !(standing.Footprint.Reach(spot) <= ReachOf(structure, groundOffset)))
            {
                standing.Code = StandingFailure.Reach;
                standing.Failure = "it lies " + Text(standing.Footprint.Reach(spot) - ReachOf(structure, groundOffset), "0.00") + " m further from its pivot than its limits allow";
            }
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
        public static double ReachOf(StructureDef structure) => ReachOf(structure, structure.GroundOffset);

        private static double ReachOf(StructureDef structure, float groundOffset)
        {
            PieceMeasure piece = structure.Piece;
            double level = FootprintAt(structure, Vector2D.Zero, 0).Reach(Vector2D.Zero);
            if (piece.HasStatic)
                return level;

            double height = (double)piece.Box.Max.Y - piece.Box.Min.Y + structure.MaxHeightVariation + Math.Max(groundOffset, 0);
            return level + Math.Sin(Math.Min(structure.MaxSlope, 90.0) * Math.PI / 180) * height + MapRect.Tolerance;
        }

        private static string Text(double value, string format)
        {
            return value.ToString(format, CultureInfo.InvariantCulture);
        }
    }
}
