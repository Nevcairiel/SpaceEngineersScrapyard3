using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Xunit;

namespace Scrapyard.UnitTests.Loot
{
    public partial class LootQueueTests
    {
        // --- the budget ---------------------------------------------------------------------

        [Fact]
        public void WithABudgetOfOneTheListingTheFillWithItsDatapadAndTheLastBlockEachTakeATick()
        {
            _settings.ContainersPerTick = 1;
            Stories("Mod/S", "A");
            Rules("Mod/Loot", With(Counted("Loot", 1, 1, Cargo), "Mod/S", 1, 1), Counted("Plain", 1, 1, Drill));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0), B(Drill, 10, 1));
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10" }, Tick());
            Assert.Equal(new[] { "Fill 1000 Loot", "Datapad 1000" }, Tick());
            Assert.Equal(new[] { "A" }, _world.Titles);
            Assert.Equal(new[] { "A's body\nsecond line" }, _world.Bodies);
            Assert.Empty(_lines);
            Assert.Equal(1, _queue.Pending);

            Assert.Equal(new[] { "Fill 1001 Plain" }, Tick());
            Assert.Equal(0, _queue.Pending);
            Assert.Equal(new[] { Summary(1, 2, 0, 1) }, _lines);
        }

        [Theory]
        [InlineData(5, new[] { "Blocks 10", "Fill 1000 Loot", "Fill 1001 Loot", "Blocks 11", "Fill 1100 Loot" })]
        [InlineData(6, new[] { "Blocks 10", "Fill 1000 Loot", "Fill 1001 Loot", "Blocks 11", "Fill 1100 Loot", "Blocks 20" })]
        [InlineData(7, new[] { "Blocks 10", "Fill 1000 Loot", "Fill 1001 Loot", "Blocks 11", "Fill 1100 Loot", "Blocks 20", "Fill 2000 Loot" })]
        public void ABudgetSpansPiecesAndClusters(int budget, string[] first)
        {
            _settings.ContainersPerTick = budget;
            Rules("Mod/Loot", Counted("Loot", 9, 9, Cargo));
            ClusterPlan one = Open(1, 2);
            Grid(1, 10, 0, B(Cargo, 10, 0), B(Cargo, 10, 1));
            Grid(1, 11, 1, B(Cargo, 11, 0));
            Add(1, one);
            ClusterPlan two = Open(2, 1);
            Grid(2, 20, 0, B(Cargo, 20, 0));
            Add(2, two);

            Wait();
            Assert.Equal(first, Tick());
            // The first cluster leaves with its last unit, and has its line in that tick.
            Assert.Equal(new[] { Summary(1, 3, 0, 0) }, _lines.Take(1));
            var rest = new List<string> { "Blocks 20", "Fill 2000 Loot" }.Skip(first.Length - 5).ToArray();
            Assert.Equal(rest, Tick());
            Assert.Equal(new[] { Summary(1, 3, 0, 0), Summary(2, 1, 0, 0) }, _lines);
            Assert.Equal(0, _queue.Pending);
        }

        [Fact]
        public void APieceOfMoreBlocksThanTheBudgetGoesOnOverTicks()
        {
            _settings.ContainersPerTick = 2;
            Rules("Mod/Loot", Counted("Loot", 9, 9, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0), B(Cargo, 10, 1), B(Cargo, 10, 2), B(Cargo, 10, 3), B(Cargo, 10, 4));
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot" }, Tick());
            Assert.Equal(new[] { "Fill 1001 Loot", "Fill 1002 Loot" }, Tick());
            Assert.Empty(_lines);
            Assert.Equal(new[] { "Fill 1003 Loot", "Fill 1004 Loot" }, Tick());
            Assert.Equal(new[] { Summary(1, 5, 0, 0) }, _lines);
            Assert.Equal(0, _queue.Pending);
        }

        [Fact]
        public void PiecesWithNothingToDoCostOneUnitEachAndOnlyAMissingRuleSetSaysSomething()
        {
            _settings.ContainersPerTick = 1;
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            var theme = new ThemeDef { Mod = "Mod", Id = "Bare" };
            ClusterPlan plan = Open(1, Plan(theme,
                new StructureDef { Mod = "Mod", Id = "NoLoot" },
                new StructureDef { Mod = "Mod", Id = "Empty", Loot = "" },
                new StructureDef { Mod = "Mod", Id = "Missing", Loot = "Mod/Missing" },
                new StructureDef { Mod = "Mod", Id = "NoGrid", Loot = "Mod/Loot" },
                new StructureDef { Mod = "Mod", Id = "Lists", Loot = "Mod/Loot" },
                new StructureDef { Mod = "Mod", Id = "Drills", Loot = "Mod/Loot" }));
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Grid(1, 20, 1, B(Cargo, 20, 0));
            Grid(1, 30, 2, B(Cargo, 30, 0));
            // The only grid of piece 3 is claimed: no grid of it is left to list.
            Grid(1, 40, 3, B(Cargo, 40, 0));
            _table.SetClaimed(40, true);
            Grid(1, 50, 4);
            Grid(1, 60, 5, B(Drill, 60, 0));
            Add(1, plan);

            Wait();
            Assert.Empty(Tick());
            Assert.Empty(Tick());
            Assert.Empty(_lines);
            Assert.Empty(Tick());
            Assert.Equal(new[] { "Scrapyard: error: loot: cluster 1, structure 2: finding its loot rule set: the content has no loot rule set 'Mod/Missing'" }, _lines);
            Assert.Empty(Tick());
            Assert.Equal(new[] { "Blocks 50" }, Tick());
            Assert.Equal(1, _queue.Pending);
            Assert.Equal(new[] { "Blocks 60" }, Tick());
            Assert.Equal(0, _queue.Pending);
            Assert.Single(_lines);
        }

        [Fact]
        public void FailedAndSkippedPiecesCostNoUnit()
        {
            _settings.ContainersPerTick = 3;
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan plan = Open(1, 4);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Grid(1, 40, 3, B(Cargo, 40, 0));
            Add(1, plan, PieceOutcome.Added, PieceOutcome.Failed, PieceOutcome.Skipped, PieceOutcome.Added);

            Wait();
            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot", "Blocks 40" }, Tick());
            Assert.Equal(new[] { "Fill 4000 Loot" }, Tick());
            Assert.Equal(0, _queue.Pending);
        }

        [Fact]
        public void APieceWithNothingPickedIsDoneWithItsBeginningUnitAndHasNoLine()
        {
            _settings.ContainersPerTick = 2;
            Rules("Mod/Loot", Counted("Loot", 0, 0, Cargo), Share("Loot", 0, Drill));
            ClusterPlan one = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0), B(Drill, 10, 1));
            Add(1, one);
            Rules("Mod/Two", Counted("Two", 1, 1, Drill));
            ClusterPlan two = Open(2, Plan(_theme, new StructureDef { Mod = "Mod", Id = "Two", Loot = "Mod/Two" }));
            Grid(2, 20, 0, B(Drill, 20, 0));
            Add(2, two);

            Wait();
            // Nothing is filled in the first cluster, and the second is begun with the unit left.
            Assert.Equal(new[] { "Blocks 10", "Blocks 20" }, Tick());
            Assert.Equal(1, _queue.Pending);
            Assert.False(_queue.IsPending(1));
            Assert.Empty(_lines);
            Assert.Equal(new[] { "Fill 2000 Two" }, Tick());
            Assert.Equal(new[] { Summary(2, 1, 0, 0) }, _lines);
        }

        [Fact]
        public void APieceWithWorkFollowedByOneThatMatchesNothingStillHasItsLine()
        {
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan plan = Open(1, 2);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Grid(1, 20, 1, B(Drill, 20, 0));
            Add(1, plan);

            Assert.Equal(new[] { "Blocks 10", "Fill 1000 Loot", "Blocks 20" }, RunOut());
            Assert.Equal(new[] { Summary(1, 1, 0, 0) }, _lines);
        }

        [Fact]
        public void GridsAreListedByTheirPrefabIndexAndThePartsByEntityIdWithoutSortingTheRecord()
        {
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 50, 0, 2);
            Grid(1, 60, 0, 0);
            Grid(1, 90, 0, -1);
            Grid(1, 80, 0, -1);
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 60", "Blocks 50", "Blocks 80", "Blocks 90" }, Tick());
            Assert.Equal(new long[] { 50, 60, 90, 80 }, _table.Cluster(1).Grids.Select(g => g.EntityId));
        }

        // Worked out with the Framework's System.Random: Seeds.Mix(1) is 1364076727, and a
        // generator made from it gives Next(5) = 2, then 1. A generator made anew for the
        // second piece would give 2 again; one made from the seed 1 unstirred gives 1, then 0.
        [Theory]
        [InlineData(25)]
        [InlineData(1)]
        [InlineData(3)]
        public void TheGeneratorGoesOnFromPieceToPiece(int budget)
        {
            _settings.ContainersPerTick = budget;
            Rules("Mod/Loot", Share("Loot", 0.2f, Cargo));
            ClusterPlan plan = Open(1, 2);
            plan.LootSeed = 1;
            Grid(1, 10, 0, Enumerable.Range(0, 5).Select(x => B(Cargo, 10, x)).ToArray());
            Grid(1, 20, 1, Enumerable.Range(0, 5).Select(x => B(Cargo, 20, x)).ToArray());
            Add(1, plan);

            List<string> calls = RunOut();
            Assert.Equal(new[] { "Fill 1002 Loot", "Fill 2001 Loot" }, calls.Where(c => c.StartsWith("Fill", StringComparison.Ordinal)));
            // The eight blocks not picked count nowhere.
            Assert.Equal(new[] { Summary(1, 2, 0, 0) }, _lines);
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

        // --- bounded ------------------------------------------------------------------------

        [Fact]
        public void ThreeHundredClustersWhoseRecordsAreGoneTakeTheBudgetEachTick()
        {
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            for (long id = 1; id <= 300; id++)
            {
                ClusterPlan plan = Open(id, 1);
                Grid(id, id * 10, 0, B(Cargo, id * 10, 0));
                Add(id, plan);
                _table.Remove(id * 10);
            }

            for (int tick = 1; tick <= 12; tick++)
            {
                Assert.Empty(Tick());
                Assert.Equal(300 - 25 * tick, _queue.Pending);
            }

            Assert.Empty(_lines);
        }

        [Fact]
        public void ThreeHundredBlocksOnAGridClaimedAfterTheRollTakeTheBudgetEachTick()
        {
            Rules("Mod/Loot", Counted("Loot", 300, 300, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, 0, Enumerable.Range(0, 300).Select(x => B(Cargo, 10, x)).ToArray());
            Grid(1, 11, 0, 1);
            _world.On["Blocks 11"] = () => _table.SetClaimed(10, true);
            Add(1, plan);

            Wait();
            // The piece and 24 blocks, then 25 a tick: the last of the 300 in the 13th tick.
            Assert.Equal(new[] { "Blocks 10", "Blocks 11" }, Tick());
            for (int tick = 2; tick <= 12; tick++)
            {
                Assert.Empty(Tick());
                Assert.Equal(1, _queue.Pending);
            }

            Assert.Empty(_lines);
            Assert.Empty(Tick());
            Assert.Equal(0, _queue.Pending);
            Assert.Equal(new[] { Summary(1, 0, 300, 0) }, _lines);
        }
    }
}
