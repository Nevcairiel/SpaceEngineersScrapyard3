using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Loot;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    // One adapter per request. Group binds a watch for each component.
    // Blocks returns a fresh, complete list in gameplay order or fails the read.
    public interface ILootRead
    {
        string Pick(SelectionOwner owner, Vector3D start, Vector3D end, out LootBlock hit, out bool inventory);
        string Group(long grid, out long[] members);
        bool Claimed(long grid);
        List<LootBlock> Blocks(long grid);
        void ReleaseListing();
        bool MatchesCandidate(LootBlock block);
        void BeginClaims();
        bool ClaimsChanged { get; }
        bool Lost { get; }
        bool Current { get; }
        void Stop();
    }

    /// <summary>Original hit and candidates. The caller owns a successful capture until Stop.</summary>
    public sealed class LootSnapshot
    {
        internal const string Changed = "The selected build changed. Try again.";
        private const string Unavailable = "Selection unavailable.";
        private const string Failed = "Could not read the selected build.";
        private readonly SelectionService _selection;
        private readonly SelectionOwner _owner;
        private ILootRead _read;
        private Action<Exception> _fault;
        private bool _published;
        private int _nextCandidate;
        internal bool Lost => _read == null || _read.Lost;
        internal int Cost;
        internal int GridCount => _scope == null ? 1 : _scope.Grids.Count;
        private LootScope _scope;
        private readonly List<LootBlock> _blocks = new List<LootBlock>();

        public LootBlock Hit { get; private set; }
        public bool Inventory { get; private set; }
        public LootRuleSet Rules => _scope?.Rules;
        public bool Paste => _scope != null && _scope.Paste;
        public int Excluded => _scope == null ? 0 : _scope.Excluded;
        public bool Pending { get; private set; }
        public IReadOnlyList<LootBlock> Candidates => _blocks;

        private LootSnapshot(SelectionService selection, SelectionOwner owner, ILootRead read)
        {
            _selection = selection;
            _owner = owner;
            _read = read;
        }

        public static string Capture(SelectionService selection, SelectionOwner owner, ILootRead read,
            SelectionRay ray, bool inspect, string rules, out LootSnapshot result, Action<Exception> fault = null, LootSnapshot previous = null,
            bool pasteOnly = false)
        {
            result = null;
            var scan = new LootSnapshot(selection, owner, read) { _fault = fault };
            try
            {
                string error = scan.Start(ray, inspect, rules, previous, pasteOnly);
                if (error != null) return error;
                read.ReleaseListing();
                result = scan;
                return null;
            }
            catch (Exception ex) { return scan.Problem(ex); }
            finally { if (result == null) scan.Stop(); }
        }

        private string Start(SelectionRay ray, bool inspect, string rules, LootSnapshot previous, bool pasteOnly)
        {
            if (_read == null || _selection == null || !_selection.Allowed(_owner)) return Unavailable;
            if (inspect && rules != null) return "Inspect does not take a rule set.";
            Vector3D end;
            if (!ray.End(out end)) return MeasureError.BadRay.Detail;
            LootBlock hit;
            bool inventory;
            string error = _read.Pick(_owner, ray.Origin, end, out hit, out inventory);
            if (error != null) return error;
            if (hit == null || hit.Grid == 0 || hit.Subtype == null || string.IsNullOrEmpty(hit.Type) ||
                (inventory && hit.Block == 0)) return MeasureError.InvalidHit.Detail;
            Hit = hit;
            Inventory = inventory;
            if (inspect)
            {
                if (!inventory) return "Aim at an inventory block.";
            }
            else
            {
                // Only a live, authoritative watch can carry a paste choice to a new pick.
                // A tracked hit always resolves its own rules, even after a paste preview.
                if (!pasteOnly && previous != null && previous.Paste && previous._owner.Same(_owner) &&
                    previous._scope.Contains(hit.Grid) && previous.Current()) rules = previous.Rules.Key;
                _scope = new LootScope(_selection);
                error = _scope.Resolve(_read, hit.Grid, rules, pasteOnly);
                if (error != null) return error;
                error = LootWork.CheckLimits(Rules, out Cost);
                if (error != null) return error;
                if (!ReadCandidates(false)) return Changed;
            }
            return Current() ? null : Changed;
        }

        private static bool Same(LootBlock a, LootBlock b) =>
            a.Grid == b.Grid && a.Min == b.Min && a.Block == b.Block && a.Type == b.Type && a.Subtype == b.Subtype;

        private bool ReadCandidates(bool verify)
        {
            int index = 0;
            bool hitExpected = false, found = false;
            foreach (var grid in _scope.Grids)
            {
                if (grid.Excluded) continue;
                if (grid.Id == Hit.Grid) hitExpected = Inventory;
                foreach (var block in _read.Blocks(grid.Id))
                {
                    if (block.Grid != grid.Id || block.Block == 0 || block.Subtype == null ||
                        string.IsNullOrEmpty(block.Type) || index >= LivePiece.MaxBlocks) return false;
                    if (grid.Id == Hit.Grid && block.Min == Hit.Min)
                    {
                        if (found || !Same(block, Hit)) return false;
                        found = true;
                    }
                    if (!verify) _blocks.Add(block);
                    else if (index >= _blocks.Count || !Same(block, _blocks[index])) return false;
                    index++;
                }
            }
            return found == hitExpected && index == _blocks.Count;
        }

        private string Problem(Exception ex)
        {
            if (ex is InvalidOperationException && ex.Message == Changed) return Changed;
            _fault?.Invoke(ex);
            return Failed;
        }

        // The retained sweep already resolved the live author this tick. Collection
        // and publication must still authenticate on both sides of their reads.
        internal bool Current(bool retained = false) => _read != null && (retained || _selection.Allowed(_owner)) &&
            (_scope == null || _scope.Current(_read, retained)) && _read.Current && (retained || _selection.Allowed(_owner));

        // Block edits are event-driven. Also rotate through individual identities to catch
        // a silent change of definition or inventory capability without enumerating the grid.
        internal bool CandidatesCurrent()
        {
            if (Lost) return false;
            // Each of eight views checks eight identities per update. Even a full target
            // gets a complete pass within 1,024 ticks, independently of grid rotation.
            int checks = Math.Min(LootLimits.Identities / LootLimits.Retained, _blocks.Count);
            for (int i = 0; i < checks; i++)
            {
                if (!_read.MatchesCandidate(_blocks[_nextCandidate])) return false;
                _nextCandidate = (_nextCandidate + 1) % _blocks.Count;
            }
            return !Lost;
        }

        // A separate verification pass. Pending describes this publication only.
        public string Publish(Func<long, bool> pending)
        {
            try
            {
                if (_published || !Current()) return Reject(Changed);
                _published = true;
                if (_scope == null) return null;
                if (!ReadCandidates(true)) return Reject(Changed);
                bool queued = !Paste && pending(_scope.Cluster);
                if (!Current()) return Reject(Changed);
                Pending = queued;
                return null;
            }
            catch (Exception ex) { return Reject(Problem(ex)); }
        }

        private string Reject(string error)
        {
            Stop();
            return error;
        }

        public void Stop()
        {
            var read = _read;
            _read = null;
            read?.Stop();
        }
    }
}
