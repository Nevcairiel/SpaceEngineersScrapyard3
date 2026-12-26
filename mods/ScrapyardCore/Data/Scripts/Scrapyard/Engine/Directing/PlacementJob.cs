using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using VRageMath;

namespace Scrapyard.Engine.Directing
{
    public enum PlacementState
    {
        Running,
        Spawned,
        Failed,
    }

    /// <summary>What a placement job needs that is the same for every job of a director. The job reads it when it needs it and changes nothing of it but the reservations.</summary>
    public sealed class PlacementParts
    {
        public ContentRegistry Content;
        public DirectorSettings Settings;

        /// <summary>
        /// Asked in this order. The list must not change while a job runs: a job keeps its
        /// counts of refusals by the index of the check.
        /// </summary>
        public IList<ISiteCheck> Checks;

        public Reservations Reservations;
        public IFactions Factions;

        /// <summary>
        /// The spawn runner's Spawn: starts the plan's spawn job with its grids owned by the
        /// identity given; the callback comes once, when the spawn job has ended.
        /// </summary>
        public Func<ClusterPlan, long, Action<SpawnJob>, SpawnJob> Spawn;

        /// <summary>Gets every line whole, with the "Scrapyard: " prefix. Null: the lines are lost.</summary>
        public Action<string> Log;
        internal Func<bool> Trace;
    }

    /// <summary>
    /// One attempt to place a cluster for a player: the theme, the candidate sites, the plan,
    /// the check of the plan, and the spawn, over as many steps as it takes.
    /// <para>
    /// The first site where every piece of the cluster stands is taken. Where some find no
    /// room, the plan is kept and the job goes on, until it has compared as many plans as the
    /// settings allow or has no candidate left. It takes the one with the most pieces then.
    /// </para>
    /// <para>
    /// The theme and every candidate are drawn from one generator of the job's own, started
    /// from the seed, in a fixed order; the content is rolled from the seed itself. Nothing is
    /// decided from the budget, so the same seed, planet, start, heading, content and answers
    /// of the checks give the same theme, candidates and site however the work is stepped.
    /// </para>
    /// <para>
    /// <see cref="Step"/>, <see cref="Cancel"/> and the callback given to the spawn never
    /// throw: whatever throws in them fails a job that is running, with one error line in the
    /// log. What throws after the job has ended, as a spawn that threw after it had called
    /// back, is logged as one error line, and the outcome stands.
    /// </para>
    /// <para>
    /// The job may be cancelled from within anything it calls: a check, the terrain, the
    /// factions, the log, the spawn. After every such call it looks whether it still runs, and
    /// a job that has ended reserves, plans and spawns nothing more.
    /// </para>
    /// </summary>
    public sealed class PlacementJob
    {
        private enum Stage
        {
            New,
            Candidates,
            Spawning,
            Ended,
        }

        private readonly Vector3D _from;
        private readonly Vector3D _heading;
        private readonly PlanetGround _planet;
        private readonly PlacementParts _parts;
        private readonly Random _random;

        private Stage _stage;
        private RolledCluster _rolled;
        private long _founder;

        // The candidate being planned, its plan job dropped, never disposed, when it ends.
        private PlanJob _planJob;

        // The plan with the most pieces of all sites that had one, and how many had. Its site
        // is not reserved while the job looks at others.
        private ClusterPlan _best;
        private int _plans;

        // The candidates refused by each check, in the order of the checks, and by the ground.
        private int[] _refused = new int[0];
        private int _ground;

        // The work of the step under way, as Step returns it.
        private long _work;

        // A step is under way: a step from within it does nothing.
        private bool _stepping;

        // An exception is being handled: nothing from within it (its text, the log) can step,
        // cancel or end the job, which Unexpected ends itself.
        private bool _handling;

        /// <param name="id">The job's id; its reservation and the site checks know it by this.</param>
        /// <param name="player">The identity id of the player it is for.</param>
        /// <param name="from">Where the player is: the ring is around the point under them.</param>
        /// <param name="heading">The player's direction of travel. Only its part that is level at the player counts; with too little of that left, or one that is no finite number, there is none (see <see cref="CandidateRing.Centre"/>).</param>
        public PlacementJob(long id, long player, int seed, Vector3D from, Vector3D heading, PlanetGround planet, PlacementParts parts)
        {
            Id = id;
            Player = player;
            Seed = seed;
            _from = from;
            _heading = heading;
            _planet = planet;
            _parts = parts;
            _random = new Random(Seeds.Mix(~seed));
        }

