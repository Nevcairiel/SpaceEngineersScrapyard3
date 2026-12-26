using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Loot;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Xunit;

namespace Scrapyard.UnitTests.Loot
{
    public partial class LootQueueTests
    {
        // --- the world's answers ------------------------------------------------------------

        [Theory]
        [InlineData(LootOutcome.Done, null, 2, 0)]
        [InlineData(LootOutcome.NothingGenerated, null, 1, 1)]
        [InlineData(LootOutcome.Gone, null, 1, 1)]
        [InlineData(LootOutcome.Claimed, null, 1, 1)]
        [InlineData(LootOutcome.NoContainerType, "Scrapyard: error: loot: cluster 1: no usable container type 'Loot'", 1, 1)]
        [InlineData(LootOutcome.Failed, "Scrapyard: error: loot: cluster 1, structure 0, grid 10, block 1000: filling it from 'Loot': it broke halfway", 1, 1)]
        public void EveryAnswerCostsItsUnitIsCountedAndTheNextBlockIsStillDone(LootOutcome outcome, string error, int filled, int left)
        {
            _settings.ContainersPerTick = 1;
            Rules("Mod/Loot", Counted("Loot", 2, 2, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0), B(Cargo, 10, 1));
            _world.Answers[1000] = new LootResult(outcome, outcome == LootOutcome.Failed ? "it broke\nhalfway" : null);
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10" }, Tick());
            Assert.Equal(new[] { "Fill 1000 Loot" }, Tick());
            Assert.Equal(error == null ? new string[0] : new[] { error }, _lines);
            Assert.Equal(new[] { "Fill 1001 Loot" }, Tick());
            Assert.Equal(0, _queue.Pending);
            Assert.Equal(Summary(1, filled, left, 0), _lines.Last());
            Assert.Equal(error == null ? 1 : 2, _lines.Count);
        }

        [Fact]
        public void AListingThatThrowsLosesItsGridsBlocksWithOneErrorLine()
        {
            Rules("Mod/Loot", Counted("Loot", 9, 9, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, 0, B(Cargo, 10, 0), B(Cargo, 10, 1));
            Grid(1, 11, 0, 1, B(Cargo, 11, 0));
            _world.On["Blocks 10"] = () => { throw new InvalidOperationException("listing broke\nhere"); };
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10", "Blocks 11", "Fill 1100 Loot" }, Tick());
            Assert.Equal(2, _lines.Count);
            Assert.StartsWith("Scrapyard: error: loot: cluster 1, structure 0, grid 10: listing its blocks: System.InvalidOperationException: listing broke here", _lines[0]);
            Assert.DoesNotContain("\n", _lines[0]);
            Assert.DoesNotContain("\r", _lines[0]);
            Assert.Equal(Summary(1, 1, 0, 0), _lines[1]);
        }

        [Fact]
        public void AWorldThatThrowsInFillOrAddDatapadLeavesThatBlockAndGoesOn()
        {
            Stories("Mod/S", "A", "B");
            Rules("Mod/Loot", With(Counted("Loot", 9, 9, Cargo), "Mod/S", 9, 9), Counted("Plain", 9, 9, Drill));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0), B(Cargo, 10, 1), B(Drill, 10, 2), B(Drill, 10, 3));
            _world.On["Fill 1000 Loot"] = () => { throw new InvalidOperationException("fill broke"); };
            _world.On["Datapad 1001"] = () => { throw new InvalidOperationException("datapad broke"); };
            _world.On["Fill 1002 Plain"] = () => { throw new InvalidOperationException("plain fill broke"); };
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot", "Fill 1001 Loot", "Datapad 1001", "Fill 1002 Plain", "Fill 1003 Plain" }, Tick());
            Assert.Equal(4, _lines.Count);
            Assert.StartsWith("Scrapyard: error: loot: cluster 1, structure 0, grid 10, block 1000: filling it from 'Loot': System.InvalidOperationException: fill broke", _lines[0]);
            Assert.StartsWith("Scrapyard: error: loot: cluster 1, structure 0, grid 10, block 1001: adding the datapad '" + _world.Titles[0] + "': System.InvalidOperationException: datapad broke", _lines[1]);
            Assert.StartsWith("Scrapyard: error: loot: cluster 1, structure 0, grid 10, block 1002: filling it from 'Plain': System.InvalidOperationException: plain fill broke", _lines[2]);
            Assert.All(_lines, line => Assert.DoesNotContain("\n", line));
            Assert.Equal(Summary(1, 2, 2, 0) + ", 2 datapads left out", _lines[3]);
        }

