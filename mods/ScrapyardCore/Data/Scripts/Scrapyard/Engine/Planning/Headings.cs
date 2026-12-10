using System;
using VRageMath;

namespace Scrapyard.Engine.Planning
{
    /// <summary>
    /// Angles on the map. The map is the ground at a site seen from above: X to the right, Y
    /// backwards, as x and z of a piece frame. A heading is an angle in radians, clockwise seen
    /// from above; heading 0 looks along the map's forward (0, -1), a quarter turn along its
    /// right (1, 0).
    /// </summary>
    /// <remarks>
    /// All of it is done in double from Math.PI. The game's MathHelper.Pi and TwoPi are
    /// float and would put float error into every planned position; its double helpers
    /// (MathHelper.ToRadians(double), MathHelperD) multiply in another order than
    /// <see cref="FromDegrees"/> and would move every recorded plan in its last digits. An
    /// angle from a content file is a float to begin with and keeps that rounding.
    /// </remarks>
    public static class Headings
    {
        /// <summary>The unit direction a heading looks along.</summary>
        public static Vector2D Direction(double heading)
        {
            return new Vector2D(Math.Sin(heading), -Math.Cos(heading));
        }

        /// <summary>
        /// The heading that looks along a direction, from 0 up to but not including a full turn.
        /// A direction of length 0 has no heading; the caller must not ask for one.
        /// </summary>
        public static double Of(Vector2D direction)
        {
            double heading = Math.Atan2(direction.X, -direction.Y);
            if (heading < 0)
                heading += 2 * Math.PI;

            // A tiny negative angle plus a full turn rounds to the full turn itself, and
            // atan2 can give a negative zero, which would print as "-0".
            return heading >= 2 * Math.PI || heading == 0 ? 0 : heading;
        }

        /// <summary>
        /// A point given by x and z in the frame of a piece with this heading, as an offset on
        /// the map from the piece's pivot.
        /// </summary>
        public static Vector2D Turn(Vector2D pieceXZ, double heading)
        {
            double sin = Math.Sin(heading);
            double cos = Math.Cos(heading);
            return new Vector2D(pieceXZ.X * cos - pieceXZ.Y * sin, pieceXZ.X * sin + pieceXZ.Y * cos);
        }

        /// <summary>An angle from a content file, in degrees, as a heading.</summary>
        public static double FromDegrees(float degrees)
        {
            return degrees * Math.PI / 180;
        }
    }
}
