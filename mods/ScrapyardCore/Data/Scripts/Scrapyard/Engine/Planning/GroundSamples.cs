using System;
using VRageMath;

namespace Scrapyard.Engine.Planning
{
    /// <summary>What the terrain under a rectangle looks like.</summary>
    public struct GroundFit
    {
        /// <summary>The lowest and highest sample, measured along the up given, from the origin given.</summary>
        public double Low, High;

        /// <summary>
        /// The tilt, in degrees, of the plane that fits all samples best. One bump or hole
        /// hardly changes it; that is what <see cref="High"/> and <see cref="Low"/> are for.
        /// </summary>
        public double Slope;

        /// <summary>The up of that plane: the up given, leant towards where the ground falls.</summary>
        public Vector3D Normal;

        /// <summary>
        /// The lowest and highest sample measured along <see cref="Normal"/> instead: how
        /// rough the ground is for something that lies on the slope.
        /// </summary>
        public double TiltedLow, TiltedHigh;

        /// <summary>How many samples it took.</summary>
        public int Samples;
    }

    /// <summary>Samples the terrain on a grid under a rectangle.</summary>
    public static class GroundSamples
    {
        /// <summary>The widest step between two samples on any terrain, in metres.</summary>
        public const double LargestStep = 5;

        /// <summary>The narrowest, however small the planet.</summary>
        public const double SmallestStep = 1;

        /// <summary>The radius of a planet that gets <see cref="LargestStep"/>, in metres.</summary>
        public const double ReferenceRadius = 60000;

        /// <summary>
        /// The most samples a side gets: beyond it the steps grow wider. No piece comes near
        /// it; it keeps a number written wrong in a content file from counting without end.
        /// </summary>
        public const int MostPerSide = 10001;

        /// <summary>
        /// The most samples the grid under one piece may have; a piece that needs more can
        /// stand nowhere. A 300 m bridge on a 9.5 km moon takes 2601, and a square of 1.5 km
        /// on a large planet this many.
        /// </summary>
        public const int MostForOnePiece = 100000;

        /// <summary>
        /// The step between samples for a planet of this radius.
        /// </summary>
        /// <remarks>
        /// The game's height maps have the same number of pixels whatever the planet's size,
        /// so a small planet's relief is finer. Between two samples the ground can dip or
        /// rise unseen, by an amount that grows with the square of the step and shrinks with
        /// the radius. Measured on the game's maps, on ground under 10°, as how far the
        /// ground leaves the straight line between two samples in the worst 1 % of spots:
        /// with 5 m steps 0.07 m on EarthLike (60 km) and 0.32 m on the Moon (9.5 km). A step
        /// that grows with the square root of the radius evens that out: 5 m at 60 km, 2 m
        /// at 9.5 km, and then no vanilla body is worse than EarthLike (the Moon 0.05 m).
        /// What is left differs with how rough each planet's map was drawn.
        /// </remarks>
        public static double StepFor(double radius)
        {
            double step = LargestStep * Math.Sqrt(radius / ReferenceRadius);

            // Written so that a radius that is no number gives the smallest step.
            if (!(step >= SmallestStep))
                return SmallestStep;
            return Math.Min(step, LargestStep);
        }

        /// <summary>
        /// How many samples a side of this length gets: the smallest odd number, 3 at least,
        /// with steps of <paramref name="step"/> at most. Odd, so that the middle is one of
        /// them. A step outside <see cref="SmallestStep"/> to <see cref="LargestStep"/>, or
        /// one that is no number, is taken as the nearer of the two.
        /// </summary>
        public static int Count(double length, double step)
        {
            if (!(step >= SmallestStep))
                step = SmallestStep;
            step = Math.Min(step, LargestStep);

            int count = 3;
            while (count < MostPerSide && length / (count - 1) > step)
                count += 2;
            return count;
        }

        /// <summary>How many samples the grid under a box takes, seen from above.</summary>
        public static long Needed(BoundingBox box, double step)
        {
            return (long)Count((double)box.Max.X - box.Min.X, step) * Count((double)box.Max.Z - box.Min.Z, step);
        }

        /// <summary>
        /// Samples under a rectangle given by <paramref name="min"/> and <paramref name="max"/>
        /// in a piece's x and z, the piece's axes being given in the world. Only the grid's
        /// samples: a caller who wants the pivot counted adds it.
        /// </summary>
        /// <param name="cornersAndCentreOnly">
        /// The quick look: five samples whatever the size. Its lowest and highest are never
        /// outside the full grid's, but its slope is the corners' from end to end and can be
        /// a degree or two over the full grid's where the ground bends.
        /// </param>
        public static GroundFit Under(ITerrain terrain, Vector3D origin, Vector3D right, Vector3D forward,
            Vector3D up, Vector2D min, Vector2D max, bool cornersAndCentreOnly)
        {
            var cursor = new Cursor();
            cursor.Start(terrain, min, max, cornersAndCentreOnly, null);
            int calls = int.MaxValue, reductions = int.MaxValue;
            cursor.Advance(terrain, origin, right, forward, up, ref calls, ref reductions);
            return cursor.Fit;
        }