        [Fact]
        public void AMissingContainerTypeIsSaidOncePerClusterAndNameAndEveryBlockIsTried()
        {
            Rules("Mod/Loot", Counted("Bad", 9, 9, Cargo), Counted("Worse", 9, 9, Drill));
            _world.Containers["Bad"] = LootOutcome.NoContainerType;
            _world.Containers["Worse"] = LootOutcome.NoContainerType;
            ClusterPlan one = Open(1, 2);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Grid(1, 11, 1, B(Cargo, 11, 0), B(Drill, 11, 1));
            Add(1, one);
            ClusterPlan two = Open(2, 1);
            Grid(2, 20, 0, B(Cargo, 20, 0));
            Add(2, two);

            List<string> calls = RunOut();
            Assert.Equal(new[] { "Fill 1000 Bad", "Fill 1100 Bad", "Fill 1101 Worse", "Fill 2000 Bad" }, calls.Where(c => c.StartsWith("Fill", StringComparison.Ordinal)));
            Assert.Equal(new[]
            {
                "Scrapyard: error: loot: cluster 1: no usable container type 'Bad'",
                "Scrapyard: error: loot: cluster 1: no usable container type 'Worse'",
                Summary(1, 0, 3, 0),
                "Scrapyard: error: loot: cluster 2: no usable container type 'Bad'",
                Summary(2, 0, 1, 0),
            }, _lines);
        }

        // --- datapads -----------------------------------------------------------------------

        [Fact]
        public void ADatapadIsAddedOnlyAfterADoneFillAndOnlyTheRollsDatapadsAreLeftOut()
        {
            Stories("Mod/S", "S1", "S2", "S3", "S4", "S5");
            Rules("Mod/Loot", With(Counted("Loot", 9, 9, Cargo), "Mod/S", 5, 5), Counted("Plain", 1, 1, Drill));
            ClusterPlan plan = Open(1, 2);
            Grid(1, 10, 0, 0, B(Cargo, 10, 0), B(Cargo, 10, 1), B(Cargo, 10, 2), B(Cargo, 10, 3), B(Drill, 10, 4));
            Grid(1, 11, 0, 1, B(Cargo, 11, 0));
            Grid(1, 20, 1, B(Cargo, 20, 0));
            _world.Datapads[1001] = false;
            _world.On["Datapad 1002"] = () => { throw new InvalidOperationException("datapad broke"); };
            _world.Answers[1003] = new LootResult(LootOutcome.NothingGenerated);
            _world.Answers[1004] = new LootResult(LootOutcome.Gone);
            // Passed over by the table: its grid is claimed after the roll.
            _world.On["Fill 1000 Loot"] = () => _table.SetClaimed(11, true);
            Add(1, plan);

            Wait();
            Assert.Equal(new[]
            {
                "Blocks 10", "Blocks 11",
                "Fill 1000 Loot", "Datapad 1000",
                "Fill 1001 Loot", "Datapad 1001",
                "Fill 1002 Loot", "Datapad 1002",
                "Fill 1003 Loot",
                "Fill 1004 Plain",
                // The second piece: the five stories are used, also those that did not arrive.
                "Blocks 20", "Fill 2000 Loot",
            }, Tick());
            Assert.Equal(3, _world.Titles.Distinct().Count());
            Assert.Equal(2, _lines.Count);
            Assert.StartsWith("Scrapyard: error: loot: cluster 1, structure 0, grid 10, block 1002: adding the datapad '", _lines[0]);
            Assert.Equal(Summary(1, 4, 3, 1) + ", 4 datapads left out", _lines[1]);
        }

        [Fact]
        public void StoriesAreUsedAcrossThePiecesOfAClusterAndNotAcrossClusters()
        {
            Stories("Mod/S", "A");
            Rules("Mod/Loot", With(Counted("Loot", 1, 1, Cargo), "Mod/S", 1, 1));
            ClusterPlan one = Open(1, 2);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Grid(1, 11, 1, B(Cargo, 11, 0));
            Add(1, one);
            ClusterPlan two = Open(2, 1);
            Grid(2, 20, 0, B(Cargo, 20, 0));
            Add(2, two);

            Assert.Equal(new[]
            {
                "Blocks 10", "Fill 1000 Loot", "Datapad 1000",
                "Blocks 11", "Fill 1100 Loot",
                "Blocks 20", "Fill 2000 Loot", "Datapad 2000",
            }, RunOut());
            Assert.Equal(new[] { "A", "A" }, _world.Titles);
        }

