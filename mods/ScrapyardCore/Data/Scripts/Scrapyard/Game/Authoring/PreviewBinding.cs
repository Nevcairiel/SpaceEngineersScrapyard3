using System.Collections.Generic;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace Scrapyard.Game.Authoring
{
    // Independent of the selection watch. A replication gap only hides this client's view.
    internal sealed class PreviewBinding : IPreviewBinding
    {
        private readonly ParentWatch _watch;
        private readonly IMyCubeGrid _reference;
        private readonly List<IMyCubeGrid> _members;

        private PreviewBinding(IMyGridGroupData group, List<IMyCubeGrid> members, IMyCubeGrid reference)
        {
            _reference = reference;
            _members = members;
            _watch = new ParentWatch(group, members);
        }

        public static IPreviewBinding Bind(MeasureRole role, out bool changed)
        {
            changed = false;
            IMyEntity entity;
            if (!MyAPIGateway.Entities.TryGetEntityById(role.Reference, out entity)) return null;
            var grid = entity as IMyCubeGrid;
            if (grid == null || grid.Closed || grid.MarkedForClose || !grid.InScene) return null;
            var group = grid.GetGridGroup(GridLinkTypeEnum.Mechanical);
            if (group == null) return null;
            var members = new SelectionWorld.Members();
            group.GetGrids(members);
            foreach (var member in members)
            {
                if (member == null || member.Closed || member.MarkedForClose || !member.InScene) return null;
                if (!role.Drawing.Contains(member.EntityId)) { changed = true; return null; }
            }
            if (members.Count != role.Count || !members.Contains(grid)) return null;
            members.Sort((a, b) => a.EntityId.CompareTo(b.EntityId));
            for (int i = 0; i < members.Count; i++)
                if (members[i].EntityId != role.Drawing.Member(i)) return null;
            return new PreviewBinding(group, members, grid);
        }

        public bool Changed => _watch.ExtraMember || _watch.Cause == SelectionLoss.Split || _watch.Cause == SelectionLoss.Merged;
        public bool Verify() => _watch.Verify();
        public void Stop() => _watch.Stop();

        public bool TryWorld(out MatrixD world)
        {
            world = default(MatrixD);
            if (!_watch.Current) return false;
            foreach (var grid in _members)
                if (grid.MarkedForClose || grid.Closed || !grid.InScene) return false;
            world = _reference.WorldMatrix;
            return true;
        }
    }
}