        public long Id { get; private set; }

        /// <summary>The planet it was given.</summary>
        public PlanetGround Planet
        {
            get { return _planet; }
        }

        /// <summary>The identity id of the player it is for.</summary>
        public long Player { get; private set; }

        public int Seed { get; private set; }

        public PlacementState State { get; private set; }

        /// <summary>When Failed: why, in one line. Null otherwise.</summary>
        public string Failure { get; private set; }

        /// <summary>
        /// The failure is private: it holds an exception's message, which must not leave the
        /// server.
        /// </summary>
        public bool PrivateFailure { get; private set; }

        /// <summary>The failure for reports: a fixed sentence in place of a private one.</summary>
        public string ReportFailure => PrivateFailure ? "Spawn failed. Check the server log." : Failure;

        private bool Trace => _parts.Trace == null || _parts.Trace();

        /// <summary>The theme picked, whose content was rolled. Null until then, and for a job that found none.</summary>
        public ThemeDef Theme { get; private set; }

        /// <summary>The candidate sites drawn so far, refused, rejected or planned.</summary>
        public int Candidates { get; private set; }

        /// <summary>
        /// Every terrain sample taken so far: the candidates' ground points and the spots of
        /// their plans that ended. What <see cref="Step"/> returns is the work, which counts
        /// what took no sample too.
        /// </summary>
        public int Samples { get; private set; }

        /// <summary>Its spawn job runs: no step does anything, and it can't be cancelled.</summary>
        public bool Spawning
        {
            get { return _stage == Stage.Spawning && State == PlacementState.Running; }
        }

        /// <summary>The spawn job. Null until the spawn has given it.</summary>
        public SpawnJob Job { get; private set; }

        /// <summary>
        /// One tick's work. The first step picks the theme, rolls the content and finds the
        /// owner; every step then draws candidates and plans one. A step ends when the job has
        /// ended or spawns, when <see cref="DirectorSettings.CandidatesPerTick"/> candidates
        /// were refused in it, when its plan job is still running, or when the budget is
        /// spent; but it does one thing at least, a candidate or a plan's spot, whatever the
        /// budget; a budget below 0 is 0. The plan job is stepped one spot at a time, and the
        /// step stops after the spot in which the job was cancelled. Returns the work it did,
        /// as it counted it against the budget: 1 for each candidate drawn, its ground point,
        /// and the <see cref="PlanJob.Cost"/> of its plan job's spots, which counts a spot
        /// that took no sample as 1; at least 1 for a step that did any work, and 0 for a job
        /// that spawns or has ended, which a step does nothing to, and for a step called from
        /// within a step or while the job handles an exception. When the plan job throws, the
        /// spot it threw in is not counted: the plan job counts a spot only when it is done.
        /// </summary>
        public int Step(int sampleBudget)
        {
            if (State != PlacementState.Running || _stage == Stage.Spawning || _stepping || _handling)
                return 0;

            _work = 0;
            _stepping = true;
            try
            {
                if (_stage == Stage.New)
                {
                    _stage = Stage.Candidates;
                    Begin();
                }

                if (State == PlacementState.Running)
                    Work(Math.Max(sampleBudget, 0));
            }
            catch (Exception e)
            {
                Unexpected(e);
            }
            finally
            {
                _stepping = false;
            }

            return (int)Math.Min(int.MaxValue, Math.Max(_work, 1));
        }

        /// <summary>
        /// Ends a job that has not begun to spawn as Failed with this reason, its reservation
        /// released and its plan job dropped; a reason of null is "it was cancelled". Nothing
        /// happens to one that spawns or has ended.
        /// </summary>
        public void Cancel(string why)
        {
            if (State != PlacementState.Running || _stage == Stage.Spawning || _handling)
                return;

            End(PlacementState.Failed, why ?? "it was cancelled");
        }

