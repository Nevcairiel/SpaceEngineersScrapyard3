using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using Scrapyard.Engine;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Loot;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Loot
{
    public class LootQueueTests
    {
        private const string Cargo = "CargoContainer";
        private const string Drill = "Drill";

        /// <summary>
        /// A world that writes down every call, in order, and answers as a test set it up. A
        /// hook runs inside a call, after it was written down (for a listing: after the blocks
        /// were appended), and may change the table or throw. Tests assert on the record
        /// afterwards: an assertion thrown in here would be caught by the queue.
        /// </summary>
        private sealed class FakeWorld : ILootWorld
        {
            public readonly List<string> Calls = new List<string>();
            public readonly Dictionary<long, List<LootBlock>> Grids = new Dictionary<long, List<LootBlock>>();

            // Fill by block id; Done when not set.
            public readonly Dictionary<long, LootResult> Answers = new Dictionary<long, LootResult>();

            // Fill by container type, before the answer by block.
            public readonly Dictionary<string, LootOutcome> Containers = new Dictionary<string, LootOutcome>();

            // AddDatapad by block id; true when not set.
            public readonly Dictionary<long, bool> Datapads = new Dictionary<long, bool>();

            public readonly List<string> Titles = new List<string>();
            public readonly List<string> Bodies = new List<string>();

            // By the call as written down; for a datapad "Datapad <block>".
            public readonly Dictionary<string, Action> On = new Dictionary<string, Action>();

            public void Blocks(long grid, List<LootBlock> into)
            {
                string call = "Blocks " + grid;
                Calls.Add(call);
                List<LootBlock> blocks;
                if (Grids.TryGetValue(grid, out blocks))
                    into.AddRange(blocks);
                Hook(call);
            }

            public LootResult Fill(LootBlock block, string containerType)
            {
                string call = "Fill " + block.Block + " " + containerType;
                Calls.Add(call);
                Hook(call);
                LootOutcome outcome;
                if (Containers.TryGetValue(containerType, out outcome))
                    return new LootResult(outcome);
                return Answer(block);
            }

            public bool AddDatapad(LootBlock block, string title, string body)
            {
                string call = "Datapad " + block.Block;
                Calls.Add(call);
                Titles.Add(title);
                Bodies.Add(body);
                Hook(call);
                bool added;
                return !Datapads.TryGetValue(block.Block, out added) || added;
            }

            private LootResult Answer(LootBlock block)
            {
                LootResult result;
                return Answers.TryGetValue(block.Block, out result) ? result : new LootResult(LootOutcome.Done);
            }

            private void Hook(string call)
            {
                Action hook;
                if (On.TryGetValue(call, out hook))
                    hook();
            }
        }

        private readonly ClusterTable _table = new ClusterTable();
        private readonly ContentRegistry _content = new ContentRegistry(new ContentLog());
        private readonly FakeWorld _world = new FakeWorld();
        private readonly LootSettings _settings = new LootSettings();
        private readonly List<string> _lines = new List<string>();
        private readonly ThemeDef _theme = new ThemeDef { Mod = "Mod", Id = "Farm", Loot = "Mod/Loot" };
        private readonly StructureDef _shed = new StructureDef { Mod = "Mod", Id = "Shed" };
        private LootQueue _queue;

        // Runs once, inside the log's call for the next line, after the line was written down.
        private Action<string> _onLine;

        public LootQueueTests()
        {
            _queue = new LootQueue(_content, _table, _world, _settings, line =>
            {
                _lines.Add(line);
                Action<string> once = _onLine;
                _onLine = null;
                if (once != null)
                    once(line);
            });
        }

        // --- building blocks ----------------------------------------------------------------

        // A block of a grid; its id is the grid's times 100 plus its place.
        private static LootBlock B(string type, long grid, int x)
        {
            return new LootBlock(type, "", grid, new Vector3I(x, 0, 0), grid * 100 + x);
        }

        private static LootRule Counted(string container, int min, int max, params string[] types)
        {
            return new LootRule
            {
                Container = container,
                Count = new IntRange(min, max),
                Blocks = types.Select(t => new BlockMatch { Type = t }).ToList(),
            };
        }

        private static LootRule Share(string container, float fraction, params string[] types)
        {
            return new LootRule { Container = container, Fraction = fraction, Blocks = types.Select(t => new BlockMatch { Type = t }).ToList() };
        }

        private static LootRule With(LootRule rule, string from, int min, int max)
        {
            rule.Datapads = new DatapadDrop { From = from, Chance = 1, Count = new IntRange(min, max) };
            return rule;
        }

        private void Rules(string key, params LootRule[] rules)
        {
            string[] parts = key.Split('/');
            var set = new LootRuleSet { Mod = parts[0], Id = parts[1] };
            for (int i = 0; i < rules.Length; i++)
            {
                rules[i].Number = i + 1;
                set.Rules.Add(rules[i]);
            }

            _content.LootRuleSets[key] = set;
        }

        private void Stories(string key, params string[] titles)
        {
            string[] parts = key.Split('/');
            _content.DatapadSets[key] = new DatapadSet
            {
                Mod = parts[0],
                Id = parts[1],
                Entries = titles.Select(t => new DatapadEntry { Title = t, Body = t + "'s body\nsecond line", Weight = 1 }).ToList(),
            };
        }

        private ClusterPlan Plan(ThemeDef theme, params StructureDef[] pieces)
        {
            var plan = new ClusterPlan { Theme = theme, LootSeed = 7 };
            foreach (StructureDef piece in pieces)
                plan.Pieces.Add(new PlannedPiece { Structure = piece });
            return plan;
        }

        // A plan of so many sheds in the theme, and its record opened.
        private ClusterPlan Open(long cluster, int pieces)
        {
            return Open(cluster, Plan(_theme, Enumerable.Repeat(_shed, pieces).ToArray()));
        }

        private ClusterPlan Open(long cluster, ClusterPlan plan)
        {
            _table.Open(cluster, plan);
            return plan;
        }

        // A grid of a piece in the record, and what the world lists for it.
        private void Grid(long cluster, long entity, int piece, params LootBlock[] blocks)
        {
            Grid(cluster, entity, piece, 0, blocks);
        }

        private void Grid(long cluster, long entity, int piece, int index, params LootBlock[] blocks)
        {
            _table.Add(cluster, new TrackedGrid { EntityId = entity, Piece = piece, Grid = index, Structure = "Mod/Shed", Ownable = true });
            _world.Grids[entity] = blocks.ToList();
        }

        // The job has ended, every piece in the world unless said otherwise.
        private void Add(long cluster, ClusterPlan plan, params PieceOutcome[] outcomes)
        {
            _table.Placed(cluster);
            if (outcomes.Length == 0)
                outcomes = Enumerable.Repeat(PieceOutcome.Added, plan.Pieces.Count).ToArray();
            _queue.Add(cluster, plan, outcomes);
        }

        // One tick: the table's, then the queue's. The world's calls of the queue's update.
        private string[] Tick()
        {
            _table.Tick();
            _world.Calls.Clear();
            _queue.Update();
            return _world.Calls.ToArray();
        }

        // The two ticks after the add, in which nothing is begun.
        private void Wait()
        {
            Assert.Empty(Tick());
            Assert.Empty(Tick());
        }

        // Ticks until nothing is pending; every call of them.
        private List<string> RunOut()
        {
            var calls = new List<string>();
            for (int i = 0; i < 1000 && _queue.Pending > 0; i++)
                calls.AddRange(Tick());
            Assert.Equal(0, _queue.Pending);
            return calls;
        }

        private static string Summary(long cluster, int filled, int left, int datapads)
        {
            return "Scrapyard: loot: cluster " + cluster + ": " + filled + " filled, " + left + " left, " + datapads + " datapads";
        }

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
            Assert.Equal(new[] { "Scrapyard: error: loot: cluster 1, piece 2: finding its loot rule set: the content has no loot rule set 'Mod/Missing'" }, _lines);
            Assert.Empty(Tick());
            Assert.Equal(new[] { "Blocks 50" }, Tick());
            Assert.Equal(1, _queue.Pending);
            Assert.Equal(new[] { "Blocks 60" }, Tick());
            Assert.Equal(0, _queue.Pending);
            Assert.Single(_lines);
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

        // --- which rule set -----------------------------------------------------------------

        private readonly StructureDef _anchorA = new StructureDef { Mod = "A", Id = "Anchor", DefaultLoot = "A/Default" };
        private readonly StructureDef _hutB = new StructureDef { Mod = "B", Id = "Hut", DefaultLoot = "B/Default" };
        private readonly StructureDef _ownB = new StructureDef { Mod = "B", Id = "Own", Loot = "Mod/Own", DefaultLoot = "B/Default" };
        private readonly StructureDef _bareB = new StructureDef { Mod = "B", Id = "Bare", Loot = "", DefaultLoot = "B/Default" };

        private void FourRuleSets()
        {
            Rules("Mod/ThemeLoot", Counted("T", 1, 1, Cargo));
            Rules("A/Default", Counted("D", 1, 1, Cargo));
            Rules("B/Default", Counted("X", 1, 1, Cargo));
            Rules("Mod/Own", Counted("O", 1, 1, Cargo));
        }

        [Fact]
        public void InAThemeAPieceTakesItsOwnLootOrTheThemes()
        {
            FourRuleSets();
            var theme = new ThemeDef { Mod = "Mod", Id = "Farm", Loot = "Mod/ThemeLoot" };
            ClusterPlan plan = Open(1, Plan(theme, _anchorA, _hutB, _ownB, _bareB));
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Grid(1, 11, 1, B(Cargo, 11, 0));
            Grid(1, 12, 2, B(Cargo, 12, 0));
            Grid(1, 13, 3, B(Cargo, 13, 0));
            Add(1, plan);

            Assert.Equal(new[] { "Blocks 10", "Fill 1000 T", "Blocks 11", "Fill 1100 T", "Blocks 12", "Fill 1200 O" }, RunOut());
        }

        [Fact]
        public void AloneEveryPieceWithoutLootOfItsOwnTakesTheAnchorsDefaultAlsoWhenTheAnchorIsGone()
        {
            _settings.ContainersPerTick = 2;
            FourRuleSets();
            ClusterPlan plan = Open(1, Plan(null, _anchorA, _hutB, _ownB, _bareB));
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Grid(1, 11, 1, B(Cargo, 11, 0));
            Grid(1, 12, 2, B(Cargo, 12, 0));
            Grid(1, 13, 3, B(Cargo, 13, 0));
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10", "Fill 1000 D" }, Tick());
            _table.Remove(10);
            Assert.Equal(new[] { "Blocks 11", "Fill 1100 D", "Blocks 12", "Fill 1200 O" }, RunOut());
        }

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

        // --- the world's answers ------------------------------------------------------------

        [Theory]
        [InlineData(LootOutcome.Done, null, 2, 0)]
        [InlineData(LootOutcome.NothingGenerated, null, 1, 1)]
        [InlineData(LootOutcome.Gone, null, 1, 1)]
        [InlineData(LootOutcome.Claimed, null, 1, 1)]
        [InlineData(LootOutcome.NoContainerType, "Scrapyard: error: loot: cluster 1: no usable container type 'Loot'", 1, 1)]
        [InlineData(LootOutcome.Failed, "Scrapyard: error: loot: cluster 1, piece 0, grid 10, block 1000: filling it from 'Loot': it broke halfway", 1, 1)]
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
            Assert.StartsWith("Scrapyard: error: loot: cluster 1, piece 0, grid 10: listing its blocks: System.InvalidOperationException: listing broke here", _lines[0]);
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
            Assert.StartsWith("Scrapyard: error: loot: cluster 1, piece 0, grid 10, block 1000: filling it from 'Loot': System.InvalidOperationException: fill broke", _lines[0]);
            Assert.StartsWith("Scrapyard: error: loot: cluster 1, piece 0, grid 10, block 1001: adding the datapad '" + _world.Titles[0] + "': System.InvalidOperationException: datapad broke", _lines[1]);
            Assert.StartsWith("Scrapyard: error: loot: cluster 1, piece 0, grid 10, block 1002: filling it from 'Plain': System.InvalidOperationException: plain fill broke", _lines[2]);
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
            Assert.StartsWith("Scrapyard: error: loot: cluster 1, piece 0, grid 10, block 1002: adding the datapad '", _lines[0]);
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
                "Scrapyard: error: loot: cluster 1, piece 0, grid 10, block 1000: filling it from 'Loot': broke",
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

        // Runs the action inside the world's next call of that name, once.
        private void Once(string call, Action action)
        {
            _world.On[call] = () =>
            {
                _world.On.Remove(call);
                action();
            };
        }

        // Cluster 1: a cargo block filled with a datapad, then a drill filled without one.
        private ClusterPlan TwoFills()
        {
            Stories("Mod/S", "A");
            Rules("Mod/Loot", With(Counted("Loot", 1, 1, Cargo), "Mod/S", 1, 1), Counted("Plain", 1, 1, Drill));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0), B(Drill, 10, 1));
            Add(1, plan);
            return plan;
        }

        private static readonly string[] TwoFillsCalls = { "Blocks 10", "Fill 1000 Loot", "Datapad 1000", "Fill 1001 Plain" };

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

        // --- an exception the engine does not expect ----------------------------------------

        [Fact]
        public void AnExceptionWhileBeginningAPieceSkipsItAndTheClusterLeavesInTheNextUpdate()
        {
            // Malformed on purpose: a rule with neither Count nor Fraction makes the roll throw.
            var broken = new LootRule { Container = "Loot" };
            broken.Blocks.Add(new BlockMatch { Type = Cargo });
            Rules("Mod/Loot", broken);
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10" }, Tick());
            Assert.Single(_lines);
            Assert.StartsWith("Scrapyard: error: loot: the update failed: System.InvalidOperationException", _lines[0]);
            Assert.Equal(1, _queue.Pending);

            Assert.Empty(Tick());
            Assert.Equal(0, _queue.Pending);
            Assert.Empty(Tick());
            Assert.Single(_lines);
        }

        // --- more on pieces, the table and the counts ----------------------------------------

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
                "Scrapyard: error: loot: cluster -5, piece 0, grid -10, block -1000: filling it from 'Loot': broke",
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
            Assert.StartsWith("Scrapyard: error: loot: cluster 1, piece 0, grid 10, block 1000: filling it from 'Loot': System.InvalidOperationException: outer ---> System.ArgumentException: inner reason", _lines[0]);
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

        // --- calls back, guards, exceptions -------------------------------------------------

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

        [Fact]
        public void AnExceptionWhileBeginningAPieceKeepsTheLaterPiecesAndTheClustersBehind()
        {
            // Malformed on purpose: a rule with neither Count nor Fraction makes the roll throw.
            var broken = new LootRule { Container = "Loot" };
            broken.Blocks.Add(new BlockMatch { Type = Cargo });
            Rules("Mod/Broken", broken);
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan one = Open(1, Plan(_theme, new StructureDef { Mod = "Mod", Id = "Bad", Loot = "Mod/Broken" }, _shed));
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Grid(1, 11, 1, B(Cargo, 11, 0));
            Add(1, one);
            ClusterPlan two = Open(2, 1);
            Grid(2, 20, 0, B(Cargo, 20, 0));
            Add(2, two);

            Wait();
            Assert.Equal(new[] { "Blocks 10" }, Tick());
            Assert.Single(_lines);
            Assert.StartsWith("Scrapyard: error: loot: the update failed: System.InvalidOperationException", _lines[0]);
            Assert.Equal(new[] { "Blocks 11", "Fill 1100 Loot", "Blocks 20", "Fill 2000 Loot" }, Tick());
            Assert.Equal(new[] { Summary(1, 1, 0, 0), Summary(2, 1, 0, 0) }, _lines.Skip(1));
            Assert.Equal(0, _queue.Pending);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ThrowFromTheWorldOnPurpose()
        {
            throw new InvalidOperationException("thrown from a named method");
        }

        [Fact]
        public void AnErrorLineHasAStackFrameOfTheException()
        {
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Once("Fill 1000 Loot", ThrowFromTheWorldOnPurpose);
            Add(1, plan);

            RunOut();
            Assert.StartsWith("Scrapyard: error: loot: cluster 1, piece 0, grid 10, block 1000: filling it from 'Loot': System.InvalidOperationException: thrown from a named method", _lines[0]);
            Assert.Contains("ThrowFromTheWorldOnPurpose", _lines[0]);
        }

        // An exception whose text is watched: how often it was asked for, and what asking does.
        private sealed class WatchedException : Exception
        {
            private readonly Action _onText;

            public WatchedException(Action onText) : base("watched")
            {
                _onText = onText;
            }

            public int Texts { get; private set; }

            public override string ToString()
            {
                Texts++;
                if (_onText != null)
                    _onText();
                return "WatchedException: watched";
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void AnUnloadWhileTheExceptionIsWrittenKeepsTheLineOut(int at)
        {
            TwoFills();
            var e = new WatchedException(() => _queue.Unload());
            Once(TwoFillsCalls[at], () => { throw e; });

            Wait();
            Assert.Equal(TwoFillsCalls.Take(at + 1), Tick());
            Assert.Equal(1, e.Texts);
            Assert.Empty(_lines);
            Assert.Equal(0, _queue.Pending);
            Assert.Empty(Tick());
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void AnExceptionThrownAfterAnUnloadIsNotWritten(int at)
        {
            TwoFills();
            var e = new WatchedException(null);
            Once(TwoFillsCalls[at], () =>
            {
                _queue.Unload();
                throw e;
            });

            Wait();
            Assert.Equal(TwoFillsCalls.Take(at + 1), Tick());
            Assert.Equal(0, e.Texts);
            Assert.Empty(_lines);
            Assert.Equal(0, _queue.Pending);
        }
    }
}
