using Scrapyard.Engine.Commands;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Commands
{
    public class SpawnPlaceTests
    {
        // 6 m to the left, 30 to the right, 8 to the back, 40 to the front: it reaches 50 m from its pivot.
        private static readonly BoundingBox Box = new BoundingBox(new Vector3(-6, 0, -40), new Vector3(30, 12, 8));

        [Fact]
        public void TheReachIsToTheFarthestCornerSeenFromAbove()
        {
            Assert.Equal(50, SpawnPlace.Reach(Box), 9);
            Assert.Equal(5, SpawnPlace.Reach(new BoundingBox(new Vector3(-3, -100, -4), new Vector3(1, 100, 2))), 9);
        }

        [Fact]
        public void TheSiteIsAheadByTheReachAndTheClearGround()
        {
            var position = new Vector3D(1000, 2000, 3000);

            Vector3D site = SpawnPlace.Ahead(position, Vector3D.Forward, Vector3D.Up, Box);

            Assert.Equal(60, Vector3D.Distance(site, position), 9);
            Assert.True(Vector3D.Distance(site, position + Vector3D.Forward * 60) < 1e-9);
        }

        [Fact]
        public void LookingUpOrDownASlopeStillPutsItLevelAhead()
        {
            Vector3D up = Vector3D.Normalize(new Vector3D(0.2, 1, -0.1));
            Vector3D facing = Vector3D.Normalize(new Vector3D(1, 0.9, 0.3));

            Vector3D offset = SpawnPlace.Ahead(Vector3D.Zero, facing, up, Box);

            Assert.Equal(0, Vector3D.Dot(offset, up), 9);
            Assert.Equal(60, offset.Length(), 9);
            Assert.True(Vector3D.Dot(offset, facing) > 0);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(-1)]
        public void LookingStraightUpOrDownGivesSomeLevelDirection(double sign)
        {
            Vector3D up = Vector3D.Normalize(new Vector3D(0.3, -0.5, 0.8));

            Vector3D offset = SpawnPlace.Ahead(Vector3D.Zero, up * sign, up, Box);

            Assert.Equal(0, Vector3D.Dot(offset, up), 9);
            Assert.Equal(60, offset.Length(), 9);
        }

        [Fact]
        public void AFacingOfNothingGivesSomeLevelDirection()
        {
            Vector3D offset = SpawnPlace.Ahead(Vector3D.Zero, Vector3D.Zero, Vector3D.Up, Box);

            Assert.Equal(0, offset.Y, 9);
            Assert.Equal(60, offset.Length(), 9);
        }
    }
}
