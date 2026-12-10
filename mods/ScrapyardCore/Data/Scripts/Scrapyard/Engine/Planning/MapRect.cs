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

        // Where its right and its back point on the map. Kept, since gaps are asked for
        // many times for every spot tried and a sine is slow.
        private readonly Vector2D _right, _back;

        public MapRect(Vector2D centre, Vector2D half, double heading)
        {
            Centre = centre;
            Half = half;
            Heading = heading;
            _right = Headings.Turn(new Vector2D(1, 0), heading);
            _back = Headings.Turn(new Vector2D(0, 1), heading);
        }

        private MapRect(Vector2D centre, MapRect like)
        {
            Centre = centre;
            Half = like.Half;
            Heading = like.Heading;
            _right = like._right;
            _back = like._back;
        }

        /// <summary>
        /// The rectangle that reaches from <paramref name="min"/> to <paramref name="max"/>
        /// in the frame of something that has its pivot at a spot and looks along a heading.
        /// </summary>
        public static MapRect Around(Vector2D pivot, Vector2D min, Vector2D max, double heading)
        {
            return new MapRect(pivot + Headings.Turn((min + max) / 2, heading), (max - min) / 2, heading);
        }

        /// <summary>The same rectangle somewhere else, without working out its directions again.</summary>
        public MapRect Moved(Vector2D by)
        {
            return new MapRect(Centre + by, this);
        }

        /// <summary>One of the four corners, 0 to 3, going round.</summary>
        public Vector2D Corner(int index)
        {
            double x = index == 0 || index == 3 ? -Half.X : Half.X;
            double y = index < 2 ? -Half.Y : Half.Y;
            return Centre + _right * x + _back * y;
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
            Vector2D a0 = a.Corner(0), a1 = a.Corner(1), a2 = a.Corner(2), a3 = a.Corner(3);
            Vector2D b0 = b.Corner(0), b1 = b.Corner(1), b2 = b.Corner(2), b3 = b.Corner(3);
            return Math.Min(
                Math.Min(Math.Min(ToEdges(a0, b0, b1, b2, b3), ToEdges(a1, b0, b1, b2, b3)), Math.Min(ToEdges(a2, b0, b1, b2, b3), ToEdges(a3, b0, b1, b2, b3))),
                Math.Min(Math.Min(ToEdges(b0, a0, a1, a2, a3), ToEdges(b1, a0, a1, a2, a3)), Math.Min(ToEdges(b2, a0, a1, a2, a3), ToEdges(b3, a0, a1, a2, a3))));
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
                Vector2D axis = i == 0 ? a._right : i == 1 ? a._back : i == 2 ? b._right : b._back;
                widest = Math.Max(widest, Math.Abs(Vector2D.Dot(between, axis)) - a.Radius(axis) - b.Radius(axis));
            }
            return widest;
        }

        /// <summary>How far the rectangle reaches from its centre along a unit direction.</summary>
        private double Radius(Vector2D direction)
        {
            return Half.X * Math.Abs(Vector2D.Dot(_right, direction)) + Half.Y * Math.Abs(Vector2D.Dot(_back, direction));
        }

        // From a point to the nearest of the four edges of a rectangle, given by its corners going round.
        private static double ToEdges(Vector2D point, Vector2D c0, Vector2D c1, Vector2D c2, Vector2D c3)
        {
            return Math.Min(Math.Min(DistanceToEdge(point, c0, c1), DistanceToEdge(point, c1, c2)), Math.Min(DistanceToEdge(point, c2, c3), DistanceToEdge(point, c3, c0)));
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
