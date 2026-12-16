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
                group.OnGridAdded += Added;
                group.OnGridRemoved += Changed;
                foreach (var grid in members)
                {
                    grid.OnMarkForClose += Closing;
                    grid.OnGridSplit += Split;
                    grid.OnGridMerge += Merged;
                }
            }
            catch { Stop(); throw; }
        }

        public bool Current => !_stopped;
        public SelectionLoss Cause { get; private set; }

        private void Lost(SelectionLoss cause)
        {
            if (_stopped) return;
            Cause = cause;
            Stop();
        }

        // Verify on server requests and on client binding updates. The server sweep uses event flags.
        public bool Verify()
        {
            if (_stopped) return false;
            foreach (var grid in _members)
            {
                IMyEntity found;
                if (grid.MarkedForClose || grid.Closed || !grid.InScene || !MyAPIGateway.Entities.TryGetEntityById(grid.EntityId, out found)
                    || found != grid || grid.GetGridGroup(GridLinkTypeEnum.Mechanical) != _group) return false;
            }
            return true;
        }

        public void Stop()
        {
            if (_stopped) return;
            _stopped = true;
            _group.OnReleased -= Released;
            _group.OnGridAdded -= Added;
            _group.OnGridRemoved -= Changed;
            _group = null;
            foreach (var grid in _members)
            {
                grid.OnMarkForClose -= Closing;
                grid.OnGridSplit -= Split;
                grid.OnGridMerge -= Merged;
            }
            _members.Clear();
        }

        private void Released(IMyGridGroupData group) { Lost(SelectionLoss.Membership); }
        public bool ExtraMember { get; private set; }
        private void Added(IMyGridGroupData group, IMyCubeGrid grid, IMyGridGroupData other)
        {
            ExtraMember = grid != null && !_members.Contains(grid);
            Lost(SelectionLoss.Membership);
        }

        private void Changed(IMyGridGroupData group, IMyCubeGrid grid, IMyGridGroupData other) { Lost(SelectionLoss.Membership); }
        private void Closing(IMyEntity entity) { Lost(SelectionLoss.Closed); }
        private void Split(IMyCubeGrid first, IMyCubeGrid second) { Lost(SelectionLoss.Split); }
        private void Merged(IMyCubeGrid first, IMyCubeGrid second) { Lost(SelectionLoss.Merged); }
    }
}
