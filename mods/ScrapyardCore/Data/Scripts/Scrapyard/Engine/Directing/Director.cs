using System;
using System.Collections.Generic;
using System.Globalization;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using VRageMath;

namespace Scrapyard.Engine.Directing
{
    /// <summary>How often a theme was tried and spawned in this session.</summary>
    public sealed class ThemeCount
    {
        /// <summary>Jobs that had picked the theme when they ended, however they ended.</summary>
        public int Attempts;

        /// <summary>Those of them whose cluster's anchor came into the world.</summary>
        public int Spawned;
    }

    /// <summary>
    /// Places clusters around travelling players: looks at the players now and then, decides
    /// whose travel calls for an attempt, and runs a <see cref="PlacementJob"/> for each
    /// attempt (design §5.1). It keeps a <see cref="PlayerTravel"/> for every identity it has
    /// seen.
    /// <para>
    /// Its clock is the table's <see cref="ClusterTable.Now"/>, which it never ticks. Its
    /// master generator draws a chance roll where a roll decides and a seed for each job,
    /// nothing else, so the same history gives the same draws.
    /// </para>
    /// <para>
    /// A job has landed when its cluster's anchor is in the world, as the spawn job says: it
    /// has the anchor added, as every job that has spawned has. The table's record of the
    /// cluster alone is no landing: it can be opened and then dropped when the spawn ends
    /// before the anchor came. The landing consumes the attempt: it is applied to the player's
    /// record once, at the first jobs' part of an update or switching off that sees it, or
    /// when the job is taken out; the job stays in flight until it ends.
    /// </para>
    /// <para>
    /// A failed attempt, a full area or a job that ended Failed, makes the player wait
    /// <see cref="DirectorSettings.RetryDelayTicks"/>; a placement slot that is busy does not:
    /// the player waits for a slot (<see cref="PlayerTravel.WaitingSince"/>) and is looked at
    /// again at their next evaluation.
    /// </para>
    /// <para>
    /// The slots go to the players in turn. While a slot is free as an evaluation of a run would
    /// begin, the connected players who wait are due whatever their evaluation tick and go
    /// before all others: the one who waits longest first, of equal ones the one whose last
    /// job came first by its number (none yet first; jobs of one run begin at one tick), then
    /// the one seen first. Once no slot is free the run goes on with the players due by their
    /// evaluation tick, those who wait among them as anybody else; all count in
    /// <see cref="DirectorSettings.PlayersPerRun"/>. A wait ends at an evaluation of theirs
    /// that ends anywhere but at a busy slot (one that throws included), when the world does
    /// not list them in a run, and when the director is switched off.
    /// </para>
    /// <para>
    /// When a cluster of theirs lands, a player gets no new attempt for
    /// <see cref="DirectorSettings.SpawnCooldownTicks"/>, as the setting is then. Their travel
    /// is noted and counted meanwhile, and they do not wait for a slot.
    /// </para>
    /// <para>
    /// The area of a player is counted around the ground under them, and the travel point a
    /// landing sets lies on the job's planet: where the player is when they are there, alive,
    /// on that planet, or else the last place on it the director knows of them.
    /// </para>
    /// <para>
    /// The records live in memory, as long as the director: after a restart every player is
    /// new to it. A record is never removed, so every job's player has one.
    /// </para>
    /// <para>
    /// <see cref="Update"/>, <see cref="Enabled"/> and <see cref="Unload"/> never throw. What
    /// throws in the world, in one player's evaluation or in applying one job's landing or
    /// outcome is logged, and the rest goes on. Error lines are held back by the kind of place
    /// they come from (reading the players, evaluating a player, stepping a job, and so on),
    /// whatever ids they name: a line of a kind is written when none of that kind was written
    /// in the last <see cref="ErrorRepeatTicks"/> ticks, and at most one line in a call,
    /// counted from the outermost when one of these is called from within another (from the
    /// log, say); it says how many of its kind were held back before it. A log that is missing
    /// or throws loses its line and nothing else. <see cref="Request"/> alone lets out what the
    /// world or the terrain throws, for the one who asked.
    /// </para>
    /// <para>
    /// A call from within the director's own work, from the log, the world, the terrain, the
    /// master generator or a spawn, is taken as it comes: a job taken out meanwhile is not
    /// taken out again; after a switch off or an <see cref="Unload"/> from within, the
    /// evaluation under way ends at once, opening, delaying or drawing nothing more, no
    /// further player is evaluated and no job is made in that update; and after
    /// <see cref="Unload"/> a spawn asked for starts nothing. An <see cref="Update"/> from
    /// within one of the director's own calls does nothing; one from a spawn's callback that
    /// the spawn runner delivers outside of them is a call like any other.
    /// </para>
    /// </summary>
    public sealed class Director
    {
        /// <summary>Ticks after which an error line of a kind that was written is written again.</summary>
        public const long ErrorRepeatTicks = 3600;

