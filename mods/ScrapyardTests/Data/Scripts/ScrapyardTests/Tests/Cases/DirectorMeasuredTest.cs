using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Directing;
using Scrapyard.Game.Spawning;
using Scrapyard.Game.Tracking;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Measures the director in the game with its settings as shipped, for the owner's
    /// decisions on the placement slots and the retry delay; it fails only when something
    /// throws, and its lines in the game log carry the figures. First a queue of made-up
    /// players on one slot, whose jobs spawn the example content: per job the ticks from its
    /// start to its first step, the hand-over to the runner, the anchor's start, the first
    /// grid, the job's end and the slot free, and the time of the director's and the
    /// runner's updates. Then placements that only place, at many places of the test
    /// planet: how many candidates a job needs, and how often it finds no site. It runs early
    /// in the session, so that a theme's first spawn here is its first use in the session;
    /// "again" is a later spawn of a theme in this case.
    /// </summary>
    public sealed class DirectorMeasuredTest : IGameTest, IAbandonableGameTest
    {
        private const string LogPrefix = "ScrapyardTests: director-measured: ";

        // The parts end here, each with what it has: the case is bounded in time.
        private const int QueueTicks = 4200;
        private const int PlacingTicks = 900;
        private const int Passes = 2;
        private const int Deadline = Passes * QueueTicks + PlacingTicks + 600;

        // The queue's players, and the places that only place.
        private const int QueuePlayers = 8;
        private const int Places = 100;
        private const long FirstPlayerId = 990000100;

        private readonly HashSet<long> _before = new HashSet<long>();
        private IEnumerator<string> _run;
        private int _tick;
        private MyPlanet _planet;
        private PlanetGround _ground;
        private GameDirectorWorld _real;

        private ClusterTable _table;
        private ClusterTracker _tracker;
        private SpawnRunner _runner;
        private Timing _timing;
        private Director _director;
        private readonly List<string> _runnerLog = new List<string>();

        // The time of each update, in milliseconds, and what it did.
        private readonly Stopwatch _clock = new Stopwatch();
        private readonly List<DirectorUpdate> _updates = new List<DirectorUpdate>();
        private readonly List<RunnerUpdate> _runnerUpdates = new List<RunnerUpdate>();

        // What the case's wrappers around the director's world, terrain, game checks and
        // hand-over, and around the runner's piece starts, timed and counted; reset before
        // each update.
        private readonly Meter _terrainMeter = new Meter();
        private readonly Meter _gridsMeter = new Meter();
        private readonly Meter _zonesMeter = new Meter();
        private readonly Meter _worldMeter = new Meter();
        private readonly Meter _spawnMeter = new Meter();
        private readonly Meter _startMeter = new Meter();

        // The case's own second grid query, which counts the entities: timed apart, and its
        // time taken out of the director's.
        private readonly Meter _queryMeter = new Meter();
        private readonly List<MyEntity> _found = new List<MyEntity>();

        // How many of the runner's lines were looked at for errors so far.
        private int _runnerLogSeen;

        // For the deadline's message: the part under way and the last state seen.
        private string _part = "setting up";
        private string _state = "nothing yet";

        // Before the director's update: each record's next evaluation, each job's candidates
        // and samples.
        private readonly Dictionary<long, long> _evaluateAt = new Dictionary<long, long>();
        private readonly Dictionary<PlacementJob, int> _candidates = new Dictionary<PlacementJob, int>();
        private readonly Dictionary<PlacementJob, int> _samples = new Dictionary<PlacementJob, int>();

        private sealed class Meter
        {
            public readonly Stopwatch Watch = new Stopwatch();
            public int Calls;
            public int Items;

            public double Ms
            {
                get { return Watch.Elapsed.TotalMilliseconds; }
            }

            public void Reset()
            {
                Watch.Reset();
                Calls = 0;
                Items = 0;
            }
        }

        private sealed class DirectorUpdate
        {
            public int Tick;
            public double Ms;
            public int Work;
            public int Evaluations;
            public int Candidates;
            public bool Stepped;
            public double TerrainMs, GridsMs, ZonesMs, WorldMs, SpawnMs, QueryMs;
            public int Samples, GridChecks, Entities, ZoneChecks, PlayersCalls, PlanetCalls, Spawns;

            public double RestMs
            {
                get { return Ms - TerrainMs - GridsMs - ZonesMs - WorldMs - SpawnMs; }
            }
        }

        private sealed class RunnerUpdate
        {
            public int Tick;
            public double Ms;
            public int Jobs;
            public int Started;
            public double StartMs;
            public int Arrived;
        }

        public string Name
        {
            get { return "director-measured"; }
        }

        public int TimeoutTicks
        {
            get { return Deadline + 300; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            _tick = context.Tick;
            try
            {
                if (_tick >= Deadline)
                {
                    context.Message = "the case did not end within its own deadline of " + Deadline + " ticks, in the part '" + _part + "'; last seen: " + _state;
                }
                else
                {
                    if (_tracker != null)
                        _tracker.Update();
                    if (_timing != null)
                        _timing.Tick = _tick;
                    if (_run == null)
                        _run = Run().GetEnumerator();
                    bool more = _run.MoveNext();

                    // As the session: the director with the tick's budget, the runner with
                    // what the director did; each timed, and what each did noted.
                    if (_director != null)
                    {
                        Before();
                        foreach (Meter meter in new[] { _terrainMeter, _gridsMeter, _zonesMeter, _worldMeter, _spawnMeter, _startMeter, _queryMeter })
                            meter.Reset();
                        _clock.Restart();
                        int work = _director.Update(SpawnSettings.SamplesPerTick);
                        _clock.Stop();
                        DirectorUpdate update = After(_clock.Elapsed.TotalMilliseconds, work);
                        _updates.Add(update);

                        var ran = new RunnerUpdate { Tick = _tick };
                        foreach (PlacementJob job in _director.Jobs)
                        {
                            if (job.Job != null && job.Job.State == SpawnState.Running)
                                ran.Jobs++;
                        }

                        _clock.Restart();
                        _runner.Update(work);
                        _clock.Stop();
                        ran.Ms = _clock.Elapsed.TotalMilliseconds;
                        ran.Started = _startMeter.Calls;
                        ran.StartMs = _startMeter.Ms;
                        ran.Arrived = _startMeter.Items;
                        _runnerUpdates.Add(ran);
                    }
                    else if (_runner != null)
                    {
                        _runner.Update();
                    }

                    if (!more)
                    {
                        _run = null;
                        CleanUp();
                        return GameTestStatus.Passed;
                    }

                    if (_run.Current == null)
                        return GameTestStatus.Running;
                    context.Message = _run.Current;
                }
            }
            catch (Exception e)
            {
                context.Message = e.ToString();
            }

            // Not disposed: the game's compiler counts a yield as leaving the method.
            _run = null;
            try
            {
                CleanUp();
            }
            catch (Exception e)
            {
                context.Message += "; cleaning up then threw: " + e;
            }

            return GameTestStatus.Failed;
        }

        public void Abandon()
        {
            CleanUp();
        }

        // Passes the runner's lines of an error on into the game log, which fails the run:
        // the case measures, and fails only when something throws. Each line once.
        private void PassOnRunnerErrors()
        {
            for (; _runnerLogSeen < _runnerLog.Count; _runnerLogSeen++)
            {
                string line = _runnerLog[_runnerLogSeen];
                if (line.StartsWith("Scrapyard: error:", StringComparison.Ordinal))
                    MyLog.Default.WriteLineAndConsole(LogPrefix + "the case's runner wrote: " + line);
            }
        }

        // Each step gives null to be called again in the next tick, or what is wrong.
        private IEnumerable<string> Run()
        {
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities);
            foreach (IMyEntity entity in entities)
            {
                if (entity is MyPlanet)
                    _planet = (MyPlanet)entity;
                if (entity is IMyCubeGrid)
                    _before.Add(entity.EntityId);
            }

            if (_planet == null || ScrapyardSession.Content == null || ScrapyardSession.Prefabs == null)
            {
                yield return "no planet or no content in the test world";
                yield break;
            }

            _real = new GameDirectorWorld(line => MyLog.Default.WriteLineAndConsole(LogPrefix + "the case's world wrote: " + line));
            _ground = _real.Planet(_planet.EntityId);
            if (_ground == null)
            {
                yield return "the director's world does not give the test planet";
                yield break;
            }

            // The queue twice: what the first pass pays for the first use in the process,
            // the second does not.
            for (int pass = 1; pass <= Passes; pass++)
            {
                _part = "the queue, pass " + pass;
                foreach (string step in Queue(pass))
                    yield return step;
                PassOnRunnerErrors();
            }

            // The runner's lines after its unload are passed on in the clean-up.
            _part = "placing only";
            foreach (string step in Placing())
                yield return step;
        }

        // --- a queue on one slot --------------------------------------------------------------

        private sealed class Watched
        {
            public PlacementJob Job;
            public int Made = -1, FirstStep = -1, HandOver = -1, AnchorStart = -1, FirstGrid = -1, End = -1, SlotFree = -1;
        }

        private IEnumerable<string> Queue(int pass)
        {
            string prefix = LogPrefix + "pass " + pass + ": ";
            var settings = new DirectorSettings();
            foreach (string warning in settings.Warnings())
                MyLog.Default.WriteLineAndConsole(prefix + "the settings as shipped warn: " + warning);

            // A table, tracker and runner of each pass: the clusters of the first, ended, do
            // not keep the second from the same sites.
            if (_tracker != null)
                _tracker.Unload();
            if (_runner != null)
                _runner.Unload();
            _table = new ClusterTable();
            _tracker = new ClusterTracker(_table, id => MyAPIGateway.Players.TryGetSteamId(id) != 0);
            var factory = new PieceFactory(ScrapyardSession.Prefabs, new PlaceholderPool(), _tracker);
            _timing = new Timing(factory, _startMeter);
            _runner = new SpawnRunner(factory, _timing, _tracker, line => _runnerLog.Add(line));
            _updates.Clear();
            _runnerUpdates.Clear();

            // The made-up players, spread over the planet: no two within the area or the
            // players' distance of each other.
            var players = new List<PlayerState>();
            Vector3D[] units = Spread(QueuePlayers, 0.5);
            for (int i = 0; i < units.Length; i++)
                players.Add(new PlayerState { Id = FirstPlayerId + 100 * (pass - 1) + i, Name = "measured " + i, Alive = true, Position = Standing(units[i]), Planet = _planet.EntityId });

            var log = new List<string>();
            // The world, the game's checks and the hand-over wrapped, timed and counted.
            double clearance = settings.MinGridClearance;
            SpawnRunner runner = _runner;
            var checks = new List<ISiteCheck>
            {
                new TimedCheck(new GridsCheck(clearance), _gridsMeter, candidate => GridQuery(candidate, clearance)),
                new TimedCheck(new SafeZonesCheck(), _zonesMeter, null),
            };
            Func<ClusterPlan, long, Action<SpawnJob>, SpawnJob> spawn = (plan, owner, done) =>
            {
                _spawnMeter.Watch.Start();
                try
                {
                    return runner.Spawn(plan, owner, done);
                }
                finally
                {
                    _spawnMeter.Watch.Stop();
                    _spawnMeter.Calls++;
                }
            };
            _director = new Director(ScrapyardSession.Content, _table, new CaseWorld(_real, players, _worldMeter, _terrainMeter), new GameFactions(),
                checks, spawn, settings, new Random(8642), line => log.Add(line));

            var watched = new List<Watched>();
            int start = _tick;
            while (_tick - start < QueueTicks)
            {
                yield return null;

                // What the last update did: the step sees it one tick later.
                int at = _tick - 1;
                foreach (PlacementJob job in _director.Jobs)
                {
                    if (!watched.Exists(w => w.Job == job))
                        watched.Add(new Watched { Job = job, Made = at });
                }

                foreach (Watched w in watched)
                {
                    PlacementJob job = w.Job;
                    if (w.FirstStep < 0 && (job.Candidates > 0 || job.State != PlacementState.Running))
                        w.FirstStep = at;
                    if (w.HandOver < 0 && job.Job != null)
                        w.HandOver = at;
                    if (job.Job != null)
                    {
                        int started, arrived;
                        if (w.AnchorStart < 0 && _timing.Started.TryGetValue(job.Job.Cluster, out started))
                            w.AnchorStart = started;
                        if (w.FirstGrid < 0 && _timing.Arrived.TryGetValue(job.Job.Cluster, out arrived))
                            w.FirstGrid = arrived;
                    }

                    if (w.End < 0 && job.State != PlacementState.Running)
                        w.End = at;
                    if (w.SlotFree < 0 && !_director.Jobs.Contains(job))
                        w.SlotFree = at;
                }

                _state = "pass " + pass + ": " + (_tick - start) + " ticks of the queue, " + watched.Count + " jobs seen, " + watched.FindAll(w => w.SlotFree >= 0).Count + " of them done";
                if (watched.Count >= QueuePlayers && watched.TrueForAll(w => w.SlotFree >= 0))
                    break;
            }

            // A queue that ran out of time before every player's job was done: what follows
            // covers only what was seen.
            int finished = watched.FindAll(w => w.SlotFree >= 0).Count;
            bool complete = watched.Count >= QueuePlayers && finished == watched.Count;
            if (!complete)
                MyLog.Default.WriteLineAndConsole(prefix + "INCOMPLETE measurement: the queue ended after " + (_tick - start) + " ticks with " + watched.Count + " of " + QueuePlayers
                    + " players' jobs made and " + finished + " done; the figures below cover only those");

            foreach (string line in log)
            {
                if (line.Contains("spawning the theme") || line.Contains(": failed: ") || line.StartsWith("Scrapyard: error:", StringComparison.Ordinal))
                    MyLog.Default.WriteLineAndConsole(prefix + "the director wrote: " + line);
            }

            // Per job, and per theme the spawn's ticks, from the hand-over to the end, at its
            // first use and again.
            var themesSeen = new HashSet<string>();
            var first = new Dictionary<string, List<int>>();
            var again = new Dictionary<string, List<int>>();
            foreach (Watched w in watched)
            {
                PlacementJob job = w.Job;
                string theme = job.Theme != null ? job.Theme.Key : "none";
                MyLog.Default.WriteLineAndConsole(prefix + "job " + job.Id + " for player " + job.Player + ": theme '" + theme + "', seed " + job.Seed + ", " + job.State
                    + (job.Failure != null ? " (" + job.Failure + ")" : "") + ", " + job.Candidates + " candidates, " + job.Samples + " samples; ticks from its start: first step "
                    + Since(w.Made, w.FirstStep) + ", hand-over " + Since(w.Made, w.HandOver) + ", anchor started " + Since(w.Made, w.AnchorStart) + ", first grid "
                    + Since(w.Made, w.FirstGrid) + ", end " + Since(w.Made, w.End) + ", slot free " + Since(w.Made, w.SlotFree) + "; the spawn from the hand-over to the end "
                    + Since(w.HandOver, w.End));
                if (job.State != PlacementState.Spawned || w.HandOver < 0 || w.End < 0)
                    continue;

                Dictionary<string, List<int>> into = themesSeen.Add(theme) ? first : again;
                List<int> list;
                if (!into.TryGetValue(theme, out list))
                    into[theme] = list = new List<int>();
                list.Add(w.End - w.HandOver);
            }

            foreach (string theme in ScrapyardSession.Content.Themes.Keys)
            {
                List<int> a, b;
                first.TryGetValue(theme, out a);
                again.TryGetValue(theme, out b);
                MyLog.Default.WriteLineAndConsole(prefix + "the spawn of the theme '" + theme + "', from the hand-over to the end, in ticks: at its first use "
                    + (a == null ? "not seen" : string.Join(" ", a)) + "; again " + (b == null ? "not seen" : string.Join(" ", b)));
            }

            // How long each job held the slot, and what share of a run interval that is: a new
            // job comes only at a run, so the interval, not the jobs, sets how many a minute.
            var held = new List<string>();
            var shares = new List<string>();
            double heldAll = 0;
            int heldCount = 0;
            foreach (Watched w in watched)
            {
                if (w.Made < 0 || w.SlotFree < 0)
                {
                    held.Add("-");
                    shares.Add("-");
                    continue;
                }

                int ticks = w.SlotFree - w.Made;
                held.Add(ticks.ToString(CultureInfo.InvariantCulture));
                shares.Add((100.0 * ticks / settings.RunIntervalTicks).ToString("0", CultureInfo.InvariantCulture) + "%");
                heldAll += ticks;
                heldCount++;
            }

            MyLog.Default.WriteLineAndConsole(prefix + (complete ? "" : "INCOMPLETE: ") + "the queue of " + QueuePlayers + " players on " + settings.MaxSpawnsInFlight + " slot (a job starts only at a run, every "
                + settings.RunIntervalTicks + " ticks): each job held the slot, in ticks from its start to the slot free, " + string.Join(" ", held)
                + "; of the run interval " + string.Join(" ", shares) + (heldCount == 0 ? "" : ", mean "
                + (100.0 * heldAll / heldCount / settings.RunIntervalTicks).ToString("0", CultureInfo.InvariantCulture) + "%"));

            foreach (string line in DirectorTimes())
                MyLog.Default.WriteLineAndConsole(prefix + line);
            foreach (string line in RunnerTimes())
                MyLog.Default.WriteLineAndConsole(prefix + line);

            _director.Unload();
            _director = null;

            // The clusters go: the next part places on the same planet.
            yield return null;
            Sweep();
            yield return null;
        }

        private void Before()
        {
            _evaluateAt.Clear();
            _candidates.Clear();
            _samples.Clear();
            foreach (PlayerTravel record in _director.Players)
                _evaluateAt[record.Id] = record.EvaluateAt;
            foreach (PlacementJob job in _director.Jobs)
            {
                _candidates[job] = job.Candidates;
                _samples[job] = job.Samples;
            }
        }

        // What the update did: a record whose evaluation tick moved was evaluated, also a new
        // one, which starts with 0, but not a record that was only made; a job whose
        // candidates or samples grew was stepped, also one that ended in it. The time of the
        // case's own grid query is not the director's.
        private DirectorUpdate After(double ms, int work)
        {
            var update = new DirectorUpdate { Tick = _tick, Ms = ms - _queryMeter.Ms, Work = work, QueryMs = _queryMeter.Ms };
            foreach (PlayerTravel record in _director.Players)
            {
                long at;
                if (!_evaluateAt.TryGetValue(record.Id, out at))
                    at = 0;
                if (at != record.EvaluateAt)
                    update.Evaluations++;
            }

            var jobs = new List<PlacementJob>(_candidates.Keys);
            foreach (PlacementJob job in _director.Jobs)
            {
                if (!_candidates.ContainsKey(job))
                    jobs.Add(job);
            }

            foreach (PlacementJob job in jobs)
            {
                int candidates, samples;
                _candidates.TryGetValue(job, out candidates);
                _samples.TryGetValue(job, out samples);
                update.Candidates += job.Candidates - candidates;
                if (job.Candidates != candidates || job.Samples != samples)
                    update.Stepped = true;
            }

            update.TerrainMs = _terrainMeter.Ms;
            update.Samples = _terrainMeter.Calls;
            update.GridsMs = _gridsMeter.Ms;
            update.GridChecks = _gridsMeter.Calls;
            update.Entities = _gridsMeter.Items;
            update.ZonesMs = _zonesMeter.Ms;
            update.ZoneChecks = _zonesMeter.Calls;
            update.WorldMs = _worldMeter.Ms;
            update.PlayersCalls = _worldMeter.Calls;
            update.PlanetCalls = _worldMeter.Items;
            update.SpawnMs = _spawnMeter.Ms;
            update.Spawns = _spawnMeter.Calls;
            return update;
        }

        // The director's updates in four kinds: the first that evaluated and the first that
        // stepped a job, each alone, as they pay for what is first used in the process; then
        // the others that stepped a job, those that only evaluated, and those that did
        // neither. Of the updates that stepped a job the five slowest with where their time
        // went, and the totals.
        private List<string> DirectorTimes()
        {
            var lines = new List<string>();
            DirectorUpdate evaluated = _updates.Find(u => u.Evaluations > 0);
            DirectorUpdate stepped = _updates.Find(u => u.Stepped);
            var steps = _updates.FindAll(u => u != evaluated && u != stepped && u.Stepped);
            var evaluations = _updates.FindAll(u => u != evaluated && u != stepped && !u.Stepped && u.Evaluations > 0);
            var idle = _updates.FindAll(u => u != evaluated && u != stepped && !u.Stepped && u.Evaluations == 0);
            lines.Add("the director's update: the first that evaluated " + Describe(evaluated) + "; the first that stepped a job " + Describe(stepped));
            lines.Add("the director's update, after those: stepped a job " + Typical(steps.ConvertAll(u => u.Ms)) + "; only evaluated " + Typical(evaluations.ConvertAll(u => u.Ms))
                + "; neither " + Typical(idle.ConvertAll(u => u.Ms)) + ". Where the time went is: the terrain (the plan's samples and the candidates' ground), the game's checks, "
                + "the world's players and planets, the hand-over to the runner, and the rest, which holds the engine's own checks (players, clusters), the roll, the planner's own "
                + "work between its samples and the director's");

            var slowest = new List<DirectorUpdate>(steps);
            if (stepped != null)
                slowest.Add(stepped);
            slowest.Sort((a, b) => b.Ms.CompareTo(a.Ms));
            for (int i = 0; i < slowest.Count && i < 5; i++)
                lines.Add("the director's update that stepped a job, slowest " + (i + 1) + ": " + Describe(slowest[i]));

            var all = new DirectorUpdate { Tick = -1 };
            foreach (DirectorUpdate u in slowest)
            {
                all.Ms += u.Ms;
                all.Work += u.Work;
                all.Evaluations += u.Evaluations;
                all.Candidates += u.Candidates;
                all.TerrainMs += u.TerrainMs;
                all.Samples += u.Samples;
                all.GridsMs += u.GridsMs;
                all.GridChecks += u.GridChecks;
                all.Entities += u.Entities;
                all.ZonesMs += u.ZonesMs;
                all.ZoneChecks += u.ZoneChecks;
                all.WorldMs += u.WorldMs;
                all.PlayersCalls += u.PlayersCalls;
                all.PlanetCalls += u.PlanetCalls;
                all.SpawnMs += u.SpawnMs;
                all.Spawns += u.Spawns;
                all.QueryMs += u.QueryMs;
            }

            lines.Add("the director's updates that stepped a job, " + slowest.Count + " together: " + Describe(all));
            return lines;
        }

        // The runner's updates: typical and slowest with a spawn in flight and without, and
        // the five slowest with what they did. The runner is timed whole; of its parts only
        // the pieces' starts are timed, in the case's factory. The rest is its steps of the
        // jobs and the factory's own update of the pieces it holds open, which the case
        // cannot time apart without changing the runner.
        private List<string> RunnerTimes()
        {
            var lines = new List<string>();
            lines.Add("the runner's update: with a spawn in flight " + Typical(_runnerUpdates.FindAll(u => u.Jobs > 0).ConvertAll(u => u.Ms)) + "; with none "
                + Typical(_runnerUpdates.FindAll(u => u.Jobs == 0).ConvertAll(u => u.Ms)));
            var slowest = new List<RunnerUpdate>(_runnerUpdates);
            slowest.Sort((a, b) => b.Ms.CompareTo(a.Ms));
            CultureInfo invariant = CultureInfo.InvariantCulture;
            for (int i = 0; i < slowest.Count && i < 5; i++)
            {
                RunnerUpdate u = slowest[i];
                lines.Add("the runner's update, slowest " + (i + 1) + ": " + u.Ms.ToString("0.000", invariant) + " ms at tick " + u.Tick + " (" + u.Jobs + " spawns in flight, "
                    + u.Started + " pieces started in " + u.StartMs.ToString("0.000", invariant) + " ms, " + u.Arrived + " seen arrived, the rest "
                    + (u.Ms - u.StartMs).ToString("0.000", invariant) + " ms)");
            }

            return lines;
        }

        private static string Describe(DirectorUpdate u)
        {
            if (u == null)
                return "not seen";
            CultureInfo invariant = CultureInfo.InvariantCulture;
            return u.Ms.ToString("0.000", invariant) + " ms" + (u.Tick >= 0 ? " at tick " + u.Tick : "") + " (" + u.Evaluations + " evaluations, " + u.Candidates + " candidates, work "
                + u.Work + "; the terrain " + u.TerrainMs.ToString("0.000", invariant) + " ms over " + u.Samples + " samples, grids " + u.GridsMs.ToString("0.000", invariant)
                + " ms over " + u.GridChecks + " checks and " + u.Entities + " entities in their queries, safe zones " + u.ZonesMs.ToString("0.000", invariant) + " ms over "
                + u.ZoneChecks + " checks, the world " + u.WorldMs.ToString("0.000", invariant) + " ms over " + u.PlayersCalls + " calls of Players and " + u.PlanetCalls
                + " of Planet, the hand-over " + u.SpawnMs.ToString("0.000", invariant) + " ms over " + u.Spawns + ", the rest " + u.RestMs.ToString("0.000", invariant)
                + " ms; the case's own grid query, " + u.QueryMs.ToString("0.000", invariant) + " ms, left out)";
        }

        // "typical (median) x ms, slowest y ms over n updates".
        private static string Typical(List<double> times)
        {
            if (times.Count == 0)
                return "none";
            times.Sort();
            CultureInfo invariant = CultureInfo.InvariantCulture;
            return "typical " + times[times.Count / 2].ToString("0.000", invariant) + " ms, slowest " + times[times.Count - 1].ToString("0.000", invariant) + " ms over " + times.Count + " updates";
        }

        // How many entities the grids check's query gives for a candidate: the same query,
        // asked again apart and timed apart, so that its time can be taken out of the
        // director's.
        private int GridQuery(SiteCandidate candidate, double clearance)
        {
            _queryMeter.Watch.Start();
            try
            {
                var sphere = new BoundingSphereD(candidate.Centre, candidate.Radius + clearance);
                _found.Clear();
                MyGamePruningStructure.GetAllTopMostEntitiesInSphere(ref sphere, _found, MyEntityQueryType.Both);
                int count = _found.Count;
                _found.Clear();
                return count;
            }
            finally
            {
                _queryMeter.Watch.Stop();
                _queryMeter.Calls++;
            }
        }

        private static string Since(int from, int to)
        {
            return from < 0 || to < 0 ? "-" : (to - from).ToString(CultureInfo.InvariantCulture);
        }

        // --- placing only -----------------------------------------------------------------------

        // Placement jobs with the settings as shipped at places spread over the planet, which
        // stop where they would spawn: how many candidates a job needs, and how often it finds
        // no site, by what.
        private IEnumerable<string> Placing()
        {
            var settings = new DirectorSettings();
            var players = new List<PlayerState>();
            var lines = new List<string>();
            var parts = new PlacementParts
            {
                Content = ScrapyardSession.Content,
                Settings = settings,
                Reservations = new Reservations(),
                Factions = new GameFactions(),
                Spawn = (plan, owner, callback) => null,
                Log = line => lines.Add(line),
            };
            parts.Checks = new List<ISiteCheck>
            {
                new PlayersCheck(new CaseWorld(_real, players, new Meter(), null), settings.MinPlayerDistance),
                new ClustersCheck(new ClusterTable(), parts.Reservations, settings.MinGridClearance),
                new GridsCheck(settings.MinGridClearance),
                new SafeZonesCheck(),
            };

            Vector3D[] units = Spread(Places, 0.25);
            var seeds = new Random(97531);
            var candidates = new List<int>();
            var noSite = new List<string>();
            var other = new List<string>();
            int ticks = 0, done = 0, slowest = 0;
            int start = _tick;
            for (int i = 0; i < units.Length && _tick - start < PlacingTicks; i++)
            {
                Vector3D from = Standing(units[i]);
                players.Clear();
                players.Add(new PlayerState { Id = FirstPlayerId, Name = "placing", Alive = true, Position = from, Planet = _planet.EntityId });
                var job = new PlacementJob(i + 1, FirstPlayerId, seeds.Next(), from, Vector3D.Zero, _ground, parts);
                int took = 0;
                while (job.State == PlacementState.Running && !job.Spawning)
                {
                    job.Step(SpawnSettings.SamplesPerTick);
                    took++;
                    yield return null;
                }

                ticks += took;
                slowest = Math.Max(slowest, took);
                done++;
                _state = "placing only: " + done + " of " + Places + " places, " + (_tick - start) + " ticks";
                string failure = job.Failure ?? "";
                if (failure.StartsWith("the spawn was not started", StringComparison.Ordinal))
                    candidates.Add(job.Candidates);
                else if (failure.StartsWith("no site", StringComparison.Ordinal))
                    noSite.Add("place " + i + ": " + failure);
                else
                    other.Add("place " + i + ": " + job.State + " " + failure);
            }

            candidates.Sort();
            CultureInfo invariant = CultureInfo.InvariantCulture;
            if (done < Places)
                MyLog.Default.WriteLineAndConsole(LogPrefix + "INCOMPLETE measurement: placing only ran out of its " + PlacingTicks + " ticks after " + done + " of " + Places
                    + " places; the figures below cover only those");
            MyLog.Default.WriteLineAndConsole(LogPrefix + (done < Places ? "INCOMPLETE: " : "") + "placing only, " + settings.MaxCandidatesPerJob + " candidates at most: " + done + " jobs at " + done + " places spread over the planet (of "
                + Places + " planned), each from a player 2 m over the ground; " + candidates.Count + " found a site, " + noSite.Count + " none, " + other.Count + " ended otherwise; "
                + ticks + " ticks in all, at most " + slowest + " for one job");
            if (candidates.Count > 0)
            {
                double sum = 0;
                foreach (int n in candidates)
                    sum += n;
                MyLog.Default.WriteLineAndConsole(LogPrefix + "candidates of a job that found a site: least " + candidates[0] + ", median " + candidates[candidates.Count / 2] + ", mean "
                    + (sum / candidates.Count).ToString("0.0", invariant) + ", most " + candidates[candidates.Count - 1] + "; all: " + string.Join(" ", candidates));
            }

            foreach (string line in noSite)
                MyLog.Default.WriteLineAndConsole(LogPrefix + "no site: " + line);
            foreach (string line in other)
                MyLog.Default.WriteLineAndConsole(LogPrefix + "ended otherwise: " + line);
            foreach (string line in lines)
            {
                if (line.StartsWith("Scrapyard: error:", StringComparison.Ordinal))
                    MyLog.Default.WriteLineAndConsole(LogPrefix + "a placing job wrote: " + line);
            }
        }

        // --- helpers ------------------------------------------------------------------------------

        // Unit vectors spread evenly over the sphere (a Fibonacci spiral), turned by an offset.
        private static Vector3D[] Spread(int count, double offset)
        {
            var units = new Vector3D[count];
            double golden = Math.PI * (3 - Math.Sqrt(5));
            for (int i = 0; i < count; i++)
            {
                double y = 1 - (i + 0.5) * 2 / count;
                double r = Math.Sqrt(1 - y * y);
                double angle = golden * i + offset;
                units[i] = new Vector3D(Math.Cos(angle) * r, y, Math.Sin(angle) * r);
            }

            return units;
        }

        // 2 m over the ground, on the line from the planet's centre through the unit vector.
        private Vector3D Standing(Vector3D unit)
        {
            Vector3D ground = _ground.Terrain.SurfaceAt(_ground.Centre + unit * _ground.Radius);
            return _ground.Centre + unit * ((ground - _ground.Centre).Length() + 2);
        }

        private int Sweep()
        {
            var mine = new List<IMyCubeGrid>();
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities, entity => entity is IMyCubeGrid);
            foreach (IMyEntity entity in entities)
            {
                if (!_before.Contains(entity.EntityId) && !entity.MarkedForClose)
                    mine.Add((IMyCubeGrid)entity);
            }

            foreach (IMyCubeGrid grid in mine)
                grid.Close();
            return mine.Count;
        }

        // Each step is tried whatever one before it threw, the director before its world,
        // tracker and runner; then the runner's lines of an error, its unload's too, are
        // passed on. The first exception leaves afterwards.
        private void CleanUp()
        {
            var steps = new Action[]
            {
                () =>
                {
                    Director director = _director;
                    _director = null;
                    if (director != null)
                        director.Unload();
                },
                () =>
                {
                    GameDirectorWorld real = _real;
                    _real = null;
                    if (real != null)
                        real.Unload();
                },
                () =>
                {
                    ClusterTracker tracker = _tracker;
                    _tracker = null;
                    if (tracker != null)
                        tracker.Unload();
                },
                () =>
                {
                    SpawnRunner runner = _runner;
                    _runner = null;
                    if (runner != null)
                        runner.Unload();
                },
                () => Sweep(),
                PassOnRunnerErrors,
            };
            Calls.Each(steps.Length, i => steps[i]());
        }

        // The game's planets, the case's players; each call timed and counted. The planet's
        // ground is given with a terrain that times its samples (none: as the world has it).
        private sealed class CaseWorld : IDirectorWorld
        {
            private readonly GameDirectorWorld _real;
            private readonly List<PlayerState> _players;
            private readonly Meter _meter;
            private readonly Meter _terrain;
            private PlanetGround _timed;

            public CaseWorld(GameDirectorWorld real, List<PlayerState> players, Meter meter, Meter terrain)
            {
                _real = real;
                _players = players;
                _meter = meter;
                _terrain = terrain;
            }

            public void Players(List<PlayerState> into)
            {
                _meter.Watch.Start();
                into.AddRange(_players);
                _meter.Watch.Stop();
                _meter.Calls++;
            }

            public PlanetGround Planet(long id)
            {
                PlanetGround ground;
                _meter.Watch.Start();
                try
                {
                    ground = _real.Planet(id);
                }
                finally
                {
                    _meter.Watch.Stop();
                    _meter.Items++;
                }

                if (ground == null || _terrain == null)
                    return ground;

                // One object for the planet, as the world gives it.
                if (_timed == null || _timed.Id != ground.Id)
                    _timed = new PlanetGround { Id = ground.Id, Centre = ground.Centre, Radius = ground.Radius, Info = ground.Info, Terrain = new TimedTerrain(ground.Terrain, _terrain) };
                return _timed;
            }
        }

        // The real terrain, each sample timed and counted.
        private sealed class TimedTerrain : ITerrain
        {
            private readonly ITerrain _real;
            private readonly Meter _meter;

            public TimedTerrain(ITerrain real, Meter meter)
            {
                _real = real;
                _meter = meter;
            }

            public double SampleStep
            {
                get { return _real.SampleStep; }
            }

            public Vector3D UpAt(Vector3D point)
            {
                _meter.Watch.Start();
                try
                {
                    return _real.UpAt(point);
                }
                finally
                {
                    _meter.Watch.Stop();
                }
            }

            public Vector3D SurfaceAt(Vector3D point)
            {
                _meter.Watch.Start();
                try
                {
                    return _real.SurfaceAt(point);
                }
                finally
                {
                    _meter.Watch.Stop();
                    _meter.Calls++;
                }
            }
        }

        // A game check, each call timed and counted; what count gives is added to the items,
        // untimed.
        private sealed class TimedCheck : ISiteCheck
        {
            private readonly ISiteCheck _real;
            private readonly Meter _meter;
            private readonly Func<SiteCandidate, int> _count;

            public TimedCheck(ISiteCheck real, Meter meter, Func<SiteCandidate, int> count)
            {
                _real = real;
                _meter = meter;
                _count = count;
            }

            public string Name
            {
                get { return _real.Name; }
            }

            public string Refuse(SiteCandidate candidate)
            {
                string why;
                _meter.Watch.Start();
                try
                {
                    why = _real.Refuse(candidate);
                }
                finally
                {
                    _meter.Watch.Stop();
                    _meter.Calls++;
                }

                if (_count != null)
                    _meter.Items += _count(candidate);
                return why;
            }
        }

        // The session's kind of factory, noting the tick each cluster's anchor was started in
        // and the tick its first grid was seen in the world; each piece's start timed and
        // counted, and each piece counted once when it is first seen in the world (the
        // meter's items).
        private sealed class Timing : IPieceFactory
        {
            private readonly IPieceFactory _real;
            public readonly Meter Meter;

            public Timing(IPieceFactory real, Meter meter)
            {
                _real = real;
                Meter = meter;
            }

            public int Tick;
            public readonly Dictionary<long, int> Started = new Dictionary<long, int>();
            public readonly Dictionary<long, int> Arrived = new Dictionary<long, int>();

            public IPieceHandle Start(PlannedPiece piece, long owner, PieceTag tag)
            {
                IPieceHandle handle;
                Meter.Watch.Start();
                try
                {
                    handle = _real.Start(piece, owner, tag);
                }
                finally
                {
                    Meter.Watch.Stop();
                    Meter.Calls++;
                }

                if (tag.Piece == 0 && !Started.ContainsKey(tag.Cluster))
                    Started[tag.Cluster] = Tick;
                return new TimedHandle(this, tag.Cluster, tag.Piece == 0, handle);
            }
        }

        private sealed class TimedHandle : IPieceHandle
        {
            private readonly Timing _timing;
            private readonly long _cluster;
            private readonly bool _anchor;
            private readonly IPieceHandle _real;
            private bool _seen;

            public TimedHandle(Timing timing, long cluster, bool anchor, IPieceHandle real)
            {
                _timing = timing;
                _cluster = cluster;
                _anchor = anchor;
                _real = real;
            }

            public PieceProgress Progress
            {
                get
                {
                    PieceProgress progress = _real.Progress;
                    if (progress == PieceProgress.InWorld && !_seen)
                    {
                        _seen = true;
                        _timing.Meter.Items++;
                        if (_anchor && !_timing.Arrived.ContainsKey(_cluster))
                            _timing.Arrived[_cluster] = _timing.Tick;
                    }

                    return progress;
                }
            }

            public string Failure
            {
                get { return _real.Failure; }
            }

            public bool KeepHeld
            {
                get { return _real.KeepHeld; }
                set { _real.KeepHeld = value; }
            }

            public void Discard()
            {
                _real.Discard();
            }
        }
    }
}
