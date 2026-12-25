using System.Collections.Generic;
using Scrapyard.Engine.Planning;
using VRageMath;

namespace Scrapyard.Tests.Content
{
    /// <summary>How the pieces of one line of a plan stand to each other.</summary>
    public sealed class LineJoins
    {
        public LineJoins(string slotRef, int parent)
        {
            Ref = slotRef;
            Parent = parent;
        }

        /// <summary>What the line's slot names, as a key.</summary>
        public string Ref { get; private set; }

        /// <summary>The index of the piece the line belongs to, -1 for the anchor's own line.</summary>
        public int Parent { get; private set; }

        /// <summary>The pieces that have a place.</summary>
        public int Pieces { get; set; }

        /// <summary>
        /// For each two pieces that follow each other how far the later stands over the
        /// earlier, and the open ground between them. A line that starts at an offset begins
        /// with the join to its parent.
        /// </summary>
        public List<double> Steps { get; } = new List<double>();
        public List<double> Holes { get; } = new List<double>();

        /// <summary>The lines of a plan, in the order they were placed.</summary>
        public static List<LineJoins> Of(ClusterPlan plan)
        {
            var lines = new List<LineJoins>();
            var byFirst = new Dictionary<int, LineJoins>();
            var last = new Dictionary<int, PlannedPiece>();
            foreach (PlannedPiece piece in plan.Pieces)
            {
                if (piece.Line < 0)
                    continue;

                LineJoins line;
                if (!byFirst.TryGetValue(piece.Line, out line))
                {
                    line = new LineJoins(piece.Slot.Ref, piece.Parent);
                    byFirst.Add(piece.Line, line);
                    lines.Add(line);
                    if (piece.LineByOffset)
                        line.Join(plan.Pieces[piece.Parent], piece);
                }
                else
                {
                    line.Join(last[piece.Line], piece);
                }

                line.Pieces++;
                last[piece.Line] = piece;
            }

            return lines;
        }

        private void Join(PlannedPiece earlier, PlannedPiece later)
        {
            // Along the mean of their ups, the curve of the planet between them is no step.
            Vector3D up = Vector3D.Normalize(earlier.World.Up + later.World.Up);
            Steps.Add(Vector3D.Dot(later.World.Translation - earlier.World.Translation, up));
            Holes.Add(MapRect.Gap(earlier.Footprint, later.Footprint));
        }
    }
}
