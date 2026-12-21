using System.Collections.Generic;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using Scrapyard.Game.Loot;
using VRage.Game.ModAPI;
using VRageMath;

namespace Scrapyard.Game.Authoring
{
    // Never enumerate a grid on the client. Bind the aimed block and at most 48 marker identities.
    internal sealed class LootBinding : ILootBinding
    {
        private readonly LootPreview _view;
        private readonly Dictionary<long, IMyCubeGrid> _grids = new Dictionary<long, IMyCubeGrid>();
        private readonly List<ParentWatch> _watches = new List<ParentWatch>();
        private readonly IMySlimBlock[] _blocks;
        private bool _changed, _bound;
        private int _retry;

        internal LootBinding(LootPreview view)
        {
            _view = view;
            _blocks = new IMySlimBlock[view.Markers.Count + 1];
        }

        public bool Changed
        {
            get
            {
                if (_changed) return true;
                foreach (var watch in _watches) if (!watch.Current) return true;
                return false;
            }
        }

        private void Edited(IMySlimBlock block) { _changed = true; }

        private bool Include(long id)
        {
            if (_grids.ContainsKey(id)) return true;
            var grid = MyAPIGateway.Entities.GetEntityById(id) as IMyCubeGrid;
            if (grid == null || grid.Closed || grid.MarkedForClose || !grid.InScene) return false;
            var group = grid.GetGridGroup(GridLinkTypeEnum.Mechanical);
            if (group == null) return false;
            _watches.Add(new ParentWatch(group, new List<IMyCubeGrid> { grid }));
            _grids.Add(id, grid);
            grid.OnBlockAdded += Edited;
            grid.OnBlockRemoved += Edited;
            return true;
        }

        private bool Read(int index, long id, Vector3I min, long block, bool inventory, out Vector3D position)
        {
            position = Vector3D.Zero;
            if (!_bound && !Include(id)) return false;
            var grid = _grids[id];
            var slim = grid.GetCubeBlock(min);
            if (slim == null || slim.CubeGrid != grid || slim.Min != min || _bound && slim != _blocks[index])
                return false;
            var fat = slim.FatBlock;
            if ((fat == null ? 0 : fat.EntityId) != block || GameLootWorld.Candidate(fat) != inventory ||
                fat != null && (fat.CubeGrid != grid || fat.Closed || fat.MarkedForClose)) return false;
            if (index == 0 && !_bound)
            {
                var hit = GameLootWorld.Describe(slim, id, min, fat);
                if (hit.Type != _view.Hit.Type || hit.Subtype != _view.Hit.Subtype) return false;
            }
            _blocks[index] = slim;
            position = (grid.GridIntegerToWorld(min) + grid.GridIntegerToWorld(slim.Max)) * .5;
            return position.IsValid();
        }

        public bool Positions(Vector3D[] points)
        {
            if (Changed) return false;
            if (_retry > 0) { _retry--; return false; }
            bool valid = false;
            try
            {
                foreach (var watch in _watches) if (!watch.Verify()) return false;
                var hit = _view.Hit;
                Vector3D aimed;
                if (!Read(0, hit.Grid, hit.Min, hit.Block, _view.Inventory, out aimed)) return false;
                for (int i = 0; i < _view.Markers.Count; i++)
                {
                    var m = _view.Markers[i];
                    if (!Read(i + 1, m.Grid, m.Min, m.Block, true, out points[i])) return false;
                }
                valid = _bound = !Changed;
                return valid;
            }
            finally
            {
                if (!valid)
                {
                    if (_bound) _changed = true;
                    Release();
                    _retry = 29;
                }
            }
        }

        public void Stop()
        {
            _changed = true;
            Release();
        }

        private void Release()
        {
            foreach (var watch in _watches) watch.Stop();
            _watches.Clear();
            foreach (var grid in _grids.Values)
            {
                grid.OnBlockAdded -= Edited;
                grid.OnBlockRemoved -= Edited;
            }
            _grids.Clear();
            System.Array.Clear(_blocks, 0, _blocks.Length);
        }
    }
}