        // The guards, the theme with its content, the owner and the bound against the ring.
        // The job has ended when one of them fails.
        private void Begin()
        {
            if (_planet == null)
            {
                End(PlacementState.Failed, "there is no planet");
                return;
            }

            if (!_planet.Centre.IsValid())
            {
                End(PlacementState.Failed, "the planet's centre is no finite number");
                return;
            }

            double radius = _planet.Radius;
            if (double.IsNaN(radius) || double.IsInfinity(radius))
            {
                End(PlacementState.Failed, "the planet's radius is no finite number");
                return;
            }

            if (radius <= 0)
            {
                End(PlacementState.Failed, "the planet's radius of " + Number(radius) + " m is not above 0");
                return;
            }

            if (!_from.IsValid())
            {
                End(PlacementState.Failed, "the player's position is no finite number");
                return;
            }

            // A theme whose content can't be rolled on the planet is passed over for another.
            // The themes are gathered once; each draw is the one ThemePick.From would make
            // without the themes passed over, so a seed gives the theme it always gave.
            var themes = new ThemeDraw(_parts.Content, _planet.Info);
            while (_rolled == null)
            {
                ThemeDef theme = themes.Next(_random);
                if (Over)
                    return;
                if (theme == null)
                {
                    End(PlacementState.Failed, "no theme for this planet (" + _planet.Info.Generator + ")");
                    return;
                }

                _rolled = ClusterRoll.Roll(_parts.Content, theme, _planet.Info, Seed);
                if (Over)
                    return;
                if (_rolled == null)
                    themes.Drop(theme);
                else
                    Theme = theme;
            }

            if (Trace) Log("Scrapyard: " + Who() + ": the theme '" + Theme.Key + "' with seed " + Seed.ToString(CultureInfo.InvariantCulture));
            if (Over)
                return;

            long? founder = _parts.Factions.FounderOf(Theme.Owner);
            if (Over)
                return;
            if (founder == null)
            {
                End(PlacementState.Failed, "the faction '" + Theme.Owner + "' that would own it does not exist in this world");
                return;
            }

            if (founder == 0)
            {
                End(PlacementState.Failed, "the faction '" + Theme.Owner + "' that would own it has no founder, so its grids would belong to nobody");
                return;
            }

            if (_parts.Factions.IsPlayer(founder.Value))
            {
                End(PlacementState.Failed, "the faction '" + Theme.Owner + "' that would own it has a player as its founder, so its grids would belong to that player");
                return;
            }

            _founder = founder.Value;

            DirectorSettings settings = _parts.Settings;
            double nearest = settings.MinSpawnDistance + _rolled.RadiusBound;
            if (nearest > settings.MaxSpawnDistance)
            {
                End(PlacementState.Failed, "the cluster's radius bound of " + Number(_rolled.RadiusBound) + " m and the MinSpawnDistance of " + Number(settings.MinSpawnDistance)
                    + " m make " + Number(nearest) + " m, more than the MaxSpawnDistance of " + Number(settings.MaxSpawnDistance) + " m");
                return;
            }

            _refused = new int[_parts.Checks.Count];
        }

        // Candidates and their plans, until the step's end.
        private void Work(int budget)
        {
            DirectorSettings settings = _parts.Settings;
            int refused = 0;
            bool worked = false;
            while (!Over)
            {
                if (_planJob == null)
                {
                    if (Candidates >= settings.MaxCandidatesPerJob)
                    {
                        if (_best != null)
                            Planned(_best);
                        else
                            End(PlacementState.Failed, NoSite());
                        return;
                    }

                    if (worked && (refused >= settings.CandidatesPerTick || _work >= budget))
                        return;

                    // A candidate costs 1, its ground point or a point that means nothing.
                    worked = true;
                    _work++;
                    if (!Candidate())
                    {
                        refused++;
                        continue;
                    }
                }

                // One spot at a time, at least one: each spot's work is counted as it ends, and
                // a job cancelled within a spot goes no further. The spots end where one
                // PlanJob.Step with the rest of the budget would end them, and cost what it
                // counts: a spot its samples and 1 at least. The call that only ends the plan,
                // after its last spot, is no spot and costs nothing. The next candidate goes
                // by the same count: spots without a sample are work too, and a step that
                // rejected plan after plan of them would otherwise go on far past its budget.
                worked = true;
                PlanJob planJob = _planJob;
                PlanState state;
                while (true)
                {
                    int samples = planJob.Samples;
                    state = planJob.Step(1);
                    Samples += planJob.Samples - samples;
                    _work += planJob.StepCost;
                    if (Over || state != PlanState.Running || _work >= budget)
                        break;
                }

                if (Over || state == PlanState.Running)
                    return;

                if (state == PlanState.Rejected)
                {
                    _planJob = null;
                    _parts.Reservations.Release(Id);
                    _ground++;
                    continue;
                }

                ClusterPlan plan = planJob.Plan;
                _planJob = null;
                Compare(plan);
                if (plan.Dropped.Count > 0 && _plans < settings.PlansPerJob)
                {
                    _parts.Reservations.Release(Id);
                    continue;
                }

                Planned(_best);
                return;
            }
        }

