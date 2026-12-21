using System.Collections.Generic;
using Scrapyard.Engine.Loot;
using Scrapyard.Engine.Content.Definitions;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    public static class LootLimits
    {
        public const int Jobs = 8, Retained = 8, Deadline = 300;
        public const int HiddenTicks = 3600, PulseInterval = 300, WatchTimeout = 1200;
        public const int Rules = 256, Selectors = 4096, Comparisons = 65536, PerUpdate = 4096;
        public const int Checks = 64, Identities = 64, Rows = 8, Markers = 48, Cells = 1000000;
    }

    // Charge each distinct grid before the first block enumeration, including the hit grid.
    public sealed class LootBounds
    {
        private int _remaining = LivePiece.MaxBlocks;
        private long _cells = LootLimits.Cells;

        public string Include(int count, Vector3I min, Vector3I max)
        {
            if (count <= 0 || count > _remaining) return MeasureError.BlockCount(count <= 0).Detail;
            long x = (long)max.X - min.X + 1, y = (long)max.Y - min.Y + 1, z = (long)max.Z - min.Z + 1;
            if (x <= 0 || y <= 0 || z <= 0 || x > _cells || y > _cells / x || z > _cells / (x * y))
                return MeasureError.CellLimit.Detail;
            _cells -= x * y * z;
            _remaining -= count;
            return null;
        }
    }

    public sealed class LootMarker
    {
        public long Grid, Block;
        public Vector3I Min;
        public int Matches;
    }

    public sealed class LootRow
    {
        public int Number, Count;
        public string Container;
    }

    public sealed class LootPreview
    {
        public string Key;
        public LootBlock Hit;
        internal bool Handheld;
        public bool Paste, Pending, Inventory, Eligible;
        public int Excluded, Total, Unmatched, Overlaps, Rules;
        public readonly List<LootRow> Aimed = new List<LootRow>();
        public readonly List<LootRow> Rows = new List<LootRow>();
        public readonly List<LootMarker> Markers = new List<LootMarker>();
        public int OmittedRules => Rules - Rows.Count;
        public int OmittedMarkers => Total - Markers.Count;
    }

    // One comparison group per exact definition. Keep the candidate order for both filters.
    internal sealed class LootWork
    {
        private sealed class Group
        {
            public LootBlock First;
            public int Copies;
            public List<int> Matches;
        }

        private readonly List<Group> _groups = new List<Group>();
        private readonly List<Group> _order = new List<Group>();
        private LootTally _tally;
        private int _cost, _next, _aim = -1;
        public bool Complete => _next == _groups.Count;

        internal static string CheckLimits(LootRuleSet set, out int cost)
        {
            cost = 0;
            if (set.Rules.Count > LootLimits.Rules)
                return "Preview limit exceeded (" + LootLimits.Rules + " rules). " + set.Key;
            foreach (var rule in set.Rules)
            {
                if (rule.Blocks.Count > LootLimits.Selectors - cost)
                    return "Preview limit exceeded (" + LootLimits.Selectors + " selectors). " + set.Key;
                cost += rule.Blocks.Count;
            }
            return null;
        }

        public string Prepare(LootSnapshot scan)
        {
            var set = scan.Rules;
            _cost = scan.Cost;
            _tally = new LootTally(set);
            var types = new Dictionary<string, Dictionary<string, Group>>();
            foreach (var block in scan.Candidates)
            {
                Dictionary<string, Group> subtypes;
                if (!types.TryGetValue(block.Type, out subtypes))
                    types.Add(block.Type, subtypes = new Dictionary<string, Group>());
                Group group;
                if (!subtypes.TryGetValue(block.Subtype, out group))
                {
                    if ((_groups.Count + 1) * _cost > LootLimits.Comparisons)
                        return "Preview limit exceeded (" + LootLimits.Comparisons + " comparisons). " + set.Key;
                    group = new Group { First = block };
                    subtypes.Add(block.Subtype, group);
                    _groups.Add(group);
                }
                if (block.Grid == scan.Hit.Grid && block.Min == scan.Hit.Min) _aim = _order.Count;
                group.Copies++;
                _order.Add(group);
            }
            return null;
        }

        // Reserve even failed and short-circuited comparisons before entering the predicate.
        public void Match(ref int remaining)
        {
            while (!Complete && remaining >= _cost)
            {
                remaining -= _cost;
                var group = _groups[_next++];
                group.Matches = _tally.Add(group.First, group.Copies);
            }
        }

        public LootPreview Result(LootSnapshot scan)
        {
            var rules = scan.Rules.Rules;
            var result = new LootPreview
            {
                Key = scan.Rules.Key, Hit = scan.Hit, Inventory = scan.Inventory, Eligible = _aim >= 0,
                Excluded = scan.Excluded, Paste = scan.Paste, Pending = scan.Pending, Rules = rules.Count,
                Total = _tally.Total, Unmatched = _tally.Unmatched, Overlaps = _tally.Overlaps
            };
            var aimed = _aim < 0 ? null : _order[_aim].Matches;
            int next = 0;
            for (int i = 0; i < rules.Count; i++)
            {
                var rule = rules[i];
                bool hit = aimed != null && next < aimed.Count && rule.Number == aimed[next];
                if (!hit && i >= LootLimits.Rows) continue;
                var row = new LootRow { Number = rule.Number, Container = rule.Container, Count = _tally.CountAt(i) };
                if (hit) { result.Aimed.Add(row); next++; }
                if (i < LootLimits.Rows) result.Rows.Add(row);
            }
            if (_aim >= 0) Mark(result, scan, _aim);
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < _order.Count && result.Markers.Count < LootLimits.Markers; i++)
                    if (i != _aim && (_order[i].Matches.Count > 1) == (pass == 0)) Mark(result, scan, i);
            return result;
        }

        private void Mark(LootPreview result, LootSnapshot scan, int i)
        {
            var block = scan.Candidates[i];
            result.Markers.Add(new LootMarker
            {
                Grid = block.Grid, Min = block.Min, Block = block.Block, Matches = _order[i].Matches.Count
            });
        }
    }
}