        // A player due for an evaluation, by their place in the records.
        private struct Due
        {
            public int Index;
            public PlayerState State;
        }

        // What the director keeps with a job in flight.
        private sealed class Flight
        {
            public PlacementJob Job;

            // The ground under the player at the evaluation that started it, or their place
            // where that was no number: where it counts in an area while it has no site.
            public Vector3D AreaPoint;

            // The player's last place on the job's planet that the director knows.
            public Vector3D Kept;

            // Its landing was applied to the record.
            public bool Landed;

            // The director cancelled it itself: its end brings no retry delay.
            public bool Cancelled;

            // Set for a job that was asked for (Request): called once when it is taken out. Its
            // failure brings no retry delay either. Null for a job of the director's own.
            public Action<PlacementJob> Ended;
        }

        // The places an error line comes from. Lines are held back by kind, whatever ids they name.
        private enum Kind
        {
            Players,
            Evaluating,
            Stepping,
            Cancelling,
            Outcome,
            Answering,
            Landing,
            Finding,
            JobsPart,
            Run,
            SwitchingOff,
            Count,
        }

        private const string SwitchedOff = "the director was switched off";

        /// <summary>Why a command that needs the director does nothing in a session without one.</summary>
        public const string NotRunning = "the director is not running in this session";

        private readonly ClusterTable _table;
        private readonly IDirectorWorld _world;
        private readonly Func<ClusterPlan, long, Action<SpawnJob>, SpawnJob> _spawn;
        private readonly DirectorSettings _settings;
        private readonly Random _master;
        private readonly Action<string> _log;
        private readonly Reservations _reservations = new Reservations();
        private readonly PlacementParts _parts;

        private readonly List<PlayerTravel> _players = new List<PlayerTravel>();
        private readonly Dictionary<long, int> _byId = new Dictionary<long, int>();
        private readonly List<PlacementJob> _jobs = new List<PlacementJob>();
        private readonly Dictionary<PlacementJob, Flight> _flights = new Dictionary<PlacementJob, Flight>();
        private readonly Dictionary<string, ThemeCount> _themes = new Dictionary<string, ThemeCount>();

        // Kept between calls so that a run allocates nothing once they have grown.
        private readonly List<PlayerState> _states = new List<PlayerState>();
        private readonly List<PlayerState> _found = new List<PlayerState>();
        private readonly HashSet<long> _seen = new HashSet<long>();
        private readonly List<Due> _due = new List<Due>();

        private long _nextJob = 1;

        // The ground samples of the areas in the update under way.
        private long _areaSamples;

        private bool _enabled = true;
        private bool _unloaded;

        // An error line was written in the call under way: later ones are dropped.
        private bool _errorWritten;

        // Calls under way, one inside another: the one-line rule counts from the outermost.
        private int _depth;

        // For each kind of error: whether a line of it was written, the tick of the last one,
        // and the errors of it not written since.
        private readonly bool[] _kindWritten = new bool[(int)Kind.Count];
        private readonly long[] _kindWrittenAt = new long[(int)Kind.Count];
        private readonly int[] _kindHeld = new int[(int)Kind.Count];

        /// <summary>
        /// <see cref="DirectorSettings.MinPlayerDistance"/> and
        /// <see cref="DirectorSettings.MinGridClearance"/> are read here, into the director's own
        /// checks; a later change to them does not count. The other settings are read where
        /// they are used.
        /// </summary>
        /// <param name="gameChecks">Asked after the engine's own two (players, clusters), in this order. Null: none.</param>
        /// <param name="spawn">The spawn runner's Spawn. The director hands it a callback of its own, which reaches the job only until <see cref="Unload"/>.</param>
        /// <param name="master">Draws each job's seed and each chance roll.</param>
        /// <param name="log">Gets whole lines with the "Scrapyard: " prefix, the jobs' lines among them. Null: the lines are lost.</param>
        public Director(ContentRegistry content, ClusterTable table, IDirectorWorld world, IFactions factions, IList<ISiteCheck> gameChecks,
            Func<ClusterPlan, long, Action<SpawnJob>, SpawnJob> spawn, DirectorSettings settings, Random master, Action<string> log)
        {
            _table = table;
            _world = world;
            _spawn = spawn;
            _settings = settings;
            _master = master;
            _log = log;

            var checks = new List<ISiteCheck>
            {
                new PlayersCheck(world, settings.MinPlayerDistance),
                new ClustersCheck(table, _reservations, settings.MinGridClearance),
            };
            if (gameChecks != null)
                checks.AddRange(gameChecks);

            _parts = new PlacementParts
            {
                Content = content,
                Settings = settings,
                // Built once and never changed: a job counts its refusals by the check's index.
                Checks = checks,
                Reservations = _reservations,
                Factions = factions,
                Spawn = Spawn,
                Log = JobLog,
                Trace = () => TraceEnabled == null || TraceEnabled(),
            };
        }

