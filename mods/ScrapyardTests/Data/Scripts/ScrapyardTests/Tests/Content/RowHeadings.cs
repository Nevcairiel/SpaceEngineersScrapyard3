using System;

namespace Scrapyard.Tests.Content
{
    /// <summary>
    /// A plan turns its anchor to a heading drawn from its plan seed. For pieces that are all
    /// to look the same way this gives the seed whose first draw is the heading wanted.
    /// </summary>
    public static class RowHeadings
    {
        // The first draws of so many seeds lie closer together than half a degree.
        private const int Seeds = 4000;

        private const double Off = 0.5 * Math.PI / 180;

        private static double[] _drawn;

        public static int SeedFor(double heading)
        {
            if (_drawn == null)
            {
                _drawn = new double[Seeds];
                for (int seed = 0; seed < Seeds; seed++)
                    _drawn[seed] = 2 * Math.PI * new Random(seed).NextDouble();
            }

            int best = 0;
            for (int seed = 1; seed < Seeds; seed++)
            {
                if (Between(heading, _drawn[seed]) < Between(heading, _drawn[best]))
                    best = seed;
            }

            return best;
        }

        /// <summary>Whether two headings differ by no more than half a degree.</summary>
        public static bool Near(double a, double b)
        {
            return Between(a, b) <= Off;
        }

        private static double Between(double a, double b)
        {
            double apart = Math.Abs(a - b) % (2 * Math.PI);
            return Math.Min(apart, 2 * Math.PI - apart);
        }
    }
}
