using System;
using System.Collections.Generic;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Game.Prefabs;
using VRage.Utils;

namespace Scrapyard.Game.Spawning
{
    /// <summary>Steps the session's spawn jobs each tick, within one tick's budget for all of them. Game thread only.</summary>
    public sealed class SpawnRunner
    {
        private struct Run
        {
            public SpawnJob Job;
            public ClusterPlan Plan;
            public Action<SpawnJob> Done;
        }

        private readonly PieceFactory _factory;
        private readonly List<Run> _runs = new List<Run>();
        private readonly List<Run> _ended = new List<Run>();
        private int _unloads;

        public SpawnRunner(PrefabLoader loader, PlaceholderPool placeholders)
        {
            _factory = new PieceFactory(loader, placeholders);
        }

        /// <summary>
        /// Spawns a finished plan, its grids owned by this identity. <paramref name="done"/>
        /// is called once, on the game thread, in the update in which the job ends; never
        /// after <see cref="Unload"/>. It may be null.
        /// </summary>
        public SpawnJob Spawn(ClusterPlan plan, long owner, Action<SpawnJob> done)
        {
            var job = new SpawnJob(plan, owner, _factory);
            _runs.Add(new Run { Job = job, Plan = plan, Done = done });
            return job;
        }

        /// <summary>Once per tick.</summary>
        public void Update()
        {
            _factory.Update();

            // The jobs share the tick's blocks, the earliest given first.
            int budget = SpawnSettings.BlocksPerTick;
            for (int i = 0; i < _runs.Count;)
            {
                Run run = _runs[i];
                SpawnState state = run.Job.Step(budget);
                budget -= run.Job.StartedBlocks;
                if (state == SpawnState.Running)
                {
                    i++;
                    continue;
                }

                _runs.RemoveAt(i);
                _ended.Add(run);

                // Whoever asked for the cluster, a piece that is missing from it is in the log.
                foreach (string failure in run.Job.Failures)
                    MyLog.Default.WriteLineAndConsole("Scrapyard: " + Name(run.Plan) + ": not spawned: " + failure);
            }

            // Afterwards, so that a callback may give the runner another plan.
            if (_ended.Count == 0)
                return;

            Run[] ended = _ended.ToArray();
            _ended.Clear();
            int unloads = _unloads;
            foreach (Run run in ended)
            {
                // One of the callbacks may have unloaded the runner.
                if (run.Done != null && unloads == _unloads)
                    run.Done(run.Job);
            }
        }

        private static string Name(ClusterPlan plan)
        {
            return plan.Theme == null ? "a cluster without a theme" : "the cluster '" + plan.Theme.Key + "' with seed " + plan.Seed;
        }

        /// <summary>
        /// Cancels every job. No job's end is reported afterwards, and grids the game still
        /// delivers for a cancelled job are closed as they come.
        /// </summary>
        /// <remarks>
        /// When a session ends, the game first waits for every spawn it has begun and saves
        /// the world, and unloads the mods after that: what a job had brought into the world
        /// by then is in the save, as it is in any save made while a job runs.
        /// </remarks>
        public void Unload()
        {
            _unloads++;
            foreach (Run run in _runs)
                run.Job.Cancel();
            _runs.Clear();
            _ended.Clear();
        }
    }
}
