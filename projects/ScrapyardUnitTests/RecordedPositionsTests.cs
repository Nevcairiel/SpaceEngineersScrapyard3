using System.Collections.Generic;
using Scrapyard.Tests;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests
{
    public class RecordedPositionsTests
    {
        private static RecordedPositions Of(params Vector3D[] points)
        {
            var positions = new RecordedPositions(new Dictionary<string, double> { { "up", 1e-9 }, { "ground", 0.02 } });
            for (int i = 0; i < points.Length; i++)
                positions.Add((i % 2 == 0 ? "ground " : "up ") + i, points[i]);
            return positions;
        }

        private static readonly Vector3D Ground = new Vector3D(-41234.567890123, 1.5, 30000.125), Up = new Vector3D(0.6, 0, 0.8);

        [Fact]
        public void TheSamePositionsHaveNoDifferenceWhateverTheLineEnds()
        {
            string recorded = Of(Ground, Up).Text;
            Assert.Null(Of(Ground, Up).Difference(recorded));
            Assert.Null(Of(Ground, Up).Difference(recorded.Replace("\n", "\r\n")));
            Assert.Null(Of(Ground, Up).Difference(recorded.TrimEnd('\n')));
        }

        [Fact]
        public void EachKindHasItsOwnTolerance()
        {
            string recorded = Of(Ground, Up).Text;
            var shift = new Vector3D(0.019, 0, 0);
            RecordedPositions within = Of(Ground + shift, Up);
            Assert.Null(within.Difference(recorded));
            Assert.Equal(0.019, within.Largest["ground"], 6);
            Assert.Equal(0, within.Largest["up"]);

            Assert.StartsWith("ground 0 is 0.021 off", Of(Ground + new Vector3D(0.021, 0, 0), Up).Difference(recorded));
            Assert.StartsWith("up 1 is ", Of(Ground, Up + new Vector3D(2e-9, 0, 0)).Difference(recorded));
        }

        [Fact]
        public void TheOneFurthestOverItsToleranceIsNamed()
        {
            string recorded = Of(Ground, Up, Ground).Text;
            Assert.StartsWith("ground 2 is ", Of(Ground + new Vector3D(0.03, 0, 0), Up, Ground + new Vector3D(0.5, 0, 0)).Difference(recorded));
            Assert.StartsWith("ground 0 is ", Of(Ground + new Vector3D(0.5, 0, 0), Up, Ground + new Vector3D(0.03, 0, 0)).Difference(recorded));
        }

        [Fact]
        public void APositionThatIsNoNumberIsADifference()
        {
            Assert.StartsWith("ground 0 is ", Of(new Vector3D(double.NaN, 0, 0), Up).Difference(Of(Ground, Up).Text));
        }

        [Fact]
        public void AnotherLineOneMissingAndOneTooManyAreDifferences()
        {
            string recorded = Of(Ground, Up).Text;
            Assert.Equal("line 2 is '(end)', recorded is 'up 1'", Of(Ground).Difference(recorded));
            Assert.Equal("line 3 is 'ground 2', recorded is '(end)'", Of(Ground, Up, Ground).Difference(recorded));
            Assert.Equal("line 1 is 'ground 0', recorded is 'ground 7'", Of(Ground, Up).Difference(recorded.Replace("ground 0", "ground 7")));
        }

        [Fact]
        public void AKindWithoutAToleranceIsADifference()
        {
            RecordedPositions positions = Of();
            positions.Add("piece 1", Ground);
            Assert.Equal("line 1 is of no known kind: 'piece 1'", positions.Difference(positions.Text));
        }
    }
}
