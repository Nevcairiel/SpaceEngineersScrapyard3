using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using VRageMath;

namespace Scrapyard.Tests
{
    /// <summary>
    /// Positions and directions as lines of text, "label: x y z", held against recorded ones.
    /// The label's first word is the kind of the line and gives its tolerance. It reads no
    /// file and asks the game nothing, so the unit tests can hold it to that.
    /// </summary>
    public sealed class RecordedPositions
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        private readonly StringBuilder _text = new StringBuilder();

        // How far two points of a kind may be apart.
        private readonly Dictionary<string, double> _tolerances;

        /// <summary>The largest distance <see cref="Difference"/> met for each kind.</summary>
        public readonly Dictionary<string, double> Largest = new Dictionary<string, double>();

        public RecordedPositions(Dictionary<string, double> tolerances)
        {
            _tolerances = tolerances;
        }

        public string Text
        {
            get { return _text.ToString(); }
        }

        public void Add(string label, Vector3D at)
        {
            _text.Append(label).Append(": ").Append(at.X.ToString("G17", Invariant)).Append(' ')
                .Append(at.Y.ToString("G17", Invariant)).Append(' ').Append(at.Z.ToString("G17", Invariant)).Append('\n');
        }

        /// <summary>
        /// What is wrong with the lines added, against the recorded text, or null: another
        /// line than recorded, one missing or too many, or the one furthest over its
        /// tolerance. A distance that is no number is over every tolerance.
        /// </summary>
        public string Difference(string recorded)
        {
            Largest.Clear();
            string[] want = recorded.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
            string[] have = Text.TrimEnd('\n').Split('\n');
            string worst = null;
            double most = 0;
            for (int i = 0; i < want.Length || i < have.Length; i++)
            {
                string label = i < have.Length ? Label(have[i]) : "(end)";
                string wanted = i < want.Length ? Label(want[i]) : "(end)";
                if (label != wanted)
                    return "line " + (i + 1).ToString(Invariant) + " is '" + label + "', recorded is '" + wanted + "'";

                double tolerance;
                string kind = label.Split(' ')[0];
                if (!_tolerances.TryGetValue(kind, out tolerance))
                    return "line " + (i + 1).ToString(Invariant) + " is of no known kind: '" + label + "'";

                double off = Vector3D.Distance(Point(have[i]), Point(want[i]));
                double before;
                if (!Largest.TryGetValue(kind, out before) || !(off <= before))
                    Largest[kind] = off;

                // Written so that NaN is over too.
                double over = off / tolerance;
                if (!(over <= 1) && !(over <= most))
                {
                    most = over;
                    worst = label + " is " + off.ToString("G4", Invariant) + " off, at most " + tolerance.ToString("G4", Invariant) + " is allowed";
                }
            }

            return worst;
        }

        private static string Label(string line)
        {
            int colon = line.LastIndexOf(": ", StringComparison.Ordinal);
            return colon < 0 ? line : line.Substring(0, colon);
        }

        private static Vector3D Point(string line)
        {
            string[] parts = line.Substring(line.LastIndexOf(": ", StringComparison.Ordinal) + 2).Split(' ');
            return new Vector3D(double.Parse(parts[0], Invariant), double.Parse(parts[1], Invariant), double.Parse(parts[2], Invariant));
        }
    }
}
