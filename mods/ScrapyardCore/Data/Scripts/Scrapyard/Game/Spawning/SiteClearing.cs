using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Game.Entities;
using Sandbox.Game.WorldEnvironment;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using VRage.Game.Entity;
using VRageMath;

namespace Scrapyard.Game.Spawning
{
    /// <summary>
    /// Clears the trees where the pieces of a cluster arrive, by the rule of
    /// <see cref="ClearedGround"/>: a dynamic piece set on a tree is thrown and loses blocks.
    /// Only where the ground is loaded, as the server has no trees elsewhere. Game thread only.
    /// </summary>
    public sealed class SiteClearing
    {
        /// <summary>
        /// How long a cluster is watched after its job ended. A dynamic piece loads its own
        /// ground, which was there at most 13 updates after the piece when tried.
        /// </summary>
        private const int TicksAfterJob = 600;

        private readonly Action<string> _log;
        private readonly List<Site> _sites = new List<Site>();

        /// <param name="log">Gets whole lines with the "Scrapyard: " prefix. It must not throw.</param>
        public SiteClearing(Action<string> log)
        {
            _log = log;
        }

        /// <summary>
        /// Clears the places of the plan's pieces in every <see cref="Update"/> until some time
        /// after the job's end. Never throws. A cluster without a planet or a box is passed over.
        /// </summary>
        public void Watch(ClusterPlan plan, SpawnJob job)
        {
            try
            {
                BoundingBoxD? around = null;
                foreach (PlannedPiece piece in plan.Pieces)
                {
                    BoundingBoxD? box = ClearedGround.Around(piece);
                    if (box != null)
                        around = around == null ? box : BoundingBoxD.CreateMerged(around.Value, box.Value);
                }

                // Only then the game: the unit tests run without it.
                Site site = around == null ? null : Site.At(plan, job, around.Value);
                if (site != null)
                    _sites.Add(site);
            }
            catch (Exception e)
            {
                GiveUp(job, e);
            }
        }

        /// <summary>Once per tick, after the jobs were stepped. Never throws.</summary>
        public void Update()
        {
            for (int i = _sites.Count - 1; i >= 0; i--)
            {
                Site site = _sites[i];
                bool goesOn = false;
                try
                {
                    goesOn = site.Update(_log);
                }
                catch (Exception e)
                {
                    GiveUp(site.Job, e);
                }

                if (!goesOn)
                    _sites.RemoveAt(i);
            }
        }

        /// <summary>Watches no cluster any more.</summary>
        public void Clear()
        {
            _sites.Clear();
        }

        private void GiveUp(SpawnJob job, Exception e)
        {
            _log("Scrapyard: error: clearing trees for " + Name(job) + " failed and is given up: " + e);
        }

        private static string Name(SpawnJob job)
        {
            return "cluster " + job.Cluster.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>One watched cluster. All that names a type of the game is in here.</summary>
        private sealed class Site
        {
            public readonly SpawnJob Job;
            private readonly ClusterPlan _plan;
            private readonly MyPlanet _planet;
            private readonly List<MyEntity> _found = new List<MyEntity>();

            /// <summary>The ids of the sectors that were cleared.</summary>
            private readonly HashSet<long> _done = new HashSet<long>();

            private BoundingBoxD _around;
            private int _ticksAfterJob;

            private Site(ClusterPlan plan, SpawnJob job, MyPlanet planet, BoundingBoxD around)
            {
                Job = job;
                _plan = plan;
                _planet = planet;
                _around = around;
            }

            /// <summary>Null when no planet is there.</summary>
            public static Site At(ClusterPlan plan, SpawnJob job, BoundingBoxD around)
            {
                MyPlanet planet = MyGamePruningStructure.GetClosestPlanet(plan.Centre);
                return planet == null ? null : new Site(plan, job, planet, around);
            }

            /// <summary>Clears every sector that has become ready. False when the cluster needs no more watching.</summary>
            public bool Update(Action<string> log)
            {
                if (_planet.Closed || _planet.MarkedForClose)
                    return false;
                if (Job.State != SpawnState.Running && _ticksAfterJob++ > TicksAfterJob)
                    return false;

                _found.Clear();
                _planet.Hierarchy.QueryAABB(ref _around, _found);
                foreach (MyEntity entity in _found)
                {
                    // Only once it has its collision: before that the trunk is still made, and
                    // stays where its tree is gone.
                    var sector = entity as MyEnvironmentSector;
                    if (sector != null && !sector.IsClosed && sector.HasPhysics && sector.DataView != null && _done.Add(sector.SectorId))
                        Clear(sector, log);
                }

                return true;
            }

            private void Clear(MyEnvironmentSector sector, Action<string> log)
            {
                int trees = 0;
                var structures = new List<string>();
                MyEnvironmentDataView view = sector.DataView;
                for (int k = 0; k < view.LogicalSectors.Count; k++)
                {
                    MyLogicalEnvironmentSectorBase logical = view.LogicalSectors[k];
                    int first = view.SectorOffsets[k];
                    logical.IterateItems((int i, ref ItemInfo item) =>
                    {
                        // Without a model it is cleared or felled already.
                        if (item.ModelIndex < 0)
                            return;

                        PlannedPiece piece = PieceAt(logical.WorldPos + item.Position);

                        // Only trees. Bushes have no collision, and for clearing one the game would
                        // make the collision of the whole sector again. Wild crops are rare.
                        if (piece == null || sector.GetEnvironmentalItemDefinitionId(first + i) != "Tree")
                            return;

                        sector.EnableItem(first + i, false);
                        trees++;
                        if (!structures.Contains(piece.Structure.Key))
                            structures.Add(piece.Structure.Key);
                    });
                }

                if (trees > 0)
                    log("Scrapyard: " + Name(Job) + ": cleared " + trees.ToString(CultureInfo.InvariantCulture) + (trees == 1 ? " tree for " : " trees for ") + string.Join(", ", structures));
            }

            /// <summary>The first piece that a tree with its foot here is in the way of, or null.</summary>
            private PlannedPiece PieceAt(Vector3D foot)
            {
                if (_around.Contains(foot) == ContainmentType.Disjoint)
                    return null;

                foreach (PlannedPiece piece in _plan.Pieces)
                {
                    if (ClearedGround.Takes(piece, foot))
                        return piece;
                }

                return null;
            }
        }
    }
}
