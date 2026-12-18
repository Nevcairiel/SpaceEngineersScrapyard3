using Scrapyard.Engine.Loot;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Xunit;

namespace Scrapyard.UnitTests.Loot
{
    public partial class LootQueueTests
    {
        // --- Add ----------------------------------------------------------------------------

        [Fact]
        public void AddTakesNothingWithoutPiecesOrWithAnAnchorThatFailedOrWasSkipped()
        {
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            _queue.Add(1, Plan(_theme), new PieceOutcome[0]);

            ClusterPlan failed = Open(2, 2);
            Grid(2, 20, 1, B(Cargo, 20, 0));
            Add(2, failed, PieceOutcome.Failed, PieceOutcome.Added);

            ClusterPlan skipped = Open(3, 1);
            Grid(3, 30, 0, B(Cargo, 30, 0));
            Add(3, skipped, PieceOutcome.Skipped);

            Assert.Equal(0, _queue.Pending);
            for (int i = 0; i < 6; i++)
                Assert.Empty(Tick());
            Assert.Empty(_lines);
        }

        [Fact]
        public void PiecesAreKeptUnderTheirIndexInThePlan()
        {
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan plan = Open(1, 4);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Grid(1, 40, 3, B(Cargo, 40, 0));
            Add(1, plan, PieceOutcome.Added, PieceOutcome.Failed, PieceOutcome.Skipped, PieceOutcome.Added);

            Wait();
            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot", "Blocks 40", "Fill 4000 Loot" }, Tick());
            Assert.Equal(new[] { Summary(1, 2, 0, 0) }, _lines);
        }

        [Fact]
        public void FewerOutcomesThanPiecesTakeThePiecesTheyName()
        {
            // The runner gives one outcome a piece; with fewer, the pieces without one are left out.
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan plan = Open(1, 3);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Grid(1, 20, 1, B(Cargo, 20, 0));
            Grid(1, 30, 2, B(Cargo, 30, 0));
            Add(1, plan, PieceOutcome.Added, PieceOutcome.Added);

            Wait();
            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot", "Blocks 20", "Fill 2000 Loot" }, Tick());
            Assert.Equal(new[] { Summary(1, 2, 0, 0) }, _lines);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(5)]
        [InlineData(60)]
        public void LootWaitsThroughTheConfiguredSplitWindow(int frames)
        {
            _queue = new LootQueue(_content, _table, _world, _settings, null, frames);
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Add(1, plan);
            long since = _table.Now;
            for (int i = 0; i < frames; i++) Assert.Empty(Tick());
            Assert.True(TrackingSettings.WithinSplitWindow(_table.Now, since, frames));
            Assert.False(TrackingSettings.WithinSplitWindow(_table.Now + 1, since, frames));
            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot" }, Tick());
        }

        [Fact]
        public void AddingTheSameIdDuringTheWaitKeepsItsTick()
        {
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Add(1, plan);

            Assert.Empty(Tick());
            _queue.Add(1, plan, new[] { PieceOutcome.Added });
            Assert.Empty(Tick());
            Assert.Equal(1, _queue.Pending);
            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot" }, Tick());
            Assert.Equal(new[] { Summary(1, 1, 0, 0) }, _lines);
        }

        [Fact]
        public void AddingTheSameIdInTheMiddleOfAPieceKeepsItsProgress()
        {
            _settings.ContainersPerTick = 1;
            Rules("Mod/Loot", Counted("Loot", 2, 2, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0), B(Cargo, 10, 1));
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10" }, Tick());
            _queue.Add(1, plan, new[] { PieceOutcome.Added });
            Assert.Equal(new[] { "Fill 1000 Loot" }, Tick());
            _queue.Add(1, plan, new[] { PieceOutcome.Added });
            Assert.Equal(new[] { "Fill 1001 Loot" }, Tick());
            Assert.Equal(0, _queue.Pending);
            Assert.Empty(Tick());
            Assert.Equal(new[] { Summary(1, 2, 0, 0) }, _lines);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public void WhileLootIsOffAddTakesNothing(int budget)
        {
            _settings.ContainersPerTick = budget;
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Add(1, plan);

            Assert.Equal(0, _queue.Pending);
            _settings.ContainersPerTick = 25;
            for (int i = 0; i < 5; i++)
                Assert.Empty(Tick());
        }

        // --- the wait -----------------------------------------------------------------------

        [Fact]
        public void AClusterIsBegunThreeTicksAfterItWasAddedAndNotBefore()
        {
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan first = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Add(1, first);

            Assert.Empty(Tick());
            // Added a tick later, so it waits a tick longer.
            ClusterPlan second = Open(2, 1);
            Grid(2, 20, 0, B(Cargo, 20, 0));
            Add(2, second);

            Assert.Empty(Tick());
            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot" }, Tick());
            Assert.Equal(1, _queue.Pending);
            Assert.Equal(new[] { "Blocks 20", "Fill 2000 Loot" }, Tick());
            Assert.Equal(0, _queue.Pending);
        }

        [Fact]
        public void APartOfAnOwnSplitAddedInTheLastTickOfTheWaitIsInTheRoll()
        {
            Rules("Mod/Loot", Counted("Loot", 2, 2, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Add(1, plan);

            Wait();
            Grid(1, 11, 0, -1, B(Cargo, 11, 0));
            Assert.Equal(new[] { "Blocks 10", "Blocks 11", "Fill 1000 Loot", "Fill 1100 Loot" }, Tick());
        }

        [Fact]
        public void ARecordStillPlacingWaitsAndHoldsUpTheClusterBehindIt()
        {
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan placing = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            _queue.Add(1, placing, new[] { PieceOutcome.Added });
            ClusterPlan ready = Open(2, 1);
            Grid(2, 20, 0, B(Cargo, 20, 0));
            Add(2, ready);

            for (int i = 0; i < 6; i++)
                Assert.Empty(Tick());
            Assert.Equal(2, _queue.Pending);

            _table.Placed(1);
            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot", "Blocks 20", "Fill 2000 Loot" }, Tick());
        }

        // --- whether a cluster is pending --------------------------------------------------------

        [Fact]
        public void IsPendingSaysWhetherTheClusterIsInTheQueue()
        {
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Assert.False(_queue.IsPending(1));
            Add(1, plan);

            Assert.True(_queue.IsPending(1));
            Assert.False(_queue.IsPending(2));
            RunOut();
            Assert.False(_queue.IsPending(1));
        }

        [Fact]
        public void IsPendingForAClusterBehindTheHeadAndABegunHeadAndNotInsideItsOwnLine()
        {
            _settings.ContainersPerTick = 1;
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan one = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Add(1, one);
            ClusterPlan two = Open(2, 1);
            Grid(2, 20, 0, B(Cargo, 20, 0));
            Add(2, two);

            Wait();
            Assert.Equal(new[] { "Blocks 10" }, Tick());
            Assert.True(_queue.IsPending(1));
            Assert.True(_queue.IsPending(2));

            bool? inside = null;
            _onLine = line => inside = _queue.IsPending(1);
            Assert.Equal(new[] { "Fill 1000 Loot" }, Tick());
            Assert.Equal(new[] { Summary(1, 1, 0, 0) }, _lines);
            Assert.False(inside.Value);
            Assert.True(_queue.IsPending(2));
        }
    }
}
