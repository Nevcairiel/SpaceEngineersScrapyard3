using System;
using VRageMath;
using Xunit;
using Xunit.Sdk;

namespace Scrapyard.UnitTests
{
    public class FarRunTests
    {
        // Other fractions of a metre, or rounding both would cancel out in the distance.
        private static readonly Vector3D A = new Vector3D(3, 4, 0), B = new Vector3D(30.5, 40.25, 0);

        [Fact]
        public void ACalculationInDoublesPasses()
        {
            FarRun.Check(run => run.Distance("distance", Vector3D.Distance(run.At("a", A), run.At("b", B))));
        }

        [Fact]
        public void APositionThatGoesThroughAFloatFails()
        {
            Refused("distance was", run => run.Distance("distance", Vector3D.Distance((Vector3)run.At("a", A), run.At("b", B))));
        }

        [Fact]
        public void AnotherResultFarOutFails()
        {
            Refused("up was", run => run.Direction("up", new Vector3D(Far(run) ? 1e-7 : 0, 1, 0)));
            Refused("distance was", run => run.Distance("distance", Far(run) ? double.NaN : 1));
            Refused("text was", run => run.Exact("text", Far(run)));
            Refused("one became other", run => run.Exact(Far(run) ? "other" : "one", 1));
            Refused("same became same", run =>
            {
                if (Far(run)) run.Distance("same", 1);
                else run.Place("same", new Vector3D(1, 0, 0));
            });
            Refused("2 results became 3", run =>
            {
                run.Exact("text", 1);
                if (Far(run)) run.Exact("text", 1);
            });
        }

        [Fact]
        public void OtherInputsFarOutFail()
        {
            Refused("Assert.Equal", run => run.Place("a", run.At(Far(run) ? "b" : "a", A)));
        }

        [Fact]
        public void ARunWithoutInputsOrResultsFails()
        {
            Assert.Throws<NotEmptyException>(() => FarRun.Check(run => run.Exact("text", 1)));
            Assert.Throws<NotEmptyException>(() => FarRun.Check(run => run.At("a", A)));
        }

        private static bool Far(FarRun run) => run.By != Vector3D.Zero;

        // The calculation has an input that shows its rounding, so only the reason given is left.
        private static void Refused(string why, Action<FarRun> calculate)
        {
            var e = Assert.ThrowsAny<XunitException>(() => FarRun.Check(run =>
            {
                run.Place("input", run.At("input", A));
                calculate(run);
            }));
            Assert.Contains(why, e.Message);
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
