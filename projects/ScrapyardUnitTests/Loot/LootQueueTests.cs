using System;
using System.Collections.Generic;
using System.Linq;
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
    /// <summary>
    /// The loot queue's rules, in a file for each subject. This file holds the fixture: a
    /// cluster table, a world that records its calls, and the building blocks of a test.
    /// </summary>
    public partial class LootQueueTests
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
    }
}