        /// <summary>
        /// On when the director is made; the session sets it from Director.Enabled right
        /// after. Switching it off applies the landings that are due, then cancels
        /// every job that has not begun to spawn, without a retry delay and with the attempt
        /// left open, and applies the outcomes of the jobs that have ended at once; a job that
        /// spawns finishes through later updates. Every wait for a slot ends; the cooldowns
        /// stay. While it is off no player is looked at and no job starts. Setting the value it
        /// has does nothing, and so does any setting after <see cref="Unload"/>.
        /// </summary>
        public bool Enabled
        {
            get { return _enabled; }
            set
            {
                if (_unloaded || value == _enabled)
                    return;

                _enabled = value;
                if (value)
                    return;

                Enter();
                try
                {
                    SwitchOff();
                }
                finally
                {
                    Leave();
                }
            }
        }

        public DirectorSettings Settings
        {
            get { return _settings; }
        }

        /// <summary>A record for every identity seen, in the order they were first seen. The director's own list: read it, don't change it.</summary>
        public IList<PlayerTravel> Players
        {
            get { return _players; }
        }

        /// <summary>The jobs in flight, the earliest first, also those that have landed. The director's own list: read it, don't change it.</summary>
        public IList<PlacementJob> Jobs
        {
            get { return _jobs; }
        }

        /// <summary>The attempts and spawns of this session, by theme key.</summary>
        public IDictionary<string, ThemeCount> Themes
        {
            get { return _themes; }
        }

        /// <summary>
        /// Once per tick, after the table's tick. First the jobs, in every update, on or off,
        /// whatever the budget: each still running and not spawning is stepped with what the
        /// earlier steps left of the budget, while anything is left; then a landing that is due
        /// is applied; then a job that has ended is taken out and its outcome applied. Then,
        /// when on and the table's tick is a multiple of
        /// <see cref="DirectorSettings.RunIntervalTicks"/> (every tick for an interval below
        /// 1), a run: the players are read, each new one gets a record, and some of them are
        /// evaluated, which notes their travel. Returns the work the update did, which can be
        /// more than the budget: what the jobs' steps returned (<see cref="PlacementJob.Step"/>),
        /// and 1 for the ground sample of each area counted. 0 after <see cref="Unload"/>.
        /// Called from within one of the director's own calls it does nothing and returns 0.
        /// </summary>
        public int Update(int sampleBudget)
        {
            if (_unloaded || _depth > 0)
                return 0;

            Enter();
            long taken = 0;
            _areaSamples = 0;
            try
            {
                try
                {
                    taken = StepJobs(sampleBudget);
                }
                catch (Exception e)
                {
                    Error(Kind.JobsPart, "the jobs' part of the update failed", e);
                }

                try
                {
                    long interval = Math.Max(_settings.RunIntervalTicks, 1);
                    if (Going && _table.Now % interval == 0)
                        Run();
                }
                catch (Exception e)
                {
                    Error(Kind.Run, "the run failed", e);
                }
            }
            finally
            {
                Leave();
            }

            return (int)Math.Min(taken + _areaSamples, int.MaxValue);
        }

