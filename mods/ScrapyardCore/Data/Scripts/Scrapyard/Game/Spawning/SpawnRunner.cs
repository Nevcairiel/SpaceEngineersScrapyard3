using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Game.Entities;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Tracking;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Game.Spawning
{
    /// <summary>Steps the session's plan jobs and spawn jobs each tick, within one tick's budget for all of each kind. Game thread only.</summary>
    public sealed class SpawnRunner
    {
        private struct Run
        {
            public SpawnJob Job;
            public ClusterPlan Plan;
            public Action<SpawnJob> Done;
        }

        private struct Planning
        {
            public PlanJob Job;

            /// <summary>"the theme 'x' with seed n at x y z", for the log.</summary>
            public string What;

            public long Owner;
            public Action<ClusterPlan, SpawnJob, string> Done;

            /// <summary>Why the plan ended unplanned when its job threw; null otherwise.</summary>
            public string Failure;
        }

        private readonly PieceFactory _factory;
        private readonly IPieceFactory _starts;
        private readonly ClusterTracker _tracker;
        private readonly Action<string> _log;
        private readonly List<Planning> _plans = new List<Planning>();
        private readonly List<Run> _runs = new List<Run>();
        private readonly List<Run> _ended = new List<Run>();
        private int _unloads;

        /// <summary>The tracker hears of every cluster the runner spawns. It is updated by whoever owns it, before the runner.</summary>
        public SpawnRunner(PieceFactory factory, ClusterTracker tracker)
            : this(factory, factory, tracker)
        {
        }

        /// <summary>
        /// <paramref name="factory"/> is updated each tick; the jobs start their pieces
        /// through <paramref name="starts"/>, which may be one that wraps it.
        /// </summary>
        public SpawnRunner(PieceFactory factory, IPieceFactory starts, ClusterTracker tracker)
            : this(factory, starts, tracker, line => MyLog.Default.WriteLineAndConsole(line))
        {
        }

        /// <summary>
        /// <paramref name="log"/> gets every line the runner writes, each whole and with the
        /// "Scrapyard: " prefix; the other constructors give the game log, and so does null.
        /// A case gives one of its own, to see the errors it provokes without them failing
        /// the run. The factory's update writes through it too.
        /// </summary>
        public SpawnRunner(PieceFactory factory, IPieceFactory starts, ClusterTracker tracker, Action<string> log)
        {
            _factory = factory;
            _starts = starts;
            _tracker = tracker;
            if (log == null)
                log = line => MyLog.Default.WriteLineAndConsole(line);
            _log = log;
        }

        /// <summary>
        /// Spawns a finished plan, its grids owned by this identity, as a cluster with an id
        /// of its own. <paramref name="done"/> is called once, on the game thread, in the
        /// update in which the job ends; never after <see cref="Unload"/>. It may be null.
        /// </summary>
        public SpawnJob Spawn(ClusterPlan plan, long owner, Action<SpawnJob> done)
        {
            long cluster = _tracker.Table.TakeId();
            _tracker.Expect(cluster, plan);
            var job = new SpawnJob(plan, owner, _starts, cluster);
            _runs.Add(new Run { Job = job, Plan = plan, Done = done });
            return job;
        }

        /// <summary>
        /// Plans the cluster at the site and spawns what was planned.
        /// <paramref name="done"/> is called once, on the game thread: with the plan and
        /// its job when the job has ended, or with neither and the reason when the
        /// cluster can't be there. Never after <see cref="Unload"/>.
        /// </summary>
        public void PlanAndSpawn(RolledCluster rolled, MyPlanet planet, Vector3D site, long owner, Action<ClusterPlan, SpawnJob, string> done)
        {
            PlanAndSpawn(rolled, new PlanetTerrain(planet), site, owner, done);
        }

        /// <summary>As the planet's overload, on any terrain.</summary>
        public void PlanAndSpawn(RolledCluster rolled, ITerrain terrain, Vector3D site, long owner, Action<ClusterPlan, SpawnJob, string> done)
        {
            // With these three the same cluster can be planned again.
            CultureInfo invariant = CultureInfo.InvariantCulture;
            string what = (rolled.Theme != null ? "the theme '" + rolled.Theme.Key + "'" : "the structure '" + rolled.Anchor.Pieces[0].Structure.Key + "'")
                + " with seed " + rolled.Seed.ToString(invariant) + " at " + site.X.ToString("G17", invariant) + " " + site.Y.ToString("G17", invariant) + " " + site.Z.ToString("G17", invariant);
            _log("Scrapyard: planning " + what);
            _plans.Add(new Planning { Job = new PlanJob(rolled, terrain, site), What = what, Owner = owner, Done = done });
        }

        // The plan jobs share the tick's terrain samples, the earliest given first. A job
        // that is stepped tries one spot at least, so with nothing left none is stepped.
        private void StepPlans()
        {
            if (_plans.Count == 0)
                return;

            int budget = SpawnSettings.SamplesPerTick;
            var ended = new List<Planning>();
            for (int i = 0; i < _plans.Count && budget > 0;)
            {
                Planning planning = _plans[i];
                int before = planning.Job.Samples;
                PlanState state;
                try
                {
                    state = planning.Job.Step(budget);
                }
                catch (Exception e)
                {
                    // The terrain is the game's. Whatever threw, the plan has ended as not
                    // planned, and the plans after it go on.
                    _log("Scrapyard: error: planning " + planning.What + " failed: " + e);
                    planning.Failure = "planning failed unexpectedly: " + e.GetType().Name + ": " + e.Message;
                    state = PlanState.Rejected;
                }

                budget -= Math.Max(planning.Job.Samples - before, 1);
                if (state == PlanState.Running)
                {
                    i++;
                    continue;
                }

                _plans.RemoveAt(i);
                ended.Add(planning);
            }

            int unloads = _unloads;
            foreach (Planning planning in ended)
            {
                if (unloads != _unloads)
                    return;

                Action<ClusterPlan, SpawnJob, string> done = planning.Done;
                if (planning.Failure == null && planning.Job.State == PlanState.Planned)
                {
                    ClusterPlan plan = planning.Job.Plan;
                    Spawn(plan, planning.Owner, done == null ? (Action<SpawnJob>)null : job => done(plan, job, null));
                }
                else
                {
                    string reason = planning.Failure ?? planning.Job.Rejection;
                    _log("Scrapyard: not planned: " + reason);
                    if (done != null)
                        Call(() => done(null, null, reason), planning.What);
                }
            }
        }

        /// <summary>Once per tick.</summary>
        public void Update()
        {
            StepPlans();
            _factory.Update(_log);

            // The jobs share the tick's blocks, the earliest given first.
            int budget = SpawnSettings.BlocksPerTick;
            for (int i = 0; i < _runs.Count;)
            {
                Run run = _runs[i];
                SpawnState state;
                try
                {
                    state = run.Job.Step(budget);
                }
                catch (Exception e)
                {
                    // A piece's start is the game's. The job is cancelled and leaves as any
                    // ended job does; what a step has seen in the world stays, and tracked.
                    _log("Scrapyard: error: a step of " + Name(run) + " failed: " + e);
                    try
                    {
                        run.Job.Cancel("a step failed unexpectedly: " + e.GetType().Name + ": " + e.Message);
                    }
                    catch (Exception cancel)
                    {
                        _log("Scrapyard: error: cancelling " + Name(run) + " failed: " + cancel);
                    }

                    state = SpawnState.Failed;
                }

                budget -= run.Job.StartedBlocks;
                if (state == SpawnState.Running)
                {
                    i++;
                    continue;
                }

                _runs.RemoveAt(i);
                _ended.Add(run);
                Left(run.Job);

                // Whoever asked for the cluster, a piece that is missing from it is in the log.
                foreach (string failure in run.Job.Failures)
                    _log("Scrapyard: " + Name(run) + ": not spawned: " + failure);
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
                    Call(() => run.Done(run.Job), Name(run));
            }
        }

        // Whoever was called back, a callback that throws is logged, and the others are still called.
        private void Call(Action callback, string what)
        {
            try
            {
                callback();
            }
            catch (Exception e)
            {
                _log("Scrapyard: error: the callback of " + what + " failed: " + e);
            }
        }

        // A job has left the runner. Its cluster is placed, or thrown away when no step saw
        // its anchor in the world: a cancel closes an anchor that arrived since the last step.
        private void Left(SpawnJob job)
        {
            _tracker.Ended(job.Cluster, job.Outcomes.Count > 0 && job.Outcomes[0] == PieceOutcome.Added);
        }

        // "cluster 7, the theme 'x' with seed n". A job may have a plan without pieces.
        private static string Name(Run run)
        {
            ClusterPlan plan = run.Plan;
            string what = plan.Theme != null ? "the theme '" + plan.Theme.Key + "'"
                : plan.Pieces.Count > 0 ? "the structure '" + plan.Pieces[0].Structure.Key + "'"
                : "without pieces,";
            return "cluster " + run.Job.Cluster.ToString(CultureInfo.InvariantCulture) + ", " + what + " with seed " + plan.Seed.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Cancels every job. No job's end is reported afterwards, and grids the game still
        /// delivers for a cancelled job are closed as they come. The tracker hears of the
        /// jobs' end; the session unloads its tracker first, so that it hears nothing.
        /// </summary>
        /// <remarks>
        /// When a session ends, the game first waits for every spawn it has begun and saves
        /// the world, and unloads the mods after that: what a job had brought into the world
        /// by then is in the save, as it is in any save made while a job runs.
        /// </remarks>
        public void Unload()
        {
            _unloads++;
            _plans.Clear();
            foreach (Run run in _runs)
            {
                run.Job.Cancel();
                Left(run.Job);
            }

            _runs.Clear();
            _ended.Clear();
        }
    }
}
