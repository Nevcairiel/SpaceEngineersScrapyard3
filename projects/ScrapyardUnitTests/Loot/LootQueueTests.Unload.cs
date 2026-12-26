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
        // --- loot off and unload -----------------------------------------------------------------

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

        // --- an unload from within a call --------------------------------------------------------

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
            Assert.Equal(new[] { "Scrapyard: error: loot: cluster 1, structure 0, grid 10, block 1000: filling it from 'Loot': broke" }, _lines);
            Assert.Equal(0, _queue.Pending);
            Assert.Empty(Tick());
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
