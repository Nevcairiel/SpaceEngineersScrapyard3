using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Directing;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Spawning;
using Scrapyard.Game.Tracking;
using VRage;
using VRage.Game;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.ObjectBuilders;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// The director in the game, on a table, tracker and runner of the case's own, with
    /// directors whose world has the game's planets (a real <see cref="GameDirectorWorld"/>)
    /// and the case's made-up players. Its parts: a first cluster for a player; travel, which
    /// gives a second one only beyond the trigger distance; the game's two site checks on real
    /// grids and safe zones; the real world on a server without players; and the tick's one
    /// budget of work, shared by a director and a runner. Every grid and zone it made is
    /// removed again.
    /// </summary>
    public sealed class DirectorTest : IGameTest, IAbandonableGameTest
    {
        private const string LogPrefix = "ScrapyardTests: director-spawns: ";

        // The case cleans up and fails by itself after this many ticks, and says in which
        // part. The harness's timeout above it is the last resort: it cleans up through
        // Abandon, but its message names no part.
        private const int Deadline = 6000;

        // A job's spawn on the example content, at most.
        private const int MostTicksPerJob = 1500;

        // The made-up players' identity ids: no identity of the world has them.
        private const long PlayerId = 990000001;
        private const long BudgetPlayerId = 990000002;
        private const long ConflictPlayerId = 990000003;

        // A site of its own, away from the other cases' places.
        private static readonly Vector3D Direction = new Vector3D(0.433, -0.612, 0.662);

        private readonly HashSet<long> _before = new HashSet<long>();
        private readonly List<IMyEntity> _made = new List<IMyEntity>();
        private IEnumerator<string> _run;
        private int _tick;
        private MyPlanet _planet;
        private PlanetGround _ground;
        private GameDirectorWorld _real;

        // The worlds a part makes, unloaded at the clean-up whatever the part did.
        private readonly List<GameDirectorWorld> _worlds = new List<GameDirectorWorld>();
        private long _founder;

        private ClusterTable _table;
        private ClusterTracker _tracker;
        private SpawnRunner _runner;
        private readonly List<string> _runnerLog = new List<string>();

        // The director updated in each tick, the runner it hands its work to, and a work to
        // hand over instead of the director's (the part "the budget"). The other runners are
        // updated with none.
        private Director _director;
        private SpawnRunner _directed;
        private int? _forced;
        private int _handed;
        private string _caught;

        // The part "the budget": the director's update throws once.
        private const string Thrown = "the case's director throws";
        private bool _throwOnce;
        private int _thrownCaught;
        private readonly List<Director> _directors = new List<Director>();

        // The part "the budget": its own table, tracker and runner.
        private ClusterTable _budgetTable;
        private ClusterTracker _budgetTracker;
        private const int TestSamples = 503;
        private SpawnRunner _budgetRunner;
        private HeldStarts _held;

        // For the deadline's message: the part under way and the last state a wait saw.
        private string _part = "setting up";
        private string _state = "nothing yet";

        public string Name
        {
            get { return "director-spawns"; }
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
                    // The trackers, then the case's step, so that what it changes is seen by
                    // the director in the same tick. Then the session's own update of the
                    // director and the runner it hands its work to; the other runner gets
                    // none. The session's update is given no tracker: the case's were updated
                    // before its step.
                    if (_tracker != null)
                        _tracker.Update();
                    if (_budgetTracker != null)
                        _budgetTracker.Update();
                    if (_held != null)
                        _held.Tick = _tick;
                    if (_run == null)
                        _run = Run().GetEnumerator();
                    bool more = _run.MoveNext();

                    _handed = 0;
                    ScrapyardSession.UpdateEngine(null, _director == null ? null : (Func<int, int>)DirectorUpdate, _directed, Caught, Caught, Caught);
                    if (_runner != null && _runner != _directed)
                        _runner.Update();
                    if (_budgetRunner != null && _budgetRunner != _directed)
                        _budgetRunner.Update();
                    if (_caught != null)
                    {
                        context.Message = _caught;
                    }
                    else if (!more)
                    {
                        // The runners' log after their final update and their unload too.
                        _run = null;
                        var wrong = new List<string>();
                        if (CleanUp() > 0)
                            wrong.Add("grids were left in the world at the end");
                        string errors = RunnerErrors();
                        if (errors != null)
                            wrong.Add(errors);
                        context.Message = wrong.Count == 0 ? null : string.Join("; ", wrong);
                        return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
                    }
                    else
                    {
                        if (_run.Current == null)
                            return GameTestStatus.Running;
                        context.Message = _run.Current;
                    }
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

            string late = RunnerErrors();
            if (late != null)
                context.Message += "; " + late;
            return GameTestStatus.Failed;
        }

        public void Abandon()
        {
            CleanUp();
        }

        // The lines of an error the case's runners wrote over the whole case, their unload
        // included. Null: none. The case provokes none.
        private string RunnerErrors()
        {
            var errors = _runnerLog.FindAll(line => line.StartsWith("Scrapyard: error:", StringComparison.Ordinal));
            return errors.Count == 0 ? null : "the case's runner wrote: " + string.Join(" | ", errors);
        }

        // The director's update as the session's update calls it, with the work the part
        // "the budget" sets in place of the director's own. What it returns is noted: it is
        // what the runner was handed.
        private int DirectorUpdate(int budget)
        {
            if (_directed != null && budget != _directed.SamplesPerTick)
                throw new InvalidOperationException("The director and runner received different sample budgets.");
            if (_throwOnce)
            {
                // As a director that throws: the session's update gives the runner's plans
                // nothing in this tick.
                _throwOnce = false;
                _handed = budget;
                throw new InvalidOperationException(Thrown);
            }

            int work = _director.Update(budget);
            _handed = _forced ?? work;
            return _handed;
        }

        // What the session's update caught: the case's own exception is counted, anything
        // else fails the case.
        private void Caught(Exception e)
        {
            if (e is InvalidOperationException && e.Message == Thrown)
                _thrownCaught++;
            else if (_caught == null)
                _caught = "the session's update caught: " + e;
        }

        // Each step gives null to be called again in the next tick, or what is wrong.
        private IEnumerable<string> Run()
        {
            string wrong = Setup();
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            var first = new FirstCluster();
            _part = "a first cluster";
            foreach (string step in FirstClusterPart(first))
                yield return step;
            if (first.Record == null)
                yield return "the first cluster's part gave no result";

            _part = "travel";
            foreach (string step in TravelPart(first))
                yield return step;

            _part = "the game's checks: grids";
            foreach (string step in GridsPart(first))
                yield return step;

            _part = "the game's checks: safe zones";
            foreach (string step in ZonesPart())
                yield return step;

            _part = "the real world";
            foreach (string step in WorldPart())
                yield return step;

            // Whether the runners wrote a line of an error is looked at after their unload.
            _part = "the budget";
            foreach (string step in BudgetPart(first))
                yield return step;
        }

        private string Setup()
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

            if (_planet == null)
                return "no planet in the test world";
            if (ScrapyardSession.Content == null || ScrapyardSession.Prefabs == null)
                return "the session has no content";

            long? founder = new GameFactions().FounderOf("SCRAP");
            if (founder == null || founder == 0)
                return "the world has no faction SCRAP with a founder";
            _founder = founder.Value;

            _real = new GameDirectorWorld(line => MyLog.Default.WriteLineAndConsole(LogPrefix + "the case's world wrote: " + line));
            _ground = _real.Planet(_planet.EntityId);
            if (_ground == null)
                return "the director's world does not give the test planet " + _planet.EntityId;

            _table = new ClusterTable();
            _tracker = new ClusterTracker(_table, id => MyAPIGateway.Players.TryGetSteamId(id) != 0);
            var factory = new PieceFactory(ScrapyardSession.Prefabs, new PlaceholderPool(), _tracker);
            _runner = new SpawnRunner(factory, factory, _tracker, line => _runnerLog.Add(line));
            return null;
        }

        // --- a first cluster -----------------------------------------------------------------

        private sealed class FirstCluster
        {
            public Director Director;
            public List<PlayerState> Players;
            public Recorder Recorder;
            public List<ClusterPlan> Handed;
            public List<string> Log;
            public Vector3D Start;
            public ClusterRecord Record;
            public DirectorSettings Settings;

            // The travel's plan and its job's seed: a theme, seed and site known to plan.
            public ClusterPlan Second;
            public int SecondSeed;

            // The owner each plan was handed over with.
            public List<long> Owners;
        }

        // One player on the test planet: their first evaluation gives a job, which spawns.
        private IEnumerable<string> FirstClusterPart(FirstCluster first)
        {
            first.Settings = CaseSettings();
            first.Players = new List<PlayerState>();
            first.Recorder = new Recorder();
            first.Handed = new List<ClusterPlan>();
            first.Log = new List<string>();
            first.Owners = new List<long>();
            List<ClusterPlan> handed = first.Handed;
            List<long> owners = first.Owners;
            first.Director = MakeDirector(_table, first.Players, first.Settings, 7001, new List<ISiteCheck> { first.Recorder, new GridsCheck(first.Settings.MinGridClearance), new SafeZonesCheck() },
                (given, owner, done) =>
                {
                    handed.Add(given);
                    owners.Add(owner);
                    return _runner.Spawn(given, owner, done);
                }, first.Log);

            Vector3D up = Vector3D.Normalize(Direction);
            first.Start = Standing(up);
            first.Players.Add(Player(PlayerId, first.Start));
            Use(first.Director, _runner);

            var jobs = new List<PlacementJob>();
            foreach (string step in Jobs(first.Director, jobs, 1, "the first cluster"))
                yield return step;
            if (jobs.Count == 0)
                yield return "the first cluster: waiting for the director's job gave no result";

            PlacementJob job = jobs[0];

            // Echo empties the log; the replay reads the lines of it.
            var written = new List<string>(first.Log);
            Echo(first.Log);
            if (job.State != PlacementState.Spawned || job.Id != 1)
            {
                yield return "the first cluster's job " + job.Id + " is " + job.State + ": " + job.Failure;
                yield break;
            }

            ClusterRecord record = job.Job == null ? null : _table.Cluster(job.Job.Cluster);
            if (record == null || handed.Count != 1)
            {
                yield return "the first cluster's job spawned, but the table has " + (record == null ? "no record of it" : "its record") + " and " + handed.Count + " plans were handed over";
                yield break;
            }

            first.Record = record;
            ClusterPlan plan = handed[0];

            // The circle: at least MinSpawnDistance from the player, its centre at most
            // MaxSpawnDistance, both along the surface.
            double toCentre = Travel.AlongSurface(first.Start, plan.Centre, _ground.Centre, _ground.Radius);
            double extent = PlanExtent.Of(plan);
            MyLog.Default.WriteLineAndConsole(LogPrefix + "the first cluster: theme '" + plan.Theme.Key + "', its centre " + Metres(toCentre) + " from the player, its circle " + Metres(extent)
                + ", " + job.Candidates + " candidates, the pieces " + string.Join(" ", Outcomes(job.Job)));
            if (toCentre - extent < first.Settings.MinSpawnDistance)
                yield return "the first cluster's circle is " + Metres(toCentre - extent) + " from the player along the surface, under MinSpawnDistance " + Metres(first.Settings.MinSpawnDistance);
            if (toCentre > first.Settings.MaxSpawnDistance)
                yield return "the first cluster's centre is " + Metres(toCentre) + " from the player along the surface, over MaxSpawnDistance " + Metres(first.Settings.MaxSpawnDistance);

            // Every piece added has its grids in the world and in the record.
            string pieces = PiecesIn(job.Job, record, plan);
            if (pieces != null)
                yield return "the first cluster: " + pieces;

            // Owned by the founder of the theme's faction, SCRAP's, as found in the setup:
            // handed over so, and so on the blocks that can have an owner.
            if (first.Owners.Count != 1 || first.Owners[0] != _founder)
                yield return "the first cluster was handed over with the owners " + string.Join(" ", first.Owners) + ", not with SCRAP's founder " + _founder;
            string owned = OwnedByFounder(record);
            if (owned != null)
                yield return "the first cluster: " + owned;

            PlayerTravel travel = Record(first.Director, PlayerId);
            if (travel == null || !travel.FirstUsed || travel.Open || !travel.HasPoint || travel.Point != first.Start || travel.Planet != _planet.EntityId)
                yield return "after the first cluster the player's record is not used, closed and at the player's place";

            // The log's spawning line, and the plan again from its theme, seed and site.
            string replay = Replay(written, job, plan);
            if (replay != null)
                yield return "the first cluster: " + replay;
        }

        // --- travel ----------------------------------------------------------------------------

        // The same director: a player who stays gets nothing; just under the trigger distance
        // nothing either; beyond it a second cluster, off the first one's circle.
        private IEnumerable<string> TravelPart(FirstCluster first)
        {
            Director director = first.Director;
            for (int i = 0; i < 600; i++)
            {
                yield return null;
                if (director.Jobs.Count > 0)
                {
                    yield return "a player who stayed where their first cluster put their travel point got job " + director.Jobs[0].Id + " after " + i + " ticks";
                    yield break;
                }
            }

            // Away from the first cluster, along the surface from the travel point.
            Vector3D point = Record(director, PlayerId).Point;
            Vector3D unit = Vector3D.Normalize(point - _ground.Centre);
            Vector3D away = point - first.Record.Centre;
            double trigger = first.Settings.TravelDistanceTrigger;
            Vector3D under = Standing(Turn(unit, away, (trigger - 10) / _ground.Radius));
            double along = Travel.AlongSurface(point, under, _ground.Centre, _ground.Radius);
            if (!(along < trigger) || along < trigger - 11)
            {
                yield return "the place just under the trigger distance is " + Metres(along) + " from the travel point";
                yield break;
            }

            first.Players[0] = Player(PlayerId, under);
            for (int i = 0; i < 60; i++)
            {
                yield return null;
                if (director.Jobs.Count > 0)
                {
                    yield return "a player " + Metres(along) + " along the surface from their travel point, under the trigger of " + Metres(trigger) + ", got a job";
                    yield break;
                }
            }

            Vector3D beyond = Standing(Turn(unit, away, (trigger + 500) / _ground.Radius));
            first.Players[0] = Player(PlayerId, beyond);
            int seen = first.Recorder.Asked.Count;
            var jobs = new List<PlacementJob>();
            foreach (string step in Jobs(director, jobs, 2, "the second cluster"))
                yield return step;
            if (jobs.Count == 0)
                yield return "the second cluster: waiting for the director's job gave no result";

            Echo(first.Log);
            PlacementJob job = jobs[0];
            ClusterRecord second = job.Job == null ? null : _table.Cluster(job.Job.Cluster);
            if (job.State != PlacementState.Spawned || second == null || first.Handed.Count != 2)
            {
                yield return "the second cluster's job " + job.Id + " is " + job.State + ": " + job.Failure + ", " + first.Handed.Count + " plans handed over";
                yield break;
            }

            first.Second = first.Handed[1];
            first.SecondSeed = job.Seed;

            // Off the first cluster's circle by the clearance, as the director's own check has it.
            double clearance = first.Settings.MinGridClearance;
            double apart = Vector3D.Distance(second.Centre, first.Record.Centre);
            MyLog.Default.WriteLineAndConsole(LogPrefix + "the second cluster: theme '" + second.Theme + "', " + Metres(apart) + " from the first, " + job.Candidates + " candidates");
            if (apart < second.Radius + first.Record.Radius + clearance)
                yield return "the second cluster's centre is " + Metres(apart) + " from the first's, under the two radii and the clearance, " + Metres(second.Radius + first.Record.Radius + clearance);

            // No candidate the game's checks were asked about stood on the first cluster: the
            // director's own checks, asked first, had refused any that did.
            for (int i = seen; i < first.Recorder.Asked.Count; i++)
            {
                SiteCandidate candidate = first.Recorder.Asked[i];
                if (Vector3D.Distance(candidate.Centre, first.Record.Centre) < candidate.Radius + first.Record.Radius + clearance)
                    yield return "a candidate " + Metres(Vector3D.Distance(candidate.Centre, first.Record.Centre)) + " from the first cluster passed the director's own checks";
            }

            Done(director);

            // A conflict through a director's own checks: a player at the first cluster's
            // centre, every candidate within its radius and the clearance of it. Nothing else
            // refuses: no distance to a player is asked but 1 m, so that the candidate's
            // circle, its centre the radius bound and 1 m along the surface away, never
            // reaches the player.
            var conflict = CaseSettings();
            conflict.MinPlayerDistance = 0;
            conflict.MinSpawnDistance = 1;
            conflict.MaxSpawnDistance = first.Record.Radius + clearance;
            conflict.MaxCandidatesPerJob = 24;
            var conflictPlayers = new List<PlayerState> { Player(ConflictPlayerId, first.Record.Centre) };
            var conflictLog = new List<string>();
            var conflictHanded = new List<ClusterPlan>();
            Director conflicted = MakeDirector(_table, conflictPlayers, conflict, 7003, new List<ISiteCheck> { new GridsCheck(clearance), new SafeZonesCheck() },
                (given, owner, done) =>
                {
                    conflictHanded.Add(given);
                    return _runner.Spawn(given, owner, done);
                }, conflictLog);
            Use(conflicted, _runner);
            PlacementJob conflictJob = null;
            for (int i = 0; i < MostTicksPerJob && (conflictJob == null || conflicted.Jobs.Count > 0); i++)
            {
                yield return null;
                if (conflictJob == null && conflicted.Jobs.Count > 0)
                    conflictJob = conflicted.Jobs[0];
                _state = "the conflict's job " + (conflictJob == null ? "not made yet" : conflictJob.State + " after " + conflictJob.Candidates + " candidates") + ", " + i + " ticks";
            }

            Done(conflicted);
            Echo(conflictLog);
            const string expected = "no site in 24 candidates: players 0, clusters 24,";
            if (conflictJob == null)
                yield return "the director with a player at the first cluster's centre made no job";
            else if (conflictJob.State != PlacementState.Failed || conflictJob.Candidates != 24 || conflictJob.Failure == null || !conflictJob.Failure.StartsWith(expected, StringComparison.Ordinal)
                || conflictHanded.Count != 0)
                yield return "the job of a player at the first cluster's centre is " + conflictJob.State + " after " + conflictJob.Candidates + " candidates (" + conflictJob.Failure + "), "
                    + conflictHanded.Count + " plans handed over; expected it failed with '" + expected + " …'";
            else
                MyLog.Default.WriteLineAndConsole(LogPrefix + "a player at the first cluster's centre: " + conflictJob.Failure);

            // The second cluster is not needed after this; the first one stays for the grids.
            foreach (TrackedGrid grid in second.Grids.ToArray())
            {
                IMyEntity entity = MyAPIGateway.Entities.GetEntityById(grid.EntityId);
                if (entity != null)
                    entity.Close();
            }
        }

        // --- the game's checks: grids -------------------------------------------------------------

        private IEnumerable<string> GridsPart(FirstCluster first)
        {
            var check = new GridsCheck(300);
            if (check.Name != "grids")
                yield return "the grids check is named '" + check.Name + "'";

            // Empty ground 5 km from the first cluster, on the side away from the travel, with
            // a floating object on it: the query gives the planet, voxels and the object, and
            // none of them is a grid.
            Vector3D centreUnit = Vector3D.Normalize(first.Record.Centre - _ground.Centre);
            Vector3D emptyUnit = Turn(centreUnit, first.Record.Centre - Record(first.Director, PlayerId).Point, 5000 / _ground.Radius);
            Vector3D empty = Standing(emptyUnit) - emptyUnit * 2;
            IMyEntity stone = FloatingStone(empty + emptyUnit * 1);
            yield return null;
            yield return null;

            List<string> found = Query(empty, 350);
            if (found.Exists(what => what.StartsWith("grid", StringComparison.Ordinal)))
            {
                yield return "the empty ground for the grids check has a grid within 350 m: " + string.Join(", ", found);
                yield break;
            }

            if (stone != null && !found.Exists(what => what.Contains("FloatingObject")))
                yield return "the query at the empty ground does not give the floating object made there: " + string.Join(", ", found);
            if (stone == null)
                yield return "no floating object could be made";
            string why = check.Refuse(Candidate(empty, 50));
            if (why != null)
                yield return "the grids check refuses empty ground, with " + string.Join(", ", found) + " in the query: " + why;

            // The first cluster's centre names one of its grids.
            why = check.Refuse(Candidate(first.Record.Centre, 10));
            if (why == null || !first.Record.Grids.Exists(grid => why.Contains(grid.EntityId.ToString(CultureInfo.InvariantCulture))))
                yield return "a candidate at the first cluster's centre is " + (why == null ? "not refused" : "refused without one of its grids named: " + why);

            // A long grid, its pivot at one end, and a grid made without physics.
            Vector3D along = Vector3D.Normalize(Vector3D.CalculatePerpendicularVector(emptyUnit));
            IMyCubeGrid longGrid = Row(empty + emptyUnit * 30, along, emptyUnit, 60, true);
            Vector3D noPhysicsAt = Standing(Turn(emptyUnit, along, 1000 / _ground.Radius)) + emptyUnit * 28;
            IMyCubeGrid ghost = Row(noPhysicsAt, along, Vector3D.Normalize(noPhysicsAt - _ground.Centre), 4, false);
            yield return null;
            yield return null;
            if (longGrid == null || ghost == null)
            {
                yield return "the case's grids could not be made";
                yield break;
            }

            // Just inside and just outside the clearance, off the face of the long grid's box
            // farthest from its pivot.
            double radius = 20;
            double reach = radius + 300;
            BoundingBoxD box = longGrid.WorldAABB;
            Vector3D pivot = longGrid.WorldMatrix.Translation;
            Vector3D face, normal;
            FarFace(box, pivot, out face, out normal);
            Vector3D inside = face + normal * (reach - 0.01);
            Vector3D outside = face + normal * (reach + 0.01);
            if (Vector3D.Distance(inside, pivot) <= reach + 50)
                yield return "the long grid's pivot is " + Metres(Vector3D.Distance(inside, pivot)) + " from the candidate, not far";
            if (check.Refuse(Candidate(inside, radius)) == null)
                yield return "a candidate 0.01 m inside the clearance off the long grid's box is not refused (its pivot " + Metres(Vector3D.Distance(inside, pivot)) + " away)";
            why = check.Refuse(Candidate(outside, radius));
            if (why != null)
                yield return "a candidate 0.01 m outside the clearance off the long grid's box is refused: " + why;

            var custom = new GridsCheck(123);
            double customReach = radius + 123;
            if (custom.Refuse(Candidate(face + normal * (customReach - 0.01), radius)) == null ||
                custom.Refuse(Candidate(face + normal * (customReach + 0.01), radius)) != null)
                yield return "the configured 123 m grid clearance did not separate the two faces at +/- 1 cm";

            // The grid without physics is in the query and refuses nothing.
            if (ghost.Physics != null)
                yield return "the grid made without physics has physics";
            if (!Query(ghost.WorldMatrix.Translation, 30).Contains("grid " + ghost.EntityId))
                yield return "the query does not give the grid made without physics";
            why = check.Refuse(Candidate(ghost.WorldMatrix.Translation, 10));
            if (why != null)
                yield return "the grid without physics refuses a candidate: " + why;

            // Closed: nothing refuses from the tick of the close on, though the query gives
            // the grid in that tick.
            longGrid.Close();
            bool given = Query(inside, reach).Contains("grid " + longGrid.EntityId);
            why = check.Refuse(Candidate(inside, radius));
            if (why != null)
                yield return "in the tick the long grid was closed, it still refuses: " + why;
            MyLog.Default.WriteLineAndConsole(LogPrefix + "in the tick of its close the query " + (given ? "still gives" : "no longer gives") + " the long grid");
            foreach (TrackedGrid grid in first.Record.Grids.ToArray())
            {
                IMyEntity entity = MyAPIGateway.Entities.GetEntityById(grid.EntityId);
                if (entity != null)
                    entity.Close();
            }

            why = check.Refuse(Candidate(first.Record.Centre, 10));
            if (why != null)
                yield return "in the tick the first cluster's grids were closed, its centre is still refused: " + why;
            yield return null;
            if (check.Refuse(Candidate(inside, radius)) != null || check.Refuse(Candidate(first.Record.Centre, 10)) != null)
                yield return "in the tick after the close a closed grid still refuses";
        }

        // The face of the box farthest from the point, and its outward normal; the face's
        // middle is returned.
        private static void FarFace(BoundingBoxD box, Vector3D pivot, out Vector3D face, out Vector3D normal)
        {
            Vector3D centre = box.Center;
            double best = -1;
            face = centre;
            normal = Vector3D.Zero;
            for (int axis = 0; axis < 3; axis++)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    double plane = side > 0 ? box.Max.GetDim(axis) : box.Min.GetDim(axis);
                    double distance = Math.Abs(plane - pivot.GetDim(axis));
                    if (distance <= best)
                        continue;

                    best = distance;
                    face = centre;
                    face.SetDim(axis, plane);
                    normal = Vector3D.Zero;
                    normal.SetDim(axis, side);
                }
            }
        }

        // --- the game's checks: safe zones ----------------------------------------------------------

        private IEnumerable<string> ZonesPart()
        {
            var check = new SafeZonesCheck();
            if (check.Name != "safezones")
                yield return "the safe zones check is named '" + check.Name + "'";

            // Zones 3 km apart in the air over a place of their own, at quarter metres: a
            // double holds them, so that the contact below is exact, and far from the origin
            // a float doesn't.
            Vector3D unit = Vector3D.Normalize(new Vector3D(-0.201, 0.873, -0.444));
            Vector3D b = Round(_ground.Centre + unit * (_ground.Radius + 9000)) + 0.25;
            Vector3D sphereAt = b;
            Vector3D sphereOffAt = b + new Vector3D(0, 3000, 0);
            Vector3D boxAt = b + new Vector3D(0, 6000, 0);
            Vector3D turnedAt = b + new Vector3D(0, 9000, 0);
            Vector3D turnedOffAt = b + new Vector3D(0, 12000, 0);
            var size = new Vector3(200, 100, 300);
            MatrixD turned = MatrixD.CreateFromYawPitchRoll(0.52, 0.35, 0.2);

            // A box of the largest size turned 45° about the world's z, its centre 600 m into
            // a 5 km cell of the game's lookup, so that its corner reaches 107 m into the next.
            double cellEdge = 5000 * Math.Round(b.X / 5000);
            if (Math.Abs(cellEdge) < 5000)
                cellEdge = b.X < 0 ? -10000 : 10000;
            double outward = Math.Sign(cellEdge);
            var edgeAt = new Vector3D(cellEdge + 600 * outward, b.Y + 15000, b.Z);
            Vector3D edgeCandidate = new Vector3D(cellEdge - 50 * outward, edgeAt.Y, edgeAt.Z);

            MySafeZone sphere = Zone(sphereAt, MatrixD.Identity, MySafeZoneShape.Sphere, 100, size, true);
            MySafeZone sphereOff = Zone(sphereOffAt, MatrixD.Identity, MySafeZoneShape.Sphere, 100, size, false);
            MySafeZone box = Zone(boxAt, MatrixD.Identity, MySafeZoneShape.Box, 100, size, true);
            MySafeZone turnedBox = Zone(turnedAt, turned, MySafeZoneShape.Box, 100, size, true);
            MySafeZone turnedOff = Zone(turnedOffAt, turned, MySafeZoneShape.Box, 100, size, false);
            MySafeZone edge = Zone(edgeAt, MatrixD.CreateRotationZ(Math.PI / 4), MySafeZoneShape.Box, 100, new Vector3(1000, 1000, 1000), true);
            yield return null;
            if (sphere == null || sphereOff == null || box == null || turnedBox == null || turnedOff == null || edge == null)
            {
                yield return "the case's safe zones could not be made";
                yield break;
            }

            var wrong = new List<string>();

            // A sphere of 100 m: exact contact, a hair short of it, wholly inside, missed.
            Expect(check, wrong, "the sphere, touched exactly", sphereAt + new Vector3D(150, 0, 0), 50, true);
            Expect(check, wrong, "the sphere, 1 mm short", sphereAt + new Vector3D(150, 0, 0), 49.999, false);
            Expect(check, wrong, "the sphere, a candidate wholly inside", sphereAt, 10, true);
            Expect(check, wrong, "the sphere, a candidate of radius 0 inside", sphereAt + new Vector3D(20, 0, 0), 0, true);
            Expect(check, wrong, "the sphere, missed", sphereAt + new Vector3D(200, 0, 0), 50, false);
            Expect(check, wrong, "the disabled sphere, a candidate inside", sphereOffAt, 10, false);

            // A box of 200 x 100 x 300 m not turned: exact contact on its x face.
            Expect(check, wrong, "the box, touched exactly", boxAt + new Vector3D(150, 0, 0), 50, true);
            Expect(check, wrong, "the box, 1 mm short", boxAt + new Vector3D(150, 0, 0), 49.999, false);
            Expect(check, wrong, "the box, a candidate of radius 0 inside", boxAt, 0, true);

            // The same box turned: 1 m off its x face, wholly inside, and 3 m off it near a
            // corner, inside the box's bounding sphere.
            MatrixD turnedWorld = turnedBox.WorldMatrix;
            Expect(check, wrong, "the turned box, 1 m off a face, radius 2", Vector3D.Transform(new Vector3D(101, 0, 0), turnedWorld), 2, true);
            Expect(check, wrong, "the turned box, 1 m off a face, radius 0.5", Vector3D.Transform(new Vector3D(101, 0, 0), turnedWorld), 0.5, false);
            Expect(check, wrong, "the turned box, a candidate of radius 0 inside", turnedAt, 0, true);
            Vector3D nearCorner = Vector3D.Transform(new Vector3D(103, 50, 140), turnedWorld);
            if (Vector3D.Distance(nearCorner, turnedAt) >= turnedBox.PositionComp.WorldVolume.Radius)
                wrong.Add("the point near the turned box's corner is not inside its bounding sphere");
            Expect(check, wrong, "the turned box, 3 m off near a corner, radius 2", nearCorner, 2, false);
            Expect(check, wrong, "the turned box, 3 m off near a corner, radius 3.5", nearCorner, 3.5, true);
            Expect(check, wrong, "the disabled turned box, a candidate inside", turnedOffAt, 1, false);

            // The turned box across the cell's edge: the game's lookup without the padding
            // does not give it, the check does.
            var unpadded = new List<MySafeZone>();
            MySessionComponentSafeZones.GetSafeZonesInAABB(new BoundingBoxD(edgeCandidate - 1, edgeCandidate + 1), unpadded);
            if (unpadded.Contains(edge))
                wrong.Add("the lookup without padding gives the zone across the cell's edge: the case's setup does not show what it is for");
            if (!edge.Contains(edgeCandidate))
                wrong.Add("the point across the cell's edge is not in the turned zone");
            Expect(check, wrong, "the turned box across a 5 km cell's edge", edgeCandidate, 1, true);

            // A player's point in a zone, as the world asks it.
            var buffer = new List<MySafeZone>();
            InZone(buffer, wrong, "inside the sphere", sphereAt + new Vector3D(20, 0, 0), true);
            InZone(buffer, wrong, "50 m outside the sphere", sphereAt + new Vector3D(150, 0, 0), false);
            InZone(buffer, wrong, "inside the disabled sphere", sphereOffAt, false);
            InZone(buffer, wrong, "inside the box", boxAt, true);
            InZone(buffer, wrong, "inside the turned box", turnedAt, true);
            InZone(buffer, wrong, "1 m off the turned box's face", Vector3D.Transform(new Vector3D(101, 0, 0), turnedWorld), false);
            InZone(buffer, wrong, "near the turned box's corner, in its bounding sphere", nearCorner, false);
            InZone(buffer, wrong, "inside the disabled turned box", turnedOffAt, false);
            InZone(buffer, wrong, "in the turned box across the cell's edge", edgeCandidate, true);
            if (buffer.Count != 0)
                wrong.Add("the buffer given to InEnabledZone holds " + buffer.Count + " zones after it");

            foreach (MySafeZone zone in new[] { sphere, sphereOff, box, turnedBox, turnedOff, edge })
                zone.Close();
            yield return null;

            foreach (string line in wrong)
                yield return "safe zones: " + line;
        }

        private static void InZone(List<MySafeZone> buffer, List<string> wrong, string what, Vector3D point, bool inside)
        {
            if (SafeZonesCheck.InEnabledZone(point, buffer) != inside)
                wrong.Add("a player " + what + " is " + (inside ? "not " : "") + "in an enabled zone");
        }

        private void Expect(SafeZonesCheck check, List<string> wrong, string what, Vector3D centre, double radius, bool refused)
        {
            string why = check.Refuse(Candidate(centre, radius));
            if ((why != null) != refused)
                wrong.Add(what + ": " + (why == null ? "not refused" : "refused: " + why));
        }

        // --- the real world -------------------------------------------------------------------------

        private IEnumerable<string> WorldPart()
        {
            var lines = new List<string>();
            var world = new GameDirectorWorld(line => lines.Add(line));
            _worlds.Add(world);
            var unloaded = new GameDirectorWorld(line => lines.Add(line));
            _worlds.Add(unloaded);
            unloaded.Unload();

            // No player on the test server; the list given is appended to.
            var sentinel = new PlayerState { Id = -42, Name = "sentinel" };
            var players = new List<PlayerState> { sentinel };
            world.Players(players);
            if (players.Count != 1 || players[0].Id != -42)
                yield return "the world's players on a server without players are " + players.Count + ", the sentinel " + (players.Count > 0 && players[0].Id == -42 ? "first" : "gone");

            PlanetGround ground = world.Planet(_planet.EntityId);
            if (ground == null || ground != world.Planet(_planet.EntityId))
                yield return "the world does not give the test planet, or not the same object twice";
            else if (ground.Id != _planet.EntityId || ground.Centre != _planet.PositionComp.GetPosition() || ground.Radius != _planet.AverageRadius || ground.Terrain == null
                || string.IsNullOrEmpty(ground.Info.Generator))
                yield return "the test planet as the world gives it: id " + ground.Id + ", radius " + ground.Radius + ", generator '" + ground.Info.Generator + "'";
            if (world.Planet(0) != null || world.Planet(_planet.EntityId + 1) != null)
                yield return "the world gives a planet for an id that is none";
            foreach (long id in _before)
            {
                if (world.Planet(id) != null)
                    yield return "the world gives a planet for the grid " + id;
                break;
            }

            // The player's planet: over the test planet it, far out none. The test world has
            // no other body; the moon below is the second.
            Vector3D moonWay = Vector3D.Normalize(new Vector3D(0.3, 0.9, -0.3));
            long over = world.PlanetAt(_ground.Centre + moonWay * (_ground.Radius + 1000));
            if (over != _planet.EntityId)
                yield return "1 km over the test planet the player's planet is " + over;
            long outside = world.PlanetAt(_ground.Centre + moonWay * 1e7);
            if (outside != 0)
                yield return "10000 km from the test planet the player's planet is " + outside;

            // A planet added, a moon far out: the world sees it, the unloaded one does not;
            // closed, it is gone at once.
            Vector3D farAt = _ground.Centre + moonWay * 1000000;
            IMyVoxelBase moon = MyAPIGateway.Session.VoxelMaps.SpawnPlanet("Moon", 19000, 4711, farAt);
            Vector3D offset = Vector3D.Zero;
            if (moon == null)
            {
                yield return "the moon could not be made";
                yield break;
            }

            _made.Add(moon);
            long moonId = moon.EntityId;
            PlanetGround moonGround = world.Planet(moonId);
            if (moonGround == null || moonGround.Id != moonId)
                yield return "the world does not give a planet added after it was made";
            if (unloaded.Planet(moonId) != null)
                yield return "a world that was unloaded gives a planet added after: its handlers are still called";
            if (unloaded.Planet(_planet.EntityId) == null)
                yield return "a world that was unloaded no longer gives the planet it had";

            // The place SpawnPlanet is given is not the planet's centre but, by this, where
            // the centre lands from it.
            offset = moon.PositionComp.GetPosition() - farAt;
            var moonTerrain = new PlanetTerrain((MyPlanet)moon);
            Vector3D moonCentre = moon.PositionComp.GetPosition();
            Vector3D overMoon = moonCentre + moonWay * 10000;
            Vector3D moonSurface = moonTerrain.SurfaceAt(overMoon);
            moon.Close();
            if (world.Planet(moonId) != null)
                yield return "the world gives the moon in the tick it was closed";
            Vector3D inTick = moonTerrain.SurfaceAt(overMoon);
            yield return null;
            if (world.Planet(moonId) != null)
                yield return "the world gives the moon after it was closed";

            // A plan or a job that still runs asks the ground of a planet that is gone: the
            // game answers without an exception, first as before, then with the world's origin.
            Vector3D deleted = moonTerrain.SurfaceAt(overMoon);
            MyLog.Default.WriteLineAndConsole(LogPrefix + "the closed moon's ground: " + Metres(Vector3D.Distance(moonSurface, moonCentre)) + " from its centre before, "
                + Metres(Vector3D.Distance(inTick, moonCentre)) + " in the tick of the close, and " + deleted + " a tick later");
            if (moonSurface != inTick)
                yield return "in the tick it was closed the moon's ground is " + inTick + ", before " + moonSurface;
            if (deleted != Vector3D.Zero)
                yield return "a tick after the moon was closed its ground is " + deleted + ", expected the world's origin as read";
            NotePlanOnDeleted(moonTerrain, moonSurface);
            MyLog.Default.WriteLineAndConsole(LogPrefix + "a moon was added and closed: the world followed it; its centre lands " + Metres(offset.Length()) + " from the place given");

            // A moon inside the test planet's gravity, and a point 1.5 km over it on the side
            // of the test planet: in both gravities, the moon's ground the nearer.
            var gravity = _planet.Components.Get<MyGravityProviderComponent>();
            double limit = gravity.GravityLimit;
            Vector3D innerAt = _ground.Centre + moonWay * (limit - 2000);
            IMyVoxelBase inner = MyAPIGateway.Session.VoxelMaps.SpawnPlanet("Moon", 19000, 4712, innerAt - offset);
            if (inner == null)
            {
                yield return "the moon inside the test planet's gravity could not be made";
                yield break;
            }

            _made.Add(inner);
            PlanetGround innerGround = world.Planet(inner.EntityId);
            if (innerGround == null)
            {
                yield return "the world does not give the moon inside the test planet's gravity";
            }
            else
            {
                Vector3D both = innerGround.Centre - moonWay * (innerGround.Radius + 1500);
                var innerGravity = ((MyPlanet)inner).Components.Get<MyGravityProviderComponent>();
                double overTest = Vector3D.Distance(both, _ground.Centre) - _ground.Radius;
                MyLog.Default.WriteLineAndConsole(LogPrefix + "the test planet's gravity reaches " + Metres(limit) + " from its centre; a moon of radius " + Metres(innerGround.Radius)
                    + " stands with its centre " + Metres(Vector3D.Distance(innerGround.Centre, _ground.Centre)) + " from it; the point between is " + Metres(overTest)
                    + " over the test planet's average ground and 1500 m over the moon's");
                if (!gravity.IsPositionInRange(both) || innerGravity == null || !innerGravity.IsPositionInRange(both) || overTest < 5000)
                    yield return "the point over the moon is not in both gravities, well over the test planet: the case's setup does not show the choice (in the test planet's gravity: "
                        + gravity.IsPositionInRange(both) + ", the moon's gravity " + (innerGravity == null ? "none" : "reaching " + Metres(innerGravity.GravityLimit) + ", in it: " + innerGravity.IsPositionInRange(both)) + ")";
                else if (world.PlanetAt(both) != inner.EntityId)
                    yield return "in the gravities of both, 1500 m over the moon, the player's planet is " + world.PlanetAt(both) + ", not the moon " + inner.EntityId;
            }

            inner.Close();
            yield return null;

            foreach (string line in lines)
                yield return "the world wrote: " + line;

            world.Unload();

            // The session's own director runs, on as its settings have it.
            if (ScrapyardSession.Director == null)
                yield return "the session has no director";
            else if (!ScrapyardSession.Director.Enabled)
                yield return "the session's director is off";
        }

        // --- the budget ---------------------------------------------------------------------------

        // A director and a runner of the part's own, as the session has them: the runner's own
        // plan, made in the tick the director's job takes its first step, gets in each tick
        // what the director left of the tick's budget, and goes as far as a plan job given
        // just that. Some ticks hand over a work the case sets instead, so that a rest of 0
        // and one below 0 are seen whatever the director does; the log says which ticks were
        // whose. What runs is the session's own update, ScrapyardSession.UpdateEngine.
        private IEnumerable<string> BudgetPart(FirstCluster first)
        {
            _budgetTable = new ClusterTable();
            _budgetTracker = new ClusterTracker(_budgetTable, id => false);
            _held = new HeldStarts();
            _budgetRunner = new SpawnRunner(new PieceFactory(ScrapyardSession.Prefabs, new PlaceholderPool(), _budgetTracker), _held, _budgetTracker, line => _runnerLog.Add(line),
                settings: new Engine.Settings.WorldSettings { SamplesPerTick = TestSamples });

            // A spawn already running, its one piece never in the world until the end.
            var running = new ClusterPlan { Site = _ground.Centre, Centre = _ground.Centre, Up = Vector3D.Up, Radius = 10 };
            running.Pieces.Add(new PlannedPiece { Structure = new StructureDef { Mod = "ScrapyardTests", Id = "Held", Piece = new PieceMeasure { Blocks = 10 } }, Kind = PieceKind.Anchor, World = MatrixD.Identity });
            SpawnJob runningJob = _budgetRunner.Spawn(running, 0, null);

            // A step that starts a piece does not look at it: from the next tick on it is looked at.
            yield return null;
            if (runningJob.State != SpawnState.Running || _held.Looks != 0)
            {
                yield return "the budget: the running spawn is " + runningJob.State + " with " + _held.Looks + " looks after its first tick";
                yield break;
            }

            DirectorSettings settings = CaseSettings();
            var players = new List<PlayerState>();
            var log = new List<string>();
            Director director = MakeDirector(_budgetTable, players, settings, 7002, null, _budgetRunner.Spawn, log);
            Use(director, _budgetRunner);

            // The runner's plan is the travel's second cluster planned again: its theme, seed
            // and site are known to plan, so it runs long enough. A plan of some other place
            // may be refused after a few spots (a run had one end after 49 samples).
            if (first.Second == null)
            {
                yield return "the budget: the travel part gave no plan to plan again";
                yield break;
            }

            ThemeDef theme = first.Second.Theme;
            Vector3D site = first.Second.Site;
            RolledCluster rolled = ClusterRoll.Roll(ScrapyardSession.Content, theme, _ground.Info, first.SecondSeed);
            var counted = new CountingTerrain(new PlanetTerrain(_planet));
            var reference = new CountingTerrain(new PlanetTerrain(_planet));
            var referenceJob = new PlanJob(rolled, reference, site);

            // First ticks with a rest the case sets: 0, below 0 and above 0. The one above 0 is
            // 1, one spot, so that the plan still runs when the director plans.
            var kinds = new List<string>();
            int[] forced = { TestSamples, TestSamples + 150, TestSamples - 1 };
            string rejected = null;
            int calls = 0;
            ClusterPlan given = null;
            SpawnJob planSpawn = null;
            _budgetRunner.PlanAndSpawn(rolled, counted, site, _founder, (plan, job, why) =>
            {
                calls++;
                rejected = why;
                given = plan;
                planSpawn = job;
            });
            int looks = _held.Looks;
            var wrong = new List<string>();
            int tick = 0;
            for (; tick < forced.Length; tick++)
            {
                _forced = forced[tick];
                yield return null;
                Compare(referenceJob, counted, reference, "set", kinds, wrong, ref looks);
            }

            // A tick in which the director throws: the session's update hands it to its
            // caught, gives the runner's plans nothing and still steps the running spawn.
            int samplesBefore = counted.Samples;
            _throwOnce = true;
            yield return null;
            Compare(referenceJob, counted, reference, "the director threw", kinds, wrong, ref looks);
            if (_thrownCaught != 1)
                wrong.Add("the director's exception reached the caught callback " + _thrownCaught + " times, not once");
            if (counted.Samples != samplesBefore)
                wrong.Add("in the tick the director threw, the runner's plan took " + (counted.Samples - samplesBefore) + " samples");

            // Then a player on fresh ground. Until the director has made the player's job, the
            // case holds the rest at 0, so that the runner's plan still runs when the job takes
            // its first step, in the update after the one that made it.
            players.Add(Player(BudgetPlayerId, Standing(Vector3D.Normalize(new Vector3D(0.712, 0.221, 0.665)))));
            _forced = TestSamples;
            int start = _tick;
            while (director.Jobs.Count == 0 && _tick - start < 600 && wrong.Count == 0)
            {
                yield return null;
                Compare(referenceJob, counted, reference, "set, no job yet", kinds, wrong, ref looks);
                _state = "the budget: waiting for the director's job, " + (_tick - start) + " ticks; the runner's plan has taken " + counted.Samples + " samples";
            }

            _forced = null;
            if (director.Jobs.Count == 0 || director.Jobs[0].Candidates > 0)
                wrong.Add(director.Jobs.Count == 0 ? "the director made no job within 600 ticks" : "the director's job had planned before the case let it give the rest");

            // The director's own: what it handed over is the work it did in the tick.
            start = _tick;
            bool planned = false;
            while (referenceJob.State == PlanState.Running && _tick - start < 600)
            {
                yield return null;
                _state = "the budget: the runner's plan running, " + (_tick - start) + " ticks, " + counted.Samples + " samples; the director's jobs: " + Seen(new List<PlacementJob>(director.Jobs));
                planned |= _handed > 0;
                Compare(referenceJob, counted, reference, _handed > 0 ? "the director's" : "the director's, it did no work", kinds, wrong, ref looks);
                if (wrong.Count > 0)
                    break;
            }

            MyLog.Default.WriteLineAndConsole(LogPrefix + "the budget: " + string.Join("; ", kinds));
            foreach (string line in wrong)
                yield return "the budget: " + line;
            if (!planned)
                yield return "the budget: the director did no work while the runner's plan ran";
            if (referenceJob.State == PlanState.Running)
                yield return "the budget: the runner's plan did not end within 600 ticks";
            else if (referenceJob.State != PlanState.Planned || rejected != null)
                yield return "the budget: the travel's plan, planned again, was " + referenceJob.State + ": " + (rejected ?? referenceJob.Rejection);

            // The pieces come; the director's spawn, if it has one, the running one and the
            // spawn of the runner's plan end, and the plan's callback comes.
            _held.Release = true;
            start = _tick;
            while (runningJob.State == SpawnState.Running || director.Jobs.Count > 0 || calls == 0)
            {
                if (_tick - start > 120)
                {
                    yield return "the budget: 120 ticks after the pieces were let come, the running spawn is " + Spawn(runningJob) + ", the director's jobs " + Seen(new List<PlacementJob>(director.Jobs))
                        + ", the runner's plan's callback came " + calls + " times";
                    Echo(log);
                    Done(director);
                    yield break;
                }

                yield return null;
                _state = "the budget: after the release, the running spawn " + runningJob.State + ", " + director.Jobs.Count + " director's jobs, the plan's callback " + calls + " times";
            }

            Echo(log);
            Done(director);

            // The running spawn ended by coming, not by failing.
            if (runningJob.State != SpawnState.Done || runningJob.Outcomes.Count != 1 || runningJob.Outcomes[0] != PieceOutcome.Added)
                yield return "the budget: after the pieces were let come, the running spawn ended " + Spawn(runningJob) + ", expected Done with its anchor Added";

            // The plan the runner handed back is the one a plan job given just the rest made.
            yield return null;
            string handedBack = Same(given, referenceJob.Plan);
            if (calls != 1)
                yield return "the budget: the runner's plan's callback came " + calls + " times";
            else if (rejected != null || planSpawn == null || planSpawn.State != SpawnState.Done)
                yield return "the budget: the runner's plan ended with " + (rejected ?? "its spawn " + (planSpawn == null ? "missing" : planSpawn.State.ToString()));
            else if (handedBack != null)
                yield return "the budget: the plan the runner handed back is not the reference's: " + handedBack;
        }

        // "Done, pieces Added (failures)".
        private static string Spawn(SpawnJob job)
        {
            return job.State + ", pieces " + string.Join(" ", Outcomes(job)) + (job.Failures.Count > 0 ? " (" + string.Join("; ", job.Failures) + ")" : "");
        }

        // Null when the two plans are the same in every field, their pieces and dropped
        // pieces too; else the first field that differs, with its two values.
        private static string Same(ClusterPlan a, ClusterPlan b)
        {
            if (a == null || b == null)
                return a == null ? "no plan was handed back" : "the reference has no plan";
            string differs = Field("theme", a.Theme == b.Theme, Key(a.Theme), Key(b.Theme))
                ?? Field("seed", a.Seed == b.Seed, a.Seed, b.Seed)
                ?? Field("plan seed", a.PlanSeed == b.PlanSeed, a.PlanSeed, b.PlanSeed)
                ?? Field("loot seed", a.LootSeed == b.LootSeed, a.LootSeed, b.LootSeed)
                ?? Field("site", a.Site == b.Site, a.Site, b.Site)
                ?? Field("centre", a.Centre == b.Centre, a.Centre, b.Centre)
                ?? Field("up", a.Up == b.Up, a.Up, b.Up)
                ?? Field("radius", SameNumber(a.Radius, b.Radius), a.Radius, b.Radius)
                ?? Field("radius bound", SameNumber(a.RadiusBound, b.RadiusBound), a.RadiusBound, b.RadiusBound)
                ?? Field("number of pieces", a.Pieces.Count == b.Pieces.Count, a.Pieces.Count, b.Pieces.Count)
                ?? Field("number of dropped pieces", a.Dropped.Count == b.Dropped.Count, a.Dropped.Count, b.Dropped.Count);
            if (differs != null)
                return differs;

            for (int i = 0; i < a.Pieces.Count; i++)
            {
                differs = Differs(a.Pieces[i], b.Pieces[i]);
                if (differs != null)
                    return "piece " + i + ": " + differs;
            }

            for (int i = 0; i < a.Dropped.Count; i++)
            {
                DroppedPiece x = a.Dropped[i], y = b.Dropped[i];
                differs = Field("structure", x.Structure == y.Structure, Key(x.Structure), Key(y.Structure))
                    ?? Field("slot", x.Slot == y.Slot, Slot(x.Slot), Slot(y.Slot))
                    ?? Field("parent", x.Parent == y.Parent, x.Parent, y.Parent)
                    ?? Field("reason", x.Reason == y.Reason, "'" + x.Reason + "'", "'" + y.Reason + "'");
                if (differs != null)
                    return "dropped piece " + i + ": " + differs;
            }

            return null;
        }

        // Every field of a placed piece. A plain pinned piece has no number as its bottom,
        // so no number equals no number here.
        private static string Differs(PlannedPiece x, PlannedPiece y)
        {
            return Field("structure", x.Structure == y.Structure, Key(x.Structure), Key(y.Structure))
                ?? Field("slot", x.Slot == y.Slot, Slot(x.Slot), Slot(y.Slot))
                ?? Field("kind", x.Kind == y.Kind, x.Kind, y.Kind)
                ?? Field("parent", x.Parent == y.Parent, x.Parent, y.Parent)
                ?? Field("line", x.Line == y.Line, x.Line, y.Line)
                ?? Field("line by offset", x.LineByOffset == y.LineByOffset, x.LineByOffset, y.LineByOffset)
                ?? Field("world", x.World == y.World, x.World, y.World)
                ?? Field("spot", x.Spot == y.Spot, x.Spot, y.Spot)
                ?? Field("heading", SameNumber(x.Heading, y.Heading), x.Heading, y.Heading)
                ?? Field("footprint centre", x.Footprint.Centre == y.Footprint.Centre, x.Footprint.Centre, y.Footprint.Centre)
                ?? Field("footprint half", x.Footprint.Half == y.Footprint.Half, x.Footprint.Half, y.Footprint.Half)
                ?? Field("footprint heading", SameNumber(x.Footprint.Heading, y.Footprint.Heading), x.Footprint.Heading, y.Footprint.Heading)
                ?? Field("bottom", SameNumber(x.Bottom, y.Bottom), x.Bottom, y.Bottom);
        }

        // Null when the field is the same; else "<name> <one> against <other>".
        private static string Field(string name, bool same, object one, object other)
        {
            return same ? null : name + " " + Shown(one) + " against " + Shown(other);
        }

        private static string Shown(object value)
        {
            if (value is double)
                return ((double)value).ToString("R", CultureInfo.InvariantCulture);
            return value == null ? "null" : value.ToString();
        }

        private static bool SameNumber(double one, double other)
        {
            return one == other || double.IsNaN(one) && double.IsNaN(other);
        }

        private static string Key(Definition definition)
        {
            return definition == null ? "none" : definition.Key;
        }

        // Slots are compared as objects; two with the same mod and pool are told apart by
        // their file and place in the content only by the object.
        private static string Slot(SlotDef slot)
        {
            return slot == null ? "none" : "the slot of " + slot.Mod + " on '" + slot.Ref + "' (" + slot.File + ", object " + slot.GetHashCode().ToString(CultureInfo.InvariantCulture) + ")";
        }

        // One tick of the runner's plan against the reference given the same rest. Called in
        // the step after the tick's runner update, with what that tick handed over.
        private void Compare(PlanJob referenceJob, CountingTerrain counted, CountingTerrain reference, string whose, List<string> kinds, List<string> wrong, ref int looks)
        {
            int rest = TestSamples - _handed;
            if (referenceJob.State == PlanState.Running && rest > 0)
                referenceJob.Step(rest);

            string kind = rest > 0 ? "rest above 0" : rest == 0 ? "rest 0" : "rest below 0";
            kinds.Add(whose + ": " + kind + " (" + rest + "), samples " + counted.Samples);
            if (counted.Samples != reference.Samples)
                wrong.Add("with a rest of " + rest + " (" + whose + ") the runner's plan has taken " + counted.Samples + " samples, a plan job given just the rest " + reference.Samples);

            // The running spawn was looked at in this tick too.
            if (_held.Looks == looks)
                wrong.Add("with a rest of " + rest + " (" + whose + ") the running spawn was not looked at");
            looks = _held.Looks;
        }

        // --- helpers --------------------------------------------------------------------------------

        // The settings of the case's directors: every attempt rolls yes, a failed one waits a
        // second, players are looked at every 10 ticks, and no cooldown holds a second cluster.
        // The clearance is small, so that heights in the ground hardly count in the conflict's ring.
        private static DirectorSettings CaseSettings()
        {
            return new DirectorSettings
            {
                SpawnChancePerTrigger = 1,
                RetryDelayTicks = 60,
                RunIntervalTicks = 10,
                EvaluationIntervalTicks = 10,
                MaxCandidatesPerJob = 200,
                SpawnCooldownTicks = 0,
                MinGridClearance = 300,
            };
        }

        private Director MakeDirector(ClusterTable table, List<PlayerState> players, DirectorSettings settings, int seed, List<ISiteCheck> checks, Func<ClusterPlan, long, Action<SpawnJob>, SpawnJob> spawn, List<string> log)
        {
            foreach (string warning in settings.Warnings())
                MyLog.Default.WriteLineAndConsole(LogPrefix + "the case's settings warn: " + warning);
            var director = new Director(ScrapyardSession.Content, table, new CaseWorld(_real, players), new GameFactions(), checks, spawn, settings, new Random(seed), line => log.Add(line));
            _directors.Add(director);
            return director;
        }

        private void Use(Director director, SpawnRunner runner)
        {
            _director = director;
            _directed = runner;
        }

        private void Done(Director director)
        {
            director.Unload();
            if (_director == director)
            {
                _director = null;
                _directed = null;
            }
        }

        // Waits for the director's next job and its end, watching every tick. Gives the jobs
        // seen: the part means one job, and a second one, or one that failed, is wrong.
        private IEnumerable<string> Jobs(Director director, List<PlacementJob> jobs, long id, string what)
        {
            int start = _tick;
            while (true)
            {
                if (_tick - start > MostTicksPerJob)
                {
                    yield return what + ": no job of the director ended within " + MostTicksPerJob + " ticks; " + Seen(jobs);
                    jobs.Clear();
                    yield break;
                }

                yield return null;
                foreach (PlacementJob job in director.Jobs)
                {
                    if (!jobs.Contains(job))
                        jobs.Add(job);
                }

                _state = what + ": " + (_tick - start) + " ticks waiting for job " + id + "; " + Seen(jobs);

                if (jobs.Count > 1 || jobs.Count == 1 && (jobs[0].Id != id || jobs[0].State == PlacementState.Failed))
                {
                    yield return what + ": the director's jobs were not the one meant: " + Seen(jobs);
                    jobs.Clear();
                    yield break;
                }

                if (jobs.Count == 1 && director.Jobs.Count == 0)
                    yield break;
            }
        }

        private static string Seen(List<PlacementJob> jobs)
        {
            var seen = new List<string>();
            foreach (PlacementJob job in jobs)
                seen.Add("job " + job.Id + " " + job.State + (job.Failure != null ? " (" + job.Failure + ")" : ""));
            return seen.Count == 0 ? "none seen" : string.Join(", ", seen);
        }

        private static List<string> Outcomes(SpawnJob job)
        {
            var outcomes = new List<string>();
            if (job == null)
                return outcomes;
            foreach (PieceOutcome outcome in job.Outcomes)
                outcomes.Add(outcome.ToString());
            return outcomes;
        }

        // Each piece added has in the record, each once, the prefab's grids that processing
        // left blocks in (and any part of an own split, grid -1), each in the world. Null when so.
        private static string PiecesIn(SpawnJob job, ClusterRecord record, ClusterPlan plan)
        {
            for (int i = 0; i < job.Outcomes.Count; i++)
            {
                if (job.Outcomes[i] != PieceOutcome.Added)
                    continue;

                int piece = i;
                List<TrackedGrid> grids = record.Grids.FindAll(grid => grid.Piece == piece);
                var expected = new List<int>();
                var measured = plan.Pieces[i].Structure.Piece.Grids;
                for (int g = 0; g < measured.Count; g++)
                {
                    if (measured[g].Blocks > 0)
                        expected.Add(g);
                }

                var found = new List<int>();
                foreach (TrackedGrid grid in grids)
                {
                    if (grid.Grid >= 0)
                        found.Add(grid.Grid);
                }

                found.Sort();
                if (string.Join(" ", found) != string.Join(" ", expected))
                    return "piece " + i + " (" + plan.Pieces[i].Structure.Key + ") was added with the prefab's grids " + string.Join(" ", found) + " in the record, expected " + string.Join(" ", expected);
                foreach (TrackedGrid grid in grids)
                {
                    IMyEntity entity = MyAPIGateway.Entities.GetEntityById(grid.EntityId);
                    if (entity == null || entity.MarkedForClose)
                        return "the grid " + grid.EntityId + " of piece " + i + " is not in the world";
                }
            }

            foreach (TrackedGrid grid in record.Grids)
            {
                if (grid.Piece < 0 || grid.Piece >= job.Outcomes.Count || job.Outcomes[grid.Piece] != PieceOutcome.Added)
                    return "the record has a grid of piece " + grid.Piece + ", which was not added";
            }

            return null;
        }

        // Every block of the record's ownable grids that has an owner is owned by SCRAP's
        // founder, and there is such a block. Null when so.
        private string OwnedByFounder(ClusterRecord record)
        {
            int owned = 0;
            foreach (TrackedGrid tracked in record.Grids)
            {
                var grid = MyAPIGateway.Entities.GetEntityById(tracked.EntityId) as IMyCubeGrid;
                if (!tracked.Ownable || grid == null)
                    continue;

                var blocks = new List<IMySlimBlock>();
                grid.GetBlocks(blocks, block => block.FatBlock != null && block.FatBlock.OwnerId != 0);
                foreach (IMySlimBlock block in blocks)
                {
                    if (block.FatBlock.OwnerId != _founder)
                        return "the block '" + block.FatBlock.DisplayNameText + "' of grid " + tracked.EntityId + " is owned by " + block.FatBlock.OwnerId + ", not by SCRAP's founder " + _founder;
                    owned++;
                }
            }

            return owned == 0 ? "no block of an ownable grid has an owner" : null;
        }

        // The job's spawning line, and the plan made again from its theme, seed and site.
        private string Replay(List<string> log, PlacementJob job, ClusterPlan plan)
        {
            string head = "Scrapyard: director: job " + job.Id + " for player " + job.Player + ": spawning the theme '";
            string line = log.Find(entry => entry.StartsWith(head, StringComparison.Ordinal));
            if (line == null)
                return "the director's log has no spawning line for job " + job.Id;

            int quote = line.IndexOf('\'', head.Length);
            string key = quote < 0 ? "" : line.Substring(head.Length, quote - head.Length);

            // "with seed <n> at <x> <y> <z>"
            string[] words = quote < 0 ? new string[0] : line.Substring(quote + 1).Trim().Split(' ');
            int seed;
            double x, y, z;
            CultureInfo invariant = CultureInfo.InvariantCulture;
            if (words.Length != 7 || words[0] != "with" || words[1] != "seed" || words[3] != "at" || !int.TryParse(words[2], NumberStyles.Integer, invariant, out seed)
                || !double.TryParse(words[4], NumberStyles.Float, invariant, out x) || !double.TryParse(words[5], NumberStyles.Float, invariant, out y)
                || !double.TryParse(words[6], NumberStyles.Float, invariant, out z))
                return "the spawning line can't be read: " + line;

            ThemeDef theme;
            if (!ScrapyardSession.Content.Themes.TryGetValue(key, out theme))
                return "the spawning line's theme '" + key + "' is not in the content";
            var site = new Vector3D(x, y, z);
            if (seed != job.Seed || site != plan.Site || theme != plan.Theme)
                return "the spawning line does not give the job's seed, the plan's site and theme: " + line;

            var again = new PlanJob(ClusterRoll.Roll(ScrapyardSession.Content, theme, _ground.Info, seed), _ground.Terrain, site);
            while (again.Step(100000) == PlanState.Running)
            {
            }

            if (again.State != PlanState.Planned)
                return "planned again from the spawning line, the plan was " + again.State + ": " + again.Rejection;
            ClusterPlan copy = again.Plan;
            if (copy.Pieces.Count != plan.Pieces.Count || copy.Dropped.Count != plan.Dropped.Count)
                return "planned again from the spawning line: " + copy.Pieces.Count + " pieces and " + copy.Dropped.Count + " dropped, the job's plan " + plan.Pieces.Count + " and " + plan.Dropped.Count;
            for (int i = 0; i < plan.Pieces.Count; i++)
            {
                PlannedPiece a = plan.Pieces[i], b = copy.Pieces[i];
                if (a.Structure != b.Structure || a.Parent != b.Parent || a.Kind != b.Kind || a.World != b.World)
                    return "planned again from the spawning line, piece " + i + " differs: " + a.Structure.Key + " parent " + a.Parent + " against " + b.Structure.Key + " parent " + b.Parent;
            }

            for (int i = 0; i < plan.Dropped.Count; i++)
            {
                DroppedPiece a = plan.Dropped[i], b = copy.Dropped[i];
                if (a.Structure != b.Structure || a.Slot != b.Slot || a.Parent != b.Parent || a.Reason != b.Reason)
                    return "planned again from the spawning line, dropped piece " + i + " differs";
            }

            return null;
        }

        private static PlayerTravel Record(Director director, long id)
        {
            foreach (PlayerTravel record in director.Players)
            {
                if (record.Id == id)
                    return record;
            }

            return null;
        }

        private PlayerState Player(long id, Vector3D position)
        {
            return new PlayerState { Id = id, Name = "case player " + id, Alive = true, Position = position, Planet = _planet.EntityId };
        }

        private static SiteCandidate Candidate(Vector3D centre, double radius)
        {
            return new SiteCandidate { Job = 99, Player = PlayerId, Centre = centre, Radius = radius };
        }

        // 2 m over the ground, on the line from the planet's centre through the unit vector:
        // a place whose distance along the surface is the angle's.
        private Vector3D Standing(Vector3D unit)
        {
            Vector3D ground = _ground.Terrain.SurfaceAt(_ground.Centre + unit * _ground.Radius);
            return _ground.Centre + unit * ((ground - _ground.Centre).Length() + 2);
        }

        // The unit vector turned by the angle towards the level part of the other.
        private static Vector3D Turn(Vector3D unit, Vector3D toward, double angle)
        {
            Vector3D level = Vector3D.Normalize(toward - unit * toward.Dot(unit));
            return Vector3D.Normalize(unit * Math.Cos(angle) + level * Math.Sin(angle));
        }

        private static Vector3D Round(Vector3D point)
        {
            return new Vector3D(Math.Round(point.X), Math.Round(point.Y), Math.Round(point.Z));
        }

        // What the game's query gives within the radius: "grid <id>", or the entity's type.
        private static List<string> Query(Vector3D centre, double radius)
        {
            var sphere = new BoundingSphereD(centre, radius);
            var found = new List<MyEntity>();
            MyGamePruningStructure.GetAllTopMostEntitiesInSphere(ref sphere, found, MyEntityQueryType.Both);
            var names = new List<string>();
            foreach (MyEntity entity in found)
                names.Add(entity is IMyCubeGrid ? "grid " + entity.EntityId : entity.GetType().Name);
            return names;
        }

        // A static row of large armour blocks along the direction, its pivot at the first block.
        private IMyCubeGrid Row(Vector3D at, Vector3D along, Vector3D up, int blocks, bool physics)
        {
            Vector3D forward = Vector3D.Normalize(Vector3D.Cross(up, along));
            var grid = new MyObjectBuilder_CubeGrid
            {
                GridSizeEnum = MyCubeSize.Large,
                IsStatic = true,
                CreatePhysics = physics,
                PersistentFlags = MyPersistentEntityFlags2.InScene | MyPersistentEntityFlags2.CastShadows,
                PositionAndOrientation = new MyPositionAndOrientation(at, forward, up),
                DisplayName = "director-spawns " + (physics ? "row" : "row without physics"),
            };

            // The grid's x runs along: its right is the cross of forward and up.
            for (int i = 0; i < blocks; i++)
            {
                var block = (MyObjectBuilder_CubeBlock)MyObjectBuilderSerializer.CreateNewObject(new MyDefinitionId(typeof(MyObjectBuilder_CubeBlock), "LargeBlockArmorBlock"));
                block.Min = new SerializableVector3I(i, 0, 0);
                grid.CubeBlocks.Add(block);
            }

            MyAPIGateway.Entities.RemapObjectBuilder(grid);
            var made = MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(grid) as IMyCubeGrid;
            if (made != null)
                _made.Add(made);
            return made;
        }

        private IMyEntity FloatingStone(Vector3D at)
        {
            var stone = MyObjectBuilderSerializer.CreateNewObject<MyObjectBuilder_Ore>("Stone");
            var builder = new MyObjectBuilder_FloatingObject
            {
                Item = new MyObjectBuilder_InventoryItem { Amount = 1, PhysicalContent = stone },
                PersistentFlags = MyPersistentEntityFlags2.InScene,
                PositionAndOrientation = new MyPositionAndOrientation(at, Vector3.Forward, Vector3.Up),
            };
            MyAPIGateway.Entities.RemapObjectBuilder(builder);
            IMyEntity made = MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(builder);
            if (made != null)
                _made.Add(made);
            return made;
        }

        private MySafeZone Zone(Vector3D at, MatrixD turn, MySafeZoneShape shape, float radius, Vector3 size, bool enabled)
        {
            var builder = new MyObjectBuilder_SafeZone
            {
                Enabled = enabled,
                Shape = shape,
                Radius = radius,
                Size = size,
                PersistentFlags = MyPersistentEntityFlags2.InScene,
                PositionAndOrientation = new MyPositionAndOrientation(at, turn.Forward, turn.Up),
                DisplayName = "director-spawns zone",
            };
            MyAPIGateway.Entities.RemapObjectBuilder(builder);
            var zone = MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(builder) as MySafeZone;
            if (zone != null)
                _made.Add(zone);
            return zone;
        }

        // The director's lines, echoed into the game's log: they show what it did.
        private static void Echo(List<string> log)
        {
            foreach (string line in log)
                MyLog.Default.WriteLineAndConsole(LogPrefix + "the case's director wrote: " + line);
            log.Clear();
        }

        // What the planner makes of the ground of a planet that is gone: noted, not asserted.
        private static void NotePlanOnDeleted(PlanetTerrain terrain, Vector3D site)
        {
            StructureDef truck = null;
            foreach (StructureDef structure in ScrapyardSession.Content.Structures.Values)
            {
                if (structure.Prefab == "(NPC-SY) KCLang Truck #03")
                    truck = structure;
            }

            if (truck == null)
                return;
            var plan = new PlanJob(ClusterRoll.RollStructure(ScrapyardSession.Content, truck, terrain.Info, 1), terrain, site);
            int steps = 0;
            while (plan.Step(int.MaxValue) == PlanState.Running && ++steps < 1000)
            {
            }

            MyLog.Default.WriteLineAndConsole(LogPrefix + "a truck planned on the closed moon: " + plan.State
                + (plan.State == PlanState.Planned ? " at " + plan.Plan.Pieces[0].World.Translation : ", " + plan.Rejection));
        }

        private static string Metres(double value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture) + " m";
        }

        private List<IMyCubeGrid> Mine()
        {
            var mine = new List<IMyCubeGrid>();
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities, entity => entity is IMyCubeGrid);
            foreach (IMyEntity entity in entities)
            {
                if (!_before.Contains(entity.EntityId) && !entity.MarkedForClose)
                    mine.Add((IMyCubeGrid)entity);
            }

            return mine;
        }

        // Ends what may still run, so that nothing arrives after the sweep. Returns how many
        // grids were left. Each step is tried whatever one before it threw, the directors
        // before the worlds, trackers and runners; the first exception leaves afterwards.
        private int CleanUp()
        {
            int left = 0;
            var steps = new List<Action>();
            foreach (Director director in _directors)
            {
                Director each = director;
                steps.Add(() => each.Unload());
            }

            _directors.Clear();
            _director = null;
            _directed = null;
            GameDirectorWorld real = _real;
            _real = null;
            if (real != null)
                steps.Add(() => real.Unload());
            foreach (GameDirectorWorld world in _worlds)
            {
                GameDirectorWorld each = world;
                steps.Add(() => each.Unload());
            }

            _worlds.Clear();
            foreach (ClusterTracker tracker in new[] { _tracker, _budgetTracker })
            {
                if (tracker != null)
                    steps.Add(() => tracker.Unload());
            }

            foreach (SpawnRunner runner in new[] { _runner, _budgetRunner })
            {
                if (runner != null)
                    steps.Add(() => runner.Unload());
            }

            _tracker = null;
            _budgetTracker = null;
            _runner = null;
            _budgetRunner = null;
            foreach (IMyEntity entity in _made)
            {
                IMyEntity each = entity;
                steps.Add(() =>
                {
                    if (!each.MarkedForClose)
                        each.Close();
                });
            }

            _made.Clear();
            steps.Add(() =>
            {
                List<IMyCubeGrid> mine = Mine();
                foreach (IMyCubeGrid grid in mine)
                {
                    MyLog.Default.WriteLineAndConsole(LogPrefix + "left in the world, closed: grid " + grid.EntityId + " '" + grid.DisplayName + "'");
                    grid.Close();
                }

                left = mine.Count;
            });
            Calls.Each(steps.Count, i => steps[i]());
            return left;
        }

        // --- the case's parts of the world ------------------------------------------------------------

        // The game's planets, the case's players.
        private sealed class CaseWorld : IDirectorWorld
        {
            private readonly GameDirectorWorld _real;
            private readonly List<PlayerState> _players;

            public CaseWorld(GameDirectorWorld real, List<PlayerState> players)
            {
                _real = real;
                _players = players;
            }

            public void Players(List<PlayerState> into)
            {
                into.AddRange(_players);
            }

            public PlanetGround Planet(long id)
            {
                return _real.Planet(id);
            }
        }

        // Asked first of the game's checks: keeps every candidate and refuses none.
        private sealed class Recorder : ISiteCheck
        {
            public readonly List<SiteCandidate> Asked = new List<SiteCandidate>();

            public string Name
            {
                get { return "recorder"; }
            }

            public string Refuse(SiteCandidate candidate)
            {
                Asked.Add(candidate);
                return null;
            }
        }

        // A terrain that counts its samples.
        private sealed class CountingTerrain : ITerrain
        {
            private readonly ITerrain _real;

            public CountingTerrain(ITerrain real)
            {
                _real = real;
            }

            public int Samples;

            public double SampleStep
            {
                get { return _real.SampleStep; }
            }

            public Vector3D UpAt(Vector3D point)
            {
                return _real.UpAt(point);
            }

            public Vector3D SurfaceAt(Vector3D point)
            {
                Samples++;
                return _real.SurfaceAt(point);
            }
        }

        // Spawns nothing: its pieces are still working until it is told to release them, and
        // it counts how often a runner looked at them.
        private sealed class HeldStarts : IPieceFactory
        {
            public int Tick;
            public int Looks;
            public bool Release;

            public IPieceHandle Start(PlannedPiece piece, long owner, PieceTag tag)
            {
                return new HeldHandle(this);
            }
        }

        private sealed class HeldHandle : IPieceHandle
        {
            private readonly HeldStarts _starts;

            public HeldHandle(HeldStarts starts)
            {
                _starts = starts;
            }

            public PieceProgress Progress
            {
                get
                {
                    _starts.Looks++;
                    return _starts.Release ? PieceProgress.InWorld : PieceProgress.Working;
                }
            }

            public string Failure
            {
                get { return null; }
            }

            public bool KeepHeld { get; set; }

            public void Discard()
            {
            }
        }
    }
}
