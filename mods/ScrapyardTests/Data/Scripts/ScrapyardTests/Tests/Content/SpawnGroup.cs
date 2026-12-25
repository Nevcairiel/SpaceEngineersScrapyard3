using System.Collections.Generic;
using Sandbox.ModAPI;
using Scrapyard.Engine.Planning;
using Scrapyard.Game;
using VRage.Game.ModAPI;
using VRage.ModAPI;

namespace Scrapyard.Tests.Content
{
    /// <summary>Spawns several plans at once, leaves them alone for a while and measures what the pieces did.</summary>
    public sealed class SpawnGroup
    {
        /// <summary>The clusters a step has standing at once.</summary>
        public const int AtOnce = 16;

        private const int SettleTicks = 900;
        private const int MostTicksToSpawn = 6000;

        private readonly IList<ClusterPlan> _plans;
        private readonly long _founder;
        private readonly PieceWatch _watch;

        /// <param name="plans">They must not stand in the same place.</param>
        /// <param name="founder">Who the grids belong to.</param>
        /// <param name="before">The ids of the grids that are in the world already.</param>
        public SpawnGroup(IList<ClusterPlan> plans, long founder, HashSet<long> before)
        {
            _plans = plans;
            _founder = founder;
            _watch = new PieceWatch(plans, before);
        }

        /// <summary>What each piece did, once <see cref="Run"/> is through.</summary>
        public IList<PieceStanding> Stands { get; private set; }

        /// <summary>The pieces that did not come into the world, each with why.</summary>
        public List<string> Failures { get; } = new List<string>();

        /// <summary>The ticks until the last piece had come.</summary>
        public int SpawnTicks { get; private set; }

        /// <summary>The grids that came and are no piece's.</summary>
        public int Strangers
        {
            get { return _watch.Strangers; }
        }

        /// <summary>The ids of the grids in the world.</summary>
        public static HashSet<long> GridsNow()
        {
            var ids = new HashSet<long>();
            foreach (IMyEntity grid in Grids())
                ids.Add(grid.EntityId);
            return ids;
        }

        /// <summary>Closes every grid but these.</summary>
        public static void Sweep(HashSet<long> before)
        {
            foreach (IMyEntity entity in Grids())
            {
                if (!before.Contains(entity.EntityId) && !entity.MarkedForClose)
                    entity.Close();
            }
        }

        /// <summary>Gives null to be called again in the next tick, or what makes going on pointless.</summary>
        public IEnumerable<string> Run()
        {
            int running = _plans.Count;
            foreach (ClusterPlan plan in _plans)
                {
                ScrapyardSession.Spawns.Spawn(plan, _founder, job =>
                {
                    running--;
                    Failures.AddRange(job.Failures);
                });
            }

            while (running > 0)
            {
                if (SpawnTicks > MostTicksToSpawn)
                {
                    yield return running + " of its spawns have not ended after " + MostTicksToSpawn + " ticks";
                    yield break;
                }

                yield return null;
                _watch.Look(++SpawnTicks);
            }

            for (int i = 1; i <= SettleTicks; i++)
            {
                yield return null;
                _watch.Look(SpawnTicks + i);
            }

            Stands = _watch.Now();
        }

        private static HashSet<IMyEntity> Grids()
        {
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities, entity => entity is IMyCubeGrid);
            return entities;
        }
    }
}
