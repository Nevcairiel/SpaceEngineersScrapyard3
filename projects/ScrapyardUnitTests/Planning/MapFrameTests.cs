using Scrapyard.Engine.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Planning
{
    public class MapFrameTests
    {
        private static void Same(Vector3D expected, Vector3D actual)
        {
            Assert.True(Vector3D.Distance(expected, actual) < 1e-9, "expected " + expected + ", got " + actual);
        }

        [Fact]
        public void OnASphereTheOriginLiesOnTheSurfaceUnderTheSite()
        {
            var centre = new Vector3D(2000, -500, 300);
            var terrain = new SphereTerrain(centre, 1000);
            Vector3D out37 = Vector3D.Normalize(new Vector3D(3, 7, -2));

            var frame = new MapFrame(terrain, centre + out37 * 1500);

            Same(centre + out37 * 1000, frame.Origin);
            Same(out37, frame.Up);
            Assert.Equal(1, terrain.Calls);
        }

        [Fact]
        public void RightUpAndBackwardAreARightHandedSet()
        {
            var terrain = new SphereTerrain(Vector3D.Zero, 1000);

            var frame = new MapFrame(terrain, new Vector3D(300, -800, 650));

            Assert.Equal(1, frame.Right.Length(), 12);
            Assert.Equal(1, frame.Forward.Length(), 12);
            Assert.Equal(0, Vector3D.Dot(frame.Right, frame.Up), 12);
            Assert.Equal(0, Vector3D.Dot(frame.Forward, frame.Up), 12);
            Same(-frame.Forward, Vector3D.Cross(frame.Right, frame.Up));
        }

        [Fact]
        public void OnLevelGroundTheFrameIsTheGamesOwnChoiceForUp()
        {
            var frame = new MapFrame(new FlatTerrain(12), new Vector3D(40, 300, -70));

            Same(new Vector3D(40, 12, -70), frame.Origin);
            Same(Vector3D.Up, frame.Up);
            Same(new Vector3D(-1, 0, 0), frame.Forward);
            Same(new Vector3D(0, 0, -1), frame.Right);
        }

        [Fact]
        public void TheSameSiteGivesTheSameFrame()
        {
            var terrain = new SphereTerrain(Vector3D.Zero, 1000);
            var site = new Vector3D(300, -800, 650);

            var one = new MapFrame(terrain, site);
            var two = new MapFrame(terrain, site);

            Assert.Equal(one.Origin, two.Origin);
            Assert.Equal(one.Forward, two.Forward);
            Assert.Equal(one.Right, two.Right);
        }

        [Fact]
        public void AMapPointGoesRightAndBackFromTheOrigin()
        {
            var frame = new MapFrame(new FlatTerrain(), new Vector3D(40, 0, -70));

            Same(frame.Origin + 3 * frame.Right - 5 * frame.Forward, frame.ToWorld(new Vector2D(3, 5)));
        }

        [Fact]
        public void HeadingsBecomeWorldDirections()
        {
            var frame = new MapFrame(new SphereTerrain(Vector3D.Zero, 1000), new Vector3D(300, 800, 650));

            Same(frame.Forward, frame.DirectionToWorld(0));
            Same(frame.Right, frame.DirectionToWorld(Headings.FromDegrees(90)));
            Same(-frame.Forward, frame.DirectionToWorld(Headings.FromDegrees(180)));

            // The same as the map direction taken to the world.
            double heading = Headings.FromDegrees(37);
            Same(frame.ToWorld(Headings.Direction(heading)) - frame.Origin, frame.DirectionToWorld(heading));
        }
    }
}
