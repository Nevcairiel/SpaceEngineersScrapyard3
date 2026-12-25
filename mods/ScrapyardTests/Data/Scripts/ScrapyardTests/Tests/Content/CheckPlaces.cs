using System;
using VRageMath;

namespace Scrapyard.Tests.Content
{
    /// <summary>
    /// The places a content check tries its structures at: spread evenly over the planet, and
    /// the same ones in every run.
    /// </summary>
    public struct CheckPlace
    {
        /// <summary>From the planet's centre, of length 1.</summary>
        public Vector3D Direction;

        /// <summary>In degrees, from 0 up to but not including 360.</summary>
        public double Heading;
    }

    public static class CheckPlaces
    {
        public const int Count = 200;

        /// <summary>
        /// Where a world for someone to look at is built: savannah near the equator of an
        /// EarthLike. For 8 km along the map's forward and 1 km to its right the ground is
        /// even, 4° on average, and nearly without trees. Not one of the numbered places.
        /// </summary>
        public static readonly CheckPlace Savannah = new CheckPlace { Direction = Vector3D.Normalize(new Vector3D(0.04294, 0.00446, 0.99907)) };

        // The golden angle. Each place is that much further around the planet than the one
        // before it, and one equal step lower, so none comes to lie near another.
        private const double Turn = 137.50776;

        /// <summary>Place <paramref name="i"/>, counted from 0, <paramref name="of"/> so many.</summary>
        public static CheckPlace At(int i, int of)
        {
            double turned = i * Turn % 360;
            double longitude = turned * Math.PI / 180;
            double y = 1 - 2 * (i + 0.5) / of;
            double across = Math.Sqrt(1 - y * y);
            return new CheckPlace
            {
                Direction = new Vector3D(across * Math.Cos(longitude), y, across * Math.Sin(longitude)),
                Heading = turned,
            };
        }
    }
}
