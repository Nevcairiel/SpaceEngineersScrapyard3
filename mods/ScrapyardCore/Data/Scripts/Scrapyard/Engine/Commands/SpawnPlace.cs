using System;
using VRageMath;

namespace Scrapyard.Engine.Commands
{
    /// <summary>Where a command without a place puts its cluster: ahead of the one who gave it.</summary>
    public static class SpawnPlace
    {
        /// <summary>How much ground stays free between the one who gave the command and the anchor, in metres.</summary>
        public const double Clear = 10;

        /// <summary>Under this length, a facing seen from above gives no direction.</summary>
        private const double NoDirection = 0.1;

        /// <summary>
        /// The site for an anchor with this box, the way <paramref name="facing"/> points
        /// along the ground, so far that the anchor stays <see cref="Clear"/> away from
        /// <paramref name="position"/> whichever way it is turned. Someone who looks
        /// straight up or down gets it in some level direction.
        /// </summary>
        /// <param name="up">Away from the planet at the position; of length 1.</param>
        /// <param name="anchorBox">The anchor's box in its piece frame, whose origin is the pivot the site is for.</param>
        public static Vector3D Ahead(Vector3D position, Vector3D facing, Vector3D up, BoundingBox anchorBox)
        {
            Vector3D level = facing - up * Vector3D.Dot(facing, up);
            if (!(level.Length() >= NoDirection))
                level = Vector3D.CalculatePerpendicularVector(up);

            return position + Vector3D.Normalize(level) * (Reach(anchorBox) + Clear);
        }

        /// <summary>How far the box reaches from its pivot, seen from above.</summary>
        public static double Reach(BoundingBox box)
        {
            double x = Math.Max(Math.Abs(box.Min.X), Math.Abs(box.Max.X)), z = Math.Max(Math.Abs(box.Min.Z), Math.Abs(box.Max.Z));
            return Math.Sqrt(x * x + z * z);
        }
    }
}
