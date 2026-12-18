using System;
using System.Globalization;
using Scrapyard.Engine.Authoring;
using Scrapyard.UnitTests.Content;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public sealed class GroundOffsetTests : PipelineTestBase
    {
        [Theory]
        [InlineData(-0.3f, 1, false, "-0.05")]
        [InlineData(0.2f, -1, false, "-0.05")]
        [InlineData(-1.5f, 1, false, "-1.25")]
        [InlineData(-0.03f, 5, true, "0.02")]
        [InlineData(0.03f, -3, true, "0")]
        [InlineData(-0.01f, 2, true, "0.01")]
        [InlineData(-1.5f, 8, false, "0.5")]
        public void StepsSurviveContentLoading(float start, int steps, bool fine, string expected)
        {
            Assert.True(GroundOffset.Step(start, steps, fine, out var value));
            var text = GroundOffset.Attribute(value);
            Assert.Equal("GroundOffset=\"" + expected + "\"", text);
            var registry = Load("<Structure Prefab='Base' " + text + "/>");
            Assert.Empty(Errors);
            Assert.Equal(value, registry.Structures["A/Base"].GroundOffset);
            Assert.True(GroundOffset.Step(value, -steps, fine, out var back));
            Assert.Equal(start, back);
        }

        [Theory]
        [InlineData(4194304.5f, 1, false)]
        [InlineData(4194304f, 1, false)]
        [InlineData(4194303.75f, 2, false)]
        [InlineData(100000f, 1, true)]
        [InlineData(float.Epsilon, 1, true)]
        [InlineData(float.MaxValue, 1, true)]
        [InlineData(0f, int.MinValue, true)]
        [InlineData(0f, 9, false)]
        public void RefuseWholeBatchOnLostPrecision(float start, int count, bool fine)
        {
            Assert.False(GroundOffset.Step(start, count, fine, out var next));
            Assert.Equal(start, next);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(".")]
        [InlineData(" 1")]
        [InlineData("1,2")]
        [InlineData("2E-3")]
        [InlineData("NaN")]
        [InlineData("Infinity")]
        [InlineData("--2")]
        [InlineData("2\0")]
        [InlineData("16777217")]
        [InlineData("0.00000000000000000000000000000000000000000000001")]
        [InlineData("340282346638528859811704183484516925441")]
        public void RefuseAmbiguousOrUnrepresentableTrials(string text)
        {
            Assert.False(GroundOffset.TryRead(text, out _));
        }

        [Fact]
        public void FullRangeUsesInvariantPlainDecimalsAndPositiveZero()
        {
            var culture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                Assert.True(GroundOffset.TryRead("-0.000", out var zero));
                Assert.Equal(0, BitConverter.ToInt32(BitConverter.GetBytes(zero), 0));
                Assert.True(GroundOffset.TryRead("+000.500", out var half));
                Assert.Equal(0.5f, half);
                Assert.True(GroundOffset.TryRead("-.5", out var minus));
                Assert.Equal(-half, minus);
                foreach (float n in new[] { float.MinValue, float.MaxValue, float.Epsilon, -1e-15f, 0, 0.1f, 1234567.5f })
                {
                    string text = GroundOffset.Number(n);
                    Assert.NotNull(text);
                    Assert.DoesNotContain("E", text);
                    Assert.True(GroundOffset.TryRead(text, out var actual), text);
                    Assert.Equal(n, actual);
                }
                Assert.Null(GroundOffset.Attribute(float.NaN));
                Assert.Null(GroundOffset.Attribute(float.PositiveInfinity));
            }
            finally { CultureInfo.CurrentCulture = culture; }
        }
    }
}
