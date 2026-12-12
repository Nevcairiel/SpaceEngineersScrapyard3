using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Scrapyard.Engine.Directing;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public class TravelTextTests
    {
        private const string Head = "scrapyard-travel|1\n";
        private const string Player = "player|42|1|1|2|3|99|1|0\n";

        private static List<PlayerTravel> Read(string text)
        {
            string error;
            List<PlayerTravel> records = TravelText.Read(text, out error);
            Assert.True(records != null, error);
            Assert.Null(error);
            return records;
        }

        private static string Error(string text)
        {
            string error;
            Assert.Null(TravelText.Read(text, out error));
            Assert.False(string.IsNullOrEmpty(error));
            return error;
        }

        private static List<PlayerTravel> Example()
        {
            return new List<PlayerTravel>
            {
                new PlayerTravel { Id = 144115188075855873, HasPoint = true, Point = new Vector3D(1234567.0123456789, -0.1, 1e-9), Planet = 72057594037927936, FirstUsed = true, Open = false },
                new PlayerTravel { Id = -5, HasPoint = false, FirstUsed = false, Open = false },
                new PlayerTravel { Id = 3, HasPoint = true, Point = new Vector3D(-60000.5, 2, 7), Planet = 11, FirstUsed = true, Open = true },
            };
        }

        private static void AssertSame(PlayerTravel expected, PlayerTravel actual)
        {
            Assert.Equal(expected.Id, actual.Id);
            Assert.Equal(expected.HasPoint, actual.HasPoint);
            Assert.Equal(BitConverter.DoubleToInt64Bits(expected.Point.X), BitConverter.DoubleToInt64Bits(actual.Point.X));
            Assert.Equal(BitConverter.DoubleToInt64Bits(expected.Point.Y), BitConverter.DoubleToInt64Bits(actual.Point.Y));
            Assert.Equal(BitConverter.DoubleToInt64Bits(expected.Point.Z), BitConverter.DoubleToInt64Bits(actual.Point.Z));
            Assert.Equal(expected.Planet, actual.Planet);
            Assert.Equal(expected.FirstUsed, actual.FirstUsed);
            Assert.Equal(expected.Open, actual.Open);
        }

        private static void AssertSame(List<PlayerTravel> expected, List<PlayerTravel> actual)
        {
            Assert.Equal(expected.Count, actual.Count);
            for (int i = 0; i < expected.Count; i++)
                AssertSame(expected[i], actual[i]);
        }

        [Fact]
        public void RecordsReadBackAsTheyWereWritten()
        {
            List<PlayerTravel> records = Example();

            string text = TravelText.Write(records);
            List<PlayerTravel> read = Read(text);

            AssertSame(records, read);
            Assert.Equal(text, TravelText.Write(read));
        }

        [Fact]
        public void TheTextIsTheFormatOfThePlan()
        {
            var record = new PlayerTravel { Id = 42, HasPoint = true, Point = new Vector3D(1, 2.5, -3), Planet = 99, FirstUsed = true, Open = false };
            Assert.Equal("scrapyard-travel|1\nplayer|42|1|1|2.5|-3|99|1|0\n", TravelText.Write(new[] { record }));
        }

        [Fact]
        public void TheTextHasNoCarriageReturnAndEveryLineEnds()
        {
            string text = TravelText.Write(Example());
            Assert.DoesNotContain("\r", text);
            Assert.EndsWith("\n", text);
            Assert.StartsWith(Head, text);
        }

        [Fact]
        public void WhatIsOfThisSessionIsNotSaved()
        {
            var record = new PlayerTravel
            {
                Id = 1, EvaluateAt = 500, RetryAt = 900, Seen = true, Last = new Vector3D(1, 2, 3),
                Heading = new Vector3D(1, 0, 0), InFlight = true, Outcome = "spawned",
            };

            PlayerTravel read = Assert.Single(Read(TravelText.Write(new[] { record })));

            Assert.Equal(0, read.EvaluateAt);
            Assert.Equal(0, read.RetryAt);
            Assert.False(read.Seen);
            Assert.Equal(Vector3D.Zero, read.Last);
            Assert.Equal(Vector3D.Zero, read.Heading);
            Assert.False(read.InFlight);
            Assert.Null(read.Outcome);
        }

        [Fact]
        public void AnEmptyListReadsBack()
        {
            Assert.Equal(Head, TravelText.Write(new List<PlayerTravel>()));
            Assert.Empty(Read(Head));
        }

        [Fact]
        public void ExtremeValuesReadBackBitForBit()
        {
            var records = new List<PlayerTravel>
            {
                new PlayerTravel { Id = long.MinValue, HasPoint = true, Point = new Vector3D(double.NaN, double.PositiveInfinity, double.NegativeInfinity), Planet = long.MinValue, FirstUsed = false, Open = true },
                new PlayerTravel { Id = long.MaxValue, HasPoint = true, Point = new Vector3D(double.MaxValue, double.Epsilon, double.MinValue), Planet = long.MaxValue, FirstUsed = true, Open = true },
                new PlayerTravel { Id = 0, HasPoint = false, Point = new Vector3D(4.5, -6.25, 1e300), Planet = 17, FirstUsed = true, Open = false },
            };

            string text = TravelText.Write(records);
            List<PlayerTravel> read = Read(text);

            AssertSame(records, read);
            Assert.Equal(text, TravelText.Write(read));
            Assert.True(double.IsNaN(read[0].Point.X));
        }

        [Fact]
        public void TheTextDoesNotFollowTheCulture()
        {
            string invariant = TravelText.Write(Example());
            CultureInfo before = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
                string german = TravelText.Write(Example());
                Assert.Equal(invariant, german);
                AssertSame(Example(), Read(german));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = before;
            }
        }

        [Fact]
        public void ATextCutAtALineEndIsAShorterList()
        {
            Assert.Single(Read(Head + Player));
        }

        [Theory]
        [InlineData(null, 1)]
        [InlineData("", 1)]
        [InlineData("scrapyard-travel|1", 1)]
        [InlineData("something else\n", 1)]
        [InlineData("scrapyard-table|1\n", 1)]
        [InlineData("scrapyard-travel|x\n", 1)]
        [InlineData("scrapyard-travel|0\n", 1)]
        [InlineData("scrapyard-travel|1|1\n", 1)]
        [InlineData("scrapyard-travel|1\r\nplayer|42|1|1|2|3|99|1|0\r\n", 1)]
        [InlineData(Head + "player|42|1|1|2|3|99|1\n", 2)]
        [InlineData(Head + "player|42|1|1|2|3|99|1|0|0\n", 2)]
        [InlineData(Head + "player|42|1|1,5|2|3|99|1|0\n", 2)]
        [InlineData(Head + "player|42|1|1|2|3|1.000|1|0\n", 2)]
        [InlineData(Head + "player|x|1|1|2|3|99|1|0\n", 2)]
        [InlineData(Head + "player| 42|1|1|2|3|99|1|0\n", 2)]
        [InlineData(Head + "player|99999999999999999999|1|1|2|3|99|1|0\n", 2)]
        [InlineData(Head + "player|42|2|1|2|3|99|1|0\n", 2)]
        [InlineData(Head + "player|42|1|1|2|3|99|x|0\n", 2)]
        [InlineData(Head + "player|42|1|1|2|3|99|1|\n", 2)]
        [InlineData(Head + "player|42|1|1|2|z|99|1|0\n", 2)]
        [InlineData(Head + "cluster|42\n", 2)]
        [InlineData(Head + "\n", 2)]
        [InlineData(Head + Player + "player|42|0|0|0|0|0|0|0\n", 3)]
        [InlineData(Head + Player + "player|43|0|0|0|0|0|0|0\nplayer|42|0|0|0|0|0|0|0\n", 4)]
        [InlineData(Head + Player + "player|43|0|0|0", 3)]
        [InlineData(Head + Player + "player|43|0|0|0|0|0|0|0", 3)]
        public void ATextThatIsNotTravelRecordsGivesAnErrorWithItsLine(string text, int line)
        {
            Assert.StartsWith("line " + line + ": ", Error(text));
        }

        [Fact]
        public void ATextOfANewerEngineSaysSo()
        {
            Assert.Equal("line 1: the text is from a newer engine (version 2, this engine reads version 1)", Error("scrapyard-travel|2\n"));
        }

        [Fact]
        public void ATextThatIsCutOffSaysSo()
        {
            Assert.Equal("line 3: the text ends in the middle of the line", Error(Head + Player + "player|43|0"));
        }

        [Fact]
        public void AnIdentityIdTwiceSaysSo()
        {
            Assert.Equal("line 3: player 42 is in the text twice", Error(Head + Player + "player|42|0|0|0|0|0|0|0\n"));
        }

        [Fact]
        public void AFieldTooManyOrTooFewSaysHowMany()
        {
            Assert.Equal("line 2: a player line has 9 fields, this one has 10", Error(Head + "player|42|1|1|2|3|99|1|0|0\n"));
            Assert.Equal("line 2: a player line has 9 fields, this one has 8", Error(Head + "player|42|1|1|2|3|99|1\n"));
        }

        [Fact]
        public void AnErrorDoesNotRepeatALongField()
        {
            string error = Error(Head + "player|" + new string('9', 5000) + "|1|1|2|3|99|1|0\n");
            Assert.True(error.Length < 100, error);
        }
    }
}
