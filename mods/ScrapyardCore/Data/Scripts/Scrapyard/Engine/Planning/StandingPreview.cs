using System;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Engine.Planning
{
    // One active inspection owns one scratch array, shared by successive
    // rectangles. Only the bounded trace and optional fit need to survive.
    public sealed class StandingPreview
    {
        private readonly ITerrain _terrain;
        private readonly MapFrame _frame;
        private readonly StructureDef _structure;
        private readonly double _heading;
        private readonly Vector3D _site;
        private readonly float _requested;
        private readonly StandingTrace _trace = new StandingTrace();
        private PieceStand.Traversal _traversal;
        private Vector3D[] _buffer;
        private Standing _standing;
        private bool _faulted;

        public bool Complete { get; private set; }
        public Standing? Result => Complete ? _standing : (Standing?)null;
        public StandingTrace Trace => Complete && _trace.Count > 0 ? _trace : null;
        public StandingFit Fit { get; private set; }

        public StandingPreview(ITerrain terrain, MapFrame frame, StructureDef structure, double heading)
            : this(terrain, frame, structure, heading, null, true) { }

        /// <summary>Inspect fills at zero. A fresh check samples the actual offset, even when it fails earlier.</summary>
        public static StandingPreview ForOffsets(ITerrain terrain, MapFrame frame, StructureDef structure,
            double heading, Vector3D site, bool fresh)
        {
            return new StandingPreview(terrain, frame, structure, heading, site, fresh);
        }

        private StandingPreview(ITerrain terrain, MapFrame frame, StructureDef structure, double heading,
            Vector3D? site, bool fresh)
        {
            _terrain = terrain;
            _frame = frame;
            _heading = heading;
            _requested = structure.GroundOffset;
            _site = site.GetValueOrDefault();
            _structure = site.HasValue ? Snapshot(structure, fresh) : structure;
            Complete = !PieceStand.Begin(terrain, structure, Vector2D.Zero, heading, false, out _standing);
            if (Complete) return;
            int largest;
            int rectangles;
            long work = Size(structure.Piece, terrain.SampleStep, out largest, out rectangles);
            if (site.HasValue)
            {
                if (work + 2 > MostCalls || rectangles > (MostCalls - 2) / 9)
                {
                    _standing.Code = StandingFailure.Budget;
                    _standing.Failure = "the ground under it would exceed the total terrain sample budget";
                    Complete = true;
                    return;
                }
                _trace.Requested = _requested;
                _trace.Grids = new SmallStanding[rectangles];
                int index = 0;
                for (int i = 0; i < rectangles; i++)
                {
                    BoundingBox box;
                    if (!PieceStand.NextSmall(structure.Piece, ref index, out box))
                        throw new InvalidOperationException("The grid list changed during inspection.");
                    _trace.Grids[i] = new SmallStanding(index - 1, box);
                }
            }
            _buffer = new Vector3D[largest];
        }

        private static StructureDef Snapshot(StructureDef source, bool fresh)
        {
            if (!(source.MinimumBurial >= 0 && source.MinimumBurial <= float.MaxValue) ||
                float.IsNaN(source.GroundOffset) || float.IsInfinity(source.GroundOffset))
                throw new ArgumentException("Invalid burial or ground offset.");
            return new StructureDef
            {
                Piece = new PieceMeasure { Box = source.Piece.Box, HasStatic = source.Piece.HasStatic },
                MinimumBurial = source.MinimumBurial, MaxSlope = source.MaxSlope,
                MaxHeightVariation = source.MaxHeightVariation, GroundOffset = fresh ? source.GroundOffset : 0
            };
        }

        // Absolute ceiling, including origin and pivot. Admission can impose
        // a tighter limit. Every eligible rectangle costs at least nine calls.
        public const int MostCalls = 600 * 500;

        // Worst case, excluding the map origin and standing pivot. Each
        // sampled point also costs one reduction. No storage for queued jobs.
        public static long Work(PieceMeasure piece, double step, out int largest)
        {
            int rectangles;
            return Size(piece, step, out largest, out rectangles);
        }

        private static long Size(PieceMeasure piece, double step, out int largest, out int rectangles)
        {
            long total = GroundSamples.Needed(piece.Box, step);
            largest = 0;
            rectangles = 0;
            if (total > GroundSamples.MostForOnePiece) return 0;
            largest = (int)total;
            int index = 0;
            bool stopped = false;
            BoundingBox box;
            while (piece.HasStatic && PieceStand.NextSmall(piece, ref index, out box))
            {
                // Traversal cannot pass an oversized rectangle. Still count
                // all eligible grids for the snapshot and its storage bound.
                rectangles++;
                if (stopped) continue;
                long count = GroundSamples.Needed(box, step);
                stopped = count > GroundSamples.MostForOnePiece;
                if (stopped) continue;
                largest = Math.Max(largest, (int)count);
                total += count;
            }
            return total;
        }

        public bool Advance(ref int calls, ref int reductions)
        {
            if (!Complete && calls >= 0 && reductions >= 0)
            {
                if (_faulted) throw new InvalidOperationException("The ground preview failed.");
                try
                {
                    if (!_traversal.Advance(_terrain, _frame, _structure, Vector2D.Zero, _heading,
                        false, _trace, _buffer, ref calls, ref reductions, ref _standing)) return false;
                    if (_trace.Grids != null)
                        Fit = StandingFit.Complete(_structure, _site, _heading, _trace, _requested, ref _standing);
                    Complete = true;
                }
                catch
                {
                    _faulted = true;
                    throw;
                }
                finally
                {
                    if (Complete || _faulted)
                    {
                        _buffer = null;
                        // The sampling cursor also holds the active surface array.
                        _traversal = default(PieceStand.Traversal);
                    }
                }
            }
            return Complete;
        }
    }

    /// <summary>Actual surface points from the main fit, before any small-grid checks.</summary>
    public sealed class StandingTrace
    {
        public const int Limit = 64;
        public readonly Vector3D[] Points = new Vector3D[Limit];
        public int Count, Total;
        public int Low, High;
        public Vector3D Ground, Up, Right, Forward;
        public Vector3D? Obstruction;
        internal SmallStanding[] Grids;
        internal GroundFit Primary;
        internal float Requested;
        public bool Thinned => Count < Total;

        internal void Capture(PieceMeasure piece, Vector3D ground, Vector3D up, Vector3D right, Vector3D forward,
            ref GroundSamples.Cursor samples, ref Standing standing)
        {
            Primary = samples.Fit;
            Ground = ground;
            Up = up;
            Right = right;
            Forward = forward;
            bool pivot = PieceStand.IncludesPivot(piece.Box);
            int size = samples.Fit.Samples;
            Total = size + (pivot ? 1 : 0);

            // Reserve corners and both controlling points before thinning. Pick
            // evenly spaced ranks among the unreserved indices without a rescan.
            var reserved = new int[6];
            int n = 0;
            Reserve(reserved, ref n, 0);
            Reserve(reserved, ref n, samples.Columns - 1);
            Reserve(reserved, ref n, size - samples.Columns);
            Reserve(reserved, ref n, size - 1);
            int low = piece.HasStatic ? samples.Low : samples.TiltedLow;
            int high = piece.HasStatic ? samples.High : samples.TiltedHigh;
            Reserve(reserved, ref n, low);
            Reserve(reserved, ref n, high);
            if (pivot) Points[Count++] = ground;
            for (int i = 0; i < n; i++)
            {
                if (reserved[i] == low && (!pivot || standing.Low < 0)) Low = Count;
                if (reserved[i] == high && (!pivot || standing.High > 0)) High = Count;
                Points[Count++] = samples.Surface[reserved[i]];
            }
            int available = size - n;
            int take = Math.Min(available, Limit - Count);
            for (int i = 0; i < take; i++)
            {
                int index = (2 * i + 1) * available / (2 * take);
                for (int j = 0; j < n && reserved[j] <= index; j++) index++;
                Points[Count++] = samples.Surface[index];
            }
        }

        private static void Reserve(int[] indices, ref int n, int value)
        {
            int at = 0;
            while (at < n && indices[at] < value) at++;
            if (at < n && indices[at] == value) return;
            for (int i = n; i > at; i--) indices[i] = indices[i - 1];
            indices[at] = value;
            n++;
        }
    }
}
