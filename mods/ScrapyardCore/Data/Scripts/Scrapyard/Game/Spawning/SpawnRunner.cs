using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Game.Entities;
using Scrapyard.Engine;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Loot;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Settings;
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
        private readonly LootQueue _loot;

        /// <summary>Null when the settings turn it off.</summary>
        private readonly SiteClearing _clearing;

        private readonly List<Planning> _plans = new List<Planning>();
        private readonly List<Run> _runs = new List<Run>();
        private readonly List<Run> _ended = new List<Run>();
        private int _unloads;
        private readonly int _pieceTimeout;
        internal int PlanningCount => _plans.Count;
        internal int RunningCount => _runs.Count;
        internal long LastSamples, PeakSamples, LastBlocks, PeakBlocks;

        internal int SamplesPerTick { get; }
        internal int BlocksPerTick { get; }

        /// <summary>The tracker hears of every cluster the runner spawns. It is updated by whoever owns it, before the runner.</summary>
        /// <param name="loot">Is handed every job that ends in an update; null: none is.</param>
        public SpawnRunner(PieceFactory factory, ClusterTracker tracker, LootQueue loot = null, WorldSettings settings = null)
            : this(factory, factory, tracker, null, loot, settings)
        {
        }

        /// <summary>
        /// <paramref name="factory"/> is updated each tick; the jobs start their pieces
        /// through <paramref name="starts"/>, which may be one that wraps it.
        /// <paramref name="log"/> gets every line the runner writes, each whole and with the
        /// "Scrapyard: " prefix; the other constructor gives the game log, and so does null.
        /// A case gives one of its own, to see the errors it provokes without them failing
        /// the run. The factory's update writes through it too. A line the log throws for
        /// is lost, and the runner goes on as if it had been written.
        /// <paramref name="loot"/> is handed every job that ends in an update, whatever its
        /// state, right after the tracker heard of its end and before any callback; not the
        /// jobs cancelled at <see cref="Unload"/>. Null: none is.
        /// </summary>
        public SpawnRunner(PieceFactory factory, IPieceFactory starts, ClusterTracker tracker, Action<string> log, LootQueue loot = null, WorldSettings settings = null)
        {
            SamplesPerTick = settings?.SamplesPerTick ?? SpawnSettings.SamplesPerTick;
            BlocksPerTick = settings?.BlocksPerTick ?? SpawnSettings.BlocksPerTick;
            _pieceTimeout = settings?.PieceTimeoutTicks ?? SpawnSettings.PieceTimeoutTicks;
            _factory = factory;
            _starts = starts;
            _tracker = tracker;
            if (log == null)
                log = line => MyLog.Default.WriteLineAndConsole(line);
            _log = log;
            _loot = loot;
            if (settings == null || settings.ClearTrees)
                _clearing = new SiteClearing(Log);
        }

        /// <summary>
        /// Spawns a finished plan, its grids owned by this identity, as a cluster with an id
        /// of its own. <paramref name="done"/> is called once, on the game thread, in the
        /// update in which the job ends; never after <see cref="Unload"/>. It may be null.
        /// </summary>
        public SpawnJob Spawn(ClusterPlan plan, long owner, Action<SpawnJob> done)
        {
            long cluster = _tracker.Table.TakeId();

            // The job before the tracker hears of it: a plan that can't make one leaves no
            // cluster expected for ever.
            var job = new SpawnJob(plan, owner, _starts, cluster, _pieceTimeout);
            _tracker.Expect(cluster, plan);
            _runs.Add(new Run { Job = job, Plan = plan, Done = done });
            _clearing?.Watch(plan, job);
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
            string what = (rolled.Theme != null ? "the theme '" + rolled.Theme.Key + "'" : Name(rolled.Anchor.Pieces[0].Structure))
                + " with seed " + rolled.Seed.ToString(invariant) + " at " + site.X.ToString("G17", invariant) + " " + site.Y.ToString("G17", invariant) + " " + site.Z.ToString("G17", invariant);
            Log("Scrapyard: planning " + what);
            _plans.Add(new Planning { Job = new PlanJob(rolled, terrain, site), What = what, Owner = owner, Done = done });
        }

        // The plan jobs share the tick's terrain samples, the earliest given first, each
        // taking off what its step counted against them (PlanJob.StepCost): a spot that took
        // no sample costs 1 too. A job that is stepped tries one spot at least, so with
        // nothing left none is stepped.
        private void StepPlans(int workDone)
        {
            if (_plans.Count == 0)
                return;

            int budget = SamplesPerTick - workDone;
            var ended = new List<Planning>();
            for (int i = 0; i < _plans.Count && budget > 0;)
            {
                Planning planning = _plans[i];
                PlanState state;
                try
                {
                    state = planning.Job.Step(budget);
                }
                catch (Exception e)
                {
                    // The terrain is the game's. Whatever threw, the plan has ended as not
                    // planned, and the plans after it go on.
                    planning.Failure = "planning failed. Check the server log.";
                    state = PlanState.Rejected;
                    Log("Scrapyard: error: planning " + planning.What + " failed: " + e);
                }

                int charged = (int)Math.Min(int.MaxValue, Math.Max(planning.Job.StepCost, 1));
                budget -= charged;
                LastSamples += charged;
                PeakSamples = Math.Max(PeakSamples, LastSamples);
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

                End(planning);
            }
        }

        // A plan has ended: its job is made, or its callback told why not. Its callback is
        // called once, here or when its job ends, also when making the job throws; nothing
        // here throws, so the plans after it are ended all the same.
        private void End(Planning planning)
        {
            Action<ClusterPlan, SpawnJob, string> done = planning.Done;
            string reason;
            Exception error = null;
            if (planning.Failure == null && planning.Job.State == PlanState.Planned)
            {
                ClusterPlan plan = planning.Job.Plan;
                try
                {
                    // From here on the job calls back when it ends.
                    Spawn(plan, planning.Owner, done == null ? (Action<SpawnJob>)null : job => done(plan, job, null));
                    return;
                }
                catch (Exception e)
                {
                    error = e;
                    reason = "starting the job of the plan failed. Check the server log.";
                }
            }
            else
            {
                reason = planning.Failure ?? planning.Job.Rejection;
            }

            if (done != null)
                Call(() => done(null, null, reason), planning.What);
            if (error != null)
                Log("Scrapyard: error: ending the plan of " + planning.What + " failed: " + error);
            Log("Scrapyard: not planned: " + reason);
        }

        /// <summary>
        /// Once per tick. <paramref name="workDone"/> is the work of the tick's samples done
        /// before, by the director: the plans get what is left of
        /// <see cref="SamplesPerTick"/>, and none is stepped when nothing is
        /// left. The jobs are stepped all the same.
        /// </summary>
        public void Update(int workDone = 0)
        {
            LastBlocks = 0;
            LastSamples = workDone;
            PeakSamples = Math.Max(PeakSamples, LastSamples);
            StepPlans(workDone);
            _factory.Update(Log);

            // The jobs share the tick's blocks, the earliest given first.
            int budget = BlocksPerTick;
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
                    Exception again = null;
                    try
                    {
                        run.Job.Cancel("a step failed. Check the server log.");
                    }
                    catch (Exception cancel)
                    {
                        again = cancel;
                    }

                    state = SpawnState.Failed;
                    Log("Scrapyard: error: a step of " + Name(run) + " failed: " + e);
                    if (again != null)
                        Log("Scrapyard: error: cancelling " + Name(run) + " failed: " + again);
                }

                budget -= run.Job.StartedBlocks;
                LastBlocks += run.Job.StartedBlocks;
                PeakBlocks = Math.Max(PeakBlocks, LastBlocks);
                if (state == SpawnState.Running)
                {
                    i++;
                    continue;
                }

                _runs.RemoveAt(i);
                _ended.Add(run);

                // An end that throws costs neither the job's loot and failure lines nor the jobs after it.
                try
                {
                    Left(run.Job);
                }
                catch (Exception e)
                {
                    Log("Scrapyard: error: ending " + Name(run) + " failed: " + e);
                }

                // Before the callbacks, so that whoever is called back finds its loot due. The
                // queue passes over a cluster it does not take, and never throws.
                if (_loot != null)
                    _loot.Add(run.Job.Cluster, run.Plan, run.Job.Outcomes);

                // Whoever asked for the cluster, a piece that is missing from it is in the log.
                foreach (string failure in run.Job.Failures)
                    Log("Scrapyard: " + Name(run) + ": not spawned: " + failure);
            }

            // Before the physics step of this update, so that no piece meets a tree of ground
            // that was loaded since the last one.
            _clearing?.Update();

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
                Log("Scrapyard: error: the callback of " + what + " failed: " + e);
            }
        }

        // Every line goes through here: a log that throws loses the line and nothing else.
        private void Log(string line)
        {
            Calls.Log(_log, line);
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
                : plan.Pieces.Count > 0 ? Name(plan.Pieces[0].Structure)
                : "without pieces,";
            return "cluster " + run.Job.Cluster.ToString(CultureInfo.InvariantCulture) + ", " + what + " with seed " + plan.Seed.ToString(CultureInfo.InvariantCulture);
        }

        private static string Name(StructureDef structure)
        {
            return "the structure '" + structure.Key + "'" + structure.PoseText;
        }

        /// <summary>
        /// Cancels every job. No job's end is reported afterwards, and grids the game still
        /// delivers for a cancelled job are closed as they come. The tracker hears of the
        /// jobs' end; the session unloads its tracker first, so that it hears nothing. A job
        /// whose cancel throws is logged, and the others are cancelled all the same.
        /// </summary>
        /// <remarks>
        /// When a session ends, the game first waits for every task it has begun, the spawns
        /// and their completions among them, and unloads the mods after that (read,
        /// MySession.Unload). It saves in between only on a dedicated server set to save at
        /// a restart: that save has what the jobs had brought into the world by then. The
        /// save of single-player's save and exit was taken before the unload began, so what
        /// arrived while the game waited is not in it.
        /// </remarks>
        public void Unload()
        {
            _unloads++;
            _plans.Clear();
            foreach (Run run in _runs)
            {
                try
                {
                    run.Job.Cancel();
                }
                catch (Exception e)
                {
                    Log("Scrapyard: error: cancelling " + Name(run) + " at the unload failed: " + e);
                }

                try
                {
                    Left(run.Job);
                }
                catch (Exception e)
                {
                    Log("Scrapyard: error: ending " + Name(run) + " at the unload failed: " + e);
                }
            }

            _runs.Clear();
            _ended.Clear();
            _clearing?.Clear();
        }
    }
}
