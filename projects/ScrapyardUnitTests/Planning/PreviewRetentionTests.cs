using System.Reflection;
using Scrapyard.Engine.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Planning
{
    public class PreviewRetentionTests
    {
        // Inspect both references directly. A GC timing test could pass
        // merely because the preview itself was collected.
        private static object Read(object source, string name)
        {
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            return source.GetType().GetField(name, fields).GetValue(source);
        }

        private static object Surface(StandingPreview preview)
        {
            return Read(Read(Read(preview, "_traversal"), "_samples"), "Surface");
        }

        [Fact]
        public void ReleasesScratchArrayWhenDone()
        {
            var terrain = new FlatTerrain();
            var preview = new StandingPreview(terrain, new MapFrame(terrain, Vector3D.Zero),
                PlanBuilder.Box(1570, 1, 1580).Build(), 0);
            int budget = 3, reductions = 100000;
            Assert.False(preview.Advance(ref budget, ref reductions));
            Assert.Equal(99855, ((Vector3D[])Surface(preview)).Length);
            Assert.Same(Read(preview, "_buffer"), Surface(preview));

            budget = 100000;
            Assert.True(preview.Advance(ref budget, ref reductions));
            Assert.Equal(64, preview.Trace.Count);
            Assert.Null(Read(preview, "_buffer"));
            Assert.Null(Surface(preview));
        }
    }
}
