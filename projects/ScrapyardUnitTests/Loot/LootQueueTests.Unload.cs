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
        // --- loot off, unload ---------------------------------------------------------------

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

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public void AQueueSwitchedOffWithWorkPendingWaitsAndGoesOnWhenSwitchedOn(int budget)
        {
            _settings.ContainersPerTick = 1;
            Rules("Mod/Loot", Counted("Loot", 2, 2, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0), B(Cargo, 10, 1));
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10" }, Tick());
            _settings.ContainersPerTick = budget;
            for (int i = 0; i < 5; i++)
                Assert.Empty(Tick());
            Assert.Equal(1, _queue.Pending);

            _settings.ContainersPerTick = 25;
            Assert.Equal(new[] { "Fill 1000 Loot", "Fill 1001 Loot" }, Tick());
            Assert.Equal(new[] { Summary(1, 2, 0, 0) }, _lines);
        }

        [Fact]
        public void UnloadInTheMiddleOfAPieceDropsEverythingWithoutALine()
        {
            _settings.ContainersPerTick = 1;
            Rules("Mod/Loot", Counted("Loot", 2, 2, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0), B(Cargo, 10, 1));
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10" }, Tick());
            Assert.Equal(new[] { "Fill 1000 Loot" }, Tick());
            _queue.Unload();
            Assert.Equal(0, _queue.Pending);
            Assert.False(_queue.IsPending(1));
            for (int i = 0; i < 5; i++)
                Assert.Empty(Tick());

            ClusterPlan later = Open(2, 1);
            Grid(2, 20, 0, B(Cargo, 20, 0));
            Add(2, later);
            Assert.Equal(0, _queue.Pending);
            _queue.Unload();
            for (int i = 0; i < 5; i++)
                Assert.Empty(Tick());
            Assert.Empty(_lines);
        }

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

        // --- unload and calls from within ---------------------------------------------------

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void AnUnloadInsideAWorldCallThatThenThrowsSaysAndDoesNothingMore(int at)
        {
            TwoFills();
            ClusterPlan two = Open(2, 1);
            Grid(2, 20, 0, B(Cargo, 20, 0));
            Add(2, two);
            Once(TwoFillsCalls[at], () =>
            {
                _queue.Unload();
                throw new InvalidOperationException("after the unload");
            });

            Wait();
            Assert.Equal(TwoFillsCalls.Take(at + 1), Tick());
            Assert.Equal(0, _queue.Pending);
            Assert.Empty(_lines);
            for (int i = 0; i < 4; i++)
                Assert.Empty(Tick());
            Assert.Empty(_lines);
        }

        [Fact]
        public void AnUnloadInsideAnAddDatapadThatReturnsSaysAndDoesNothingMore()
        {
            TwoFills();
            Once("Datapad 1000", () => _queue.Unload());

            Wait();
            Assert.Equal(TwoFillsCalls.Take(3), Tick());
            Assert.Equal(0, _queue.Pending);
            for (int i = 0; i < 4; i++)
                Assert.Empty(Tick());
            Assert.Empty(_lines);
        }

        [Fact]
        public void AnUnloadInsideTheLogStopsTheUpdate()
        {
            Rules("Mod/Loot", Counted("Loot", 2, 2, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0), B(Cargo, 10, 1));
            _world.Answers[1000] = new LootResult(LootOutcome.Failed, "broke");
            _onLine = line => _queue.Unload();
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot" }, Tick());
            Assert.Equal(new[] { "Scrapyard: error: loot: cluster 1, piece 0, grid 10, block 1000: filling it from 'Loot': broke" }, _lines);
            Assert.Equal(0, _queue.Pending);
            Assert.Empty(Tick());
        }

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

        // Outcomes whose reading of an index calls back.
        private sealed class CallingBackOutcomes : IList<PieceOutcome>
        {
            private readonly List<PieceOutcome> _items;
            private readonly int _at;
            private readonly Action _action;

            public CallingBackOutcomes(List<PieceOutcome> items, int at, Action action)
            {
                _items = items;
                _at = at;
                _action = action;
            }

            public PieceOutcome this[int index]
            {
                get
                {
                    if (index == _at)
                        _action();
                    return _items[index];
                }
                set { _items[index] = value; }
            }

            public int Count
            {
                get { return _items.Count; }
            }

            public bool IsReadOnly
            {
                get { return true; }
            }

            public int IndexOf(PieceOutcome item) { return _items.IndexOf(item); }
            public void Insert(int index, PieceOutcome item) { throw new NotSupportedException(); }
            public void RemoveAt(int index) { throw new NotSupportedException(); }
            public void Add(PieceOutcome item) { throw new NotSupportedException(); }
            public void Clear() { throw new NotSupportedException(); }
            public bool Contains(PieceOutcome item) { return _items.Contains(item); }
            public void CopyTo(PieceOutcome[] array, int arrayIndex) { _items.CopyTo(array, arrayIndex); }
            public bool Remove(PieceOutcome item) { throw new NotSupportedException(); }
            public IEnumerator<PieceOutcome> GetEnumerator() { return _items.GetEnumerator(); }
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() { return _items.GetEnumerator(); }
        }

        [Fact]
        public void AnUnloadWhileAddReadsItsArgumentsKeepsTheClusterOut()
        {
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan plan = Open(1, 2);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Grid(1, 11, 1, B(Cargo, 11, 0));
            _table.Placed(1);

            _queue.Add(1, plan, new CallingBackOutcomes(new List<PieceOutcome> { PieceOutcome.Added, PieceOutcome.Added }, 1, () => _queue.Unload()));
            Assert.Equal(0, _queue.Pending);
            Assert.False(_queue.IsPending(1));
            for (int i = 0; i < 5; i++)
                Assert.Empty(Tick());
            Assert.Empty(_lines);
        }

        [Fact]
        public void AnUpdateFromInsideTheLogDoesNotWorkBeyondTheOuterBudget()
        {
            _settings.ContainersPerTick = 2;
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan one = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Add(1, one);
            ClusterPlan two = Open(2, 1);
            Grid(2, 20, 0, B(Cargo, 20, 0));
            Add(2, two);
            _onLine = line => _queue.Update();

            Wait();
            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot" }, Tick());
            Assert.Equal(new[] { Summary(1, 1, 0, 0) }, _lines);
            Assert.Equal(new[] { "Blocks 20", "Fill 2000 Loot" }, Tick());
            Assert.Equal(0, _queue.Pending);
        }

        [Fact]
        public void AnUnloadInsideAListingThatReturnsListsNoFurtherGrid()
        {
            Rules("Mod/Loot", Counted("Loot", 9, 9, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, 0, B(Cargo, 10, 0));
            Grid(1, 11, 0, 1, B(Cargo, 11, 0));
            Once("Blocks 10", () => _queue.Unload());
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10" }, Tick());
            Assert.Equal(0, _queue.Pending);
            Assert.Empty(_lines);
        }

        [Fact]
        public void AnUnloadInsideAFillThatReturnsDoneAddsNoDatapad()
        {
            TwoFills();
            Once("Fill 1000 Loot", () => _queue.Unload());

            Wait();
            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot" }, Tick());
            Assert.Equal(0, _queue.Pending);
            Assert.Empty(_lines);
        }

        [Fact]
        public void AnUnloadInsideTheLogOfAListingErrorListsNoFurtherGrid()
        {
            Rules("Mod/Loot", Counted("Loot", 9, 9, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, 0, B(Cargo, 10, 0));
            Grid(1, 11, 0, 1, B(Cargo, 11, 0));
            Once("Blocks 10", () => { throw new InvalidOperationException("listing broke"); });
            _onLine = line => _queue.Unload();
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10" }, Tick());
            Assert.Single(_lines);
            Assert.Equal(0, _queue.Pending);
        }
    }
}
