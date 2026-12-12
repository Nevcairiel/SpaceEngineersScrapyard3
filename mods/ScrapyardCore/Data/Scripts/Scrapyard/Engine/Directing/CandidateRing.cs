using System;
using VRageMath;

namespace Scrapyard.Engine.Directing
{
    /// <summary>Where the director looks for a site around a player.</summary>
    public static class CandidateRing
    {
        /// <summary>
        /// A candidate centre in the ring around the player. The point lies at the planet's
        /// average radius from its centre, whatever the player's height. On a real planet that
        /// is often a kilometre or two under the ground, so whoever measures a straight
        /// distance to it has to take it to the ground first. The distances are along the
        /// surface at that radius, from the point under the player.
        /// <para>
        /// Three numbers are drawn on every call, in this order: two for the direction, one
        /// for the distance. The direction is the heading turned by π·(u + v − 1): any
        /// direction can come, ahead is the most likely, straight behind the least. Only the
        /// part of <paramref name="heading"/> that is level at the player counts; with less
        /// than 1e-6 of it left, or one that is no finite number, there is no heading, and the
        /// turn is π·(2u − 1) from a fixed level direction, so the directions are even (v is
        /// drawn all the same). The distance is even by area on the ball between
        /// <paramref name="nearest"/> and <paramref name="farthest"/>, each taken to no more
        /// than half the circumference.
        /// </para>
        /// <para>
        /// It never throws, but some input gives a point that means nothing. A radius of 0
        /// gives the planet's centre, or no number when a distance is 0. A radius below 0
        /// gives the point that far from the centre on the side opposite the player. A player
        /// at the planet's centre; a player, a planet's centre, a radius or a distance that is
        /// not a number; or an infinite radius: a point that is no finite number. A heading
        /// that is no finite number is no heading, and an infinite distance is taken to half
        /// the circumference; both give a point in the ring. The caller must not use a
        /// candidate on a planet whose radius is not above 0, nor a point that is no finite
        /// number.
        /// </para>
        /// </summary>
        public static Vector3D Centre(Vector3D player, Vector3D planetCentre, double planetRadius, Vector3D heading, double nearest, double farthest, Random random)
        {
            double u = random.NextDouble();
            double v = random.NextDouble();
            double w = random.NextDouble();

            Vector3D up = Vector3D.Normalize(player - planetCentre);

            Vector3D ahead = heading - up * heading.Dot(up);
            double length = ahead.Length();
            double turn;
            if (length >= 1e-6 && !double.IsInfinity(length))
            {
                ahead /= length;
                turn = Math.PI * (u + v - 1);
            }
            else
            {
                ahead = Vector3D.Normalize(Vector3D.CalculatePerpendicularVector(up));
                turn = Math.PI * (2 * u - 1);
            }

            Vector3D direction = ahead * Math.Cos(turn) + Vector3D.Cross(up, ahead) * Math.Sin(turn);

            // Even by area on the ball: the cosine of the angle from the player is even
            // between those of the two distances.
            double near = Math.Cos(Clamp(nearest / planetRadius));
            double far = Math.Cos(Clamp(farthest / planetRadius));
            double cos = Math.Max(-1, Math.Min(1, near + w * (far - near)));
            double sin = Math.Sqrt(1 - cos * cos);

            return planetCentre + planetRadius * (up * cos + direction * sin);
        }

        // An angle from the player taken to between 0 and half the circumference.
        private static double Clamp(double angle)
        {
            return Math.Max(0, Math.Min(Math.PI, angle));
        }
    }
}
