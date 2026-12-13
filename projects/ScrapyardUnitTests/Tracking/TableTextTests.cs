using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Tracking;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Tracking
{
    public class TableTextTests
    {
        private const string Head = "scrapyard-table|2\nnow|100|8\n";
        private const string Cluster = "cluster|3|A/Farm|A/Barn|42|1|2|3|4|5|6|60|90|0|0\n";

        private static ClusterPlan Plan(string theme, string structure, Vector3D site)
        {
            var plan = new ClusterPlan
            {
                Theme = theme != null ? new ThemeDef { Mod = "A", Id = theme } : null,
                Seed = -17,
                Site = site,
                Centre = site + new Vector3D(0.5, -2.25, 1e-7),
                Radius = 61.3,
            };
            plan.Pieces.Add(new PlannedPiece { Structure = new StructureDef { Mod = "A", Id = structure } });
            return plan;
        }

        private static ClusterTable Read(string text)
        {
            string error;
            ClusterTable table = TableText.Read(text, out error);
            Assert.True(table != null, error);
            Assert.Null(error);
            return table;
        }

        private static string Error(string text)
        {
            string error;
            Assert.Null(TableText.Read(text, out error));
            Assert.False(string.IsNullOrEmpty(error));
            return error;
        }

        private static ClusterTable Example()
        {
            var table = new ClusterTable();
            for (int i = 0; i < 1000; i++)
                table.Tick();

            // Two clusters that end, at different ticks.
            long gone = table.TakeId();
            table.Open(gone, Plan("Gone", "Shed", new Vector3D(-500, 20, 7.5)));
            table.Placed(gone);
            table.Tick();
            gone = table.TakeId();
            table.Open(gone, Plan("Gone", "Shed", new Vector3D(900.125, 0, -3)));
            table.Placed(gone);
            table.Tick();

            long first = table.TakeId();
            table.Open(first, Plan(null, "Barn", new Vector3D(100, 200, 300)));
            table.Add(first, new TrackedGrid { EntityId = 72057594037927936, Piece = 0, Grid = 0, Structure = "A/Barn", Ownable = true });
            table.Add(first, new TrackedGrid { EntityId = -5, Piece = 0, Grid = 1, Structure = "A/Barn", Ownable = false });
            table.Placed(first);
            table.Tick();

            long second = table.TakeId();
            table.Open(second, Plan("Fa|rm%7C\n\r%", "Ba|rn%0A", new Vector3D(-1, -2, -3))).Discovered = true;
            table.Add(second, new TrackedGrid { EntityId = 11, Piece = 0, Grid = 0, Structure = "A/Ba|rn%0A", Ownable = false });
            table.Add(second, new TrackedGrid { EntityId = 12, Piece = 3, Grid = -1, Structure = "A/Fen\nce", Ownable = false });
            table.Add(second, new TrackedGrid { EntityId = 13, Piece = 4, Grid = 2, Structure = "A/Truck", Ownable = true });
            table.Placed(second);
            return table;
        }

        private static void AssertSame(ClusterTable expected, ClusterTable actual)
        {
            Assert.Equal(expected.Now, actual.Now);
            Assert.Equal(expected.NextId, actual.NextId);
            Assert.Equal(expected.Live.Count, actual.Live.Count);
            for (int i = 0; i < expected.Live.Count; i++)
            {
                ClusterRecord a = expected.Live[i], b = actual.Live[i];
                Assert.Equal(a.Id, b.Id);
                Assert.Equal(a.Theme, b.Theme);
                Assert.Equal(a.Structure, b.Structure);
                Assert.Equal(a.Seed, b.Seed);
                Assert.Equal(a.Site, b.Site);
                Assert.Equal(a.Centre, b.Centre);
                Assert.Equal(a.Radius, b.Radius);
                Assert.Equal(a.Spawned, b.Spawned);
                Assert.Equal(a.OnlyUnownable, b.OnlyUnownable);
                Assert.Equal(a.Discovered, b.Discovered);
                Assert.False(b.Placing);
                Assert.Same(b, actual.Cluster(b.Id));
                Assert.Equal(a.Grids.Count, b.Grids.Count);
                for (int g = 0; g < a.Grids.Count; g++)
                {
                    TrackedGrid x = a.Grids[g], y = b.Grids[g];
                    Assert.Equal(x.EntityId, y.EntityId);
                    Assert.Equal(x.Piece, y.Piece);
                    Assert.Equal(x.Grid, y.Grid);
                    Assert.Equal(x.Structure, y.Structure);
                    Assert.Equal(x.Ownable, y.Ownable);
                    Assert.False(y.Claimed);
                    TrackedGrid found;
                    Assert.Same(b, actual.Find(y.EntityId, out found));
                    Assert.Same(y, found);
                }
            }

            Assert.Equal(expected.Ended.Count, actual.Ended.Count);
            for (int i = 0; i < expected.Ended.Count; i++)
            {
                Assert.Equal(expected.Ended[i].Centre, actual.Ended[i].Centre);
                Assert.Equal(expected.Ended[i].Radius, actual.Ended[i].Radius);
                Assert.Equal(expected.Ended[i].Ended, actual.Ended[i].Ended);
            }
        }

        [Fact]
        public void ATableReadsBackAsItWasWritten()
        {
            ClusterTable table = Example();
            Assert.Equal(2, table.Live.Count);
            Assert.Equal(2, table.Ended.Count);

            string text = TableText.Write(table);
            ClusterTable read = Read(text);

            AssertSame(table, read);
            Assert.Null(read.Live[0].Theme);
            Assert.Equal("A/Fa|rm%7C\n\r%", read.Live[1].Theme);
            Assert.Equal(text, TableText.Write(read));
        }

        [Fact]
        public void WriterPutsDiscoveryAfterOnlyUnownable()
        {
            var records = new List<ClusterRecord>
            {
                new ClusterRecord { Id = 1, OnlyUnownable = true, Discovered = false },
                new ClusterRecord { Id = 2, OnlyUnownable = false, Discovered = true }
            };
            var table = new ClusterTable(100, 8, records, new List<EndedCluster>());

            Assert.Equal(Head + "cluster|1|||0|0|0|0|0|0|0|0|0|1|0\n"
                + "cluster|2|||0|0|0|0|0|0|0|0|0|0|1\n", TableText.Write(table));
        }

        [Fact]
        public void ReaderTakesDiscoveryFromTheLastField()
        {
            // No ownable grid here: the saved-state constructor would force OnlyUnownable off.
            ClusterTable table = Read(Head + "cluster|3|A/Farm|A/Barn|42|1|2|3|4|5|6|60|90|1|0\n"
                + "cluster|4|A/Farm|A/Barn|42|1|2|3|4|5|6|60|90|0|1\n");

            Assert.True(table.Cluster(3).OnlyUnownable);
            Assert.False(table.Cluster(3).Discovered);
            Assert.False(table.Cluster(4).OnlyUnownable);
            Assert.True(table.Cluster(4).Discovered);
        }

        [Fact]
        public void TheTextHasNoCarriageReturnAndEveryLineEnds()
        {
            string text = TableText.Write(Example());
            Assert.DoesNotContain("\r", text);
            Assert.EndsWith("\n", text);
            Assert.StartsWith("scrapyard-table|2\nnow|1003|5\n", text);
        }

        [Fact]
        public void AnEmptyTableReadsBack()
        {
            Assert.Equal("scrapyard-table|2\nnow|0|1\n", TableText.Write(new ClusterTable()));
            ClusterTable read = Read("scrapyard-table|2\nnow|0|1\n");
            Assert.Equal(0, read.Now);
            Assert.Equal(1, read.NextId);
            Assert.Empty(read.Live);
            Assert.Empty(read.Ended);
        }

        [Fact]
        public void ANumberReadsBackBitForBit()
        {
            var site = new Vector3D(1234567.0123456789, -0.1, 1e-9);
            var table = new ClusterTable();
            table.Open(table.TakeId(), Plan("Farm", "Barn", site));

            Vector3D read = Read(TableText.Write(table)).Live[0].Site;

            Assert.Equal(BitConverter.DoubleToInt64Bits(site.X), BitConverter.DoubleToInt64Bits(read.X));
            Assert.Equal(BitConverter.DoubleToInt64Bits(site.Y), BitConverter.DoubleToInt64Bits(read.Y));
            Assert.Equal(BitConverter.DoubleToInt64Bits(site.Z), BitConverter.DoubleToInt64Bits(read.Z));
        }

        [Fact]
        public void TheTextDoesNotFollowTheCulture()
        {
            string invariant = TableText.Write(Example());
            CultureInfo before = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
                string german = TableText.Write(Example());
                Assert.Equal(invariant, german);
                AssertSame(Example(), Read(german));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = before;
            }
        }

        [Fact]
        public void AClusterWrittenWhileItIsPlacedReadsBackAsPlaced()
        {
            var table = new ClusterTable();
            long id = table.TakeId();
            ClusterRecord record = table.Open(id, Plan("Farm", "Barn", Vector3D.Zero));
            table.Add(id, new TrackedGrid { EntityId = 10, Structure = "A/Barn", Ownable = false });
            Assert.True(record.Placing);
            record.Discovered = true;

            ClusterTable loaded = Read(TableText.Write(table));
            ClusterRecord read = loaded.Cluster(id);

            Assert.True(read.OnlyUnownable);
            Assert.False(read.Placing);
            Assert.Single(read.Grids);
            loaded.Loaded(grid => grid == 10, grid => false);
            Assert.True(loaded.Cluster(id).Discovered);
            Assert.False(loaded.Cluster(id).Placing);
        }

        [Fact]
        public void TheNextIdIsAboveEveryClusterOfTheText()
        {
            ClusterTable read = Read("scrapyard-table|2\nnow|100|2\n" + Cluster);
            Assert.Equal(4, read.NextId);
        }

        [Fact]
        public void EndedEntriesAreKeptOldestFirst()
        {
            ClusterTable read = Read(Head + "ended|1|0|0|10|50\nended|2|0|0|10|20\n");
            Assert.Equal(20, read.Ended[0].Ended);
            Assert.Equal(50, read.Ended[1].Ended);
        }

        [Fact]
        public void ATableThatWasReadGoesOn()
        {
            ClusterTable read = Read(Head + Cluster + "grid|10|0|0|A/Barn|1\n");
            ClusterRecord record = read.Cluster(3);

            read.SetClaimed(10, true);

            Assert.Null(read.Cluster(3));
            Assert.Equal(100, Assert.Single(read.Ended).Ended);
            Assert.Equal(8, read.TakeId());
            Assert.Empty(record.Grids);
        }

        [Theory]
        [InlineData(null, 1)]
        [InlineData("", 1)]
        [InlineData("scrapyard-table|2", 1)]
        [InlineData("something else\n", 1)]
        [InlineData("scrapyard-table|x\n", 1)]
        [InlineData("scrapyard-table|0\n", 1)]
        [InlineData("scrapyard-table|2|1\n", 1)]
        [InlineData("scrapyard-table|2\n", 2)]
        [InlineData("scrapyard-table|2\ncluster|3|A/Farm|A/Barn|42|1|2|3|4|5|6|60|90|0|0\n", 2)]
        [InlineData("scrapyard-table|2\nnow|100\n", 2)]
        [InlineData("scrapyard-table|2\nnow|-1|8\n", 2)]
        [InlineData("scrapyard-table|2\nnow|100|0\n", 2)]
        [InlineData(Head + "now|100|8\n", 3)]
        [InlineData(Head + "grid|10|0|0|A/Barn|1\n", 3)]
        [InlineData(Head + "cluster|3|A/Farm|A/Barn|42|1|2|3|4|5|6|60|90|0\n", 3, "15 fields, this one has 14")]
        [InlineData(Head + "cluster|3|A/Farm|A/Barn|42|1|2|3|4|5|6|60|90|0|0|7\n", 3, "15 fields, this one has 16")]
        [InlineData(Head + "cluster|3|A/Farm|A/Barn|42|1|2|3|4|5|6|60|90|0|7\n", 3, "Discovered")]
        [InlineData(Head + "cluster|3|A/Farm|A/Barn|42|1,5|2|3|4|5|6|60|90|0|0\n", 3, "site is not three numbers")]
        [InlineData(Head + "cluster|3|A/Farm|A/Barn|42|1|2|3|4|5|6|60|90|2|0\n", 3, "neither 0 nor 1")]
        [InlineData(Head + "cluster|3|A/Fa%rm|A/Barn|42|1|2|3|4|5|6|60|90|0|0\n", 3, "theme's key")]
        [InlineData(Head + "cluster|3|A/Farm|A/Barn%7|42|1|2|3|4|5|6|60|90|0|0\n", 3, "structure's key")]
        [InlineData("scrapyard-table|2\r\nnow|100|8\r\n", 1)]
        [InlineData(Head + "cluster|99999999999999999999|A/Farm|A/Barn|42|1|2|3|4|5|6|60|90|0|0\n", 3, "not a cluster id")]
        [InlineData(Head + "cluster| 3|A/Farm|A/Barn|42|1|2|3|4|5|6|60|90|0|0\n", 3, "not a cluster id")]
        [InlineData(Head + "cluster|3|A/Farm|A/Barn|42|1|2|3|4|5|6|60|101|0|0\n", 3, "not a tick up to now")]
        [InlineData(Head + "cluster|3|A/Farm|A/Barn|42|1|2|3|4|5|6|60|-1|0|0\n", 3, "not a tick up to now")]
        [InlineData(Head + "ended|1|2|3|60|101\n", 3)]
        [InlineData(Head + "ended|1|2|3|60|-9223372036854775808\n", 3)]
        [InlineData(Head + "loot|3\n", 3)]
        [InlineData(Head + "\n", 3)]
        [InlineData(Head + Cluster + "cluster|3|A/Farm|A/Barn|42|1|2|3|4|5|6|60|90|0|0\n", 4, "cluster 3 is in the text twice")]
        [InlineData(Head + Cluster + "grid|10|0|0|A/Barn\n", 4)]
        [InlineData(Head + Cluster + "grid|10|x|0|A/Barn|1\n", 4)]
        [InlineData(Head + Cluster + "grid|10|0|0|A/Barn|1\ngrid|10|1|0|A/Shed|1\n", 5)]
        [InlineData(Head + Cluster + "grid|10|0|0|A/Barn|1\ncluster|4|A/Farm|A/Barn|42|1|2|3|4|5|6|60|90|0|0\ngrid|10|0|0|A/Barn|1\n", 6, "grid 10 is in the text twice")]
        [InlineData(Head + Cluster + "grid|10|0|0|A/Ba", 4)]
        [InlineData(Head + Cluster + "ended|1|2|3|60\n", 4)]
        [InlineData(Head + Cluster + "ended|1|2|3|60|1e3\n", 4)]
        public void ATextThatIsNotATableGivesAnErrorWithItsLine(string text, int line, string reason = null)
        {
            string error = Error(text);
            Assert.StartsWith("line " + line + ": ", error);
            if (reason != null)
                Assert.Contains(reason, error);
        }

        [Theory]
        [InlineData("")]
        [InlineData(" 1")]
        [InlineData("0 ")]
        [InlineData("01")]
        [InlineData("true")]
        [InlineData("-1")]
        public void AnInvalidDiscoveryFlagRejectsTheWholeTable(string flag)
        {
            string text = Head + Cluster + "cluster|4|A/Farm|A/Barn|42|1|2|3|4|5|6|60|90|0|" + flag + "\n";
            Assert.StartsWith("line 4: Discovered must be 0 or 1", Error(text));
        }

        [Theory]
        [InlineData("")]
        [InlineData("cluster|3|A/Farm|A/Barn|42|1|2|3|4|5|6|60|90|0\ngrid|10|0|0|A/Barn|1\n")]
        public void VersionOneIsRejectedAtTheHeaderEvenWithoutLiveClusters(string records)
        {
            Assert.Equal("line 1: the text is from an older engine (version 1, this engine reads version 2)",
                Error("scrapyard-table|1\nnow|100|8\n" + records));
        }

        [Fact]
        public void ATextOfANewerEngineSaysSo()
        {
            Assert.Equal("line 1: the text is from a newer engine (version 3, this engine reads version 2)", Error("scrapyard-table|3\nnow|0|1\n"));
        }

        [Fact]
        public void ATextThatIsCutOffSaysSo()
        {
            Assert.Equal("line 4: the text ends in the middle of the line", Error(Head + Cluster + "grid|10|0|0|A/Barn|1"));
        }

        [Fact]
        public void WhateverATableHoldsItsTextIsRead()
        {
            // None of this comes from the engine, but a text that is refused costs the
            // world its clusters.
            var table = new ClusterTable();
            ClusterPlan plan = Plan("Farm", "Barn", new Vector3D(double.NaN, double.PositiveInfinity, double.NegativeInfinity));
            plan.Radius = double.NaN;
            table.Open(-7, plan);
            table.Open(0, new ClusterPlan());
            table.Open(long.MaxValue - 1, Plan("Farm", "Barn", new Vector3D(double.MaxValue, double.Epsilon, double.MinValue)));
            table.Add(0, new TrackedGrid { EntityId = long.MinValue, Piece = -1, Grid = int.MinValue, Structure = null, Ownable = true });
            table.Add(0, new TrackedGrid { EntityId = 0, Piece = int.MaxValue, Grid = int.MaxValue, Structure = "\r\n\0\u2028", Ownable = false });
            table.Placed(-7);

            string text = TableText.Write(table);
            ClusterTable read = Read(text);

            Assert.Equal(text, TableText.Write(read));
            Assert.Equal(long.MaxValue, read.NextId);
            Assert.True(double.IsNaN(Assert.Single(read.Ended).Radius));
            Assert.Null(read.Cluster(0).Structure);
            Assert.Equal("\r\n\0\u2028", read.Cluster(0).Grids[1].Structure);
            Assert.Equal(double.Epsilon, read.Cluster(long.MaxValue - 1).Site.Y);
        }

        [Fact]
        public void NothingTurnsOverAtTheLimit()
        {
            var table = new ClusterTable();
            table.Open(long.MaxValue, new ClusterPlan());
            Assert.Equal(1, table.NextId);

            ClusterTable read = Read("scrapyard-table|2\nnow|9223372036854775807|9223372036854775807\n");
            read.Tick();
            Assert.Equal(long.MaxValue, read.TakeId());
            Assert.Equal(long.MaxValue, read.Now);
            Assert.Equal(long.MaxValue, read.NextId);
            Read(TableText.Write(read));
        }

        [Fact]
        public void AClusterWithAnOwnableGridIsNotOfUnownableGridsOnly()
        {
            ClusterTable read = Read(Head + "cluster|3|A/Farm|A/Barn|42|1|2|3|4|5|6|60|90|1|0\ngrid|10|0|0|A/Barn|1\n");
            Assert.False(read.Cluster(3).OnlyUnownable);

            read.Loaded(id => true, id => true);
            Assert.Null(read.Cluster(3));
        }

        [Fact]
        public void ATableThatWasReadForgetsItsEndedEntries()
        {
            ClusterTable read = Read(Head + "ended|1|0|0|10|50\nended|2|0|0|10|20\n");
            for (long i = 0; i < TrackingSettings.EndedClusterMemoryTicks - 80; i++)
                read.Tick();
            Assert.Equal(2, read.Ended.Count);
            read.Tick();
            Assert.Equal(50, Assert.Single(read.Ended).Ended);
        }

        [Fact]
        public void TheConstructorForSavedStateTakesNoClusterAsBeingPlaced()
        {
            var record = new ClusterRecord { Id = 1, Placing = true };
            var table = new ClusterTable(5, 0, new List<ClusterRecord> { record }, new List<EndedCluster>());
            Assert.False(record.Placing);
            Assert.Equal(2, table.NextId);
        }

        [Fact]
        public void AnErrorDoesNotRepeatALongField()
        {
            string error = Error(Head + "cluster|" + new string('9', 5000) + "|A/Farm|A/Barn|42|1|2|3|4|5|6|60|90|0|0\n");
            Assert.Contains("not a cluster id", error);
            Assert.True(error.Length < 100, error);

            error = Error(Head + "cluster|3|A/Farm|A/Barn|42|1|2|3|4|5|6|60|90|0|" + new string('9', 5000) + "\n");
            Assert.StartsWith("line 3: Discovered", error);
            Assert.True(error.Length < 100, error);
        }

        [Fact]
        public void TheConstructorForSavedStateRefusesAnIdTwice()
        {
            var one = new ClusterRecord { Id = 1 };
            one.Grids.Add(new TrackedGrid { EntityId = 10 });
            var two = new ClusterRecord { Id = 2 };
            two.Grids.Add(new TrackedGrid { EntityId = 10 });

            Assert.Throws<ArgumentException>(() => new ClusterTable(0, 1, new List<ClusterRecord> { one, two }, new List<EndedCluster>()));
            Assert.Throws<ArgumentException>(() => new ClusterTable(0, 1, new List<ClusterRecord> { one, new ClusterRecord { Id = 1 } }, new List<EndedCluster>()));
        }
    }
}
