using System;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Engine.Planning
{
    // One active inspection owns one scratch array, shared by successive
    // rectangles. Only the bounded trace survives completion.
    public sealed class StandingPreview
    {
        private readonly ITerrain _terrain;
        private readonly MapFrame _frame;
        private readonly StructureDef _structure;
        private readonly double _heading;
        private readonly StandingTrace _trace = new StandingTrace();
        private PieceStand.Traversal _traversal;
        private Vector3D[] _buffer;
        private Standing _standing;

        public bool Complete { get; private set; }
        public Standing? Result => Complete ? _standing : (Standing?)null;
        public StandingTrace Trace => Complete && _trace.Count > 0 ? _trace : null;

        public StandingPreview(ITerrain terrain, MapFrame frame, StructureDef structure, double heading)
        {
            _terrain = terrain;
            _frame = frame;
            _structure = structure;
            _heading = heading;
            Complete = !PieceStand.Begin(terrain, structure, Vector2D.Zero, heading, false, out _standing);
            if (Complete) return;
            int largest;
            Work(structure.Piece, terrain.SampleStep, out largest);
            _buffer = new Vector3D[largest];
        }

        // Worst case, excluding the map origin and standing pivot. Each
        // sampled point also costs one reduction. No storage for queued jobs.
        public static long Work(PieceMeasure piece, double step, out int largest)
        {
            long total = 0;
            largest = 0;
            int index = 0;
            BoundingBox box = piece.Box;
            do
            {
                long count = GroundSamples.Needed(box, step);
                if (count > GroundSamples.MostForOnePiece) break;
                largest = Math.Max(largest, (int)count);
                total += count;
            }
            while (piece.HasStatic && PieceStand.NextSmall(piece, ref index, out box));
            return total;
        }

        public bool Advance(ref int calls, ref int reductions)
        {
            if (!Complete && calls >= 0 && reductions >= 0)
            {
                Complete = _traversal.Advance(_terrain, _frame, _structure, Vector2D.Zero, _heading,
                    false, _trace, _buffer, ref calls, ref reductions, ref _standing);
                if (Complete)
                {
                    _buffer = null;
                    // The sampling cursor also holds the active surface array.
                    _traversal = default(PieceStand.Traversal);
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
        public bool Thinned => Count < Total;

        internal void Capture(PieceMeasure piece, Vector3D ground, Vector3D up, Vector3D right, Vector3D forward,
            ref GroundSamples.Cursor samples, ref Standing standing)
        {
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