        // The fit needs the whole first pass before the tilted heights can be
        // measured. Keep both positions so either pass can yield at a tick boundary.
        internal struct Cursor
        {
            private int _x, _z, _row, _column, _reduced, _size;
            private Vector2D _min, _max, _mean;
            private double _xh, _xx, _zh, _zz;
            private bool _quick, _capture;
            internal Vector3D[] Surface;
            internal GroundFit Fit;
            internal int Low, High, TiltedLow, TiltedHigh;
            internal int Columns => _z;

            internal void Start(ITerrain terrain, Vector2D min, Vector2D max, bool quick, Vector3D[] buffer)
            {
                _min = min;
                _max = max;
                _mean = (min + max) / 2;
                _quick = quick;
                _capture = buffer != null;
                _x = quick ? 3 : Count(max.X - min.X, terrain.SampleStep);
                _z = quick ? 3 : Count(max.Y - min.Y, terrain.SampleStep);
                _size = quick ? 5 : _x * _z;
                Surface = buffer ?? new Vector3D[_size];
                _row = _column = _reduced = 0;
                _xh = _xx = _zh = _zz = 0;
                Low = High = TiltedLow = TiltedHigh = 0;
                Fit = new GroundFit { Low = double.MaxValue, High = double.MinValue,
                    TiltedLow = double.MaxValue, TiltedHigh = double.MinValue };
            }

            internal bool Advance(ITerrain terrain, Vector3D origin, Vector3D right, Vector3D forward,
                Vector3D up, ref int calls, ref int reductions)
            {
                // The grid and quick look are symmetric about the mean, so
                // the two terms in the least-squares fit can be found separately.
                if (_row < _x)
                {
                    int row = _row, column = _column;
                    for (; row < _x; row++, column = 0)
                    {
                        double x = row == _x - 1 ? _max.X : _min.X + (_max.X - _min.X) * row / (_x - 1);
                        for (; column < _z; column++)
                        {
                            if (_quick && (row == 1) != (column == 1)) continue;
                            if (calls <= 0)
                            {
                                _row = row;
                                _column = column;
                                return false;
                            }
                            calls--;
                            // Use the edge itself, without rounding.
                            double z = column == _z - 1 ? _max.Y : _min.Y + (_max.Y - _min.Y) * column / (_z - 1);
                            Vector3D point = terrain.SurfaceAt(origin + x * right - z * forward);
                            double height = Vector3D.Dot(point - origin, up);
                            if (_capture)
                            {
                                if (height < Fit.Low) Low = Fit.Samples;
                                if (height > Fit.High) High = Fit.Samples;
                            }
                            Surface[Fit.Samples++] = point;
                            Fit.Low = Math.Min(Fit.Low, height);
                            Fit.High = Math.Max(Fit.High, height);
                            _xh += (x - _mean.X) * height;
                            _xx += (x - _mean.X) * (x - _mean.X);
                            _zh += (z - _mean.Y) * height;
                            _zz += (z - _mean.Y) * (z - _mean.Y);
                        }
                    }

                    _row = _x;
                    double a = _xx > 0 ? _xh / _xx : 0;
                    double b = _zz > 0 ? _zh / _zz : 0;
                    Fit.Slope = Math.Atan(Math.Sqrt(a * a + b * b)) * 180 / Math.PI;
                    // Piece z runs against forward.
                    Fit.Normal = Vector3D.Normalize(up - a * right + b * forward);
                }

                int count = Math.Min(reductions, _size - _reduced);
                reductions -= count;
                int end = _reduced + count;
                for (int k = _reduced; k < end; k++)
                {
                    double along = Vector3D.Dot(Surface[k] - origin, Fit.Normal);
                    if (_capture)
                    {
                        if (along < Fit.TiltedLow) TiltedLow = k;
                        if (along > Fit.TiltedHigh) TiltedHigh = k;
                    }
                    Fit.TiltedLow = Math.Min(Fit.TiltedLow, along);
                    Fit.TiltedHigh = Math.Max(Fit.TiltedHigh, along);
                }
                _reduced = end;
                return end == _size;
            }
        }
    }
}