        /// <summary>
        /// Starts a job for a player drawn at random, whatever they travelled, however high they
        /// are, whatever they wait for and whether the director is on. Who could get one is who an evaluation
        /// takes (alive, on a planet the world knows, in no safe zone) and whose area has room:
        /// one whose area is full is passed over for another. The job is one like any other,
        /// stepped by <see cref="Update"/>, and its landing counts like any other. When it
        /// fails, the player's pauses and their attempt stay as they were.
        /// <para>
        /// Returns null when the job was made, or else why not, in words for the one who asked.
        /// It throws what the world or the terrain throws, with no job made.
        /// </para>
        /// </summary>
        /// <param name="random">Draws the player and the job's seed; the director's own generator is left alone.</param>
        /// <param name="ended">Called once when the job has ended and is out. Not after <see cref="Unload"/>.</param>
        public string Request(Random random, Action<PlacementJob> ended)
        {
            if (_unloaded)
                return NotRunning;
            if (_depth > 0 || _jobs.Count >= _settings.MaxSpawnsInFlight)
                return "a cluster is still being placed. Try again when it stands";

            Enter();
            try
            {
                var states = new List<PlayerState>();
                _world.Players(states);

                var seen = new HashSet<long>();
                var able = new List<PlayerState>();
                var planets = new List<PlanetGround>();
                Vector3D up;
                foreach (PlayerState state in states)
                {
                    PlanetGround planet;
                    if (!seen.Add(state.Id) || !Eligible(state, out planet) || !UpAt(planet, state.Position, out up))
                        continue;
                    able.Add(state);
                    planets.Add(planet);
                }

                if (_unloaded)
                    return NotRunning;
                if (able.Count == 0)
                    return "no player is alive on a planet and outside a safe zone";

                bool several = able.Count > 1;
                while (able.Count > 0)
                {
                    int index = random.Next(able.Count);
                    PlayerState state = able[index];
                    PlanetGround planet = planets[index];
                    able.RemoveAt(index);
                    planets.RemoveAt(index);

                    Vector3D areaPoint = AreaPoint(planet, state.Position);
                    if (_unloaded)
                        return NotRunning;
                    if (Area(areaPoint) >= _settings.MaxClustersPerArea)
                        continue;

                    PlayerTravel record = _players[IndexOf(state.Id)];
                    UpAt(planet, state.Position, out up);
                    Travel.Note(record, state.Planet, state.Position, up, _table.Now, _settings.TravelSeen, _settings.HeadingLifeTicks);
                    StartJob(record, state, planet, areaPoint, random.Next()).Ended = ended;
                    return null;
                }

                return (several ? "the area around every player is full: " : "the area is full: ") + Wording.Whole(_settings.MaxClustersPerArea)
                    + " clusters within " + _settings.AreaRadius.ToString("R", CultureInfo.InvariantCulture) + " m are the limit. Travel on to place more";
            }
            finally
            {
                Leave();
            }
        }

        /// <summary>
        /// Drops every job without cancelling it and writes no line, nor does any job afterwards;
        /// every wait for a slot ends; no callback of a spawn reaches a job afterwards and no
        /// landing is applied. The runner cancels its own spawn jobs at its unload.
        /// </summary>
        public void Unload()
        {
            if (_unloaded)
                return;

            _unloaded = true;
            _jobs.Clear();
            _flights.Clear();
            foreach (PlayerTravel record in _players)
                record.WaitingSince = 0;
        }

        // --- the jobs -------------------------------------------------------------------------

        // The passes over the jobs go by index, without a copy: one may come from within
        // another. A job taken out from within, by something a pass called, has no flight
        // left, and TryLand and TakeOut do nothing for it.
        private long StepJobs(int sampleBudget)
        {
            long taken = 0;
            for (int i = 0; i < _jobs.Count;)
            {
                PlacementJob job = _jobs[i];
                long left = sampleBudget - taken;
                if (job.State == PlacementState.Running && !job.Spawning && left > 0)
                {
                    try
                    {
                        taken += job.Step((int)left);
                    }
                    catch (Exception e)
                    {
                        Error(Kind.Stepping, "stepping job " + Wording.Whole(job.Id) + " failed", e);
                    }
                }

                TryLand(job);
                if (job.State != PlacementState.Running)
                    TakeOut(job);
                i = After(job);
            }

            return taken;
        }

        // Where a pass goes on after a job: at the first job made after it. The list is in the
        // order the jobs were made, by their ids, and a pass only takes jobs out of it, so this
        // leaves none out whatever was taken out from within, before the job, the job itself
        // or after it. A place counted from the job's own would skip one for each job before
        // it taken out meanwhile.
        private int After(PlacementJob job)
        {
            int next = 0;
            while (next < _jobs.Count && _jobs[next].Id <= job.Id)
                next++;
            return next;
        }

        private void SwitchOff()
        {
            foreach (PlayerTravel record in _players)
                record.WaitingSince = 0;

            try
            {
                for (int i = 0; i < _jobs.Count;)
                {
                    PlacementJob job = _jobs[i];
                    Flight flight;
                    _flights.TryGetValue(job, out flight);
                    TryLand(job);
                    if (job.State == PlacementState.Running && !job.Spawning)
                    {
                        if (flight != null)
                            flight.Cancelled = true;
                        try
                        {
                            job.Cancel(SwitchedOff);
                        }
                        catch (Exception e)
                        {
                            Error(Kind.Cancelling, "cancelling job " + Wording.Whole(job.Id) + " failed", e);
                        }
                    }

                    // One the cancel did not end is not the director's cancel.
                    if (job.State != PlacementState.Running)
                        TakeOut(job);
                    else if (flight != null)
                        flight.Cancelled = false;
                    i = After(job);
                }
            }
            catch (Exception e)
            {
                Error(Kind.SwitchingOff, "switching off failed", e);
            }
        }

