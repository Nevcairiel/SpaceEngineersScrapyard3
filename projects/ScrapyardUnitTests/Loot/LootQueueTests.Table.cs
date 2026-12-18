using System.Collections.Generic;
using Scrapyard.Engine.Loot;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Tracking;
using Xunit;

namespace Scrapyard.UnitTests.Loot
{
    public partial class LootQueueTests
    {
        // --- the table between calls --------------------------------------------------------

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AGridClaimedOrUntrackedAfterTheRollGetsNoCallAndItsBlocksAreLeft(bool untrack)
        {
            _settings.ContainersPerTick = 1;
            Rules("Mod/Loot", Counted("Loot", 9, 9, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, 0, B(Cargo, 10, 0), B(Cargo, 10, 1));
            Grid(1, 11, 0, 1, B(Cargo, 11, 0), B(Cargo, 11, 1));
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10", "Blocks 11" }, Tick());
            if (untrack)
                _table.Untrack(11);
            else
                _table.SetClaimed(11, true);
            Assert.Equal(new[] { "Fill 1000 Loot" }, Tick());
            Assert.Equal(new[] { "Fill 1001 Loot" }, Tick());
            Assert.Empty(Tick());
            Assert.Equal(1, _queue.Pending);
            Assert.Empty(Tick());
            Assert.Equal(0, _queue.Pending);
            Assert.Equal(new[] { Summary(1, 2, 2, 0) }, _lines);
        }

        [Fact]
        public void AClaimInsideAFillLeavesItsDatapadAndTheGridsOtherBlocks()
        {
            Stories("Mod/S", "A");
            Rules("Mod/Loot", With(Counted("Loot", 1, 1, Cargo), "Mod/S", 1, 1), Counted("Plain", 9, 9, Drill));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, 0, B(Cargo, 10, 0), B(Drill, 10, 1));
            Grid(1, 11, 0, 1, B(Drill, 11, 0));
            _world.On["Fill 1000 Loot"] = () => _table.SetClaimed(10, true);
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10", "Blocks 11", "Fill 1000 Loot", "Fill 1100 Plain" }, Tick());
            Assert.Equal(new[] { Summary(1, 2, 1, 0) + ", 1 datapads left out" }, _lines);
        }

