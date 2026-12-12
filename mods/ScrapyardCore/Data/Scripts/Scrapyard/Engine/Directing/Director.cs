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
    /// before the anchor came. The landing consumes the attempt (design §8): it is applied to
    /// the player's record once, at the first jobs' part of an update, <see cref="Text"/> or
    /// switching off that sees it, or when the job is taken out; the job stays in flight until
    /// it ends. So a world saved while the other pieces still come holds the attempt as used.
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
    /// not list them in a run, when the director is switched off, and at <see cref="Load"/>.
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
    /// <see cref="Update"/>, <see cref="Enabled"/>, <see cref="Load"/>, <see cref="Text"/> and
    /// <see cref="Unload"/> never throw. What throws in the world, in one player's evaluation
    /// or in applying one job's landing or outcome is logged, and the rest goes on. Error lines
    /// are held back by the kind of place they come from (reading the players, evaluating a
    /// player, stepping a job, and so on), whatever ids they name: a line of a kind is written
    /// when none of that kind was written in the last <see cref="ErrorRepeatTicks"/> ticks, and
    /// at most one line in a call, counted from the outermost when one of these is called from
    /// within another (from the log, say); it says how many of its kind were held back before
    /// it. A log that is missing or throws loses its line and nothing else.
    /// </para>
    /// <para>
    /// A call from within the director's own work, from the log, the world, the terrain, the
    /// master generator or a spawn, is taken as it comes: a job taken out meanwhile is not
    /// taken out again; after a switch off, a <see cref="Load"/> or an <see cref="Unload"/>
    /// from within, the evaluation under way ends at once, opening, delaying or drawing nothing
    /// more, no further player is evaluated and no job is made in that update; and after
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
        }

        // The places an error line comes from. Lines are held back by kind, whatever ids they name.
        private enum Kind
        {
            Players,
            Evaluating,
            Stepping,
            Cancelling,
            Outcome,
            Landing,
            Finding,
            JobsPart,
            Run,
            SwitchingOff,
            Loading,
            TextLandings,
            Count,
        }

        private const string SwitchedOff = "the director was switched off";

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

        // Loads so far: an evaluation during which it changed has a record that was replaced.
        private int _loads;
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
            };
        }

        /// <summary>
        /// On at the start. Switching it off applies the landings that are due, then cancels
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
        /// The saved records become the director's, in their order, replacing those it had.
        /// Before the first update, or later while no job is in flight. With a job in flight it
        /// goes on: its landing and outcome go to the record that stands for its player then,
        /// and to none when there is none, and the player gets no other job while it runs. Of
        /// two records with one identity id the first is kept; null records are left out, and a
        /// null list is none. What is not saved starts anew, in a record used before too: no
        /// evaluation, retry, cooldown or slot is waited for, the player was not noted, no job
        /// was made and no attempt has ended. An evaluation under way when it is called from
        /// within ends without a job. Does nothing after <see cref="Unload"/>.
        /// </summary>
        public void Load(IList<PlayerTravel> saved)
        {
            if (_unloaded)
                return;

            Enter();
            try
            {
                _loads++;
                _players.Clear();
                _byId.Clear();
                if (saved == null)
                    return;

                foreach (PlayerTravel record in saved)
                {
                    if (record == null || _byId.ContainsKey(record.Id))
                        continue;

                    StartAnew(record);
                    _byId[record.Id] = _players.Count;
                    _players.Add(record);
                }
            }
            catch (Exception e)
            {
                Error(Kind.Loading, "loading the travel records failed", e);
            }
            finally
            {
                Leave();
            }
        }

        /// <summary>
        /// The records as <see cref="TravelText.Write"/> writes them; never an identity id
        /// twice. The landings that are due are applied first, so that a save holds every
        /// attempt whose anchor is in the world as used; when that throws, the records are
        /// written as they are, with one error line. After <see cref="Unload"/> only the
        /// records are written.
        /// </summary>
        public string Text()
        {
            // After Unload there is no job, and nothing to land.
            Enter();
            try
            {
                LandAll();
            }
            catch (Exception e)
            {
                Error(Kind.TextLandings, "applying the landings before the text failed", e);
            }
            finally
            {
                Leave();
            }

            return TravelText.Write(_players);
        }

        /// <summary>
        /// Drops every job without cancelling it and writes no line, nor does any job afterwards;
        /// every wait for a slot ends; no callback of a spawn reaches a job afterwards, no landing is applied, and nothing but <see cref="Text"/>,
        /// which writes the records as they are, does anything. The runner cancels its own
        /// spawn jobs at its unload.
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
                        Error(Kind.Stepping, "stepping job " + Whole(job.Id) + " failed", e);
                    }
                }

                TryLand(job);
                if (job.State != PlacementState.Running)
                    TakeOut(job);
                i = After(job);
            }

            return taken;
        }

        // The landings that are due, of every job in flight.
        private void LandAll()
        {
            for (int i = 0; i < _jobs.Count;)
            {
                PlacementJob job = _jobs[i];
                TryLand(job);
                i = After(job);
            }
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
                            Error(Kind.Cancelling, "cancelling job " + Whole(job.Id) + " failed", e);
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
                Error(Kind.Landing, "applying the landing of job " + Whole(job.Id) + " for player " + Whole(job.Player) + " failed", e);
            }
        }

        // The attempt is consumed: the first attempt is used, the attempt closed, the cooldown
        // begins, and the travel point moves to where the player is on the job's planet, or else
        // to the last place on it the director knows of them. The theme counts the spawn; a
        // player without a record changes nothing else. A job that landed has its theme and
        // its spawn job.
        private void Land(Flight flight)
        {
            PlacementJob job = flight.Job;
            Count(job.Theme.Key).Spawned++;

            PlayerTravel record = Record(job.Player);
            if (record == null)
                return;

            record.FirstUsed = true;
            record.Open = false;
            int cooldown = _settings.SpawnCooldownTicks;
            if (cooldown > 0)
                record.CooldownUntil = _table.Now + cooldown;
            record.Outcome = "spawned the theme '" + job.Theme.Key + "' as cluster " + Whole(job.Job.Cluster);

            Vector3D point = flight.Kept;
            try
            {
                Vector3D here;
                if (Where(job.Player, job.Planet.Id, out here))
                    point = here;
            }
            catch (Exception e)
            {
                Error(Kind.Finding, "finding player " + Whole(job.Player) + " for the landing of job " + Whole(job.Id) + " failed", e);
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
            bool cancelled = known && flight.Cancelled;
            _flights.Remove(job);

            PlayerTravel record = Record(job.Player);
            try
            {
                if (job.Theme != null)
                    Count(job.Theme.Key).Attempts++;

                // A landed attempt is used, however the job ended.
                if (record == null || landed)
                    return;

                if (!cancelled)
                    record.RetryAt = _table.Now + _settings.RetryDelayTicks;
                record.Outcome = job.Failure;
            }
            catch (Exception e)
            {
                Error(Kind.Outcome, "applying the outcome of job " + Whole(job.Id) + " for player " + Whole(job.Player) + " failed", e);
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
                int loads = _loads;
                for (int i = 0; i < most; i++)
                {
                    // Switched off, loaded or unloaded meanwhile, from within.
                    if (!Still(loads))
                        return;

                    // Whose turn it is depends on whether a slot is free now.
                    if (!Next(i, _jobs.Count < _settings.MaxSpawnsInFlight, now))
                        return;

                    PlayerTravel record = _players[_due[i].Index];
                    record.EvaluateAt = now + _settings.EvaluationIntervalTicks;
                    bool waits = false;
                    try
                    {
                        waits = Evaluate(record, _due[i].State, loads);
                    }
                    catch (Exception e)
                    {
                        Error(Kind.Evaluating, "evaluating player " + Whole(record.Id) + " failed", e);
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
        // off, loaded or unloaded meanwhile.
        private bool Evaluate(PlayerTravel record, PlayerState state, int loads)
        {
            // 1. Alive, in a planet's gravity, not in a safe zone, on a planet the world knows.
            if (!state.Alive || state.Planet == 0 || state.InSafeZone)
                return false;
            PlanetGround planet = _world.Planet(state.Planet);
            if (planet == null || !Still(loads))
                return false;

            // 2. Noted, with the planet's up at the player. A place where there is no up is
            // not noted: the heading would be wrong without a sign. A job of theirs on this
            // planet keeps the place.
            Vector3D up = Vector3D.Normalize(state.Position - planet.Centre);
            if (!up.IsValid() || Math.Abs(up.LengthSquared() - 1) > 1e-6)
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

            // 5. The area, around the ground under the player: one who flies high is counted
            // where they would be on foot. Its sample is counted in what the update returns.
            _areaSamples++;
            Vector3D ground = planet.Terrain.SurfaceAt(state.Position);
            if (!Still(loads))
                return false;
            Vector3D areaPoint = ground.IsValid() ? ground : state.Position;
            int clusters = Area(areaPoint);
            if (clusters >= _settings.MaxClustersPerArea)
            {
                Failed(record, "the area is full (" + Whole(clusters) + " of " + Whole(_settings.MaxClustersPerArea) + ")");
                return false;
            }

            // 6. The placements in flight. A busy slot is no failed attempt: no retry delay; the
            // player waits for a slot and is looked at again at their next evaluation, or at the
            // first run that begins with a slot free.
            if (_jobs.Count >= _settings.MaxSpawnsInFlight)
            {
                record.Outcome = "another placement is in flight";
                return true;
            }

            // 7. The chance, unless the attempt is open or it is the player's first.
            if (!record.Open)
            {
                if (record.FirstUsed && !(_master.NextDouble() < _settings.SpawnChancePerTrigger))
                {
                    record.HasPoint = true;
                    record.Point = state.Position;
                    record.Planet = state.Planet;
                    record.Outcome = "the chance said no";
                    return false;
                }

                record.Open = true;
            }

            // 8. The job, stepped from the next update on; none when the director was switched
            // off, loaded or unloaded meanwhile, from within.
            if (!Still(loads))
                return false;
            var job = new PlacementJob(_nextJob++, state.Id, _master.Next(), state.Position, record.Heading, planet, _parts);
            record.LastJob = job.Id;
            _jobs.Add(job);
            _flights[job] = new Flight { Job = job, AreaPoint = areaPoint, Kept = state.Position };
            return false;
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
            record.Outcome = why;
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

        // What is not saved starts anew, as in a record just read.
        private static void StartAnew(PlayerTravel record)
        {
            record.EvaluateAt = 0;
            record.RetryAt = 0;
            record.Seen = false;
            record.From = Vector3D.Zero;
            record.Heading = Vector3D.Zero;
            record.NotedPlanet = 0;
            record.HeadingSetAt = 0;
            record.NotedAt = 0;
            record.WaitingSince = 0;
            record.CooldownUntil = 0;
            record.LastJob = 0;
            record.Outcome = null;
        }

        private PlayerTravel Record(long id)
        {
            int index;
            return _byId.TryGetValue(id, out index) ? _players[index] : null;
        }

        // A job of the player's is in flight: found by their id, whatever record stands for
        // them.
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

        // Going, and not loaded since the loads were counted.
        private bool Still(int loads)
        {
            return Going && _loads == loads;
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
            string held = heldBack > 0 ? " (" + Whole(heldBack) + " more of this kind held back since its last line)" : "";
            _errorWritten = true;
            _kindWritten[k] = true;
            _kindWrittenAt[k] = now;
            _kindHeld[k] = 0;
            Log("Scrapyard: error: director: " + what + held + ": " + TextOf(e));
        }

        // An exception's whole text. Never throws.
        private static string TextOf(Exception e)
        {
            try
            {
                return e.ToString();
            }
            catch (Exception)
            {
                return e.GetType().Name + " (its text could not be read)";
            }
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
            try
            {
                if (_log != null)
                    _log(line);
            }
            catch (Exception)
            {
            }
        }

        private static string Whole(long value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }
    }
}