        // Whether the director writes its debug trace: the session gives Logging.Debug. Null:
        // it writes it, and the log decides, as for its jobs' trace.
        internal Func<bool> TraceEnabled;

        // Writes the theme's counts of this session to the trace.
        private void TraceTheme(string key)
        {
            if (TraceEnabled != null && !TraceEnabled()) return;
            var count = Count(key);
            Log("Scrapyard: director: " + key + " session anchors " + count.Spawned + ", completed attempts " + count.Attempts);
        }

        /// <summary>The number of placement jobs made since the director was made.</summary>
        public long JobsStarted => _nextJob - 1;

        // Whether the job's cluster has landed and the director has not applied the landing
        // yet: the runner can add the anchor between two director updates.
        internal bool LandingPending(PlacementJob job)
        {
            Flight flight;
            return _flights.TryGetValue(job, out flight) && !flight.Landed && HasLanded(job);
        }

        // Whether the job's cluster has its anchor in the world. A job that spawned has it.
        private bool HasLanded(PlacementJob job)
        {
            SpawnJob spawnJob = job.Job;
            if (spawnJob == null)
                return false;
            IList<PieceOutcome> outcomes = spawnJob.Outcomes;
            return outcomes.Count > 0 && outcomes[0] == PieceOutcome.Added;
        }

        // Applies the job's landing once, when it has landed. Never throws.
        private void TryLand(PlacementJob job)
        {
            try
            {
                Flight flight;
                if (!_flights.TryGetValue(job, out flight) || flight.Landed || !HasLanded(job))
                    return;

                flight.Landed = true;
                Land(flight);
            }
            catch (Exception e)
            {
                Error(Kind.Landing, "applying the landing of job " + Wording.Whole(job.Id) + " for player " + Wording.Whole(job.Player) + " failed", e);
            }
        }

        // The attempt is consumed: the first attempt is used, the attempt closed, the cooldown
        // begins, and the travel point moves to where the player is on the job's planet, or else
        // to the last place on it the director knows of them. The theme counts the spawn. A job
        // that landed has its theme and its spawn job.
        private void Land(Flight flight)
        {
            PlacementJob job = flight.Job;
            Count(job.Theme.Key).Spawned++;
            TraceTheme(job.Theme.Key);

            PlayerTravel record = Record(job.Player);
            record.FirstUsed = true;
            record.Open = false;
            int cooldown = _settings.SpawnCooldownTicks;
            if (cooldown > 0)
                record.CooldownUntil = _table.Now + cooldown;
            record.SetOutcome("spawned the theme '" + job.Theme.Key + "' as cluster " + Wording.Whole(job.Job.Cluster), false);

            Vector3D point = flight.Kept;
            try
            {
                Vector3D here;
                if (Where(job.Player, job.Planet.Id, out here))
                    point = here;
            }
            catch (Exception e)
            {
                Error(Kind.Finding, "finding player " + Wording.Whole(job.Player) + " for the landing of job " + Wording.Whole(job.Id) + " failed", e);
            }

            record.Planet = job.Planet.Id;
            record.Point = point;
            record.HasPoint = true;
        }

        // Takes a job that has ended out of the list, after its landing when it has landed,
        // and applies its outcome to its player's record. The job is out whatever throws on the
        // way. A job that is out already changes nothing.
        private void TakeOut(PlacementJob job)
        {
            if (!_jobs.Contains(job))
                return;

            TryLand(job);

            _jobs.Remove(job);
            Flight flight;
            bool known = _flights.TryGetValue(job, out flight);
            bool landed = known && flight.Landed;
            bool delays = !known || !flight.Cancelled && flight.Ended == null;
            _flights.Remove(job);

            PlayerTravel record = Record(job.Player);
            try
            {
                if (job.Theme != null)
                {
                    Count(job.Theme.Key).Attempts++;
                    TraceTheme(job.Theme.Key);
                }

                // A landed attempt is used, however the job ended.
                if (!landed)
                {
                    if (delays)
                        record.RetryAt = _table.Now + _settings.RetryDelayTicks;
                    record.SetOutcome(job.Failure, job.PrivateFailure);
                }
            }
            catch (Exception e)
            {
                Error(Kind.Outcome, "applying the outcome of job " + Wording.Whole(job.Id) + " for player " + Wording.Whole(job.Player) + " failed", e);
            }

            if (!known || flight.Ended == null || _unloaded)
                return;
            try
            {
                flight.Ended(job);
            }
            catch (Exception e)
            {
                Error(Kind.Answering, "answering who asked for job " + Wording.Whole(job.Id) + " failed", e);
            }
        }

