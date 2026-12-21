using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Tracking;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Tracking
{
    public class ClusterTableTests
    {
        private readonly ClusterTable _table = new ClusterTable();
        private readonly List<long> _dropped = new List<long>();
        private readonly List<ClusterRecord> _ended = new List<ClusterRecord>();
        // What a handler does when it is told of a dropped grid, to call back into the table.
        private System.Action<long> _onDropped;
        // How many ended entries there were each time a cluster's end was reported.
        private readonly List<int> _endedEntriesAtEnd = new List<int>();

        public ClusterTableTests()
        {
            _table.GridDropped = id =>
            {
                _dropped.Add(id);
                if (_onDropped != null)
                    _onDropped(id);
            };
            _table.ClusterEnded = record =>
            {
                _ended.Add(record);
                _endedEntriesAtEnd.Add(_table.Ended.Count);
                // The table is done with it when it tells of its end.
                Assert.Null(_table.Cluster(record.Id));
                Assert.Empty(record.Grids);
            };
        }

        private static ClusterPlan Plan(Vector3D centre, bool theme = true)
        {
            var plan = new ClusterPlan
            {
                Theme = theme ? new ThemeDef { Mod = "A", Id = "Farm" } : null,
                Seed = 42,
                Site = centre + new Vector3D(0, 5, 0),
                Centre = centre,
                Radius = 60,
            };
            plan.Pieces.Add(new PlannedPiece { Structure = new StructureDef { Mod = "A", Id = "Barn" } });
            return plan;
        }

        private ClusterRecord Open(Vector3D centre = default(Vector3D))
        {
            return _table.Open(_table.TakeId(), Plan(centre));
        }

        private void Add(ClusterRecord record, long entityId, bool ownable)
        {
            _table.Add(record.Id, new TrackedGrid { EntityId = entityId, Piece = 0, Grid = 0, Structure = "A/Barn", Ownable = ownable });
        }

        private bool IsLive(ClusterRecord record)
        {
            return _table.Cluster(record.Id) != null;
        }

        private bool IsTracked(long entityId)
        {
            TrackedGrid grid;
            return _table.Find(entityId, out grid) != null;
        }

        private void Ticks(long count)
        {
            for (long i = 0; i < count; i++)
                _table.Tick();
        }

        [Fact]
        public void OpeningTakesWhatThePlanSays()
        {
            Ticks(7);
            var centre = new Vector3D(100, 200, 300);
            ClusterRecord record = _table.Open(5, Plan(centre));

            Assert.Equal(5, record.Id);
            Assert.Equal("A/Farm", record.Theme);
            Assert.Equal("A/Barn", record.Structure);
            Assert.Equal(42, record.Seed);
            Assert.Equal(centre + new Vector3D(0, 5, 0), record.Site);
            Assert.Equal(centre, record.Centre);
            Assert.Equal(60, record.Radius);
            Assert.Equal(7, record.Spawned);
            Assert.True(record.Placing);
            Assert.True(record.OnlyUnownable);
            Assert.Empty(record.Grids);
            Assert.Same(record, _table.Cluster(5));
            Assert.Equal(new[] { record }, _table.Live);
        }

        [Fact]
        public void DiscoveryBelongsToTheLiveRecord()
        {
            ClusterPlan plan = Plan(Vector3D.Zero);
            ClusterRecord record = _table.Open(_table.TakeId(), plan);
            Assert.False(record.Discovered);
            record.Discovered = true;
            Add(record, 10, true);
            Add(record, 11, true);
            _table.Placed(record.Id);

            Assert.Same(record, _table.Open(record.Id, plan));
            Assert.True(record.Discovered);
            _table.SetClaimed(10, true);
            Assert.True(_table.Cluster(record.Id).Discovered);
            _table.Remove(10);
            Assert.True(_table.Cluster(record.Id).Discovered);
            Assert.False(_table.Open(_table.TakeId(), plan).Discovered);
        }

        [Fact]
        public void APlanWithoutAThemeGivesNoTheme()
        {
            ClusterRecord record = _table.Open(1, Plan(Vector3D.Zero, theme: false));
            Assert.Null(record.Theme);
            Assert.Equal("A/Barn", record.Structure);
        }

        [Fact]
        public void AGridIsFoundWithItsCluster()
        {
            ClusterRecord record = Open();
            Add(record, 10, true);

            TrackedGrid grid;
            Assert.Same(record, _table.Find(10, out grid));
            Assert.Equal(10, grid.EntityId);
            Assert.Null(_table.Find(11, out grid));
            Assert.Null(grid);
        }

        [Fact]
        public void AGridThatIsTrackedAlreadyIsNotAddedAgain()
        {
            ClusterRecord first = Open();
            ClusterRecord second = Open();
            Add(first, 10, true);
            Add(first, 10, true);
            Add(second, 10, true);

            TrackedGrid grid;
            Assert.Single(first.Grids);
            Assert.Empty(second.Grids);
            Assert.Same(first, _table.Find(10, out grid));
        }

        [Fact]
        public void AMixedClusterCountsUntilItsOwnableGridIsClaimed()
        {
            Ticks(3);
            ClusterRecord record = Open(new Vector3D(1, 2, 3));
            Add(record, 10, true);
            Add(record, 11, false);
            _table.Placed(record.Id);
            Assert.True(_table.Counts(record));
            Assert.False(record.OnlyUnownable);
            Ticks(4);

            _table.SetClaimed(10, true);

            Assert.False(IsLive(record));
            Assert.Empty(_table.Live);
            EndedCluster ended = Assert.Single(_table.Ended);
            Assert.Equal(new Vector3D(1, 2, 3), ended.Centre);
            Assert.Equal(60, ended.Radius);
            Assert.Equal(7, ended.Ended);
            Assert.False(IsTracked(10));
            Assert.False(IsTracked(11));
            Assert.Equal(new long[] { 10, 11 }, _dropped);
            Assert.Equal(new[] { record }, _ended);
        }

        [Fact]
        public void AGridThatIsNoLongerClaimedCountsAgainWhileTheClusterLives()
        {
            ClusterRecord record = Open();
            Add(record, 10, true);
            Add(record, 11, true);
            _table.Placed(record.Id);

            _table.SetClaimed(10, true);
            Assert.True(IsLive(record));
            _table.SetClaimed(10, false);
            TrackedGrid grid;
            _table.Find(10, out grid);
            Assert.False(grid.Claimed);
            Assert.True(_table.Counts(record));

            _table.SetClaimed(10, true);
            _table.SetClaimed(11, true);
            Assert.False(IsLive(record));

            // It has ended and stays ended.
            _table.SetClaimed(10, false);
            _table.SetClaimed(11, false);
            Assert.False(IsLive(record));
            Assert.Single(_table.Ended);
            Assert.Single(_ended);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AClusterOfUnownableGridsEndsWithItsLastGrid(bool untrack)
        {
            ClusterRecord record = Open();
            Add(record, 10, false);
            Add(record, 11, false);
            _table.Placed(record.Id);
            Assert.True(record.OnlyUnownable);
            Assert.True(_table.Counts(record));

            // Claiming changes nothing where nothing can be owned.
            _table.SetClaimed(10, true);
            _table.SetClaimed(11, true);
            Assert.True(IsLive(record));

            _table.Remove(10);
            Assert.True(IsLive(record));
            Assert.False(IsTracked(10));
            if (untrack)
                _table.Untrack(11);
            else
                _table.Remove(11);
            Assert.False(IsLive(record));
            Assert.Single(_table.Ended);
            Assert.Equal(new long[] { 10, 11 }, _dropped);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AMixedClusterEndsWithItsLastOwnableGrid(bool untrack)
        {
            ClusterRecord record = Open();
            Add(record, 10, true);
            Add(record, 11, false);
            Add(record, 12, false);
            _table.Placed(record.Id);

            if (untrack)
                _table.Untrack(10);
            else
                _table.Remove(10);

            Assert.False(IsLive(record));
            Assert.False(IsTracked(11));
            Assert.False(IsTracked(12));
            Assert.Equal(new long[] { 10, 11, 12 }, _dropped);
        }

        [Fact]
        public void AnUnownableAnchorAloneDoesNotEndAClusterThatIsBeingPlaced()
        {
            ClusterRecord record = Open();
            Add(record, 10, false);
            Assert.True(IsLive(record));
            Assert.True(_table.Counts(record));

            // Nor does anything else while it is being placed: its only grid goes, and the
            // next one comes claimed.
            _table.Remove(10);
            Assert.True(IsLive(record));
            Add(record, 10, false);
            _table.Add(record.Id, new TrackedGrid { EntityId = 12, Ownable = true, Claimed = true });
            Assert.False(_table.Counts(record));
            Assert.True(IsLive(record));

            Add(record, 11, true);
            _table.Placed(record.Id);

            Assert.True(IsLive(record));
            Assert.False(record.Placing);
            Assert.False(record.OnlyUnownable);
            Assert.True(_table.Counts(record));
        }

        [Fact]
        public void AClusterPlacedWithUnownableGridsOnlyCounts()
        {
            ClusterRecord record = Open();
            Add(record, 10, false);
            _table.Placed(record.Id);

            Assert.True(IsLive(record));
            Assert.True(record.OnlyUnownable);
            Assert.True(_table.Counts(record));
        }

        [Fact]
        public void AGridCountsWhenOwnableAndNotClaimedOrInAClusterOfUnownableGridsOnly()
        {
            ClusterRecord mixed = Open();
            Add(mixed, 10, true);
            Add(mixed, 11, true);
            Add(mixed, 12, false);
            _table.SetClaimed(11, true);
            ClusterRecord fences = Open();
            Add(fences, 20, false);

            TrackedGrid grid;
            _table.Find(10, out grid);
            Assert.True(_table.Counts(mixed, grid));
            _table.Find(11, out grid);
            Assert.False(_table.Counts(mixed, grid));
            _table.Find(12, out grid);
            Assert.False(_table.Counts(mixed, grid));
            _table.Find(20, out grid);
            Assert.True(_table.Counts(fences, grid));

            // A claim on a grid of a cluster of unownable grids only does not take it out.
            _table.SetClaimed(20, true);
            Assert.True(_table.Counts(fences, grid));
        }

        [Fact]
        public void AnOwnableGridThatCameAndWentWhilePlacingEndsTheClusterWhenPlaced()
        {
            ClusterRecord record = Open();
            Add(record, 10, false);
            Add(record, 11, true);
            _table.Remove(11);
            Assert.True(IsLive(record));
            Assert.False(record.OnlyUnownable);

            _table.Placed(record.Id);

            Assert.False(IsLive(record));
            Assert.Single(_table.Ended);
            Assert.False(IsTracked(10));
        }

        [Fact]
        public void AClaimWhilePlacingEndsTheClusterWhenPlaced()
        {
            ClusterRecord record = Open();
            Add(record, 10, true);
            _table.SetClaimed(10, true);
            Assert.True(IsLive(record));

            _table.Placed(record.Id);
            Assert.False(IsLive(record));
        }

        [Fact]
        public void TheOnlyOwnableGridLosingItsOwnableBlocksEndsThePlacedCluster()
        {
            ClusterRecord record = Open();
            Add(record, 10, true);
            Add(record, 11, false);
            _table.Placed(record.Id);

            _table.SetOwnable(10, false);

            Assert.False(IsLive(record));
        }

        [Fact]
        public void AGridThatLostItsLastOwnerEndsItsClusterForGood()
        {
            ClusterRecord record = Open();
            Add(record, 10, true);
            Add(record, 11, false);
            _table.Placed(record.Id);

            _table.SetOwned(10, true);
            Assert.True(IsLive(record));
            _table.SetOwned(10, false);

            Assert.False(IsLive(record));
            Assert.Equal(new[] { record }, _ended);
            Assert.Single(_table.Ended);
            Assert.Equal(1, _table.CountNear(Vector3D.Zero, 10));

            _table.SetOwned(10, true);
            Assert.False(IsLive(record));
            Assert.Single(_table.Ended);
        }

        [Fact]
        public void AGridNeverSeenWithAnOwnerKeepsCounting()
        {
            // As before the game has worked out its owners, or in a world that was loaded without any.
            ClusterRecord record = Open();
            Add(record, 10, true);
            _table.Placed(record.Id);

            _table.SetOwned(10, false);
            _table.SetOwned(10, false);

            Assert.True(_table.Counts(record));
            Assert.True(IsLive(record));
            _table.SetOwned(99, true);
            _table.SetOwned(99, false);
            Assert.True(IsLive(record));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AClusterLivesUntilItsLastOwnableGridIsStrippedOrClaimed(bool claim)
        {
            ClusterRecord record = Open();
            Add(record, 10, true);
            Add(record, 11, true);
            _table.Placed(record.Id);
            _table.SetOwned(10, true);
            _table.SetOwned(11, true);

            _table.SetOwned(10, false);
            Assert.True(IsLive(record));
            // Nothing makes the stripped grid count again.
            _table.SetOwned(10, true);
            _table.SetClaimed(10, false);

            if (claim)
                _table.SetClaimed(11, true);
            else
                _table.SetOwned(11, false);
            Assert.False(IsLive(record));
        }

        [Fact]
        public void OwnersNeverChangeAClusterOfUnownableGrids()
        {
            ClusterRecord record = Open();
            Add(record, 10, false);
            _table.Placed(record.Id);

            _table.SetOwned(10, true);
            TrackedGrid grid;
            _table.Find(10, out grid);
            Assert.False(grid.Ownable);
            Assert.True(record.OnlyUnownable);

            _table.SetOwned(10, false);
            Assert.True(_table.Counts(record));
            Assert.True(IsLive(record));
        }

        [Fact]
        public void AnOwnerLostWhilePlacingEndsTheClusterWhenPlaced()
        {
            ClusterRecord record = Open();
            Add(record, 10, true);
            _table.SetOwned(10, true);
            _table.SetOwned(10, false);
            Assert.True(IsLive(record));

            _table.Placed(record.Id);
            Assert.False(IsLive(record));
        }

        [Fact]
        public void AnOwnerLostWhileTheEndsAreHeldIsDecidedAtTheRelease()
        {
            ClusterRecord record = Open();
            Add(record, 10, true);
            Add(record, 11, true);
            _table.Placed(record.Id);
            _table.SetOwned(10, true);
            _table.SetClaimed(11, true);

            // The claim on the other grid was given up in the same batch.
            _table.HoldEnds();
            _table.SetOwned(10, false);
            Assert.False(_table.Counts(record));
            _table.SetClaimed(11, false);
            _table.ReleaseEnds();
            Assert.True(IsLive(record));

            _table.SetOwned(11, true);
            _table.HoldEnds();
            _table.SetOwned(11, false);
            Assert.True(IsLive(record));
            _table.ReleaseEnds();
            Assert.False(IsLive(record));
            Assert.Single(_ended);
        }

        [Fact]
        public void AGridGettingAnOwnableBlockMakesAMixedCluster()
        {
            ClusterRecord record = Open();
            Add(record, 10, false);
            Add(record, 11, false);
            _table.Placed(record.Id);

            _table.SetOwnable(10, true);

            Assert.False(record.OnlyUnownable);
            Assert.True(IsLive(record));

            // Now the unownable grid alone no longer holds it.
            _table.Remove(10);
            Assert.False(IsLive(record));
        }

        [Fact]
        public void PlacedWithEveryGridGoneEndsTheCluster()
        {
            ClusterRecord record = Open();
            Add(record, 10, false);
            _table.Remove(10);
            Assert.True(IsLive(record));

            _table.Placed(record.Id);

            Assert.False(IsLive(record));
            Assert.Single(_table.Ended);
        }

        [Fact]
        public void PlacedWithoutAnyGridEndsTheCluster()
        {
            ClusterRecord record = Open();
            _table.Placed(record.Id);
            Assert.False(IsLive(record));
            Assert.Single(_ended);
        }

        [Fact]
        public void ADiscardedClusterLeavesNothing()
        {
            var centre = new Vector3D(500, 0, 0);
            ClusterRecord record = Open(centre);
            Add(record, 10, true);
            Add(record, 11, false);
            Assert.Equal(1, _table.CountNear(centre, 10));

            _table.Discard(record.Id);

            Assert.False(IsLive(record));
            Assert.Empty(_table.Live);
            Assert.Empty(_table.Ended);
            Assert.False(IsTracked(10));
            Assert.False(IsTracked(11));
            Assert.Equal(0, _table.CountNear(centre, 10));
            Assert.Equal(new long[] { 10, 11 }, _dropped);
            Assert.Empty(_ended);
        }

        [Fact]
        public void DiscardDoesNothingToAPlacedCluster()
        {
            ClusterRecord record = Open();
            Add(record, 10, true);
            _table.Placed(record.Id);

            _table.Discard(record.Id);

            Assert.True(IsLive(record));
            Assert.True(IsTracked(10));
            Assert.Empty(_dropped);
        }

        [Fact]
        public void WhatNothingKnowsChangesNothing()
        {
            ClusterRecord record = Open();
            Add(record, 10, true);
            _table.Placed(record.Id);

            _table.Add(99, new TrackedGrid { EntityId = 50, Ownable = true });
            _table.Remove(50);
            _table.Untrack(50);
            _table.SetClaimed(50, true);
            _table.SetOwnable(50, false);
            _table.Placed(99);
            _table.Discard(99);

            Assert.False(IsTracked(50));
            Assert.True(IsLive(record));
            Assert.Single(record.Grids);
            Assert.Empty(_table.Ended);
            Assert.Empty(_dropped);
            Assert.Empty(_ended);
        }

        [Fact]
        public void AGridOfAnEndedClusterIsNoLongerKnown()
        {
            ClusterRecord record = Open();
            Add(record, 10, true);
            Add(record, 11, false);
            _table.Placed(record.Id);
            _table.Remove(10);
            _dropped.Clear();

            // Events that come late for the grids of a cluster that has ended.
            _table.Remove(11);
            _table.SetClaimed(11, true);
            _table.Add(record.Id, new TrackedGrid { EntityId = 12, Ownable = true });

            Assert.False(IsTracked(12));
            Assert.Empty(_dropped);
            Assert.Single(_table.Ended);
            Assert.Single(_ended);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(4)]
        public void LoadedEndedRowsUseTheCurrentWorldMemory(int memory)
        {
            _table.Placed(Open(new Vector3D(1, 0, 0)).Id);
            var table = TableText.Read(TableText.Write(_table), out var error);
            Assert.Null(error);
            for (int i = 0; i < memory; i++) table.Tick(memory);
            Assert.Single(table.Ended);
            table.Tick(memory);
            Assert.Empty(table.Ended);
        }

        [Fact]
        public void AnEndedEntryIsForgottenAfterTheMemory()
        {
            ClusterRecord record = Open(new Vector3D(1, 0, 0));
            _table.Placed(record.Id);
            Ticks(10);
            ClusterRecord later = Open(new Vector3D(2, 0, 0));
            _table.Placed(later.Id);
            Assert.Equal(2, _table.Ended.Count);

            Ticks(TrackingSettings.EndedClusterMemoryTicks - 10);
            Assert.Equal(2, _table.Ended.Count);

            _table.Tick();
            Assert.Equal(new Vector3D(2, 0, 0), Assert.Single(_table.Ended).Centre);

            Ticks(9);
            Assert.Single(_table.Ended);
            _table.Tick();
            Assert.Empty(_table.Ended);

            // Ten minutes of 60 ticks a second, whatever the constant says.
            Assert.Equal(36000L, TrackingSettings.EndedClusterMemoryTicks);
        }

        [Fact]
        public void AnEndIsReportedOnceItsEntryIsMade()
        {
            ClusterRecord record = Open();
            Add(record, 10, true);
            _table.Placed(record.Id);
            _table.Remove(10);

            Assert.Equal(new[] { 1 }, _endedEntriesAtEnd);
        }

        [Fact]
        public void AHandlerThatEndsTheClusterItIsToldOfEndsItOnce()
        {
            ClusterRecord record = Open();
            Add(record, 10, true);
            Add(record, 11, true);
            _table.Placed(record.Id);
            _onDropped = id =>
            {
                if (id == 10)
                    _table.Remove(11);
            };

            _table.Remove(10);

            Assert.False(IsLive(record));
            Assert.Single(_table.Ended);
            Assert.Single(_ended);
            Assert.Equal(new long[] { 10, 11 }, _dropped);
        }

        [Fact]
        public void AHandlerMayChangeTheTableWhileItIsBroughtToTheWorld()
        {
            ClusterRecord first = Open();
            Add(first, 10, true);
            Add(first, 11, true);
            Add(first, 12, true);
            _table.Placed(first.Id);
            ClusterRecord second = Open();
            Add(second, 20, true);
            _table.Placed(second.Id);
            _onDropped = id =>
            {
                if (id != 12)
                    return;
                _table.Remove(10);
                _table.Remove(11);
                _table.Remove(20);
            };

            _table.Loaded(id => id != 12, id => false);

            Assert.Empty(_table.Live);
            Assert.Equal(2, _table.Ended.Count);
            Assert.Equal(2, _ended.Count);
        }

        [Fact]
        public void AGridDroppedHandlerThatThrowsLeavesTheTableItsChangeFinished()
        {
            ClusterRecord record = Open();
            Add(record, 10, true);
            _table.Placed(record.Id);
            var thrown = new InvalidOperationException("the handler throws");
            _onDropped = id => { throw thrown; };

            Assert.Same(thrown, Assert.Throws<InvalidOperationException>(() => _table.Remove(10)));

            // The end was looked for all the same: the record has ended, not been left live with no grid.
            Assert.False(IsLive(record));
            Assert.Single(_table.Ended);
            Assert.Equal(new[] { record }, _ended);
        }

        [Fact]
        public void EveryGridOfAnEndIsReportedAndTheEndRaisedWhenAHandlerThrows()
        {
            // The cluster ends with its last ownable grid, and its two unownable grids are dropped with it.
            ClusterRecord record = Open();
            Add(record, 10, true);
            Add(record, 11, false);
            Add(record, 12, false);
            _table.Placed(record.Id);
            var first = new InvalidOperationException("first");
            _onDropped = id =>
            {
                if (id == 11)
                    throw first;
                if (id == 12)
                    throw new InvalidOperationException("second");
            };

            Assert.Same(first, Assert.Throws<InvalidOperationException>(() => _table.Remove(10)));

            Assert.Equal(new long[] { 10, 11, 12 }, _dropped);
            Assert.Equal(new[] { record }, _ended);
            Assert.False(IsTracked(11));
            Assert.False(IsTracked(12));
        }

        [Fact]
        public void ADiscardReportsEveryGridWhenAHandlerThrows()
        {
            ClusterRecord record = Open();
            Add(record, 10, true);
            Add(record, 11, true);
            _onDropped = id =>
            {
                if (id == 10)
                    throw new InvalidOperationException("the handler throws");
            };

            Assert.Throws<InvalidOperationException>(() => _table.Discard(record.Id));

            Assert.Equal(new long[] { 10, 11 }, _dropped);
            Assert.False(IsLive(record));
            Assert.False(IsTracked(11));
            Assert.Empty(_table.Ended);
        }

        [Fact]
        public void AClusterEndedHandlerThatThrowsKeepsNoOtherEndOfALoadFromHappening()
        {
            ClusterRecord first = Open();
            Add(first, 10, true);
            _table.Placed(first.Id);
            ClusterRecord second = Open();
            Add(second, 20, true);
            _table.Placed(second.Id);
            var thrown = new InvalidOperationException("the handler throws");
            _table.ClusterEnded = record =>
            {
                _ended.Add(record);
                if (record == first)
                    throw thrown;
            };

            Assert.Same(thrown, Assert.Throws<InvalidOperationException>(() => _table.Loaded(id => false, id => false)));

            Assert.Empty(_table.Live);
            Assert.Equal(2, _table.Ended.Count);
            Assert.Equal(new[] { first, second }, _ended);
            Assert.Equal(new long[] { 10, 20 }, _dropped);
        }

        [Fact]
        public void OpeningALiveIdAgainGivesTheSameRecord()
        {
            ClusterRecord record = Open();
            Add(record, 10, true);

            Assert.Same(record, _table.Open(record.Id, Plan(new Vector3D(9, 9, 9))));
            Assert.Single(_table.Live);
            Assert.Equal(Vector3D.Zero, record.Centre);
            Assert.True(IsTracked(10));
        }

        [Fact]
        public void AnIdThatWasOpenedWithoutBeingTakenIsNotGivenOut()
        {
            _table.Open(5, Plan(Vector3D.Zero));
            Assert.Equal(6, _table.TakeId());
        }

        [Fact]
        public void APlanWithoutPiecesGivesNoStructure()
        {
            ClusterRecord record = _table.Open(1, new ClusterPlan());
            Assert.Null(record.Structure);
        }

        [Fact]
        public void AGridThatComesClaimedCanEndAPlacedCluster()
        {
            ClusterRecord record = Open();
            Add(record, 10, false);
            _table.Placed(record.Id);

            _table.Add(record.Id, new TrackedGrid { EntityId = 11, Ownable = true, Claimed = true });

            Assert.False(IsLive(record));
            Assert.False(IsTracked(11));
        }

        [Fact]
        public void AGridThatIsGoneIsNoLongerKnownToALivingCluster()
        {
            ClusterRecord record = Open();
            Add(record, 10, true);
            Add(record, 11, true);
            _table.Placed(record.Id);

            // The grid closes, and its ownership event of the same frame comes after.
            _table.Remove(10);
            _table.SetClaimed(10, true);
            _table.SetOwnable(10, false);

            Assert.True(IsLive(record));
            Assert.True(_table.Counts(record));
            Assert.Equal(new long[] { 10 }, _dropped);
        }

        // What the tracker does for each part of an own split: the part is added, and the
        // original asked anew whether it is ownable.
        private void OwnSplitPart(long original, long part, bool partOwnable, bool originalOwnable)
        {
            _table.HoldEnds();
            _table.Add(_table.Find(original, out _).Id, new TrackedGrid { EntityId = part, Piece = 0, Grid = -1, Structure = "A/Barn", Ownable = partOwnable });
            _table.SetOwnable(original, originalOwnable);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AnOwnSplitIntoThreeGridsGivesTheSameRecordInEitherOrder(bool ownablePartFirst)
        {
            // The game parts the grid first and then tells of each part: whatever part it
            // tells of first, the original has lost its ownable blocks already.
            ClusterRecord record = Open();
            Add(record, 10, true);
            _table.Placed(record.Id);

            if (ownablePartFirst)
            {
                OwnSplitPart(10, 12, true, false);
                OwnSplitPart(10, 11, false, false);
            }
            else
            {
                OwnSplitPart(10, 11, false, false);
                OwnSplitPart(10, 12, true, false);
            }

            _table.ReleaseEnds();

            Assert.True(IsLive(record));
            Assert.True(_table.Counts(record));
            Assert.Empty(_table.Ended);
            Assert.Empty(_dropped);
            Assert.Equal(new long[] { 10, 11, 12 }, record.Grids.Select(grid => grid.EntityId).OrderBy(id => id));
            Assert.Equal(new long[] { 12 }, record.Grids.Where(grid => grid.Ownable).Select(grid => grid.EntityId));
        }

        [Fact]
        public void AnOwnSplitIntoTwoGridsIsAsItWas()
        {
            ClusterRecord record = Open();
            Add(record, 10, true);
            _table.Placed(record.Id);

            OwnSplitPart(10, 11, true, false);
            _table.ReleaseEnds();

            Assert.True(IsLive(record));
            Assert.Equal(2, record.Grids.Count);
            TrackedGrid original;
            _table.Find(10, out original);
            Assert.False(original.Ownable);
            Assert.True(_table.Counts(record));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TwoClaimsBeforeOneUpdateGiveTheSameRecordInEitherOrder(bool firstGridFirst)
        {
            // The second grid is the player's, the first the cluster's. Then the second
            // goes back to the cluster's owner and the first to a player: at every moment
            // one grid counts.
            ClusterRecord record = Open();
            Add(record, 10, true);
            Add(record, 11, true);
            _table.SetClaimed(11, true);
            _table.Placed(record.Id);

            _table.HoldEnds();
            if (firstGridFirst)
            {
                _table.SetClaimed(10, true);
                _table.SetClaimed(11, false);
            }
            else
            {
                _table.SetClaimed(11, false);
                _table.SetClaimed(10, true);
            }

            _table.ReleaseEnds();

            Assert.True(IsLive(record));
            Assert.True(_table.Counts(record));
            Assert.Empty(_table.Ended);
            Assert.Empty(_dropped);
        }

        [Fact]
        public void AHeldClusterThatNoLongerCountsEndsWhenReleased()
        {
            ClusterRecord record = Open();
            Add(record, 10, true);
            _table.Placed(record.Id);
            Ticks(4);

            OwnSplitPart(10, 11, false, false);
            OwnSplitPart(10, 12, false, false);

            // Nothing of it counts, yet it lives until the ends are released.
            Assert.True(IsLive(record));
            Assert.False(_table.Counts(record));
            Assert.Empty(_ended);

            Ticks(1);
            _table.ReleaseEnds();

            Assert.False(IsLive(record));
            Assert.Equal(new[] { record }, _ended);
            Assert.Equal(5, Assert.Single(_table.Ended).Ended);
            Assert.Equal(new long[] { 10, 11, 12 }, _dropped.OrderBy(id => id));
        }

        [Fact]
        public void EveryHeldClusterIsLookedAtWhenAHandlerThrows()
        {
            ClusterRecord first = Open();
            Add(first, 10, true);
            _table.Placed(first.Id);
            ClusterRecord second = Open();
            Add(second, 20, true);
            _table.Placed(second.Id);
            var thrown = new InvalidOperationException("the handler throws");
            _table.ClusterEnded = record =>
            {
                _ended.Add(record);
                if (record == first)
                    throw thrown;
            };

            _table.HoldEnds();
            _table.SetClaimed(10, true);
            _table.SetClaimed(20, true);
            Assert.Same(thrown, Assert.Throws<InvalidOperationException>(() => _table.ReleaseEnds()));

            Assert.Empty(_table.Live);
            Assert.Equal(new[] { first, second }, _ended);

            // The hold is over: the next change looks at once.
            ClusterRecord third = Open();
            Add(third, 30, true);
            _table.Placed(third.Id);
            _table.SetClaimed(30, true);
            Assert.False(IsLive(third));
        }

        // The clusters the table has noted while the ends are held, read from its private list:
        // that each is noted once and the list is emptied shows in no end of a cluster.
        private int Held()
        {
            var held = (List<ClusterRecord>)typeof(ClusterTable).GetField("_held", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(_table);
            return held.Count;
        }

        [Fact]
        public void AClusterChangedTwiceInAHoldEndsOnce()
        {
            // Grid 11 is claimed already: each of the two changes leaves the cluster without a
            // grid that counts, so each notes it.
            ClusterRecord record = Open();
            Add(record, 10, true);
            Add(record, 11, true);
            _table.SetClaimed(11, true);
            _table.Placed(record.Id);

            _table.HoldEnds();
            _table.SetClaimed(10, true);
            Assert.Equal(1, Held());
            _table.HoldEnds();
            _table.Remove(11);
            Assert.Equal(1, Held());
            _table.ReleaseEnds();

            Assert.False(IsLive(record));
            Assert.Single(_table.Ended);
            Assert.Single(_ended);
            Assert.Equal(0, Held());

            // Later holds start from nothing.
            _table.HoldEnds();
            _table.ReleaseEnds();
            Assert.Equal(0, Held());
            Assert.Single(_ended);
        }

        [Fact]
        public void AClusterThatCountsAgainAtTheReleaseIsNotKeptForTheNext()
        {
            ClusterRecord record = Open();
            Add(record, 10, true);
            _table.Placed(record.Id);

            _table.HoldEnds();
            _table.SetClaimed(10, true);
            _table.SetClaimed(10, false);
            _table.ReleaseEnds();

            Assert.True(IsLive(record));
            Assert.Equal(0, Held());
        }

        [Fact]
        public void ReleasingWithoutAHoldChangesNothing()
        {
            ClusterRecord record = Open();
            Add(record, 10, true);
            _table.Placed(record.Id);

            _table.ReleaseEnds();

            Assert.True(IsLive(record));
            Assert.Empty(_ended);
        }

        [Fact]
        public void TickCountsUp()
        {
            Assert.Equal(0, _table.Now);
            Ticks(3);
            Assert.Equal(3, _table.Now);
        }

        [Fact]
        public void CountNearCountsLiveAndEndedClustersByTheirCentres()
        {
            ClusterRecord near = Open(new Vector3D(100, 0, 0));
            Add(near, 10, true);
            _table.Placed(near.Id);
            ClusterRecord far = Open(new Vector3D(1000, 0, 0));
            Add(far, 11, true);
            _table.Placed(far.Id);
            ClusterRecord endedNear = Open(new Vector3D(0, 100, 0));
            _table.Placed(endedNear.Id);
            ClusterRecord endedFar = Open(new Vector3D(0, 1000, 0));
            _table.Placed(endedFar.Id);

            Assert.Equal(2, _table.CountNear(Vector3D.Zero, 100));
            Assert.Equal(0, _table.CountNear(Vector3D.Zero, 99));
            Assert.Equal(4, _table.CountNear(Vector3D.Zero, 1000));
        }

        [Fact]
        public void CountNearCountsAClusterThatIsBeingPlaced()
        {
            // No grid of it counts: its one ownable grid is claimed already.
            ClusterRecord record = Open(new Vector3D(100, 0, 0));
            Add(record, 10, true);
            _table.SetClaimed(10, true);
            Assert.False(_table.Counts(record));

            Assert.Equal(1, _table.CountNear(Vector3D.Zero, 200));

            // And one without any grid yet.
            Open(new Vector3D(0, 100, 0));
            Assert.Equal(2, _table.CountNear(Vector3D.Zero, 200));
        }

        [Fact]
        public void LoadedDropsTheGridsThatAreNotInTheWorld()
        {
            ClusterRecord record = Open();
            Add(record, 10, true);
            Add(record, 11, true);
            _table.Placed(record.Id);

            record.Placing = true;
            _table.Loaded(id => id == 10, id => false);

            Assert.True(IsLive(record));
            Assert.False(record.Placing);
            Assert.True(IsTracked(10));
            Assert.False(IsTracked(11));
            Assert.Equal(new long[] { 11 }, _dropped);
        }

        [Fact]
        public void LoadedEndsAClusterWhoseGridsAreAllGone()
        {
            ClusterRecord record = Open();
            Add(record, 10, true);
            Add(record, 11, false);
            _table.Placed(record.Id);
            Ticks(9);

            _table.Loaded(id => false, id => false);

            Assert.False(IsLive(record));
            EndedCluster ended = Assert.Single(_table.Ended);
            Assert.Equal(9, ended.Ended);
            Assert.Equal(new[] { record }, _ended);
            Assert.Equal(new long[] { 11, 10 }, _dropped);
            Assert.False(IsTracked(10));
            Assert.False(IsTracked(11));
        }

        [Fact]
        public void LoadedSetsWhatIsClaimed()
        {
            ClusterRecord one = Open();
            Add(one, 10, true);
            Add(one, 11, true);
            _table.Placed(one.Id);
            ClusterRecord both = Open();
            Add(both, 20, true);
            Add(both, 21, true);
            _table.Placed(both.Id);

            _table.Loaded(id => true, id => id != 11);

            Assert.True(IsLive(one));
            TrackedGrid grid;
            _table.Find(10, out grid);
            Assert.True(grid.Claimed);
            _table.Find(11, out grid);
            Assert.False(grid.Claimed);
            Assert.False(IsLive(both));
            Assert.Single(_table.Ended);
            Assert.Equal(new[] { both }, _ended);
        }

        [Fact]
        public void LoadedLooksAtAClusterThatWasSavedHalfPlaced()
        {
            // What a save between the anchor and the last piece leaves: the anchor, unownable
            // and alone, in a cluster that is no longer being placed.
            ClusterRecord record = Open();
            Add(record, 10, false);
            record.Placing = false;

            _table.Loaded(id => true, id => false);

            Assert.True(IsLive(record));
            Assert.True(record.OnlyUnownable);
            Assert.True(_table.Counts(record));

            _table.Remove(10);
            Assert.False(IsLive(record));
        }

        [Fact]
        public void LoadedEndsAClusterThatIsStillMarkedAsPlacing()
        {
            // Nothing places a cluster after a load, whatever the record says.
            ClusterRecord record = Open();
            Add(record, 10, true);

            _table.Loaded(id => false, id => false);

            Assert.False(IsLive(record));
        }

        [Fact]
        public void AnIdIsNeverGivenTwice()
        {
            Assert.Equal(1, _table.NextId);
            long first = _table.TakeId();
            ClusterRecord record = _table.Open(first, Plan(Vector3D.Zero));
            _table.Placed(record.Id);
            long second = _table.TakeId();
            long third = _table.TakeId();

            Assert.Equal(1, first);
            Assert.Equal(2, second);
            Assert.Equal(3, third);
            Assert.Equal(4, _table.NextId);
        }
    }
}
