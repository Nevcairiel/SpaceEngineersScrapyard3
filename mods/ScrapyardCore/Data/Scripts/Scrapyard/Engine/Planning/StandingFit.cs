using System;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Engine.Planning
{
    // Index is in the original piece. Only eligible grids get a record.
    public struct SmallStanding
    {
        public readonly int Index;
        public readonly BoundingBox Box;
        public double High { get; private set; }
        public Vector3D Peak { get; private set; }
        public int Samples { get; private set; }

        internal SmallStanding(int index, BoundingBox box) : this()
        {
            Index = index;
            Box = box;
        }

        internal void Record(GroundFit fit, Vector3D peak)
        {
            High = fit.High;
            Peak = peak;
            Samples = fit.Samples;
        }
    }

    /// <summary>A completed terrain calculation, independent of the world and the original definition.</summary>
    public sealed class StandingFit
    {
        // The job owns the stripped definition and grid array until completion.
        // Transfer both together. Only values ever leave the fit.
        private readonly StructureDef _definition;
        private readonly SmallStanding[] _grids;
        private readonly Vector3D[] _points;

        public readonly Vector3D Site, Ground, Up, Forward, Right;
        public readonly double Heading;
        public readonly GroundFit Primary;
        public readonly int Low, High, Total, Count;
        public int PointCount => _points.Length;
        private readonly int? _remoteTotal;
        public int Rectangles => _remoteTotal ?? _grids.Length;
        public BoundingBox Box => _definition.Piece.Box;
        public bool Static => _definition.Piece.HasStatic;
        public float Burial => _definition.MinimumBurial;
        public float MaxSlope => _definition.MaxSlope;
        public float MaxVariation => _definition.MaxHeightVariation;

        public Vector3D Point(int index) => _points[index];

        public SmallStanding Check(int index)
        {
            if (index < 0 || index >= Count) throw new ArgumentException("index");
            return _grids[index];
        }

        private StandingFit(StructureDef definition, Vector3D site, double heading, StandingTrace trace, int count, int? remoteTotal = null)
        {
            _definition = definition;
            Site = site;
            Heading = heading;
            Ground = trace.Ground;
            Up = trace.Up;
            Forward = trace.Forward;
            Right = trace.Right;
            Primary = trace.Primary;
            Low = trace.Low;
            High = trace.High;
            Total = trace.Total;
            _points = new Vector3D[trace.Count];
            Array.Copy(trace.Points, _points, trace.Count);
            _grids = trace.Grids;
            _remoteTotal = remoteTotal;
            trace.Grids = null;
            Count = count;
        }

        // Wire checks have only the Y needed by PieceStand.Small. Their
        // ordinal is local to this revision. The server owns the grid IDs.
        internal static StandingFit Received(StructureDef definition, Vector3D site, double heading,
            StandingTrace trace, SmallStanding[] checks, int eligible)
        {
            trace.Grids = checks;
            var fit = new StandingFit(definition, site, heading, trace, checks.Length, eligible);
            Vector3D? peak;
            // A shortened prefix is conclusive only if the zero fill
            // already rejected placement. Treat a missing check as bad input.
            var zero = fit.Replay(0, out peak);
            if (zero.CheckedGrids != fit.Count || (zero.Code == StandingFailure.None && fit.Count != eligible))
                throw new ArgumentException("Invalid check prefix.");
            return fit;
        }

        // A fresh Copy can stop earlier than a zero fill. Check the prefix at
        // the highest possible static bottom before allowing any future raise.
        internal static StandingFit Complete(StructureDef definition, Vector3D site, double heading,
            StandingTrace trace, float requested, ref Standing sampled)
        {
            if (trace.Count == 0)
            {
                trace.Grids = null;
                return null;
            }
            bool failedFill = sampled.Code == StandingFailure.Oversized || sampled.Code == StandingFailure.Unreadable;
            int count = sampled.CheckedGrids;
            if (sampled.Code == StandingFailure.Unreadable) count--;
            var fit = new StandingFit(definition, site, heading, trace, count);
            if (failedFill)
            {
                // A lower draft may already have hit an earlier grid. Only
                // that rejection is conclusive when a later sample is lost.
                Vector3D? peak;
                var earlier = fit.Replay(requested, out peak);
                if (earlier.Code == StandingFailure.SmallGrid)
                {
                    sampled = earlier;
                    trace.Obstruction = peak;
                }
                else
                {
                    // Preserve the failed rectangle's code and cost, but never
                    // expose the zero-fill pose as the requested placement.
                    sampled.World = earlier.World;
                    sampled.Bottom = earlier.Bottom;
                    sampled.Limit = earlier.Limit;
                    trace.Count = 0;
                }
                return null;
            }

            Vector3D? obstruction;
            var zero = fit.Replay(0, out obstruction);
            if (zero.CheckedGrids != count || zero.Code == StandingFailure.Unreadable ||
                (count < fit.Rectangles && zero.Code == StandingFailure.None))
            {
                // A shortened fresh Copy is still a valid rejection at its
                // own offset. Never publish a partial zero fill as a pass.
                if (sampled.Code != StandingFailure.SmallGrid)
                    throw new InvalidOperationException("Inconsistent ground fit.");
                return null;
            }

            if (requested != definition.GroundOffset)
            {
                sampled = fit.Evaluate(requested, out obstruction);
                trace.Obstruction = obstruction;
            }
            return fit;
        }

        /// <summary>Apply an absolute draft without any terrain calls. Samples is the planner's logical count.</summary>
        public Standing Evaluate(float offset, out Vector3D? obstruction)
        {
            if (float.IsNaN(offset) || float.IsInfinity(offset)) throw new ArgumentException("offset");
            var standing = Replay(offset, out obstruction);
            if (standing.Code == StandingFailure.None && standing.CheckedGrids != Rectangles)
                throw new InvalidOperationException("Incomplete ground fit.");
            return standing;
        }

        private Standing Replay(float offset, out Vector3D? obstruction)
        {
            obstruction = null;
            var s = new Standing { Footprint = PieceStand.FootprintAt(_definition, Vector2D.Zero, Heading) };
            PieceStand.Finish(_definition, Vector2D.Zero, Heading, Ground, Up, Forward, Right, Primary, ref s, offset);
            if (s.Code != StandingFailure.None) return s;
            for (int i = 0; i < Count; i++)
            {
                var grid = _grids[i];
                if (grid.Samples < 9 || grid.Samples > GroundSamples.MostForOnePiece ||
                    !grid.Peak.IsValid() || double.IsNaN(grid.High) || double.IsInfinity(grid.High) ||
                    (i > 0 && grid.Index <= _grids[i - 1].Index))
                    throw new InvalidOperationException("Invalid small-grid sample.");
                s.Samples += grid.Samples;
                if (PieceStand.Small(Box.Min.Y, grid.High, grid.Box.Min.Y, ref s))
                {
                    obstruction = grid.Peak;
                    break;
                }
            }
            return s;
        }
    }
}