        // Where the player is now, when the world has them alive on the planet at a place that
        // is a number. Of an identity given twice the first counts.
        private bool Where(long player, long planet, out Vector3D point)
        {
            point = default(Vector3D);
            _found.Clear();
            try
            {
                _world.Players(_found);
                for (int i = 0; i < _found.Count; i++)
                {
                    PlayerState state = _found[i];
                    if (state.Id != player)
                        continue;
                    if (!state.Alive || state.Planet != planet || !state.Position.IsValid())
                        return false;
                    point = state.Position;
                    return true;
                }

                return false;
            }
            finally
            {
                _found.Clear();
            }
        }

        // A job's spawn, through the director. After Unload it starts nothing and gives no spawn
        // job, which fails the job that asked; its callback reaches the job only until Unload.
        private SpawnJob Spawn(ClusterPlan plan, long owner, Action<SpawnJob> done)
        {
            if (_unloaded)
                return null;

            Action<SpawnJob> forward = job =>
            {
                if (!_unloaded)
                    done(job);
            };
            return _spawn(plan, owner, forward);
        }

        // --- a run -----------------------------------------------------------------------------

        private void Run()
        {
            _states.Clear();
            _seen.Clear();
            _due.Clear();
            try
            {
                try
                {
                    _world.Players(_states);
                }
                catch (Exception e)
                {
                    Error(Kind.Players, "reading the players failed", e);
                    return;
                }

                // Those due by their evaluation tick, and those who wait, due while a slot is free.
                long now = _table.Now;
                for (int i = 0; i < _states.Count; i++)
                {
                    PlayerState state = _states[i];
                    if (!_seen.Add(state.Id))
                        continue;

                    int index = IndexOf(state.Id);
                    PlayerTravel record = _players[index];
                    if (record.EvaluateAt <= now || record.WaitingSince != 0)
                        _due.Add(new Due { Index = index, State = state });
                }

                // The wait of a player the world does not list ends.
                foreach (PlayerTravel record in _players)
                {
                    if (record.WaitingSince != 0 && !_seen.Contains(record.Id))
                        record.WaitingSince = 0;
                }

                int most = Math.Min(_due.Count, Math.Max(_settings.PlayersPerRun, 0));
                for (int i = 0; i < most; i++)
                {
                    // Switched off or unloaded meanwhile, from within.
                    if (!Going)
                        return;

                    // Whose turn it is depends on whether a slot is free now.
                    if (!Next(i, _jobs.Count < _settings.MaxSpawnsInFlight, now))
                        return;

                    PlayerTravel record = _players[_due[i].Index];
                    record.EvaluateAt = now + _settings.EvaluationIntervalTicks;
                    bool waits = false;
                    try
                    {
                        waits = Evaluate(record, _due[i].State);
                    }
                    catch (Exception e)
                    {
                        Error(Kind.Evaluating, "evaluating player " + Wording.Whole(record.Id) + " failed", e);
                    }

                    // One who waits already keeps their tick.
                    if (!waits)
                        record.WaitingSince = 0;
                    else if (record.WaitingSince == 0)
                        record.WaitingSince = Math.Max(now, 1);
                }
            }
            finally
            {
                _states.Clear();
                _due.Clear();
            }
        }

        // Brings the next player to evaluate, of those from index on, to that index; false: none
        // is due. While a slot is free those who wait come first: the longest waiting first, of
        // equal ones the one whose last job has the smaller number, then the one seen first. Else, or
        // when none waits, the one due by the smallest EvaluateAt, of equal ones the one seen
        // first.
        private bool Next(int index, bool free, long now)
        {
            int first = -1;
            for (int j = index; j < _due.Count; j++)
            {
                PlayerTravel record = _players[_due[j].Index];
                if (record.EvaluateAt > now && !(free && record.WaitingSince != 0))
                    continue;
                if (first < 0 || Before(_due[j], _due[first], free))
                    first = j;
            }

            if (first < 0)
                return false;
            Due swap = _due[index];
            _due[index] = _due[first];
            _due[first] = swap;
            return true;
        }