        // The content is rolled once, so all plans of a job want the same pieces. They are
        // compared by those that stand: what a dropped piece would have had around it was never
        // tried and is not among the dropped. Of equals the first stays.
        private void Compare(ClusterPlan plan)
        {
            _plans++;
            if (_best == null || plan.Pieces.Count > _best.Pieces.Count)
                _best = plan;
        }

        // Draws a candidate, takes it to the ground and asks the checks. One that passes is
        // reserved and gets its plan job. False: it was refused.
        private bool Candidate()
        {
            DirectorSettings settings = _parts.Settings;
            Candidates++;
            Vector3D point = CandidateRing.Centre(_from, _planet.Centre, _planet.Radius, _heading, settings.MinSpawnDistance + _rolled.RadiusBound,
                settings.MaxSpawnDistance, _random);

            // A point that means nothing is not given to the terrain.
            if (!point.IsValid())
            {
                _ground++;
                return false;
            }

            Samples++;
            Vector3D ground = _planet.Terrain.SurfaceAt(point);
            if (Over)
                return false;
            if (!ground.IsValid())
            {
                _ground++;
                return false;
            }

            if (Ask(ground, _rolled.RadiusBound, null) != null || Over)
                return false;

            _parts.Reservations.Reserve(Id, ground, _rolled.RadiusBound);
            _planJob = new PlanJob(_rolled, _planet.Terrain, ground);
            return true;
        }

        // Asks every check in order. Null: none refused, or the job has ended meanwhile. Else
        // the first that refused is counted, and its name and reason are given back as
        // "name: why".
        private string Ask(Vector3D centre, double radius, ClusterPlan plan)
        {
            var candidate = new SiteCandidate
            {
                Job = Id,
                Player = Player,
                Planet = _planet,
                Theme = Theme,
                Centre = centre,
                Radius = radius,
                Plan = plan,
            };

            IList<ISiteCheck> checks = _parts.Checks;
            for (int i = 0; i < checks.Count; i++)
            {
                ISiteCheck check = checks[i];
                string why = check.Refuse(candidate);
                if (Over)
                    return null;
                if (why == null)
                    continue;

                if (plan == null)
                {
                    if (i >= _refused.Length)
                        Array.Resize(ref _refused, checks.Count);
                    _refused[i]++;
                }

                return check.Name + ": " + why;
            }

            return null;
        }

        // The plan that is taken: the reservation is moved to it, the checks are asked again, and it
        // is spawned.
        private void Planned(ClusterPlan plan)
        {
            double extent = PlanExtent.Of(plan);
            _parts.Reservations.Reserve(Id, plan.Centre, extent);

            string refusal = Ask(plan.Centre, extent, plan);
            if (Over)
                return;
            if (refusal != null)
            {
                End(PlacementState.Failed, "the site was no longer free before the spawn: " + refusal);
                return;
            }

            // Spawning from here on: a cancel, or a step, from within the line or the spawn does
            // nothing, and the callback may come before Spawn has returned.
            _stage = Stage.Spawning;
            CultureInfo invariant = CultureInfo.InvariantCulture;
            if (Trace && Candidates > 1)
                Log("Scrapyard: " + Who() + ": earlier rejections: " + Rejections());
            if (Trace) Log("Scrapyard: " + Who() + ": spawning the theme '" + Theme.Key + "' with seed " + Seed.ToString(invariant) + " at " + plan.Site.X.ToString("G17", invariant) + " "
                + plan.Site.Y.ToString("G17", invariant) + " " + plan.Site.Z.ToString("G17", invariant));

            SpawnJob job = _parts.Spawn(plan, _founder, Done);
            if (State != PlacementState.Running)
                return;

            if (job == null)
            {
                End(PlacementState.Failed, "the spawn was not started: no spawn job was given");
                return;
            }

            Job = job;
        }

