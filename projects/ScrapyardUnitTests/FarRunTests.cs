using VRageMath;
using Xunit;
using Xunit.Sdk;

namespace Scrapyard.UnitTests
{
    public class FarRunTests
    {
        private static readonly Vector3D A = new Vector3D(3, 4, 0), B = new Vector3D(30, 40, 0);

        [Fact]
        public void ACalculationInDoublesPasses()
        {
            FarRun.Check(run => run.Distance("distance", Vector3D.Distance(run.At("a", A), run.At("b", B))));
        }

        [Fact]
        public void APositionThatGoesThroughAFloatFails()
        {
            Assert.ThrowsAny<XunitException>(() => FarRun.Check(run =>
                run.Distance("distance", Vector3D.Distance((Vector3)run.At("a", A), run.At("b", B)))));
        }

        [Fact]
        public void ResultsThatDoNotShowARoundingFail()
        {
            var e = Assert.ThrowsAny<XunitException>(() => FarRun.Check(run =>
                run.Exact("near", Vector3D.Distance(run.At("a", A), run.At("b", B)) < 1000)));
            Assert.Contains("'a' was rounded", e.Message);
        }

        [Fact]
        public void AnInputThatAFloatHoldsTooWellFails()
        {
            // Whole metres after the shift.
            Vector3D held = new Vector3D(1000, 1000, 1000) - new Vector3D(0.37, -0.61, 0.83);
            var e = Assert.ThrowsAny<XunitException>(() => FarRun.Check(run => run.Place("same", run.At("a", held))));
            Assert.Contains("too well", e.Message);
        }
    }
}
