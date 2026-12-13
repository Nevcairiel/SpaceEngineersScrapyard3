using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;

namespace Scrapyard.Engine.Loot
{
    /// <summary>
    /// Rolls which blocks of a piece the loot rules fill and which of them get a datapad with
    /// which story. Nothing of the definitions it is given is changed.
    /// </summary>
    /// <remarks>
    /// The rules are gone through in the order written, and a rule is finished, its datapads
    /// included, before the next begins. For each rule the numbers are drawn in this order:
    /// <list type="number">
    /// <item>None for the candidates: the listed blocks the rule matches that no earlier rule
    /// filled, in listed order. With none the rule draws nothing at all.</item>
    /// <item>With a <c>Count</c>, one <see cref="IntRange.Roll"/> for how many, also for a
    /// fixed number or 0; with a <c>Fraction</c>, none.</item>
    /// <item>Unless none or all of the candidates are taken, one <c>Next(left)</c> per block
    /// picked, an index into the candidates still left in listed order.</item>
    /// <item>For datapads, unless the rule has none, filled no block, or its set is missing
    /// or has no unused entry of a weight above 0: one <c>NextDouble()</c> for the chance;
    /// when it passes, one <see cref="IntRange.Roll"/> for the count.</item>
    /// <item>Unless none or all of the blocks the rule filled are taken, one
    /// <c>Next(left)</c> per datapad, an index into those filled blocks still left in listed
    /// order.</item>
    /// <item>For each block given a datapad, in the order picked, one
    /// <see cref="Weights.Draw"/> among the set's unused entries of a weight above 0.</item>
    /// </list>
    /// A recorded generator gives the same loot only as long as this stays as it is.
    /// </remarks>
    public static class LootRoll
    {
        /// <summary>
        /// The loot of one piece, whose blocks are all in <paramref name="blocks"/>, on
        /// whatever grid they are.
        /// </summary>
        /// <param name="datapadSets">The loaded datapad sets by key.</param>
        /// <param name="used">
        /// For each datapad set's key, the indices in its <see cref="DatapadSet.Entries"/> of
        /// the stories used so far; the stories this roll uses are added. The caller keeps one
        /// for each cluster.
        /// </param>
        public static PieceLoot Of(LootRuleSet ruleSet, IList<LootBlock> blocks, IDictionary<string, DatapadSet> datapadSets,
            Dictionary<string, HashSet<int>> used, Random random)
        {
            var loot = new PieceLoot();
            foreach (LootBlock block in blocks)
                loot.Blocks.Add(new BlockLoot { Block = block, Action = LootAction.Untouched });

            foreach (LootRule rule in ruleSet.Rules)
                Apply(rule, loot.Blocks, datapadSets, used, random);

            return loot;
        }

        private static void Apply(LootRule rule, List<BlockLoot> blocks, IDictionary<string, DatapadSet> datapadSets,
            Dictionary<string, HashSet<int>> used, Random random)
        {
            var candidates = new List<int>();
            for (int i = 0; i < blocks.Count; i++)
            {
                if (!Matches(rule, blocks[i].Block))
                    continue;

                // Every block a rule matches is emptied, whether it is picked or not.
                if (blocks[i].Action == LootAction.Filled)
                    continue;
                blocks[i].Action = LootAction.Emptied;
                candidates.Add(i);
            }

            if (candidates.Count == 0)
                return;

            List<int> filled = Pick(candidates, HowMany(rule, candidates.Count, random), random);
            foreach (int i in filled)
            {
                blocks[i].Action = LootAction.Filled;
                blocks[i].Container = rule.Container;
            }

            if (filled.Count > 0)
                AddDatapads(rule.Datapads, blocks, filled, datapadSets, used, random);
        }

        private static bool Matches(LootRule rule, LootBlock block)
        {
            foreach (BlockMatch match in rule.Blocks)
            {
                if (string.Equals(block.Type, BlockRemoval.TypeName(match.Type), StringComparison.Ordinal)
                    && (match.Subtype == null || string.Equals(block.Subtype, match.Subtype, StringComparison.Ordinal)))
                    return true;
            }

            return false;
        }

        // How many of the candidates the rule fills, already cut to the candidates, so that
        // nothing larger is allocated or looped over.
        private static int HowMany(LootRule rule, int candidates, Random random)
        {
            if (rule.Count.HasValue)
                return Cut(rule.Count.Value.Roll(random), candidates);

            // Multiplied in single precision and kept so: 0.7 of five is 3.5 then and gives
            // four, where in double it is just below and would give three.
            float fraction = rule.Fraction.Value;
            float product = (float)(fraction * candidates);
            double rounded = Math.Round(product, MidpointRounding.AwayFromZero);
            if (fraction > 0 && rounded < 1)
                rounded = 1;
            return rounded >= candidates ? candidates : rounded <= 0 ? 0 : (int)rounded;
        }

        private static int Cut(int count, int most)
        {
            return count < 0 ? 0 : count > most ? most : count;
        }

        // The routine for both the blocks a rule fills and those that get a datapad: none or
        // all without a draw, all in the order given; else one Next(left) per pick, an index
        // into those still left, which keep their order. The picked come in the order picked.
        private static List<int> Pick(List<int> from, int count, Random random)
        {
            if (count == 0)
                return new List<int>();
            if (count == from.Count)
                return new List<int>(from);

            var left = new List<int>(from);
            var picked = new List<int>(count);
            for (int n = 0; n < count; n++)
            {
                int at = random.Next(left.Count);
                picked.Add(left[at]);
                left.RemoveAt(at);
            }

            return picked;
        }

        private static void AddDatapads(DatapadDrop drop, List<BlockLoot> blocks, List<int> filled, IDictionary<string, DatapadSet> datapadSets,
            Dictionary<string, HashSet<int>> used, Random random)
        {
            DatapadSet set;
            if (drop == null || !datapadSets.TryGetValue(drop.From, out set))
                return;

            HashSet<int> taken;
            if (!used.TryGetValue(drop.From, out taken))
                taken = null;

            var entries = new List<int>();
            var weights = new List<double>();
            Unused(set, taken, entries, weights);
            if (entries.Count == 0)
                return;

            if (!(random.NextDouble() < drop.Chance))
                return;

            int count = Cut(Cut(drop.Count.Roll(random), filled.Count), entries.Count);

            // The targets are chosen among the blocks this rule filled in listed order, all
            // of them before any story is drawn.
            var targets = new List<int>(filled);
            targets.Sort();
            List<int> picked = Pick(targets, count, random);
            if (picked.Count == 0)
                return;

            if (taken == null)
            {
                taken = new HashSet<int>();
                used[drop.From] = taken;
            }

            // The entries left are gathered again after each story, so that the weights stay
            // with their entries and every index taken is the one loaded.
            foreach (int block in picked)
            {
                int entry = entries[Weights.Draw(weights, random)];
                taken.Add(entry);
                blocks[block].Datapad = set.Entries[entry];
                Unused(set, taken, entries, weights);
            }
        }

        // The entries that may still be drawn, by their index in the set as loaded, with their
        // weights, in loaded order.
        private static void Unused(DatapadSet set, HashSet<int> taken, List<int> entries, List<double> weights)
        {
            entries.Clear();
            weights.Clear();
            for (int i = 0; i < set.Entries.Count; i++)
            {
                DatapadEntry entry = set.Entries[i];
                if (entry.Weight > 0 && (taken == null || !taken.Contains(i)))
                {
                    entries.Add(i);
                    weights.Add(entry.Weight);
                }
            }
        }
    }
}
