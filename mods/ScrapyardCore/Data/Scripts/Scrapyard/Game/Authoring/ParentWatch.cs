using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using VRage.Game.ModAPI;
using VRage.ModAPI;

namespace Scrapyard.Game.Authoring
{
    // One instance per selection. Group objects are pooled. Never keep one after release.
    internal sealed class ParentWatch : IParentWatch
    {
        private IMyGridGroupData _group;
        private readonly List<IMyCubeGrid> _members;
        private bool _stopped;

        public ParentWatch(IMyGridGroupData group, List<IMyCubeGrid> members)
        {
            _members = members;
            _group = group;
            try
            {
                group.OnReleased += Released;
                group.OnGridAdded += Changed;
                group.OnGridRemoved += Changed;
                foreach (var grid in members)
                {
                    grid.OnMarkForClose += Closing;
                    grid.OnGridSplit += Broken;
                    grid.OnGridMerge += Broken;
                }
            }
            catch { Stop(); throw; }
        }

        public bool Current => !_stopped;

        // Only on a request. The idle sweep needs only the event flag and owner.
        public bool Verify()
        {
            if (_stopped) return false;
            foreach (var grid in _members)
            {
                IMyEntity found;
                if (grid.MarkedForClose || grid.Closed || !MyAPIGateway.Entities.TryGetEntityById(grid.EntityId, out found)
                    || found != grid || grid.GetGridGroup(GridLinkTypeEnum.Mechanical) != _group) return false;
            }
            return true;
        }

        public void Stop()
        {
            if (_stopped) return;
            _stopped = true;
            _group.OnReleased -= Released;
            _group.OnGridAdded -= Changed;
            _group.OnGridRemoved -= Changed;
            _group = null;
            foreach (var grid in _members)
            {
                grid.OnMarkForClose -= Closing;
                grid.OnGridSplit -= Broken;
                grid.OnGridMerge -= Broken;
            }
            _members.Clear();
        }

        private void Released(IMyGridGroupData group) { Stop(); }
        private void Changed(IMyGridGroupData group, IMyCubeGrid grid, IMyGridGroupData other) { Stop(); }
        private void Closing(IMyEntity entity) { Stop(); }
        private void Broken(IMyCubeGrid first, IMyCubeGrid second) { Stop(); }
    }
}
