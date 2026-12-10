using System;
using VRageMath;

namespace Scrapyard.Engine.Planning
{
    /// <summary>
    /// A rectangle on the map, turned to a heading: the ground a piece covers, seen from above.
    /// </summary>
    public struct MapRect
    {
        /// <summary>
        /// How deep two rectangles may reach into each other and still count as touching, and
        /// how much a gap may fall short of what is asked (<see cref="KeepsGap"/>).
        /// </summary>
        public const double Tolerance = 0.001;

        public readonly Vector2D Centre;

        /// <summary>Half its size: X along its right, Y along its forward. Never negative.</summary>
        public readonly Vector2D Half;

        public readonly double Heading;

        public MapRect(Vector2D centre, Vector2D half, double heading)
        {
            Centre = centre;
            Half = half;
            Heading = heading;
        }

        /// <summary>One of the four corners, 0 to 3, going round.</summary>
        public Vector2D Corner(int index)
        {
            double x = index == 0 || index == 3 ? -Half.X : Half.X;
            double y = index < 2 ? -Half.Y : Half.Y;
            return Centre + Headings.Turn(new Vector2D(x, y), Heading);
        }

        /// <summary>
        /// The open ground between two rectangles, edge to edge; 0 when they overlap. Two that
        /// touch can give a few 1e-13 instead of 0, so ask <see cref="Overlap"/> or
        /// <see cref="KeepsGap"/> rather than comparing with 0.
        /// </summary>
        public static double Gap(MapRect a, MapRect b)
        {
            if (Separation(a, b) <= 0)
                return 0;

            // Apart, the two are closest where a corner of one faces an edge of the other.
            double smallest = double.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                Vector2D cornerOfA = a.Corner(i);
                Vector2D cornerOfB = b.Corner(i);
                for (int j = 0; j < 4; j++)
                {
                    smallest = Math.Min(smallest, DistanceToEdge(cornerOfA, b.Corner(j), b.Corner((j + 1) % 4)));
                    smallest = Math.Min(smallest, DistanceToEdge(cornerOfB, a.Corner(j), a.Corner((j + 1) % 4)));
                }
            }
            return smallest;
        }

        /// <summary>Whether two rectangles reach into each other by more than <see cref="Tolerance"/>.</summary>
        public static bool Overlap(MapRect a, MapRect b)
        {
            return Separation(a, b) < -Tolerance;
        }

        /// <summary>
        /// Whether two rectangles don't overlap and have the gap asked for between them, both
        /// within <see cref="Tolerance"/>. A gap of 0 lets them touch.
        /// </summary>
        public static bool KeepsGap(MapRect a, MapRect b, double gap)
        {
            return !Overlap(a, b) && Gap(a, b) >= gap - Tolerance;
        }

        /// <summary>How far the farthest corner lies from a point, measured along a unit direction.</summary>
        public double Extent(Vector2D from, Vector2D direction)
        {
            return Vector2D.Dot(Centre - from, direction) + Radius(direction);
        }

        /// <summary>The distance from a point to the farthest corner.</summary>
        public double Reach(Vector2D from)
        {
            double farthest = 0;
            for (int i = 0; i < 4; i++)
                farthest = Math.Max(farthest, Vector2D.Distance(from, Corner(i)));
            return farthest;
        }

        /// <summary>
        /// The widest strip of ground that parts the two along one of their four edge
        /// directions. Above 0 they are apart, though the gap itself can be wider (corner to
        /// corner). Below 0 it is exactly how deep they reach into each other: the smallest
        /// move that parts two rectangles is always across an edge of one of them.
        /// So <see cref="Overlap"/> is exact, not a cautious estimate.
        /// </summary>
        private static double Separation(MapRect a, MapRect b)
        {
            Vector2D between = b.Centre - a.Centre;
            double widest = double.MinValue;
            for (int i = 0; i < 4; i++)
            {
                double heading = (i < 2 ? a.Heading : b.Heading) + (i % 2) * Math.PI / 2;
                Vector2D axis = Headings.Direction(heading);
                widest = Math.Max(widest, Math.Abs(Vector2D.Dot(between, axis)) - a.Radius(axis) - b.Radius(axis));
            }
            return widest;
        }

        /// <summary>How far the rectangle reaches from its centre along a unit direction.</summary>
        private double Radius(Vector2D direction)
        {
            Vector2D right = Headings.Turn(new Vector2D(1, 0), Heading);
            Vector2D back = Headings.Turn(new Vector2D(0, 1), Heading);
            return Half.X * Math.Abs(Vector2D.Dot(right, direction)) + Half.Y * Math.Abs(Vector2D.Dot(back, direction));
        }

        private static double DistanceToEdge(Vector2D point, Vector2D start, Vector2D end)
        {
            Vector2D edge = end - start;
            double lengthSquared = Vector2D.Dot(edge, edge);
            double along = lengthSquared > 0 ? Vector2D.Dot(point - start, edge) / lengthSquared : 0;
            along = Math.Max(0, Math.Min(1, along));
            return Vector2D.Distance(point, start + edge * along);
        }
    }
}
