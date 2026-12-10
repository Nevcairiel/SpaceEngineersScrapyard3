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
            int countX = cornersAndCentreOnly ? 3 : Count(max.X - min.X, terrain.SampleStep);
            int countZ = cornersAndCentreOnly ? 3 : Count(max.Y - min.Y, terrain.SampleStep);

            var surface = new Vector3D[cornersAndCentreOnly ? 5 : countX * countZ];
            int samples = 0;
            var fit = new GroundFit { Low = double.MaxValue, High = double.MinValue };

            // The plane h = a*x + b*z + c that fits the heights best. The grid, and the five
            // of the quick look, are symmetric about their middle, so x and z don't mix and
            // each tilt is found on its own: a = sum((x - mx) * h) / sum((x - mx)^2).
            double meanX = (min.X + max.X) / 2;
            double meanZ = (min.Y + max.Y) / 2;
            double xh = 0, xx = 0, zh = 0, zz = 0;
            for (int i = 0; i < countX; i++)
            {
                for (int j = 0; j < countZ; j++)
                {
                    // Of the 3 x 3 of the quick look, the middles of the sides are left out.
                    if (cornersAndCentreOnly && (i == 1) != (j == 1))
                        continue;

                    // The last one is the edge itself, not the edge but for rounding.
                    double x = i == countX - 1 ? max.X : min.X + (max.X - min.X) * i / (countX - 1);
                    double z = j == countZ - 1 ? max.Y : min.Y + (max.Y - min.Y) * j / (countZ - 1);
                    Vector3D point = terrain.SurfaceAt(origin + x * right - z * forward);
                    surface[samples++] = point;

                    double height = Vector3D.Dot(point - origin, up);
                    fit.Low = Math.Min(fit.Low, height);
                    fit.High = Math.Max(fit.High, height);
                    xh += (x - meanX) * height;
                    xx += (x - meanX) * (x - meanX);
                    zh += (z - meanZ) * height;
                    zz += (z - meanZ) * (z - meanZ);
                }
            }
            fit.Samples = samples;

            // A side without length gives no tilt in its direction.
            double a = xx > 0 ? xh / xx : 0;
            double b = zz > 0 ? zh / zz : 0;
            fit.Slope = Math.Atan(Math.Sqrt(a * a + b * b)) * 180 / Math.PI;

            // Piece z runs against forward, so a rise towards +z is a rise towards the back.
            fit.Normal = Vector3D.Normalize(up - a * right + b * forward);
            fit.TiltedLow = double.MaxValue;
            fit.TiltedHigh = double.MinValue;
            for (int k = 0; k < samples; k++)
            {
                double along = Vector3D.Dot(surface[k] - origin, fit.Normal);
                fit.TiltedLow = Math.Min(fit.TiltedLow, along);
                fit.TiltedHigh = Math.Max(fit.TiltedHigh, along);
            }

            return fit;
        }
    }
}
