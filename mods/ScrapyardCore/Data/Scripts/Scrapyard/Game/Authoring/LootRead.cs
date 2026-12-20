using System;
using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Loot;
using Scrapyard.Game.Loot;
using Scrapyard.Game.Tracking;
using VRage.Game.ModAPI;
using VRageMath;

namespace Scrapyard.Game.Authoring
{
    // Private to one capture. Never build a terminal block's object builder to identify it.
    internal sealed class LootRead : ILootRead
    {
        private readonly SelectionWorld _world;
        private readonly Func<long, bool> _isPlayer;
        private readonly Dictionary<long, IMyCubeGrid> _grids = new Dictionary<long, IMyCubeGrid>();
        private readonly List<ParentWatch> _groups = new List<ParentWatch>();
        private readonly List<IMySlimBlock> _blocks = new List<IMySlimBlock>();
        private List<IMySlimBlock> _pickedBlocks;
        private readonly LootBounds _bounds = new LootBounds();
        internal bool BlocksChanged { get; private set; }
        private bool _stopped;
        private IMySlimBlock _selected;
        private LootBlock _hit;
        private bool _inventory;

        internal LootRead(SelectionWorld world, Func<long, bool> isPlayer)
        {
            _world = world;
            _isPlayer = isPlayer;
        }

        public string Pick(SelectionOwner owner, Vector3D start, Vector3D end, out LootBlock hit, out bool inventory)
        {
            hit = null;
            inventory = false;
            IMyCubeGrid grid;
            IHitInfo contact;
            var failure = _world.FirstHit(owner, start, end, out grid, out contact);
            if (failure != null) return failure.Detail;
            string error = Include(grid);
            if (error != null) return error;
            _pickedBlocks = new List<IMySlimBlock>();
            ListBlocks(grid, _pickedBlocks);
            _selected = SelectionWorld.BlockAt(grid, _pickedBlocks, contact, start, end);
            if (_selected == null || _selected.CubeGrid != grid || !_pickedBlocks.Contains(_selected))
                return "Ambiguous or missing block. Aim at a clear face.";
            _hit = DescribeHit(out _inventory);
            if (_hit == null) return LootSnapshot.Changed;
            hit = _hit;
            inventory = _inventory;
            return null;
        }

        private string Include(IMyCubeGrid grid)
        {
            var concrete = grid as MyCubeGrid;
            if (concrete == null || grid.Closed || grid.MarkedForClose || !grid.InScene || grid.EntityId == 0)
                return MeasureError.UnavailableGrid.Detail;
            IMyCubeGrid known;
            if (_grids.TryGetValue(grid.EntityId, out known))
                return known == grid ? null : LootSnapshot.Changed;
            if (_grids.Count == LivePiece.MaxGrids) return MeasureError.GridLimit.Detail;
            string problem = _bounds.Include(concrete.BlocksCount, grid.Min, grid.Max);
            if (problem != null) return problem;
            _grids.Add(grid.EntityId, grid);
            grid.OnBlockAdded += Changed;
            grid.OnBlockRemoved += Changed;
            grid.OnBlockOwnershipChanged += Ownership;
            return null;
        }

        public string Group(long id, out long[] members)
        {
            members = null;
            var grid = MyAPIGateway.Entities.GetEntityById(id) as IMyCubeGrid;
            if (grid == null || grid.Closed || grid.MarkedForClose) return MeasureError.GridGone.Detail;
            var link = grid.GetGridGroup(GridLinkTypeEnum.Mechanical);
            if (link == null) return MeasureError.NoGroup.Detail;
            var group = link.GetGrids(new SelectionWorld.Members());
            if (group.Count > LivePiece.MaxGrids) return MeasureError.GridLimit.Detail;
            if (!group.Contains(grid)) return LootSnapshot.Changed;
            members = new long[group.Count];
            for (int i = 0; i < group.Count; i++)
            {
                string error = Include(group[i]);
                if (error != null) return error;
                if (group[i].GetGridGroup(GridLinkTypeEnum.Mechanical) != link) return LootSnapshot.Changed;
                members[i] = group[i].EntityId;
            }
            _groups.Add(new ParentWatch(link, group));
            return null;
        }

        public bool Claimed(long grid) => ClusterTracker.Claimed(_grids[grid], _isPlayer);
        private volatile bool _claimsChanged;
        public void BeginClaims() { _claimsChanged = false; }
        public bool ClaimsChanged => _claimsChanged;

        internal bool SameCell => _selected != null && _selected.CubeGrid != null &&
            _selected.CubeGrid.GetCubeBlock(_selected.Min) == _selected;

