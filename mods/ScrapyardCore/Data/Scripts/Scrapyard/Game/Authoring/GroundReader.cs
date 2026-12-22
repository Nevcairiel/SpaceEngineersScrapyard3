using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace Scrapyard.Game.Authoring
{
    internal sealed partial class SelectionWorld
    {
        private static IMyEntity Present(long id)
        {
            IMyEntity e;
            return MyAPIGateway.Entities.TryGetEntityById(id, out e) && e.InScene && !e.Closed &&
                !e.MarkedForClose ? e : null;
        }

        public bool Exists(long id) => Present(id) is IMyCubeGrid;

        public IParentWatch Bind(LivePiece identity)
        {
            var reference = Present(identity.Reference) as IMyCubeGrid;
            var group = reference?.GetGridGroup(GridLinkTypeEnum.Mechanical);
            if (group == null) return null;
            var members = group.GetGrids(new Members());
            if (members.Count != identity.Count || !members.Contains(reference)) return null;
            members.Sort((a, b) => a.EntityId.CompareTo(b.EntityId));
            for (int i = 0; i < members.Count; i++)
                if (members[i].EntityId != identity.Member(i) || Present(identity.Member(i)) != members[i] ||
                    members[i].GetGridGroup(GridLinkTypeEnum.Mechanical) != group) return null;
            return new ParentWatch(group, members);
        }

        public bool Read(long id, Vector3I? wheel, out GroundBody body)
        {
            body = default(GroundBody);
            var grid = Present(id) as IMyCubeGrid;
            if (grid == null || grid.Physics == null || !grid.Physics.Enabled) return false;
            body.World = grid.WorldMatrix;
            body.Linear = grid.Physics.LinearVelocity;
            body.Angular = grid.Physics.AngularVelocity;
            if (!wheel.HasValue)
            {
                var extent = new Vector3(grid.GridSize * 0.5f);
                body.LocalBox = new BoundingBox(new Vector3(grid.Min) * grid.GridSize - extent,
                    new Vector3(grid.Max) * grid.GridSize + extent);
                return true;
            }
            var block = grid.GetCubeBlock(wheel.Value);
            if (block == null || !(block.FatBlock is IMyWheel) || block.Min != wheel.Value ||
                grid.Min != block.Min || grid.Max != block.Max) return false;
            float cell = grid.GridSize;
            var half = new Vector3(cell * 0.5f);
            body.Wheel = block.Min;
            body.Axis = Base6Directions.GetIntVector(block.Orientation.Up);
            body.Cells = new BoundingBox(new Vector3(block.Min) * cell - half, new Vector3(block.Max) * cell + half);
            return true;
        }

        public bool Support(SurfaceHit hit, out GroundBody body)
        {
            if (hit.Kind == SurfaceKind.Grid) return Read(hit.Id, null, out body);
            body = default(GroundBody);
            var voxel = Present(hit.Id) as MyVoxelBase;
            if (hit.Kind != SurfaceKind.Terrain || voxel == null) return false;
            body.World = voxel.WorldMatrix;
            return true;
        }
    }
}
