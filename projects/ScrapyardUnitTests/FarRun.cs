using System;
using System.Collections.Generic;
using System.Globalization;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests
{
    /// <summary>
    /// One calculation run three times: near the world's origin, with every position about
    /// 10,000 km away on each axis, and there once more for each input with that input rounded
    /// to a float. The second run must give what the first did. The third must not: if it did,
    /// the test could not have seen a position go through a float, and it fails.
    /// </summary>
    /// <remarks>
    /// A float has steps of 1 m at that distance but holds every whole metre, so the offset is
    /// uneven. The test gives its positions near the origin to <see cref="At(string, Vector3D)"/>
    /// and hands what comes out to the methods below, which take it back there.
    /// </remarks>
    internal sealed class FarRun
    {
        public static readonly Vector3D Offset = new Vector3D(10000123.37, -10000217.61, 10000089.83);

        private const double Metres = 0.001;
        private const double OfLengthOne = 1e-8;

        // A rounding smaller than this could stay within what the results are compared to.
        private const double LeastRounding = 0.2;

        private enum Kind { Place, Direction, Distance, Exact }

        private struct Result
        {
            public Kind Kind;
            public string What;
            public Vector3D Value;
            public string Text;
        }

        private readonly string _rounded;
        private readonly List<string> _inputs = new List<string>();
        private readonly List<Result> _results = new List<Result>();
        private double _largestRounding;

        private FarRun(Vector3D by, string rounded)
        {
            By = by;
            _rounded = rounded;
        }

        /// <summary>How far this run is from the one near the origin.</summary>
        public Vector3D By { get; }

        /// <summary>Runs the calculation as described above.</summary>
        public static void Check(Action<FarRun> calculate)
        {
            FarRun near = Run(calculate, Vector3D.Zero, null);
            FarRun far = Run(calculate, Offset, null);
            Assert.NotEmpty(near._inputs);
            Assert.NotEmpty(near._results);
            Assert.Equal(near._inputs, far._inputs);
            Assert.Null(near.Difference(far));
            foreach (string input in near._inputs)
            {
                FarRun rounded = Run(calculate, Offset, input);
                Assert.True(near.Difference(rounded) != null, "the results do not show that '" + input + "' was rounded to a float");
            }
        }

        private static FarRun Run(Action<FarRun> calculate, Vector3D by, string rounded)
        {
            var run = new FarRun(by, rounded);
            calculate(run);
            Assert.True(rounded == null || run._largestRounding >= LeastRounding, "a float holds '" + rounded + "' too well");
            return run;
        }

        /// <summary>
        /// Holds a yes or no against a limit 0.1 m on either side of the distance, once with
        /// the other place on each side: which way a rounded one crosses its limit is not known.
        /// </summary>
        /// <param name="answer">Given the side, 1 or -1, and what is added to the distance for the limit.</param>
        public void AtTheLimit(string what, Func<int, double, bool> answer)
        {
            foreach (int side in new[] { 1, -1 })
            {
                foreach (double more in new[] { 0.1, -0.1 })
                    Exact(what + ", side " + side + ", limit " + more, answer(side, more));
            }
        }

        // --- inputs -----------------------------------------------------------------------------

        /// <summary>An input: the position for this run, given near the origin. Several may share a name.</summary>
        public Vector3D At(string input, Vector3D near)
        {
            if (!_inputs.Contains(input))
                _inputs.Add(input);
            Vector3D position = near + By;
            if (input != _rounded)
                return position;

            Vector3D rounded = (Vector3)position;
            _largestRounding = Math.Max(_largestRounding, Vector3D.Distance(rounded, position));
            return rounded;
        }

        /// <summary>An input with axes, of which only the position moves.</summary>
        public MatrixD At(string input, MatrixD near)
        {
            near.Translation = At(input, near.Translation);
            return near;
        }

        // --- results ----------------------------------------------------------------------------

        /// <summary>A position in the world, the same within 1 mm.</summary>
        public void Place(string what, Vector3D position)
        {
            _results.Add(new Result { Kind = Kind.Place, What = what, Value = position - By });
        }

        /// <summary>A vector of length 1, the same within 1e-8.</summary>
        public void Direction(string what, Vector3D direction)
        {
            _results.Add(new Result { Kind = Kind.Direction, What = what, Value = direction });
        }

        /// <summary>A position with its axes.</summary>
        public void Placed(string what, MatrixD world)
        {
            Place(what, world.Translation);
            Direction(what + " forward", world.Forward);
            Direction(what + " up", world.Up);
        }

        /// <summary>A length in metres, the same within 1 mm.</summary>
        public void Distance(string what, double metres)
        {
            _results.Add(new Result { Kind = Kind.Distance, What = what, Value = new Vector3D(metres, 0, 0) });
        }

        /// <summary>A decision, a count, a draw or a text: exactly the same.</summary>
        public void Exact(string what, object value)
        {
            _results.Add(new Result { Kind = Kind.Exact, What = what, Text = Convert.ToString(value, CultureInfo.InvariantCulture) });
        }

        // The first difference, or null.
        private string Difference(FarRun other)
        {
            for (int i = 0; i < _results.Count && i < other._results.Count; i++)
            {
                Result a = _results[i], b = other._results[i];
                string both = a.What + " was " + (a.Text ?? a.Value.ToString()) + " and is " + (b.Text ?? b.Value.ToString());
                if (a.Kind != b.Kind || a.What != b.What)
                    return a.What + " became " + b.What;
                if (a.Kind == Kind.Exact ? a.Text != b.Text : !(Vector3D.Distance(a.Value, b.Value) <= (a.Kind == Kind.Direction ? OfLengthOne : Metres)))
                    return both;
            }

            return _results.Count == other._results.Count ? null : _results.Count + " results became " + other._results.Count;
        }
    }
}
