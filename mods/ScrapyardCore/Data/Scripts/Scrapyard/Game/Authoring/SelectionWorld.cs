using System;
using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Game.Directing;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace Scrapyard.Game.Authoring
{
    internal sealed partial class SelectionWorld : ISelectionWorld
    {
        private readonly GameDirectorWorld _planets;
        private readonly SelectionAccess _access;
        private readonly List<IHitInfo> _physics = new List<IHitInfo>();
        private readonly List<BlockSelector> _named;

        // How many builders the snapshots have read, for the tests.
        internal int Builders { get; private set; }

        // The content whose removal rules a pick may have to apply. Without it no rule matches by name.
        internal SelectionWorld(SelectionAccess access, GameDirectorWorld planets, ContentRegistry content)
        {
            _named = BlockRemoval.Named(content);
            _access = access;
            _planets = planets;
        }

        public bool Allowed(SelectionOwner owner) => _access.Current(owner);

        public Vector3D Down(Vector3D point)
        {
            float interference;
            Vector3D g = MyAPIGateway.Physics.CalculateNaturalGravityAt(point, out interference);
            return g.IsValid() && g.LengthSquared() > 0.0001 ? Vector3D.Normalize(g) : Vector3D.Zero;
        }

        public PlanetGround GroundAt(Vector3D site)
        {
            var planet = _planets?.OnlyPlanet(site);
            if (planet == null || planet.Terrain == null ||
                !(Vector3D.Dot(-Down(site), planet.Terrain.UpAt(site)) > 0.99999)) return null;
            return planet;
        }

        public GroundMap Map(Vector3D parent, Vector3D child, long supportBody)
        {
            if (_planets == null) return null;
            var body = _planets.OnlyPlanet(parent);
            if (body == null || body != _planets.OnlyPlanet(child) || (supportBody != 0 && body.Id != supportBody)) return null;
            if (!(Vector3D.Dot(-Down(parent), body.Terrain.UpAt(parent)) > 0.99999)
                || !(Vector3D.Dot(-Down(child), body.Terrain.UpAt(child)) > 0.99999)) return null;
            Vector3D origin = body.Terrain.SurfaceAt(parent);
            if (!origin.IsValid() || (origin - body.Centre).LengthSquared() < 1) return null;
            return GroundMap.Current(origin, body.Terrain.UpAt(origin), body.Centre);
        }

        private static IMyCubeGrid GridOf(IMyEntity entity)
        {
            var block = entity as IMyCubeBlock;
            return block != null ? block.CubeGrid : entity?.GetTopMostParent() as IMyCubeGrid;
        }

        public void Cast(Vector3D start, Vector3D end, List<SurfaceHit> hits)
        {
            try { Cast(start, end, hits, null); }
            finally { _physics.Clear(); }
        }

        private void Cast(Vector3D start, Vector3D end, List<SurfaceHit> hits, IMyCharacter ignore)
        {
            MyAPIGateway.Physics.CastRay(start, end, _physics);
            foreach (var h in _physics)
            {
                if (hits.Count > SelectionRay.MaxHits) break;
                IMyEntity entity = h.HitEntity;
                var hit = new SurfaceHit { Fraction = h.Fraction, Point = h.Position, Normal = h.Normal };
                if (entity != null && !entity.Closed && !entity.MarkedForClose)
                {
                    var grid = GridOf(entity);
                    var voxel = entity as MyVoxelBase;
                    if (ignore != null && (entity == ignore || entity.GetTopMostParent() == ignore))
                        hit.Kind = SurfaceKind.Self;
                    else if (voxel != null)
                    {
                        hit.Kind = SurfaceKind.Terrain;
                        hit.Id = voxel.RootVoxel.EntityId;
                    }
                    else if (grid != null)
                    {
                        hit.Kind = SurfaceKind.Grid;
                        hit.Id = grid.EntityId;
                    }
                    else hit.Kind = SurfaceKind.Other;
                }
                hits.Add(hit);
            }
        }

        public MeasureError Pick(SelectionOwner owner, Vector3D start, Vector3D end, out LiveGroup group)
        {
            group = null;
            IHitInfo hit;
            IMyCubeGrid grid;
            var error = FirstHit(owner, start, end, out grid, out hit);
            return error ?? Snapshot(grid, hit, start, end, out group);
        }

        internal MeasureError FirstHit(SelectionOwner owner, Vector3D start, Vector3D end,
            out IMyCubeGrid grid, out IHitInfo hit)
        {
            grid = null;
            hit = null;
            if (!MyAPIGateway.Entities.IsInsideWorld(start)) return MeasureError.OutsideWorld;
            var hits = new List<SurfaceHit>();
            try
            {
                Cast(start, end, hits, (owner.Player as IMyPlayer)?.Character);
                int index;
                var error = SelectionRay.First(hits, start, end, out index);
                if (error != null) return error;
                hit = _physics[index];
                grid = GridOf(hit.HitEntity);
                return null;
            }
            finally { _physics.Clear(); }
        }

        public MeasureError Refresh(IParentWatch watch, long hit, out LiveGroup group)
        {
            group = null;
            IMyEntity entity;
            if (!((ParentWatch)watch).Verify() || !MyAPIGateway.Entities.TryGetEntityById(hit, out entity)) return MeasureError.GridGone;
            return Snapshot(entity as IMyCubeGrid, null, Vector3D.Zero, Vector3D.Zero, out group);
        }

        public IParentWatch Watch(LiveGroup group)
        {
            var grids = new List<IMyCubeGrid>();
            IMyGridGroupData link = null;
            foreach (var member in group.Grids)
            {
                IMyEntity entity;
                if (!MyAPIGateway.Entities.TryGetEntityById(member.Id, out entity)) return null;
                var grid = entity as IMyCubeGrid;
                if (grid == null) return null;
                var current = grid.GetGridGroup(GridLinkTypeEnum.Mechanical);
                if (current == null || (link != null && link != current)) return null;
                link = current;
                grids.Add(grid);
            }
            return new ParentWatch(link, grids);
        }
    }
}
