using VRageMath;

namespace Scrapyard.UnitTests
{
    /// <summary>The game's projection for tests: a camera that looks along -Z, x and y from -1 to 1 on the screen.</summary>
    internal static class FarCamera
    {
        public static Vector3D Project(Vector3D eye, Vector3D point)
        {
            Vector3D seen = point - eye;
            return new Vector3D(seen.X / -seen.Z / 1.7, seen.Y / -seen.Z / 0.7, 0.5);
        }
    }
}
