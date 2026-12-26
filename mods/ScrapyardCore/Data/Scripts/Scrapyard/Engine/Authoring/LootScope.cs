using System.Collections.Generic;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Loot;
using Scrapyard.Engine.Tracking;

namespace Scrapyard.Engine.Authoring
{
    // One tracked piece can span several mechanical groups. A paste has exactly one.
    internal sealed class LootScope
    {
        internal sealed class Member
        {
            public long Id;
            public int Index;
            public TrackedGrid Row;
            public bool Excluded;
        }

        private readonly ClusterTable _table;
        private readonly ContentRegistry _content;
        private ClusterRecord _record;
        private int _piece;
        private string _structure, _anchor, _theme;
        private readonly Dictionary<long, Member> _members = new Dictionary<long, Member>();

        internal readonly List<Member> Grids = new List<Member>();
        internal LootRuleSet Rules { get; private set; }
        internal bool Paste => _record == null;
        internal bool Contains(long grid) => _members.ContainsKey(grid);
        internal long Cluster => _record.Id;
        internal int Excluded { get; private set; }

        internal LootScope(SelectionService selection)
        {
            _table = selection.Table;
            _content = selection.Content;
        }

        internal const string NeedsRules = "Name a loot rule set for this paste with /sy loot preview <rules>.";

        internal string Resolve(ILootRead read, long hit, string requested, bool pasteOnly)
        {
            TrackedGrid selected;
            _record = _table.Find(hit, out selected);
            string named = null;
            if (pasteOnly)
            {
                // A wheel pick never supplies an override for a tracked piece.
                if (Paste)
                {
                    if (requested == null || !_content.LootRuleSets.ContainsKey(requested))
                        return "Loot rules unavailable. Choose again.";
                    named = requested;
                }
            }
            else if (requested != null)
            {
                string problem;
                named = ContentLookup.Key(_content.LootRuleSets, requested, "loot rule set", out problem,
                    _content.Log, Kinds.LootRules);
                if (named == null) return problem;
            }
            string key = named;
            if (Paste)
            {
                if (requested == null) return NeedsRules;
                long[] ids;
                string error = read.Group(hit, out ids);
                if (error != null) return error;
                if (ids.Length > LivePiece.MaxGrids) return MeasureError.GridLimit.Detail;
                foreach (long id in ids)
                {
                    if (id == 0 || _members.ContainsKey(id) || _table.Find(id, out selected) != null)
                        return "The selected group includes tracked or inconsistent grids.";
                    Add(new Member { Id = id });
                }
            }
            else
            {
                _piece = selected.Piece;
                _structure = selected.Structure;
                _anchor = _record.Structure;
                _theme = _record.Theme;
                if (_record.Placing) return MeasureError.StillSpawning.Detail;
                if (_piece < 0 || _record.Id <= 0) return LootSnapshot.Changed;
                string error = Effective(out key);
                if (error != null) return error;
                if (named != null && named != key) return "The requested set differs from the tracked grid's loot rules.";
                error = TrackedMembers(read);
                if (error != null) return error;
            }

            if (!_members.ContainsKey(hit)) return LootSnapshot.Changed;
            LootRuleSet set;
            if (!_content.LootRuleSets.TryGetValue(key, out set)) return "The effective loot rule set is unavailable.";
            Rules = set;
            Grids.Sort((a, b) => LootQueue.CompareGrids(a.Index, a.Id, b.Index, b.Id));
            foreach (var grid in Grids)
            {
                grid.Excluded = !Paste && (grid.Row.Claimed || read.Claimed(grid.Id));
                if (grid.Excluded) Excluded++;
            }
            return null;
        }

        private string Effective(out string key)
        {
            key = null;
            StructureDef structure, anchor;
            ThemeDef theme = null;
            if (_structure == null || !_content.Structures.TryGetValue(_structure, out structure))
                return "The tracked structure definition is missing.";
            if (_anchor == null || !_content.Structures.TryGetValue(_anchor, out anchor))
                return "The anchor structure definition is missing.";
            if (_theme != null && !_content.Themes.TryGetValue(_theme, out theme))
                return "The tracked theme definition is missing.";
            key = ValueResolver.LootFor(structure, anchor, theme);
            return key == null ? "This grid has no effective loot rule set." : null;
        }

        private void Add(Member member)
        {
            _members.Add(member.Id, member);
            Grids.Add(member);
        }

        private string TrackedMembers(ILootRead read)
        {
            var indices = new HashSet<int>();
            foreach (var row in _record.Grids)
            {
                if (row.Piece != _piece) continue;
                if (Grids.Count == LivePiece.MaxGrids) return MeasureError.GridLimit.Detail;
                if (row.Structure != _structure || row.EntityId == 0 || _members.ContainsKey(row.EntityId) ||
                    row.Grid < -1 || (row.Grid >= 0 && !indices.Add(row.Grid))) return LootSnapshot.Changed;
                Add(new Member { Id = row.EntityId, Index = row.Grid, Row = row });
            }

            var seen = new HashSet<long>();
            foreach (var grid in Grids)
            {
                if (seen.Contains(grid.Id)) continue;
                long[] group;
                string error = read.Group(grid.Id, out group);
                if (error != null) return error;
                foreach (long id in group)
                    if (!_members.ContainsKey(id) || !seen.Add(id))
                        return "A mechanical group crosses the boundary of the tracked structure.";
                if (!seen.Contains(grid.Id)) return LootSnapshot.Changed;
            }
            return null;
        }

        internal bool Current(ILootRead read, bool retained)
        {
            if (Paste) return Verify(read);
            // Reading SmallOwners can itself raise the ownership event while settling a transfer.
            // Retained checks already repeat on the next turn. Before publishing, settle it now.
            read.BeginClaims();
            if (!Verify(read)) return false;
            if (retained || !read.ClaimsChanged) return true;
            read.BeginClaims();
            return Verify(read) && !read.ClaimsChanged;
        }

        private bool Verify(ILootRead read)
        {
            foreach (var member in Grids)
            {
                TrackedGrid row;
                if (_table.Find(member.Id, out row) != _record || row != member.Row) return false;
                if (Paste) continue;
                if (row.Piece != _piece || row.Structure != _structure || row.Grid != member.Index ||
                    (row.Claimed || read.Claimed(member.Id)) != member.Excluded) return false;
            }
            if (Paste) return true;
            if (_record.Placing || _record.Structure != _anchor || _record.Theme != _theme ||
                _table.Cluster(Cluster) != _record) return false;
            int count = 0;
            foreach (var row in _record.Grids)
                if (row.Piece == _piece) count++;
            return count == Grids.Count;
        }
    }
}