        private bool Before(Due a, Due b, bool free)
        {
            PlayerTravel ra = _players[a.Index], rb = _players[b.Index];
            if (free)
            {
                bool aw = ra.WaitingSince != 0, bw = rb.WaitingSince != 0;
                if (aw != bw)
                    return aw;
                if (aw && ra.WaitingSince != rb.WaitingSince)
                    return ra.WaitingSince < rb.WaitingSince;
                if (aw && ra.LastJob != rb.LastJob)
                    return ra.LastJob < rb.LastJob;
                if (aw)
                    return a.Index < b.Index;
            }

            long at = ra.EvaluateAt, bt = rb.EvaluateAt;
            return at < bt || at == bt && a.Index < b.Index;
        }

        // One player's evaluation (design §5.1), up to the first step that does not hold. True:
        // it ended at a busy slot. After each call out it ends when the director was switched
        // off or unloaded meanwhile.
        private bool Evaluate(PlayerTravel record, PlayerState state)
        {
            // 1. Alive, in a planet's gravity, not in a safe zone, on a planet the world knows.
            PlanetGround planet;
            if (!Eligible(state, out planet) || !Going)
                return false;

            // 2. Noted, with the planet's up at the player. A place where there is no up is
            // not noted: the heading would be wrong without a sign. A job of theirs on this
            // planet keeps the place.
            Vector3D up;
            if (!UpAt(planet, state.Position, out up))
                return false;
            long now = _table.Now;
            Travel.Note(record, state.Planet, state.Position, up, now, _settings.TravelSeen, _settings.HeadingLifeTicks);
            KeepPlace(state);

            // 3. No job of theirs in flight, and no retry or cooldown to wait for.
            if (HasJob(record.Id) || now < record.RetryAt || now < record.CooldownUntil)
                return false;

            // 4. An open attempt, or travel far enough.
            if (!record.Open && !Travel.FarEnough(record, state, planet, _settings.TravelDistanceTrigger))
                return false;

            // 5. Not too high above the ground. No failed attempt: no outcome and no delay. Its
            // sample, which the area uses too, is counted in what the update returns.
            _areaSamples++;
            Vector3D areaPoint = AreaPoint(planet, state.Position);
            double height;
            if (!Going || Travel.TooHigh(state.Position, areaPoint, planet.Centre, _settings.MaxPlayerAltitude, out height))
                return false;

            // 6. The area.
            int clusters = Area(areaPoint);
            if (clusters >= _settings.MaxClustersPerArea)
            {
                Failed(record, "the area is full (" + Wording.Whole(clusters) + " of " + Wording.Whole(_settings.MaxClustersPerArea) + ")");
                return false;
            }

            // 7. The placements in flight. A busy slot is no failed attempt: no retry delay; the
            // player waits for a slot and is looked at again at their next evaluation, or at the
            // first run that begins with a slot free.
            if (_jobs.Count >= _settings.MaxSpawnsInFlight)
            {
                record.SetOutcome("another placement is in flight", false);
                return true;
            }

            // 8. The chance, unless the attempt is open or it is the player's first.
            if (!record.Open)
            {
                // A used first attempt came with a landing, which gave the record its point.
                if (record.FirstUsed && !(_master.NextDouble() < _settings.SpawnChancePerTrigger))
                {
                    record.Point = state.Position;
                    record.Planet = state.Planet;
                    record.SetOutcome("the chance said no", false);
                    return false;
                }

                record.Open = true;
            }

            // 9. The job, stepped from the next update on; none when the director was switched
            // off or unloaded meanwhile, from within.
            if (!Going)
                return false;
            StartJob(record, state, planet, areaPoint, _master.Next());
            return false;
        }

        // The player can get a cluster where they are: alive, in a planet's gravity, not in a
        // safe zone, on a planet the world knows.
        private bool Eligible(PlayerState state, out PlanetGround planet)
        {
            planet = null;
            if (!state.Alive || state.Planet == 0 || state.InSafeZone)
                return false;
            planet = _world.Planet(state.Planet);
            return planet != null;
        }

        // The planet's up at a place. False: there is none, as at its centre.
        private static bool UpAt(PlanetGround planet, Vector3D position, out Vector3D up)
        {
            up = Vector3D.Normalize(position - planet.Centre);
            return up.IsValid() && Math.Abs(up.LengthSquared() - 1) <= 1e-6;
        }

        // Where a player's area is counted around: the ground under them, so that one who flies
        // high is counted where they would be on foot, or their place where that is no number.
        private static Vector3D AreaPoint(PlanetGround planet, Vector3D position)
        {
            Vector3D ground = planet.Terrain.SurfaceAt(position);
            return ground.IsValid() ? ground : position;
        }

