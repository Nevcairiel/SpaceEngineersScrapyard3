using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Loot;

namespace Scrapyard.Engine.Authoring
{
    /// <summary>Eligibility before any picks. The loaded rule set stays fixed for one preview.</summary>
    public sealed class LootTally
    {
        private readonly LootRuleSet _set;
        private readonly int[] _counts;

        public int Total { get; private set; }
        public int Unmatched { get; private set; }
        public int Overlaps { get; private set; }

        public LootTally(LootRuleSet set)
        {
            _set = set;
            _counts = new int[set.Rules.Count];
        }

        // Index in loaded order. Rule numbers may have gaps after validation.
        public int CountAt(int index) => _counts[index];

        /// <summary>Count a group of identical definitions and return their original rule numbers.</summary>
        public List<int> Add(LootBlock representative, int copies)
        {
            if (copies <= 0 || copies > int.MaxValue - Total)
                throw new ArgumentException("Expected a positive group size within the total block limit.", nameof(copies));

            var numbers = new List<int>();
            for (int i = 0; i < _counts.Length; i++)
            {
                var rule = _set.Rules[i];
                if (!LootEligibility.Matches(rule, representative)) continue;
                _counts[i] += copies;
                numbers.Add(rule.Number);
            }

            Total += copies;
            if (numbers.Count == 0) Unmatched += copies;
            if (numbers.Count > 1) Overlaps += copies;
            return numbers;
        }
    }
}
