using System.Collections.Generic;
using System.Globalization;
using Sandbox.Game.Entities;
using Scrapyard.Engine.Directing;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRageMath;

namespace Scrapyard.Game.Directing
{
    /// <summary>
    /// No cube grid's box within the clearance of the circle: a grid refuses when the nearest
    /// point of its world box to the candidate's centre is at most the candidate's radius and
    /// the clearance away. Every cube grid counts, whoever owns it, except one marked for
    /// close and one without physics (a projection, a preview; a real grid made without
    /// physics is passed over too). Game thread only.
    /// </summary>
    /// <remarks>
    /// One query of the game's pruning structure for the sphere of the radius and the
    /// clearance, which gives every top-most entity whose stored box the sphere touches: the
    /// planet, voxel maps, characters and floating objects among them, which do not count. The
    /// box is the whole grid's and lies along the axes of the world, so a long grid that lies
    /// across them keeps more ground free than it covers; it is cheap and the same every time. A grid closed in the
    /// tick is still given by the query in that tick, marked for close (run).
    /// </remarks>
    public sealed class GridsCheck : ISiteCheck
    {
        internal double MinGridClearance { get; }

        // Cleared before and after every query: nothing is kept from one call to the next.
        private readonly List<MyEntity> _found = new List<MyEntity>();

        public GridsCheck(double minGridClearance)
        {
            MinGridClearance = minGridClearance;
        }

        public string Name
        {
            get { return "grids"; }
        }

        public string Refuse(SiteCandidate candidate)
        {
            Vector3D centre = candidate.Centre;
            double reach = candidate.Radius + MinGridClearance;
            var sphere = new BoundingSphereD(centre, reach);
            _found.Clear();
            try
            {
                MyGamePruningStructure.GetAllTopMostEntitiesInSphere(ref sphere, _found, MyEntityQueryType.Both);
                foreach (MyEntity entity in _found)
                {
                    var grid = entity as IMyCubeGrid;
                    if (grid == null || grid.MarkedForClose || grid.Physics == null)
                        continue;

                    double distance = grid.WorldAABB.Distance(centre);
                    if (distance <= reach)
                    {
                        CultureInfo invariant = CultureInfo.InvariantCulture;
                        return "the grid " + grid.EntityId.ToString(invariant) + " ('" + grid.DisplayName + "') has its box " + distance.ToString("0", invariant) + " m from the centre, within the radius and "
                            + MinGridClearance.ToString("0", invariant) + " m";
                    }
                }

                return null;
            }
            finally
            {
                _found.Clear();
            }
        }
    }
}