        private LootBlock DescribeHit(out bool inventory)
        {
            inventory = false;
            if (!SameCell) return null;
            var grid = _selected.CubeGrid;
            var fat = _selected.FatBlock;
            if (fat != null && (fat.CubeGrid != grid || fat.EntityId == 0 || fat.Closed || fat.MarkedForClose)) return null;
            inventory = GameLootWorld.Candidate(fat);
            return GameLootWorld.Describe(_selected, grid.EntityId, _selected.Min, fat);
        }

        private void ListBlocks(IMyCubeGrid grid, List<IMySlimBlock> blocks)
        {
            if (BlocksChanged || _stopped) throw new InvalidOperationException(LootSnapshot.Changed);
            blocks.Clear();
            grid.GetBlocks(blocks);
            if (BlocksChanged || blocks.Count != ((MyCubeGrid)grid).BlocksCount)
                throw new InvalidOperationException(LootSnapshot.Changed);
        }

        public List<LootBlock> Blocks(long id)
        {
            var grid = _grids[id];
            var blocks = _blocks;
            if (id == _hit.Grid && _pickedBlocks != null)
            {
                blocks = _pickedBlocks;
                _pickedBlocks = null;
            }
            else ListBlocks(grid, blocks);
            var result = new List<LootBlock>();
            foreach (var slim in blocks)
            {
                var fat = slim.FatBlock;
                if (!GameLootWorld.Candidate(fat)) continue;
                if (slim.CubeGrid != grid || fat.CubeGrid != grid || grid.GetCubeBlock(slim.Min) != slim)
                    throw new InvalidOperationException(LootSnapshot.Changed);
                result.Add(GameLootWorld.Describe(slim, id, slim.Min, fat));
            }
            result.Sort(GameLootWorld.ByMin.Instance);
            blocks.Clear();
            return result;
        }

        public void ReleaseListing() { _pickedBlocks = null; }

        public bool Lost
        {
            get
            {
                if (BlocksChanged || _stopped) return true;
                foreach (var group in _groups) if (!group.Current) return true;
                return false;
            }
        }

        public bool MatchesCandidate(LootBlock block) => Matches(_grids[block.Grid], block);

        internal static bool Matches(LootBlock hit)
        {
            return Matches(MyAPIGateway.Entities.GetEntityById(hit.Grid) as IMyCubeGrid, hit);
        }

        private static bool Matches(IMyCubeGrid grid, LootBlock hit)
        {
            if (grid == null || grid.Closed || grid.MarkedForClose || !grid.InScene) return false;
            var slim = grid.GetCubeBlock(hit.Min);
            if (slim == null || slim.CubeGrid != grid || slim.Min != hit.Min) return false;
            var fat = slim.FatBlock;
            if (!GameLootWorld.Candidate(fat) || fat.CubeGrid != grid || fat.EntityId != hit.Block) return false;
            var now = GameLootWorld.Describe(slim, grid.EntityId, slim.Min, fat);
            return now.Type == hit.Type && now.Subtype == hit.Subtype;
        }

        // A claim must be read afresh, including when ownership changes during the read.
        private void Ownership(IMyCubeGrid grid) { _claimsChanged = true; }

        public bool Current
        {
            get
            {
                if (_stopped || BlocksChanged || _hit == null) return false;
                var grid = _grids[_hit.Grid];
                if (grid.Closed || grid.MarkedForClose || !grid.InScene ||
                    MyAPIGateway.Entities.GetEntityById(_hit.Grid) != grid) return false;
                foreach (var group in _groups) if (!group.Verify()) return false;
                bool inventory;
                var now = DescribeHit(out inventory);
                return now != null && inventory == _inventory && now.Grid == _hit.Grid && now.Min == _hit.Min &&
                    now.Block == _hit.Block && now.Type == _hit.Type && now.Subtype == _hit.Subtype && !BlocksChanged;
            }
        }

        private void Changed(IMySlimBlock block) { BlocksChanged = true; }

        public void Stop()
        {
            if (_stopped) return;
            _stopped = true;
            foreach (var group in _groups) group.Stop();
            foreach (var grid in _grids.Values)
            {
                grid.OnBlockAdded -= Changed;
                grid.OnBlockRemoved -= Changed;
                grid.OnBlockOwnershipChanged -= Ownership;
            }
            _groups.Clear();
            _grids.Clear();
            _blocks.Clear();
            _selected = null;
            _pickedBlocks = null;
        }
    }
}
