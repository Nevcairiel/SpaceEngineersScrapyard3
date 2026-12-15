using Scrapyard.Engine.Content.Schema;
using Scrapyard.Engine;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Xml;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    public class ValueParserTests
    {
        private static readonly Where At = new Where("Mod", "Scrapyard/File.xml", "Pool", "Sheds");

        // Texts no number setting accepts.
        public static TheoryData<string> NotANumber()
        {
            return new TheoryData<string> { "", " ", "8,5", "1 000", " 5", "5 ", "abc", "NaN", "Infinity", "1e3", "0x10", "5m", "1.2.3", "--1" };
        }

        private static void AssertOneError(ContentLog log, string name, string text)
        {
            var message = Assert.Single(log.Messages);
            Assert.Equal(ContentSeverity.Error, message.Severity);
            Assert.Equal("Mod", message.Mod);
            Assert.Equal("Scrapyard/File.xml", message.File);
            Assert.Equal("Pool", message.Kind);
            Assert.Equal("Sheds", message.Id);
            Assert.Contains(name + "=\"" + text + "\"", message.Text);
        }

        [Theory]
        [InlineData("8", 8f)]
        [InlineData("8.5", 8.5f)]
        [InlineData("-0.5", -0.5f)]
        [InlineData("+2", 2f)]
        [InlineData(".5", 0.5f)]
        [InlineData("0", 0f)]
        public void FloatAcceptsPlainDecimals(string text, float expected)
        {
            var log = new ContentLog();
            float? value;

            Assert.True(Fields.GroundOffset.TryRead(text, At, log, out value));
            Assert.Equal(expected, value);
            Assert.Empty(log.Messages);
        }

        [Theory]
        [MemberData(nameof(NotANumber))]
        public void FloatRejectsEverythingElse(string text)
        {
            var log = new ContentLog();
            float? value;

            Assert.False(Fields.MaxSlope.TryRead(text, At, log, out value));
            AssertOneError(log, "MaxSlope", text);
        }

        [Fact]
        public void FloatRejectsAnAbsentValue()
        {
            var log = new ContentLog();
            float value;

            Assert.False(Fields.Number("MaxSlope", ContentRules.Slope, use: Presence.Required).TryRead(null, At, log, out value));
            Assert.Single(log.Messages);
        }

        [Theory]
        [InlineData("-1")]
        [InlineData("90.5")]
        public void FloatOutOfRangeSaysTheRange(string text)
        {
            var log = new ContentLog();
            float? value;

            Assert.False(Fields.MaxSlope.TryRead(text, At, log, out value));
            AssertOneError(log, "MaxSlope", text);
            Assert.Contains("from 0 to 90", log.Messages[0].Text);
        }

        [Fact]
        public void FloatAcceptsBothEndsOfTheRange()
        {
            var log = new ContentLog();
            float? value;

            Assert.True(Fields.MaxSlope.TryRead("0", At, log, out value));
            Assert.True(Fields.MaxSlope.TryRead("90", At, log, out value));
        }

        [Theory]
        [InlineData("0", true)]
        [InlineData("1", true)]
        [InlineData("0.3", true)]
        [InlineData("1.01", false)]
        [InlineData("-0.1", false)]
        [InlineData("30%", false)]
        public void ChanceIsFrom0To1(string text, bool ok)
        {
            var log = new ContentLog();
            float value;

            Assert.Equal(ok, Fields.Chance.TryRead(text, At, log, out value));
            Assert.Equal(ok ? 0 : 1, log.Messages.Count);
        }

        [Theory]
        [InlineData("0", true)]
        [InlineData("2.5", true)]
        [InlineData("1000000", true)]
        [InlineData("-1", false)]
        public void WeightIsZeroOrMore(string text, bool ok)
        {
            var log = new ContentLog();
            float value;

            Assert.Equal(ok, Fields.Weight.TryRead(text, At, log, out value));
            if (!ok)
                Assert.Contains("0 or more", log.Messages[0].Text);
        }

        [Fact]
        public void BoolAcceptsTrueAndFalse()
        {
            var log = new ContentLog();
            bool? value;

            Assert.True(Fields.Required.TryRead("true", At, log, out value));
            Assert.True(value);
            Assert.True(Fields.Required.TryRead("false", At, log, out value));
            Assert.False(value);
            Assert.Empty(log.Messages);
        }

        [Theory]
        [InlineData("True")]
        [InlineData("1")]
        [InlineData("yes")]
        [InlineData("")]
        [InlineData(" true")]
        public void BoolRejectsEverythingElse(string text)
        {
            var log = new ContentLog();
            bool value;

            Assert.False(Fields.Choice("Required", ContentRules.Boolean).TryRead(text, At, log, out value));
            Assert.False(value);
            AssertOneError(log, "Required", text);

            log = new ContentLog();
            Assert.False(Fields.Required.TryRead(text, At, log, out var candidate));
            Assert.Null(candidate);
            AssertOneError(log, "Required", text);
        }

        [Fact]
        public void CountAcceptsANumberOrARange()
        {
            var log = new ContentLog();
            IntRange value;

            Assert.True(Fields.Count.TryRead("3", At, log, out value));
            Assert.Equal(3, value.Min);
            Assert.Equal(3, value.Max);
            Assert.True(Fields.Count.TryRead("3-4", At, log, out value));
            Assert.Equal(4, value.Max);
            Assert.Empty(log.Messages);
        }

        [Theory]
        [InlineData("")]
        [InlineData("2.5")]
        [InlineData("4-3")]
        [InlineData("-1")]
        [InlineData("three")]
        public void CountRejectsEverythingElse(string text)
        {
            var log = new ContentLog();
            IntRange value;

            Assert.False(Fields.Count.TryRead(text, At, log, out value));
            AssertOneError(log, "Count", text);
        }

        [Fact]
        public void DistanceAcceptsANumberOrARange()
        {
            var log = new ContentLog();
            FloatRange value;

            Assert.True(Fields.Gap.TryRead("2.5-4", At, log, out value));
            Assert.Equal(2.5, value.Min);
            Assert.Equal(4, value.Max);
            Assert.True(Fields.Gap.TryRead("0", At, log, out value));
            Assert.Empty(log.Messages);
        }

        [Theory]
        [InlineData("")]
        [InlineData("10-5")]
        [InlineData("-5")]
        [InlineData("5,5")]
        public void DistanceRejectsEverythingElse(string text)
        {
            var log = new ContentLog();
            FloatRange value;

            Assert.False(Fields.Gap.TryRead(text, At, log, out value));
            AssertOneError(log, "Gap", text);
        }

        [Fact]
        public void VectorReadsXYZ()
        {
            var log = new ContentLog();
            Vector3 value;

            Assert.True(ValueParser.Vector(ContentRules.PinnedOffset, new VectorXml { x = "14", y = "0", z = "-3.5" }, "Offset", At, log, out value));
            Assert.Equal(new Vector3(14, 0, -3.5f), value);
            Assert.Empty(log.Messages);
        }

        [Fact]
        public void VectorWithAMissingPartIsAnError()
        {
            var log = new ContentLog();
            Vector3 value;

            Assert.False(ValueParser.Vector(ContentRules.PinnedOffset, new VectorXml { x = "14", y = "0" }, "Offset", At, log, out value));
            var message = Assert.Single(log.Messages);
            Assert.Contains("<Offset>", message.Text);
            Assert.Contains("x=\"14\"", message.Text);
        }

        [Fact]
        public void VectorHeightMayBeLeftOutWhereItIsOptional()
        {
            var log = new ContentLog();
            Vector3 value;

            Assert.True(ValueParser.Vector(ContentRules.PinnedOffset, new VectorXml { x = "14", z = "-3" }, "Offset", At, log, out value, onGround: true));
            Assert.Equal(new Vector3(14, 0, -3), value);
            Assert.True(ValueParser.Vector(ContentRules.PinnedOffset, new VectorXml { x = "14", y = "2", z = "-3" }, "Offset", At, log, out value, onGround: true));
            Assert.Equal(2f, value.Y);
            Assert.Empty(log.Messages);
        }

        [Fact]
        public void VectorWithOptionalHeightStillNeedsXAndZAndAProperY()
        {
            var log = new ContentLog();
            Vector3 value;

            Assert.False(ValueParser.Vector(ContentRules.PinnedOffset, new VectorXml { x = "14" }, "Offset", At, log, out value, onGround: true));
            Assert.False(ValueParser.Vector(ContentRules.PinnedOffset, new VectorXml { x = "14", y = "", z = "0" }, "Offset", At, log, out value, onGround: true));
            Assert.False(ValueParser.Vector(ContentRules.PinnedOffset, new VectorXml { x = "14", y = "up", z = "0" }, "Offset", At, log, out value, onGround: true));
            Assert.Equal(3, log.ErrorCount);
            Assert.Contains("optionally y", log.Messages[0].Text);
        }

        [Fact]
        public void VectorWithAWrongPartOrNoElementIsAnError()
        {
            var log = new ContentLog();
            Vector3 value;

            Assert.False(ValueParser.Vector(ContentRules.Direction, new VectorXml { x = "1,5", y = "0", z = "0" }, "Up", At, log, out value));
            Assert.False(ValueParser.Vector(ContentRules.Direction, null, "Up", At, log, out value));
            Assert.Equal(2, log.ErrorCount);
            Assert.Contains("missing", log.Messages[1].Text);
        }

        [Fact]
        public void IdListSplitsAndTrims()
        {
            Assert.Equal(new[] { "A", "B C", "D" }, ValueParser.IdList("A, B C ,D"));
            Assert.Equal(new[] { "A" }, ValueParser.IdList("A,,"));
        }

        [Fact]
        public void IdListTellsAbsentFromEmpty()
        {
            Assert.Null(ValueParser.IdList(null));
            Assert.Empty(ValueParser.IdList(""));
            Assert.Empty(ValueParser.IdList("  "));
        }

        [Theory]
        [InlineData("Sheds", true)]
        [InlineData("(NPC-SY) Hangar #01", true)]
        [InlineData("", false)]
        [InlineData(null, false)]
        [InlineData(" Sheds", false)]
        [InlineData("Sheds ", false)]
        [InlineData("Mod/Sheds", false)]
        [InlineData("A,B", false)]
        public void IdRules(string text, bool ok)
        {
            Assert.Equal(ok, ValueParser.IsId(text));
        }

        [Theory]
        [InlineData("5 - 10")]
        [InlineData(" 3")]
        [InlineData("3 ")]
        [InlineData("3\t-4")]
        [InlineData("NaN")]
        [InlineData("1e3")]
        [InlineData("Infinity")]
        [InlineData("3,5")]
        [InlineData("")]
        public void RangesTakeNoSpacesAndNoOtherNotation(string text)
        {
            var log = new ContentLog();
            var at = new Where("Mod", "File.xml", "Pool", "P");
            IntRange count;
            FloatRange? distance;

            Assert.False(Fields.Count.TryRead(text, at, log, out count));
            Assert.False(Fields.Distance.TryRead(text, at, log, out distance));
            Assert.Equal(2, log.ErrorCount);
            Assert.StartsWith("Count=\"" + text + "\": ", log.Messages[0].Text);
            Assert.StartsWith("Distance=\"" + text + "\": ", log.Messages[1].Text);
        }

        [Fact]
        public void AVectorNumberBeyondTheFloatRangeIsAnError()
        {
            var log = new ContentLog();
            Vector3 value;
            var xml = new VectorXml { x = "0", y = "1" + new string('0', 44), z = "0" };

            Assert.False(ValueParser.Vector(ContentRules.Direction, xml, "Up", new Where("Mod", "File.xml", "Structure", "S"), log, out value));
            Assert.EndsWith("a number is too large", TestContent.OnlyError(log).Text);
        }

        [Fact]
        public void AnAbsentAttributeIsCalledMissing()
        {
            var log = new ContentLog();
            var at = new Where("Mod", "File.xml", "Pool", null);
            Vector3 value;

            Assert.False(Fields.Target.TryRead(null, at, log, out _));
            Assert.False(ValueParser.Vector(ContentRules.PinnedOffset, new VectorXml { x = "1", z = "2" }, "Offset", at, log, out value));
            Assert.StartsWith("Id is missing: ", log.Messages[0].Text);
            Assert.StartsWith("<Offset> is x=\"1\" without y z=\"2\": ", log.Messages[1].Text);
        }
    }
}