        // The spawn job has ended. A call that comes again, or after the job has ended,
        // changes nothing.
        private void Done(SpawnJob job)
        {
            try
            {
                if (State != PlacementState.Running || _stage != Stage.Spawning || _handling)
                    return;

                if (job != null)
                    Job = job;

                SpawnJob ended = Job;
                if (ended != null && ended.Outcomes.Count > 0 && ended.Outcomes[0] == PieceOutcome.Added)
                    End(PlacementState.Spawned, null);
                else if (ended != null && ended.Failures.Count > 0)
                {
                    End(PlacementState.Failed, ended.Failures[0]);
                }
                else
                    End(PlacementState.Failed, "the cluster's anchor did not come into the world");
            }
            catch (Exception e)
            {
                Unexpected(e);
            }
        }

        // "no site in 96 candidates: players 2, grids 5, the ground 89"
        private string NoSite()
        {
            return "no site in " + Candidates.ToString(CultureInfo.InvariantCulture) + " candidates: " + Rejections();
        }

        private string Rejections()
        {
            CultureInfo invariant = CultureInfo.InvariantCulture;
            var text = new StringBuilder();
            IList<ISiteCheck> checks = _parts.Checks;
            for (int i = 0; i < checks.Count; i++)
                text.Append(checks[i].Name).Append(' ').Append((i < _refused.Length ? _refused[i] : 0).ToString(invariant)).Append(", ");
            text.Append("the ground ").Append(_ground.ToString(invariant));
            if (_plans > 1)
                text.Append(", less complete ").Append((_plans - 1).ToString(invariant));
            return text.ToString();
        }

        // Whatever threw fails a running job, with one error line. After the end it is one
        // error line, and the outcome stands. Never throws, also for an exception whose text
        // throws.
        private void Unexpected(Exception e)
        {
            // Deaf meanwhile: the exception's text and the log can't change the outcome.
            _handling = true;
            try
            {
                string type = e.GetType().Name;
                string message;
                try
                {
                    message = type + ": " + e.Message;
                }
                catch (Exception)
                {
                    message = type;
                }

                // Ended before the line is written: whatever the log does finds a job that has ended.
                if (State == PlacementState.Running)
                {
                    PrivateFailure = true;
                    End(PlacementState.Failed, "failed unexpectedly: " + message);
                    Log("Scrapyard: error: " + Who() + " failed unexpectedly: " + Wording.TextOf(e));
                }
                else
                {
                    Log("Scrapyard: error: " + Who() + ": something threw after the job had ended as " + State + ", and that outcome stands: " + Wording.TextOf(e));
                }
            }
            finally
            {
                _handling = false;
            }
        }

        // The job has ended, also from within something it called.
        private bool Over
        {
            get { return State != PlacementState.Running; }
        }

        // The job's end, once: the outcome is set before anything is called out, then the
        // reservation is released and one line written. An end of a job that has ended does
        // nothing. Never throws.
        private void End(PlacementState state, string failure)
        {
            if (State != PlacementState.Running)
                return;

            State = state;
            Failure = state == PlacementState.Failed ? Wording.OneLine(failure) : null;
            _stage = Stage.Ended;
            _planJob = null;
            _best = null;

            try
            {
                _parts.Reservations.Release(Id);
            }
            catch (Exception e)
            {
                Log("Scrapyard: error: " + Who() + ": releasing its reservation failed: " + Wording.TextOf(e));
            }

            if (!Trace) return;
            if (state == PlacementState.Spawned)
                Log("Scrapyard: " + Who() + ": spawned as cluster " + (Job != null ? Job.Cluster.ToString(CultureInfo.InvariantCulture) : "?"));
            else
                Log("Scrapyard: " + Who() + ": failed: " + Failure);
        }

        // "director: job 3 for player 7"
        private string Who()
        {
            return "director: job " + Id.ToString(CultureInfo.InvariantCulture) + " for player " + Player.ToString(CultureInfo.InvariantCulture);
        }

        private static string Number(double value)
        {
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        // A log that is missing or throws loses the line and nothing else.
        private void Log(string line)
        {
            try
            {
                Action<string> log = _parts.Log;
                if (log != null)
                    log(line);
            }
            catch (Exception)
            {
            }
        }
    }
}
