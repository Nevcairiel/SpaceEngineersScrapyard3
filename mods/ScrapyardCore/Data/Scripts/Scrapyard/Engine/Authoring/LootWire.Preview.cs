using System;
using System.Collections.Generic;

namespace Scrapyard.Engine.Authoring
{
    public static partial class LootWire
    {
        private sealed partial class Writer
        {
            private void Row(LootRow row)
            {
                Put(row.Number, 4); Put(row.Count, 2); Text(row.Container);
            }

            internal void Preview(LootPreview v)
            {
                Text(v.Key);
                Hit(v.Hit);
                Put((v.Paste ? 1 : 0) | (v.Pending ? 2 : 0) | (v.Inventory ? 4 : 0) | (v.Eligible ? 8 : 0), 1);
                Put(v.Excluded, 1); Put(v.Total, 2); Put(v.Unmatched, 2); Put(v.Overlaps, 2);
                Put(v.Rules, 2); Put(v.Aimed.Count, 2);
                foreach (var row in v.Aimed) Row(row);
                // Both optional sections are prefixes. Reserve their counts even for an empty display.
                if (_at > Limit - 2) { _at = Limit + 1; return; }
                int rows = _at++, markers = _at++;
                foreach (var row in v.Rows)
                {
                    int start = _at;
                    Row(row);
                    if (_at > Limit) { _at = start; break; }
                    _bytes[rows]++;
                }
                foreach (var marker in v.Markers)
                {
                    int start = _at;
                    Identity(marker.Grid, marker.Min, marker.Block);
                    Put(marker.Matches, 2);
                    if (_at > Limit) { _at = start; break; }
                    _bytes[markers]++;
                }
            }
        }

        private sealed partial class Reader
        {
            private int Count(int max, int width = 2)
            {
                long n = Get(width);
                Require(n <= max);
                return (int)n;
            }

            private LootRow Row(LootPreview v, List<LootRow> rows)
            {
                int number = Count(int.MaxValue, 4);
                Require(number > (rows.Count == 0 ? 0 : rows[rows.Count - 1].Number));
                var row = new LootRow { Number = number, Count = Count(v.Total - v.Unmatched), Container = Text() };
                rows.Add(row);
                return row;
            }

            internal LootPreview Preview()
            {
                var v = new LootPreview { Key = Text(), Hit = Hit() };
                int flags = Count(15, 1);
                v.Paste = (flags & 1) != 0;
                v.Pending = (flags & 2) != 0;
                v.Inventory = (flags & 4) != 0;
                v.Eligible = (flags & 8) != 0;
                v.Excluded = Count(LivePiece.MaxGrids, 1);
                v.Total = Count(LivePiece.MaxBlocks);
                v.Unmatched = Count(v.Total);
                v.Overlaps = Count(v.Total - v.Unmatched);
                v.Rules = Count(LootLimits.Rules);
                Require(!v.Paste || !v.Pending && v.Excluded == 0);
                Require(!v.Eligible || v.Inventory && v.Total > 0);
                Require(!v.Inventory || v.Hit.Block != 0 && (v.Eligible || v.Excluded > 0));
                Require(v.Rules >= 2 || v.Overlaps == 0);
                Require(v.Excluded < LivePiece.MaxGrids || v.Total == 0);
                int hits = Count(v.Eligible ? v.Rules : 0);
                int singles = v.Total - v.Unmatched - v.Overlaps;
                if (v.Eligible) Require(hits == 0 ? v.Unmatched > 0 : hits == 1 ? singles > 0 : v.Overlaps > 0);
                for (int i = 0; i < hits; i++) Require(Row(v, v.Aimed).Count > 0);
                int rows = Count(Math.Min(v.Rules, LootLimits.Rows), 1);
                int markers = Count(Math.Min(v.Total, LootLimits.Markers), 1);
                int sum = 0, matched = 0;
                for (int i = 0; i < rows; i++)
                {
                    var row = Row(v, v.Rows);
                    sum += row.Count;
                    if (matched < hits)
                    {
                        var aim = v.Aimed[matched];
                        Require(aim.Number >= row.Number);
                        if (aim.Number == row.Number)
                        {
                            Require(aim.Count == row.Count && aim.Container == row.Container);
                            matched++;
                            continue;
                        }
                    }
                    Require(!v.Eligible || hits == 0 || row.Count < v.Total - v.Unmatched);
                }
                Require(hits - matched <= v.Rules - rows);
                Require(sum + (v.Rules - rows) * (v.Total - v.Unmatched) >= singles + 2 * v.Overlaps);
                Require(sum <= singles + rows * v.Overlaps);
                int zero = v.Unmatched, many = v.Overlaps, shown = 0;
                for (int i = 0; i < markers; i++)
                {
                    var m = new LootMarker { Grid = Get(), Min = Min(), Block = Get(), Matches = Count(v.Rules) };
                    Require(m.Grid != 0 && m.Block != 0 && m.Grid != m.Block);
                    Require(m.Grid != v.Hit.Block && m.Block != v.Hit.Grid);
                    bool aimed = v.Eligible && i == 0;
                    Require((m.Grid == v.Hit.Grid && m.Min == v.Hit.Min) == aimed &&
                        (m.Block == v.Hit.Block) == aimed && (!aimed || m.Matches == hits));
                    foreach (var other in v.Markers)
                        Require(m.Block != other.Block && m.Block != other.Grid && m.Grid != other.Block &&
                            (m.Grid != other.Grid || m.Min != other.Min));
                    if (m.Matches == 0) Require(--zero >= 0);
                    else if (m.Matches == 1) Require(--singles >= 0);
                    else Require(--many >= 0);
                    Require(aimed || m.Matches > 1 || many == 0);
                    shown += m.Matches;
                    v.Markers.Add(m);
                }
                // Each unmarked overlap contributes between two and Rules matches.
                Require(shown + singles + 2 * many <= sum + (v.Rules - rows) * (v.Total - v.Unmatched));
                Require(sum <= shown + singles + many * v.Rules);
                CheckRows(v, singles, many);
                return v;
            }

            // A marker can count at most once in each rule. Bound every subset of k visible rows
            // by checking the k smallest and k largest counts (at most eight rows).
            private static void CheckRows(LootPreview v, int singles, int many)
            {
                var counts = new List<int>();
                foreach (var row in v.Rows) counts.Add(row.Count);
                counts.Sort();
                int low = 0, high = 0;
                for (int k = 1; k <= counts.Count; k++)
                {
                    low += counts[k - 1];
                    high += counts[counts.Count - k];
                    int outside = v.Rules - k;
                    int minimum = (outside == 0 ? singles : 0) + many * Math.Max(0, 2 - outside);
                    int maximum = singles + k * many;
                    foreach (var marker in v.Markers)
                    {
                        minimum += Math.Max(0, marker.Matches - outside);
                        maximum += Math.Min(k, marker.Matches);
                    }
                    Require(low >= minimum && high <= maximum);
                }
            }
        }
    }
}