        [Fact]
        public void AClaimInsideAListingKeepsTheClaimedGridFromBeingListed()
        {
            Rules("Mod/Loot", Counted("Loot", 9, 9, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, 0, B(Cargo, 10, 0));
            Grid(1, 11, 0, 1, B(Cargo, 11, 0));
            _world.On["Blocks 10"] = () => _table.SetClaimed(11, true);
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot" }, Tick());
            Assert.Equal(new[] { Summary(1, 1, 0, 0) }, _lines);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AGridThatIsNowAnotherClustersOrAnotherPiecesGetsNoCall(bool otherCluster)
        {
            _settings.ContainersPerTick = 1;
            Rules("Mod/Loot", Counted("Loot", 9, 9, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, 0, B(Cargo, 10, 0));
            Grid(1, 11, 0, 1, B(Cargo, 11, 0));
            Add(1, plan);
            _table.Open(2, Plan(_theme, _shed));

            Wait();
            Assert.Equal(new[] { "Blocks 10", "Blocks 11" }, Tick());
            _table.Untrack(11);
            _table.Add(otherCluster ? 2 : 1, new TrackedGrid { EntityId = 11, Piece = otherCluster ? 0 : 1, Grid = 0, Structure = "Mod/Shed", Ownable = true });
            Assert.Equal(new[] { "Fill 1000 Loot" }, Tick());
            Assert.Empty(Tick());
            Assert.Equal(0, _queue.Pending);
            Assert.Equal(new[] { Summary(1, 1, 1, 0) }, _lines);
        }

        [Fact]
        public void AGridClaimedWhenThePieceWasBegunIsNotListedWhenItIsUnclaimedMeanwhile()
        {
            Rules("Mod/Loot", Counted("Loot", 9, 9, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, 0, B(Cargo, 10, 0));
            Grid(1, 11, 0, 1, B(Cargo, 11, 0));
            _table.SetClaimed(11, true);
            Once("Blocks 10", () => _table.SetClaimed(11, false));
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot" }, Tick());
            Assert.Equal(new[] { Summary(1, 1, 0, 0) }, _lines);
        }

        [Fact]
        public void TheRecordsGridsChangedInsideAListingLeaveTheCopiedGridsToTheTableCheck()
        {
            Rules("Mod/Loot", Counted("Loot", 9, 9, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, 0, B(Cargo, 10, 0));
            Grid(1, 11, 0, 1, B(Cargo, 11, 0));
            Once("Blocks 10", () =>
            {
                Grid(1, 12, 0, 2, B(Cargo, 12, 0));
                _table.Remove(11);
            });
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot" }, Tick());
            Assert.Equal(new[] { Summary(1, 1, 0, 0) }, _lines);
        }

        // --- a record that goes -------------------------------------------------------------

        [Fact]
        public void ARecordThatGoesMidPieceCountsTheRestOfTheRollAndNeverListsTheLaterPiece()
        {
            _settings.ContainersPerTick = 1;
            Stories("Mod/S", "A");
            Rules("Mod/Loot", With(Counted("Loot", 1, 1, Cargo), "Mod/S", 1, 1), Counted("Plain", 2, 2, Drill));
            ClusterPlan plan = Open(1, 2);
            Grid(1, 10, 0, B(Drill, 10, 0), B(Cargo, 10, 1), B(Drill, 10, 2));
            Grid(1, 20, 1, B(Cargo, 20, 0));
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10" }, Tick());
            Assert.Equal(new[] { "Fill 1000 Plain" }, Tick());
            _table.Remove(10);
            _table.Remove(20);
            Assert.Null(_table.Cluster(1));
            Assert.Empty(Tick());
            Assert.Equal(0, _queue.Pending);
            Assert.Equal(new[] { Summary(1, 1, 2, 0) + ", 1 datapads left out, ended before its loot was done" }, _lines);
            for (int i = 0; i < 4; i++)
                Assert.Empty(Tick());
            Assert.Single(_lines);
        }

        [Fact]
        public void ARecordGoneDuringTheWaitIsTakenOutWithoutALine()
        {
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Add(1, plan);

            Assert.Empty(Tick());
            _table.Remove(10);
            Assert.Empty(Tick());
            Assert.Equal(0, _queue.Pending);
            Assert.Empty(Tick());
            Assert.Empty(_lines);
        }

        [Fact]
        public void ARecordWhoseEndIsHeldIsStillThere()
        {
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Add(1, plan);

            _table.HoldEnds();
            _table.Remove(10);
            Assert.Empty(Tick());
            Assert.Empty(Tick());
            Assert.Equal(1, _queue.Pending);

            _table.ReleaseEnds();
            Assert.Null(_table.Cluster(1));
            Assert.Empty(Tick());
            Assert.Equal(0, _queue.Pending);
            Assert.Empty(_lines);
        }

        [Fact]
        public void AClusterWhoseEndIsHeldIsWorkedOn()
        {
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan plan = Open(1, 1);
            // A grid without an ownable block, and the ownable one that keeps the cluster.
            _table.Add(1, new TrackedGrid { EntityId = 10, Piece = 0, Grid = 0, Structure = "Mod/Shed", Ownable = false });
            _world.Grids[10] = new List<LootBlock> { B(Cargo, 10, 0) };
            Grid(1, 11, 0, 1);
            Add(1, plan);

            _table.HoldEnds();
            _table.Remove(11);
            Assert.False(_table.Counts(_table.Cluster(1)));
            Wait();
            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot" }, Tick());
            Assert.Equal(new[] { Summary(1, 1, 0, 0) }, _lines);
            _table.ReleaseEnds();
            Assert.Null(_table.Cluster(1));
        }

        [Fact]
        public void ARecordThatGoesAfterADatapadWasAddedLeavesOutOnlyTheDatapadsStillToAdd()
        {
            _settings.ContainersPerTick = 1;
            Stories("Mod/S", "A", "B");
            Rules("Mod/Loot", With(Counted("Loot", 2, 2, Cargo), "Mod/S", 2, 2));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0), B(Cargo, 10, 1));
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10" }, Tick());
            Assert.Equal(new[] { "Fill 1000 Loot", "Datapad 1000" }, Tick());
            _table.Remove(10);
            Assert.Empty(Tick());
            Assert.Equal(new[] { Summary(1, 1, 1, 1) + ", 1 datapads left out, ended before its loot was done" }, _lines);
        }

        [Theory]
        [InlineData(25)]
        [InlineData(2)]
        public void ARecordGoneInsideTheLastFillOfTheLastPieceLeavesAsDone(int budget)
        {
            _settings.ContainersPerTick = budget;
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Once("Fill 1000 Loot", () => _table.Remove(10));
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot" }, Tick());
            Assert.Null(_table.Cluster(1));
            Assert.Equal(0, _queue.Pending);
            Assert.Equal(new[] { Summary(1, 1, 0, 0) }, _lines);
        }

        [Theory]
        [InlineData(25)]
        [InlineData(2)]
        public void ARecordGoneInsideTheLastFillOfAPieceWithAnotherDueEndsBeforeItsLootWasDone(int budget)
        {
            _settings.ContainersPerTick = budget;
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan plan = Open(1, 2);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Grid(1, 20, 1, B(Cargo, 20, 0));
            Once("Fill 1000 Loot", () =>
            {
                _table.Remove(10);
                _table.Remove(20);
            });
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot" }, Tick());
            if (budget == 2)
            {
                // The taking out costs a unit, which this update has no more of.
                Assert.Empty(_lines);
                Assert.Equal(1, _queue.Pending);
                Assert.Empty(Tick());
            }

            Assert.Equal(0, _queue.Pending);
            Assert.Equal(new[] { Summary(1, 1, 0, 0) + ", ended before its loot was done" }, _lines);
        }
    }
}
