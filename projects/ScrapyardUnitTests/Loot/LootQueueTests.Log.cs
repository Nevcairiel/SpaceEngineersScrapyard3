using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Scrapyard.Engine.Loot;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Xunit;

namespace Scrapyard.UnitTests.Loot
{
    public partial class LootQueueTests
    {
        // --- the log ------------------------------------------------------------------------

        private void TwoClustersOneWithAFailedFill()
        {
            Rules("Mod/Loot", Counted("Loot", 9, 9, Cargo));
            ClusterPlan one = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0), B(Cargo, 10, 1));
            _world.Answers[1000] = new LootResult(LootOutcome.Failed, "broke");
            Add(1, one);
            ClusterPlan two = Open(2, 1);
            Grid(2, 20, 0, B(Cargo, 20, 0));
            Add(2, two);
        }

        [Fact]
        public void ALogThatThrowsLosesItsLinesAndNothingElse()
        {
            var tried = new List<string>();
            _queue = new LootQueue(_content, _table, _world, _settings, line =>
            {
                tried.Add(line);
                throw new InvalidOperationException("the log broke");
            });
            TwoClustersOneWithAFailedFill();

            Wait();
            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot", "Fill 1001 Loot", "Blocks 20", "Fill 2000 Loot" }, Tick());
            Assert.Equal(new[]
            {
                "Scrapyard: error: loot: cluster 1, structure 0, grid 10, block 1000: filling it from 'Loot': broke",
                Summary(1, 1, 1, 0),
                Summary(2, 1, 0, 0),
            }, tried);
            Assert.Equal(0, _queue.Pending);
            Assert.Empty(Tick());
        }

        [Fact]
        public void ANullLogLosesTheLinesAndNothingElse()
        {
            _queue = new LootQueue(_content, _table, _world, _settings, null);
            TwoClustersOneWithAFailedFill();

            Wait();
            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot", "Fill 1001 Loot", "Blocks 20", "Fill 2000 Loot" }, Tick());
            Assert.Equal(0, _queue.Pending);
        }

        // --- the lines' texts ---------------------------------------------------------------

        [Fact]
        public void NumbersAreWrittenInTheInvariantCulture()
        {
            Rules("Mod/Loot", Counted("Loot", 2, 2, Cargo));
            ClusterPlan plan = Open(-5, 1);
            Grid(-5, -10, 0, B(Cargo, -10, 0), B(Cargo, -10, 1));
            _world.Answers[-1000] = new LootResult(LootOutcome.Failed, "broke");
            Add(-5, plan);

            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NegativeSign = "NEG";
            CultureInfo before = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = culture;
                Assert.Equal("NEG5", (-5L).ToString());
                RunOut();
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = before;
            }

            Assert.Equal(new[]
            {
                "Scrapyard: error: loot: cluster -5, structure 0, grid -10, block -1000: filling it from 'Loot': broke",
                "Scrapyard: loot: cluster -5: 1 filled, 1 left, 0 datapads",
            }, _lines);
        }

        [Fact]
        public void AnErrorLineHasTheExceptionsWholeText()
        {
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Once("Fill 1000 Loot", () => { throw new InvalidOperationException("outer", new ArgumentException("inner reason")); });
            Add(1, plan);

            RunOut();
            Assert.StartsWith("Scrapyard: error: loot: cluster 1, structure 0, grid 10, block 1000: filling it from 'Loot': System.InvalidOperationException: outer ---> System.ArgumentException: inner reason", _lines[0]);
            Assert.Contains("--- End of inner exception stack trace ---", _lines[0]);
            Assert.DoesNotContain("\n", _lines[0]);
        }

        [Fact]
        public void AMissingContainerTypeIsSaidOnceAlsoWhenTheLogThrowsOrCallsBack()
        {
            Rules("Mod/Loot", Counted("Bad", 9, 9, Cargo));
            _world.Containers["Bad"] = LootOutcome.NoContainerType;
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0), B(Cargo, 10, 1));
            Add(1, plan);
            _onLine = line =>
            {
                _queue.Update();
                throw new InvalidOperationException("the log broke");
            };

            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Bad", "Fill 1001 Bad" }, RunOut());
            Assert.Equal(new[] { "Scrapyard: error: loot: cluster 1: no usable container type 'Bad'", Summary(1, 0, 2, 0) }, _lines);
        }

        // --- calls from inside the log -----------------------------------------------------------

        [Theory]
        [InlineData("Update")]
        [InlineData("AddSame")]
        [InlineData("AddNew")]
        [InlineData("Unload")]
        public void CallsFromInsideTheLogDoNothingTwiceAndAnAddedClusterIsDoneInItsTurn(string action)
        {
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan one = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Add(1, one);
            ClusterPlan two = Open(2, 1);
            Grid(2, 20, 0, B(Cargo, 20, 0));
            Add(2, two);
            ClusterPlan three = Open(3, 1);
            Grid(3, 30, 0, B(Cargo, 30, 0));
            _table.Placed(3);
            if (action == "Update")
                _onLine = line => _queue.Update();
            else if (action == "AddSame")
                _onLine = line => _queue.Add(2, two, new[] { PieceOutcome.Added });
            else if (action == "AddNew")
                _onLine = line => _queue.Add(3, three, new[] { PieceOutcome.Added });
            else
                _onLine = line => _queue.Unload();

            Wait();
            if (action == "Unload")
            {
                Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot" }, Tick());
                Assert.Equal(new[] { Summary(1, 1, 0, 0) }, _lines);
                Assert.Equal(0, _queue.Pending);
                Assert.Empty(Tick());
                return;
            }

            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot", "Blocks 20", "Fill 2000 Loot" }, Tick());
            Assert.Equal(new[] { Summary(1, 1, 0, 0), Summary(2, 1, 0, 0) }, _lines);
            if (action == "AddNew")
            {
                Assert.Equal(1, _queue.Pending);
                Assert.Empty(Tick());
                Assert.Empty(Tick());
                Assert.Equal(new[] { "Blocks 30", "Fill 3000 Loot" }, Tick());
            }

            Assert.Equal(0, _queue.Pending);
            Assert.Empty(Tick());
        }
    }
}