        [Theory]
        [InlineData("Failed")]
        [InlineData("NoContainerType")]
        [InlineData("Gone")]
        [InlineData("Claimed")]
        [InlineData("throw")]
        public void EveryAnswerThatLeavesABlockLeavesOutItsDatapad(string answer)
        {
            Stories("Mod/S", "A");
            Rules("Mod/Loot", With(Counted("Loot", 1, 1, Cargo), "Mod/S", 1, 1));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            if (answer == "throw")
                Once("Fill 1000 Loot", () => { throw new InvalidOperationException("broke"); });
            else
                _world.Answers[1000] = new LootResult((LootOutcome)Enum.Parse(typeof(LootOutcome), answer), "broke");
            Add(1, plan);

            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot" }, RunOut());
            Assert.Equal(Summary(1, 0, 1, 0) + ", 1 datapads left out", _lines.Last());
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void DatapadsStillToAddAreCountedDownWhateverCameOfTheFirst(bool datapadRefused)
        {
            _settings.ContainersPerTick = 1;
            Stories("Mod/S", "A", "B");
            Rules("Mod/Loot", With(Counted("Loot", 2, 2, Cargo), "Mod/S", 2, 2));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0), B(Cargo, 10, 1));
            if (datapadRefused)
                _world.Datapads[1000] = false;
            else
                _world.Answers[1000] = new LootResult(LootOutcome.Failed, "broke");
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10" }, Tick());
            Assert.Equal(datapadRefused ? new[] { "Fill 1000 Loot", "Datapad 1000" } : new[] { "Fill 1000 Loot" }, Tick());
            _table.Remove(10);
            Assert.Empty(Tick());
            string ended = ", 2 datapads left out, ended before its loot was done";
            Assert.Equal(datapadRefused ? Summary(1, 1, 1, 0) + ended : Summary(1, 0, 2, 0) + ended, _lines.Last());
        }

        // --- calls from inside a world call ------------------------------------------------------

        [Theory]
        [InlineData(0, "Update")]
        [InlineData(1, "Update")]
        [InlineData(2, "Update")]
        [InlineData(3, "Update")]
        [InlineData(0, "AddSame")]
        [InlineData(1, "AddSame")]
        [InlineData(2, "AddSame")]
        [InlineData(3, "AddSame")]
        [InlineData(0, "AddNew")]
        [InlineData(1, "AddNew")]
        [InlineData(2, "AddNew")]
        [InlineData(3, "AddNew")]
        public void CallsFromInsideAWorldCallDoNothingTwiceAndAnAddedClusterIsDoneInItsTurn(int at, string action)
        {
            ClusterPlan one = TwoFills();
            ClusterPlan two = Open(2, 1);
            Grid(2, 20, 0, B(Cargo, 20, 0));
            _table.Placed(2);
            Action act;
            if (action == "Update")
                act = () => _queue.Update();
            else if (action == "AddSame")
                act = () => _queue.Add(1, one, new[] { PieceOutcome.Added });
            else
                act = () => _queue.Add(2, two, new[] { PieceOutcome.Added });
            Once(TwoFillsCalls[at], act);

            Wait();
            Assert.Equal(TwoFillsCalls, Tick());
            Assert.Equal(new[] { Summary(1, 2, 0, 1) }, _lines);
            if (action == "AddNew")
            {
                // Added at the third tick, so begun three ticks later.
                Assert.Equal(1, _queue.Pending);
                Assert.Empty(Tick());
                Assert.Empty(Tick());
                // Its own stories: the one story of the first cluster is its too.
                Assert.Equal(new[] { "Blocks 20", "Fill 2000 Loot", "Datapad 2000" }, Tick());
                Assert.Equal(new[] { Summary(1, 2, 0, 1), Summary(2, 1, 0, 1) }, _lines);
            }

            Assert.Equal(0, _queue.Pending);
            for (int i = 0; i < 3; i++)
                Assert.Empty(Tick());
        }
    }
}