        // A job for the player where they are, stepped from the next update on.
        private Flight StartJob(PlayerTravel record, PlayerState state, PlanetGround planet, Vector3D areaPoint, int seed)
        {
            var job = new PlacementJob(_nextJob++, state.Id, seed, state.Position, record.Heading, planet, _parts);
            record.LastJob = job.Id;
            var flight = new Flight { Job = job, AreaPoint = areaPoint, Kept = state.Position };
            _jobs.Add(job);
            _flights[job] = flight;
            return flight;
        }

        // The player's place, noted on a planet, is kept by each job of theirs on that planet.
        private void KeepPlace(PlayerState state)
        {
            foreach (PlacementJob job in _jobs)
            {
                Flight flight;
                if (job.Player == state.Id && job.Planet.Id == state.Planet && _flights.TryGetValue(job, out flight))
                    flight.Kept = state.Position;
            }
        }

        // The clusters within the area's radius of a player's area point: the table's, and
        // those of the jobs in flight that the table does not have yet. A job with a site
        // counts by its site, one without by the area point of the evaluation that started it.
        private int Area(Vector3D point)
        {
            double radius = _settings.AreaRadius;
            double limit = radius * radius;
            int count = _table.CountNear(point, radius);
            IList<Reservation> reserved = _reservations.All;
            foreach (PlacementJob job in _jobs)
            {
                SpawnJob spawnJob = job.Job;
                if (spawnJob != null && _table.Cluster(spawnJob.Cluster) != null)
                    continue;

                bool found = false;
                for (int i = 0; i < reserved.Count; i++)
                {
                    if (reserved[i].Job != job.Id)
                        continue;

                    found = true;
                    if (Vector3D.DistanceSquared(reserved[i].Centre, point) <= limit)
                        count++;
                    break;
                }

                if (found)
                    continue;

                Flight flight;
                if (!_flights.TryGetValue(job, out flight) || Vector3D.DistanceSquared(flight.AreaPoint, point) <= limit)
                    count++;
            }

            return count;
        }

        // An attempt that failed for now: the player waits the retry delay; the travel point
        // and an open attempt stay.
        private void Failed(PlayerTravel record, string why)
        {
            record.RetryAt = _table.Now + _settings.RetryDelayTicks;
            record.SetOutcome(why, false);
        }

        // --- the records ---------------------------------------------------------------------

        // The player's record, made when they are new.
        private int IndexOf(long id)
        {
            int index;
            if (_byId.TryGetValue(id, out index))
                return index;

            index = _players.Count;
            _players.Add(new PlayerTravel { Id = id });
            _byId[id] = index;
            return index;
        }

        // A record is never removed, so a job's player has one.
        private PlayerTravel Record(long id)
        {
            return _players[_byId[id]];
        }

        // A job of the player's is in flight, found by their id.
        private bool HasJob(long player)
        {
            foreach (PlacementJob job in _jobs)
            {
                if (job.Player == player)
                    return true;
            }
            return false;
        }

        private ThemeCount Count(string key)
        {
            ThemeCount count;
            if (!_themes.TryGetValue(key, out count))
                _themes[key] = count = new ThemeCount();
            return count;
        }

        // On and not unloaded: players are evaluated and jobs made.
        private bool Going
        {
            get { return _enabled && !_unloaded; }
        }

        // --- lines -----------------------------------------------------------------------------

        // A call begins: the outermost one starts with no error line written.
        private void Enter()
        {
            if (_depth == 0)
                _errorWritten = false;
            _depth++;
        }

        private void Leave()
        {
            _depth--;
        }

        // "Scrapyard: error: director: <what>: <the exception>". Not written when a line was
        // written in this call already, nor when a line of the same kind was written less than
        // ErrorRepeatTicks ago; such errors are counted for their kind, and the kind's next line
        // says how many of it were held back.
        private void Error(Kind kind, string what, Exception e)
        {
            int k = (int)kind;
            long now = _table.Now;
            if (_errorWritten || _kindWritten[k] && now - _kindWrittenAt[k] < ErrorRepeatTicks)
            {
                _kindHeld[k]++;
                return;
            }

            int heldBack = _kindHeld[k];
            string held = heldBack > 0 ? " (" + Wording.Whole(heldBack) + " more of this kind held back since its last line)" : "";
            _errorWritten = true;
            _kindWritten[k] = true;
            _kindWrittenAt[k] = now;
            _kindHeld[k] = 0;
            Log("Scrapyard: error: director: " + what + held + ": " + Wording.TextOf(e));
        }

        // The jobs' lines: nothing after Unload.
        private void JobLog(string line)
        {
            if (!_unloaded)
                Log(line);
        }

        // A log that is missing or throws loses the line and nothing else.
        private void Log(string line)
        {
            Calls.Log(_log, line);
        }
    }
}
