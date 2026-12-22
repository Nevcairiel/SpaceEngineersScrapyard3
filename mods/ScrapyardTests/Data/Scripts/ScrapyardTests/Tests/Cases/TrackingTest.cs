using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Spawning;
using Scrapyard.Game.Tracking;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Spawns the example Farm through a runner, a tracker and a table of the case's own
    /// and looks at the record the table keeps of it: what it names, which grids it has,
    /// and how it ends when they are closed. Then the events at the wrong time: jobs
    /// cancelled before and as their anchor arrives, an ownership change on a grid that
    /// closes in the same tick, and grids closed after the tracker was unloaded. And what the
    /// runner does when something it calls throws: a job's callback, a plan's terrain and
    /// callback, a log that throws for every line as plans end, a job's start of a piece, a
    /// piece's update, the game's completion of a piece's spawn, and a piece's discard as
    /// the runner unloads. The runner writes into a log of the case; every part looks there
    /// for the errors it made the runner log, and fails on any other, and at the end the
    /// case fails on an error line no part looked at. Every grid it made is removed again.
    /// </summary>
    public sealed partial class TrackingTest : IGameTest, IAbandonableGameTest
    {
        private const string Truck = "(NPC-SY) KCLang Truck #03";
        private const string FarmTheme = "ScrapyardExample/Farm";
        private const int FarmSeed = 110;

        private const int MostTicksForFarm = 3000;
        private const int MostTicksPerSpawn = 900;

        // An identity that nothing has: a new owner that is no player.
        private const long Nobody = 123456789;

        // What the case makes throw, each its own text so that its error line can be told.
        private const string DoneThrows = "the case's callback throws";
        private const string TerrainThrows = "the case's terrain throws from its third call";
        private const string TerrainDoneThrows = "the callback of the plan whose terrain throws throws too";
        private const string StartThrows = "the case's factory throws for the third piece";
        private const string LogThrows = "the case's log throws for every line";
        private const string DiscardThrows = "the case's handle throws when it is discarded";
        private const string Invalid = "System.InvalidOperationException: ";
        private const string ErrorPrefix = "Scrapyard: error: ";

        // The first site of the recorded plans, as example-clusters-stand plans the Farm.
        private static readonly Vector3D Direction = TestSites.Farm;

        private readonly HashSet<long> _before = new HashSet<long>();
        private IEnumerator<string> _run;
        private MyPlanet _planet;
        private PlanetTerrain _terrain;
        private MapFrame _frame;
        private long _founder;
        private int _tick;
        private int _spots;

        private ClusterTable _table;
        private ClusterTracker _tracker;
        private SpawnRunner _runner;
        private Starts _starts;
        private readonly List<SpawnJob> _jobs = new List<SpawnJob>();

        // Every line the case's runner wrote.
        private readonly List<string> _log = new List<string>();

        // While true, the log notes every line and then throws for it.
        private bool _logThrows;

        // The lines of the log a part has looked at for errors.
        private readonly HashSet<int> _looked = new HashSet<int>();

        // Called in each update after the runner's, for what is to be seen between its steps.
        private Action _afterRunner;

        public string Name
        {
            get { return "clusters-tracked"; }
        }

        public int TimeoutTicks
        {
            get { return MostTicksForFarm + 14 * MostTicksPerSpawn + 1200; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            _tick = context.Tick;
            try
            {
                // The tracker before the runner, as the session has it; the case's step in between.
                if (_tracker != null)
                    _tracker.Update();
                if (_run == null)
                    _run = Run().GetEnumerator();
                bool more = _run.MoveNext();
                if (_runner != null)
                    _runner.Update();
                if (_afterRunner != null)
                    _afterRunner();

                if (!more)
                {
                    context.Message = CleanUp() > 0 ? "grids were left in the world at the end" : null;
                    return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
                }

                if (_run.Current == null)
                    return GameTestStatus.Running;
                context.Message = _run.Current;
            }
            catch (Exception e)
            {
                context.Message = e.ToString();
            }

            CleanUp();
            return GameTestStatus.Failed;
        }

        public void Abandon()
        {
            CleanUp();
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

            // The part that unloads the tracker comes last but one, and the one that unloads
            // the runner last.
            var parts = new Func<IEnumerable<string>>[]
            {
                FarmPart, BridgePart, PastedCopyPart, MergedIntoPart, MergedAwayPart, CancelledWhileSpawningPart, CancelledOnArrivalPart, ThrowingDonePart, ThrowingTerrainPart, ThrowingPlanEndPart, ThrowingStartPart, ThrowingHandlePart,
                ThrowingArrivalPart, UnloadedPart, ThrowingDiscardAtUnloadPart,
            };
            foreach (Func<IEnumerable<string>> part in parts)
            {
                foreach (string step in part())
                    yield return step;

                Sweep();
                yield return null;
                yield return null;
            }

            yield return Unlooked();
        }

        // An error the runner or the factory logged where no part looked: between parts, or
        // after the last one.
        private string Unlooked()
        {
            var unlooked = new List<string>();
            for (int i = 0; i < _log.Count; i++)
            {
                if (!_looked.Contains(i) && _log[i].StartsWith(ErrorPrefix, StringComparison.Ordinal))
                    unlooked.Add(_log[i]);
            }

            return unlooked.Count == 0 ? null : unlooked.Count + " errors were logged where no part looked: " + string.Join(" / ", unlooked);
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
            if (ScrapyardSession.Prefabs == null || ScrapyardSession.Content == null)
                return "the session has no content";

            long? founder = new GameFactions().FounderOf("SCRAP");
            if (founder == null || founder == 0)
                return "the world has no faction SCRAP with a founder";
            _founder = founder.Value;

            _terrain = new PlanetTerrain(_planet);
            _frame = new MapFrame(_terrain, Site());

            // Of the case's own, so that what it counts is its own.
            _table = new ClusterTable();
            _tracker = new ClusterTracker(_table, id => MyAPIGateway.Players.TryGetSteamId(id) != 0);
            var factory = new PieceFactory(ScrapyardSession.Prefabs, new PlaceholderPool(), _tracker);
            _starts = new Starts(factory);
            _runner = new SpawnRunner(factory, _starts, _tracker, Log);
            return null;
        }

        private void Log(string line)
        {
            _log.Add(line);
            if (_logThrows)
                throw new InvalidOperationException(LogThrows);
        }

        private Vector3D Site()
        {
            return _planet.WorldMatrix.Translation + Vector3D.Normalize(Direction) * _planet.AverageRadius;
        }

        // --- the parts ----------------------------------------------------------------------

        // The Farm's record from its anchor to its end.
        private IEnumerable<string> FarmPart()
        {
            int from = _log.Count;
            ThemeDef theme;
            if (!ScrapyardSession.Content.Themes.TryGetValue(FarmTheme, out theme))
            {
                yield return "the example content has no theme " + FarmTheme;
                yield break;
            }

            Vector3D site = Site();
            var planning = new PlanJob(ClusterRoll.Roll(ScrapyardSession.Content, theme, _terrain.Info, FarmSeed), _terrain, site);
            while (planning.Step(int.MaxValue) == PlanState.Running)
            {
            }

            if (planning.State != PlanState.Planned)
            {
                yield return "the Farm was not planned: " + planning.Rejection;
                yield break;
            }

            ClusterPlan plan = planning.Plan;
            bool done = false;
            SpawnJob job = _runner.Spawn(plan, _founder, ended => done = true);
            _jobs.Add(job);

            // In the update in which a step of the job sees the anchor in the world.
            string atAnchor = null;
            bool anchorSeen = false;
            _afterRunner = () =>
            {
                if (anchorSeen || job.Outcomes[0] != PieceOutcome.Added)
                    return;
                anchorSeen = true;
                ClusterRecord opened = _table.Cluster(job.Cluster);
                if (opened == null)
                    atAnchor = "in the update in which the anchor's outcome turned Added, the table had no record of cluster " + job.Cluster;
                else if (!opened.Placing)
                    atAnchor = "in the update in which the anchor's outcome turned Added, the record was not being placed";
            };

            int start = _tick;
            while (!done)
            {
                if (_tick - start > MostTicksForFarm)
                {
                    yield return "the Farm's job has not ended after " + MostTicksForFarm + " ticks";
                    yield break;
                }

                yield return null;
            }

            _afterRunner = null;
            if (atAnchor != null || !anchorSeen)
            {
                yield return atAnchor ?? "the Farm's job ended without its anchor's outcome turning Added";
                yield break;
            }

            if (job.State != SpawnState.Done)
            {
                yield return "the Farm's job is " + job.State + ": " + string.Join("; ", job.Failures);
                yield break;
            }

            if (_table.Live.Count != 1)
            {
                yield return "the table has " + _table.Live.Count + " live records after the Farm, expected 1";
                yield break;
            }

            ClusterRecord record = _table.Live[0];
            yield return Named(record, job, plan, site) ?? HasItsGrids(record, job, plan);
            yield return LiveSelectionTest.Farm(_table, record, plan);

            // An ownership change on a grid that closes in the same tick. The
            // game raises the event in its after-simulation update, which a grid marked for
            // close never gets; reading the owners raises it at once, so the tracker notes the
            // grid before it is closed, and its next update meets a grid it no longer watches.
            TrackedGrid changed = null;
            MyCubeBlock block = null;
            foreach (TrackedGrid grid in record.Grids)
            {
                block = grid.Ownable && OtherOwnable(record, grid) ? OwnedBlock(grid.EntityId) : null;
                if (block != null)
                {
                    changed = grid;
                    break;
                }
            }

            if (changed == null)
            {
                yield return "the Farm has no two grids with a block that has an owner";
                yield break;
            }

            int grids = record.Grids.Count;
            IMyCubeGrid owners = block.CubeGrid;
            int raised = 0;
            Action<IMyCubeGrid> heard = grid => raised++;
            owners.OnBlockOwnershipChanged += heard;
            block.ChangeOwner(Nobody, MyOwnershipShareModeEnum.Faction);
            bool hasNobody = owners.SmallOwners.Contains(Nobody);
            owners.OnBlockOwnershipChanged -= heard;
            owners.Close();
            if (raised == 0 || !hasNobody)
            {
                yield return "reading the owners after the change " + (hasNobody ? "" : "did not give the new owner and ") + "raised the ownership event " + raised + " times, so the tracker was not told before the close";
                yield break;
            }

            yield return null;
            yield return null;

            TrackedGrid found;
            if (_table.Find(changed.EntityId, out found) != null)
                yield return "a grid whose owner changed and that was closed in the same tick is still tracked";
            if (_table.Cluster(record.Id) != record || record.Grids.Count != grids - 1)
                yield return "after one grid of the Farm was closed, its record is " + (_table.Cluster(record.Id) == null ? "gone" : "left with " + record.Grids.Count + " of " + grids + " grids");

            // Every grid but one ownable closed: the cluster still counts.
            TrackedGrid kept = record.Grids.Find(grid => grid.Ownable);
            foreach (TrackedGrid grid in record.Grids.ToArray())
            {
                if (grid != kept)
                    MyAPIGateway.Entities.GetEntityById(grid.EntityId).Close();
            }

            if (_table.Cluster(record.Id) != record || !_table.Counts(record) || record.Grids.Count != 1)
                yield return "with only one ownable grid of the Farm left, its record is " + (_table.Cluster(record.Id) == null ? "gone" : record.Grids.Count + " grids and " + (_table.Counts(record) ? "counts" : "does not count"));

            MyAPIGateway.Entities.GetEntityById(kept.EntityId).Close();
            yield return null;

            if (_table.Cluster(record.Id) != null || _table.Live.Count != 0)
                yield return "the Farm's record is still live after its last grid was closed";
            if (_table.Ended.Count != 1 || _table.Ended[0].Centre != record.Centre || _table.Ended[0].Radius != record.Radius)
                yield return "the table has " + _table.Ended.Count + " ended entries after the Farm, expected one at its centre";
            if (_table.CountNear(record.Centre, 1) != 1)
                yield return "CountNear at the Farm's centre is " + _table.CountNear(record.Centre, 1) + ", expected 1";

            yield return Errors(from, "the Farm");
        }

        // A job cancelled while the game spawns its anchor. The grids still
        // arrive, are closed by the handle, and leave nothing in the table.
        private IEnumerable<string> CancelledWhileSpawningPart()
        {
            int from = _log.Count;
            int ended = _table.Ended.Count;
            bool done = false;
            SpawnJob job = SpawnTruck(() => done = true);

            // After the runner's update in which the game was given the piece.
            bool cancelled = false;
            _afterRunner = () =>
            {
                if (!cancelled && job.Outcomes[0] == PieceOutcome.Started && PlaceholdersTaken() > 0)
                {
                    job.Cancel();
                    cancelled = true;
                }
            };

            int start = _tick;
            while (!done || PlaceholdersTaken() > 0)
            {
                if (_tick - start > MostTicksPerSpawn)
                {
                    yield return "a job cancelled while the game spawned its anchor did not end, or its placeholder was not given back, in " + MostTicksPerSpawn + " ticks";
                    yield break;
                }

                yield return null;
            }

            _afterRunner = null;
            if (!cancelled)
            {
                yield return "the job ended before the game was seen spawning its anchor: " + job.State;
                yield break;
            }

            for (int i = 0; i < 30; i++)
                yield return null;

            yield return NothingOf(job, ended, "a job cancelled while the game spawned its anchor");
            yield return Errors(from, "a job cancelled while the game spawned its anchor");
        }

        // A job cancelled in the update in which its anchor arrived, before
        // a step of it has seen the anchor: the record was opened, and is thrown away.
        private IEnumerable<string> CancelledOnArrivalPart()
        {
            int from = _log.Count;
            int ended = _table.Ended.Count;
            bool done = false;
            bool cancelled = false;
            SpawnJob job = SpawnTruck(() => done = true);

            int start = _tick;
            while (!done)
            {
                if (_tick - start > MostTicksPerSpawn)
                {
                    yield return "a job cancelled as its anchor arrived did not end in " + MostTicksPerSpawn + " ticks";
                    yield break;
                }

                // Here the tracker has had its update and the runner not yet.
                if (!cancelled && _table.Cluster(job.Cluster) != null)
                {
                    if (job.Outcomes[0] != PieceOutcome.Started)
                    {
                        yield return "when the anchor's record was opened, its outcome was already " + job.Outcomes[0];
                        yield break;
                    }

                    job.Cancel();
                    cancelled = true;
                }

                yield return null;
            }

            if (!cancelled)
            {
                yield return "the anchor's record was never seen open: " + job.State + ", " + string.Join("; ", job.Failures);
                yield break;
            }

            for (int i = 0; i < 30; i++)
                yield return null;

            yield return NothingOf(job, ended, "a job cancelled in the update its anchor arrived");
            yield return Errors(from, "a job cancelled in the update its anchor arrived");
        }

        // A callback that throws. Two jobs end in the same update, the throwing one first: its
        // error is logged, the other's callback is called all the same, and the throwing
        // one's cluster is live. Their anchors are held back until both are in the world, so
        // that both jobs see them in the same step.
        private IEnumerable<string> ThrowingDonePart()
        {
            int from = _log.Count;
            int threwAt = -1, calledAt = -1;
            SpawnJob throwing = SpawnTruck(() =>
            {
                threwAt = _tick;
                throw new InvalidOperationException(DoneThrows);
            });
            SpawnJob other = SpawnTruck(() => calledAt = _tick);
            _starts.Held.Add(throwing.Cluster);
            _starts.Held.Add(other.Cluster);

            // Here the tracker has had its update and the runner not yet.
            int start = _tick;
            while (_table.Cluster(throwing.Cluster) == null || _table.Cluster(other.Cluster) == null)
            {
                if (_tick - start > MostTicksPerSpawn)
                {
                    yield return "the two trucks were not both in the world after " + MostTicksPerSpawn + " ticks: " + throwing.State + ", " + other.State;
                    yield break;
                }

                yield return null;
            }

            _starts.Held.Clear();
            yield return null;

            if (threwAt < 0 || calledAt != threwAt)
            {
                yield return "of two jobs whose anchors were let go in the same update, the throwing one's callback was " + (threwAt < 0 ? "not called" : "called in tick " + threwAt)
                    + " and the other's " + (calledAt < 0 ? "not at all" : "in tick " + calledAt);
                yield break;
            }

            ClusterRecord record = _table.Cluster(throwing.Cluster);
            if (throwing.State != SpawnState.Done || record == null || record.Placing)
                yield return "the job whose callback threw is " + throwing.State + " and its record " + (record == null ? "is not live" : "is still being placed");

            yield return Errors(from, "a callback that throws", "the callback of " + Named(throwing), Invalid + DoneThrows);
        }

        // A plan whose terrain throws: its callback is called once, with neither plan nor job
        // and the reason, and throws too; the plan given after it is planned and spawned.
        private IEnumerable<string> ThrowingTerrainPart()
        {
            int from = _log.Count;
            StructureDef truck = Structure(Truck);
            Vector3D site = _frame.ToWorld(TruckPiece(-1).Spot);

            int failedCalls = 0;
            bool failedGotMore = false;
            string reason = null;
            _runner.PlanAndSpawn(ClusterRoll.RollStructure(ScrapyardSession.Content, truck, _terrain.Info, 1), new FailingTerrain(_terrain), site, _founder, (plan, job, why) =>
            {
                failedCalls++;
                failedGotMore |= plan != null || job != null;
                reason = why;
                throw new InvalidOperationException(TerrainDoneThrows);
            });

            bool afterDone = false;
            ClusterPlan afterPlan = null;
            SpawnJob afterJob = null;
            string afterWhy = null;
            _runner.PlanAndSpawn(ClusterRoll.RollStructure(ScrapyardSession.Content, truck, _terrain.Info, 1), _terrain, site, _founder, (plan, job, why) =>
            {
                afterDone = true;
                afterPlan = plan;
                afterJob = job;
                afterWhy = why;
            });

            int start = _tick;
            while (!afterDone)
            {
                if (_tick - start > MostTicksPerSpawn)
                {
                    yield return "the plan given after the one whose terrain throws has not ended after " + MostTicksPerSpawn + " ticks; the throwing one's callback was called " + failedCalls + " times";
                    yield break;
                }

                yield return null;
            }

            for (int i = 0; i < 10; i++)
                yield return null;

            const string expected = "planning failed. Check the server log.";
            if (failedCalls != 1 || failedGotMore || reason == null || !reason.StartsWith(expected, StringComparison.Ordinal))
            {
                yield return "the callback of the plan whose terrain throws was called " + failedCalls + " times" + (failedGotMore ? ", with a plan or a job" : "")
                    + ", with the reason '" + reason + "', expected once with one that starts '" + expected + "'";
                yield break;
            }

            if (afterPlan == null || afterJob == null || afterJob.State != SpawnState.Done)
                yield return "the plan given after the one whose terrain throws was " + (afterPlan == null ? "not planned: " + afterWhy : "planned and its job is " + afterJob.State);

            // As the runner names a plan: its structure, its seed and its site.
            CultureInfo invariant = CultureInfo.InvariantCulture;
            string planned = "the structure '" + truck.Key + "' with seed 1 at " + site.X.ToString("G17", invariant) + " " + site.Y.ToString("G17", invariant) + " " + site.Z.ToString("G17", invariant);
            yield return Errors(from, "a terrain that throws and its callback", "planning " + planned, Invalid + TerrainThrows, "the callback of " + planned, Invalid + TerrainDoneThrows);
        }

        // Two plans that end in the same update, both not planned, with a log that throws
        // for every line: each callback is called once, in that update, with the reason, and
        // both errors reached the log, which noted them before it threw.
        private IEnumerable<string> ThrowingPlanEndPart()
        {
            int from = _log.Count;
            StructureDef truck = Structure(Truck);
            Vector3D site = _frame.ToWorld(TruckPiece(-1).Spot);
            var calls = new int[2];
            var ticks = new int[2];
            var reasons = new string[2];
            var more = new bool[2];
            for (int i = 0; i < 2; i++)
            {
                int plan = i;
                _runner.PlanAndSpawn(ClusterRoll.RollStructure(ScrapyardSession.Content, truck, _terrain.Info, 2 + i), new FailingTerrain(_terrain), site, _founder, (planned, job, why) =>
                {
                    calls[plan]++;
                    ticks[plan] = _tick;
                    more[plan] |= planned != null || job != null;
                    reasons[plan] = why;
                });
            }

            _logThrows = true;
            int start = _tick;
            while (calls[0] == 0 || calls[1] == 0)
            {
                if (_tick - start > MostTicksPerSpawn)
                {
                    _logThrows = false;
                    yield return "of two plans whose terrain throws, with a log that throws, the callbacks were called " + calls[0] + " and " + calls[1] + " times after " + MostTicksPerSpawn + " ticks";
                    yield break;
                }

                yield return null;
            }

            for (int i = 0; i < 10; i++)
                yield return null;

            _logThrows = false;
            if (ticks[0] != ticks[1])
            {
                yield return "of two plans whose terrain throws, the first ended in tick " + ticks[0] + " and the second in tick " + ticks[1] + ": the part needs both to end in the same update";
                yield break;
            }

            const string expected = "planning failed. Check the server log.";
            for (int i = 0; i < 2; i++)
            {
                if (calls[i] != 1 || more[i] || reasons[i] != expected)
                {
                    yield return "the callback of plan " + (i + 1) + " of two, with a log that throws, was called " + calls[i] + " times" + (more[i] ? ", with a plan or a job" : "")
                        + " and the reason '" + reasons[i] + "'; expected once with '" + expected + "'";
                    yield break;
                }
            }

            CultureInfo invariant = CultureInfo.InvariantCulture;
            string at = " at " + site.X.ToString("G17", invariant) + " " + site.Y.ToString("G17", invariant) + " " + site.Z.ToString("G17", invariant);
            string firstPlan = "the structure '" + truck.Key + "' with seed 2" + at, secondPlan = "the structure '" + truck.Key + "' with seed 3" + at;
            // The lines after the one the log first threw for were written too.
            string notPlanned = "Scrapyard: not planned: " + expected;
            int found = 0;
            for (int line = from; line < _log.Count; line++)
            {
                if (_log[line] == notPlanned)
                    found++;
            }

            if (found != 2)
            {
                yield return "with a log that throws, the runner wrote '" + notPlanned + "' " + found + " times, expected twice";
                yield break;
            }

            yield return Errors(from, "two plans that end with a log that throws", "planning " + firstPlan, Invalid + TerrainThrows, "planning " + secondPlan, Invalid + TerrainThrows);
        }

        // The game's completion of a piece's spawn throws: here the truck's structure lost its
        // measure while the game spawned it, which the completion reads after it has given
        // the placeholder back and before it tells the tracker. The piece fails through
        // Broke, its grids are closed, the error is logged, its job sees it failed and
        // leaves nothing in the table; no placeholder stays taken.
        private IEnumerable<string> ThrowingArrivalPart()
        {
            int from = _log.Count;
            int ended = _table.Ended.Count;
            StructureDef truck = Structure(Truck);
            PlannedPiece piece = TruckPiece(-1);
            var plan = new ClusterPlan { Site = _frame.Origin, Centre = piece.World.Translation, Up = _frame.Up, Radius = 10 };
            plan.Pieces.Add(piece);
            int calls = 0;
            SpawnJob job = _runner.Spawn(plan, _founder, done => calls++);
            _jobs.Add(job);

            // After the runner's update in which the game was given the piece: its completion comes later.
            bool changed = false;
            _afterRunner = () =>
            {
                if (changed || job.Outcomes[0] != PieceOutcome.Started || PlaceholdersTaken() == 0)
                    return;
                piece.Structure = new StructureDef { Mod = truck.Mod, Id = truck.Id, File = truck.File, Prefab = truck.Prefab };
                changed = true;
            };

            int start = _tick;
            while (calls == 0)
            {
                if (_tick - start > MostTicksPerSpawn)
                {
                    yield return "a job whose piece's arrival throws has not ended after " + MostTicksPerSpawn + " ticks: " + job.State;
                    yield break;
                }

                yield return null;
            }

            _afterRunner = null;
            if (!changed)
            {
                yield return "the job ended before the game was seen spawning its truck: " + job.State + ", " + string.Join("; ", job.Failures);
                yield break;
            }

            const string failed = "piece creation failed. Check the server log.";
            if (calls != 1 || job.State != SpawnState.Failed || job.Failures.Count != 1 || !job.Failures[0].StartsWith(truck.Key + ": " + failed, StringComparison.Ordinal))
            {
                yield return "a job whose piece's arrival threw is " + job.State + " with the failures '" + string.Join("; ", job.Failures) + "', its callback called " + calls
                    + " times; expected Failed, once, with '" + truck.Key + ": " + failed + "...'";
                yield break;
            }

            for (int i = 0; i < 10; i++)
                yield return null;

            if (PlaceholdersTaken() != 0)
                yield return "after the arrival that threw, " + PlaceholdersTaken() + " placeholders are taken";
            if (_table.Cluster(job.Cluster) != null || _table.Ended.Count != ended)
                yield return "the job whose anchor's arrival threw left " + (_table.Cluster(job.Cluster) != null ? "a record" : "an ended entry");
            int left = Mine().Count;
            if (left > 0)
                yield return "the piece whose arrival threw left " + left + " grids in the world";

            yield return Errors(from, "an arrival that throws", "the arrival of a piece of " + truck.Key, "System.NullReferenceException: ");
        }

        // A spawn job whose start of a piece throws, in the step that started the piece
        // before it: the job is cancelled with the reason and leaves the runner as any ended
        // job does. The piece started with it is discarded and never comes; the anchor stands
        // and is tracked, and its record is placed.
        private IEnumerable<string> ThrowingStartPart()
        {
            int from = _log.Count;
            StructureDef truck = Structure(Truck);
            if (truck.Piece.Blocks >= SpawnSettings.BlocksPerTick)
            {
                yield return "the truck has " + truck.Piece.Blocks + " blocks, so a step can't start two of it under the budget of " + SpawnSettings.BlocksPerTick;
                yield break;
            }

            var plan = new ClusterPlan { Site = _frame.Origin, Centre = _frame.Origin, Up = _frame.Up, Radius = 10 };
            plan.Pieces.Add(TruckPiece(-1));
            plan.Pieces.Add(TruckPiece(0));
            plan.Pieces.Add(TruckPiece(0));

            int calls = 0;
            SpawnJob given = null;
            SpawnJob job = _runner.Spawn(plan, _founder, ended =>
            {
                calls++;
                given = ended;
            });
            _jobs.Add(job);
            _starts.ThrowFor = job.Cluster;

            int start = _tick;
            while (calls == 0)
            {
                if (_tick - start > MostTicksPerSpawn)
                {
                    yield return "a job whose third piece's start throws has not ended after " + MostTicksPerSpawn + " ticks: " + job.State;
                    yield break;
                }

                yield return null;
            }

            _starts.ThrowFor = -1;
            string why = "a step failed. Check the server log.";
            if (calls != 1 || given != job || job.State != SpawnState.Failed)
            {
                yield return "a job whose third piece's start throws is " + job.State + ", and its callback was called " + calls + " times" + (given == job ? "" : " with another job");
                yield break;
            }

            if (job.Outcomes[0] != PieceOutcome.Added || job.Outcomes[1] != PieceOutcome.Failed || job.Outcomes[2] != PieceOutcome.Skipped)
            {
                yield return "after a job whose third piece's start threw, its outcomes are " + string.Join(", ", job.Outcomes) + ", expected Added, Failed, Skipped";
                yield break;
            }

            if (job.Failures.Count != 2 || job.Failures[0] != truck.Key + ": " + why || job.Failures[1] != why)
            {
                yield return "the failures of a job whose third piece's start threw are '" + string.Join("; ", job.Failures) + "', expected the second piece's and the job's, with '" + why + "'";
                yield break;
            }

            // The second piece was being built when it was discarded: nothing of it comes.
            ClusterRecord record = _table.Cluster(job.Cluster);
            for (int i = 0; i < 60; i++)
            {
                if (record == null || _table.Cluster(job.Cluster) != record || record.Placing || record.Grids.Count == 0)
                {
                    yield return "after a job whose third piece's start threw, the record " + (record == null || _table.Cluster(job.Cluster) != record ? "is not live" : record.Placing ? "is still being placed" : "has no grid");
                    yield break;
                }

                foreach (TrackedGrid grid in record.Grids)
                {
                    var entity = MyAPIGateway.Entities.GetEntityById(grid.EntityId) as IMyCubeGrid;
                    if (grid.Piece != 0 || entity == null || entity.MarkedForClose)
                    {
                        yield return "the record's grid " + grid.EntityId + " of piece " + grid.Piece + " is " + (grid.Piece != 0 ? "not the anchor's" : "not in the world");
                        yield break;
                    }
                }

                int mine = Mine().Count;
                if (mine != record.Grids.Count)
                {
                    yield return mine + " grids of the case are in the world, the anchor's record has " + record.Grids.Count + ": the discarded piece came";
                    yield break;
                }

                yield return null;
            }

            if (!_log.Exists(line => line.EndsWith(": not spawned: " + why, StringComparison.Ordinal)))
            {
                yield return "the runner logged no 'not spawned' line with '" + why + "'";
                yield break;
            }

            yield return Errors(from, "a start of a piece that throws", "a step of " + Named(job), Invalid + StartThrows);
        }

        // A piece whose update throws: here a held truck whose structure lost its measure
        // after it came, which the hold reads. The piece fails, its grids are closed, its
        // job sees it failed and reports it, and the other pieces are updated as before.
        private IEnumerable<string> ThrowingHandlePart()
        {
            int from = _log.Count;
            int ended = _table.Ended.Count;
            StructureDef truck = Structure(Truck);
            if (truck.Piece.HasStatic)
            {
                yield return "the truck has a static grid, so the factory never holds it";
                yield break;
            }

            PlannedPiece piece = TruckPiece(-1);
            var plan = new ClusterPlan { Site = _frame.Origin, Centre = piece.World.Translation, Up = _frame.Up, Radius = 10 };
            plan.Pieces.Add(piece);
            int calls = 0;
            SpawnJob job = _runner.Spawn(plan, _founder, done => calls++);
            _jobs.Add(job);

            // Here the tracker has had its update and the runner not yet, so the factory's
            // first hold of the piece comes after the change.
            bool changed = false;
            int start = _tick;
            while (calls == 0)
            {
                if (_tick - start > MostTicksPerSpawn)
                {
                    yield return "a job whose piece's update throws has not ended after " + MostTicksPerSpawn + " ticks: " + job.State;
                    yield break;
                }

                if (!changed && _table.Cluster(job.Cluster) != null)
                {
                    if (job.Outcomes[0] != PieceOutcome.Started)
                    {
                        yield return "when the truck's record was opened, its outcome was already " + job.Outcomes[0];
                        yield break;
                    }

                    piece.Structure = new StructureDef { Mod = truck.Mod, Id = truck.Id, File = truck.File, Prefab = truck.Prefab };
                    changed = true;
                }

                yield return null;
            }

            if (!changed)
            {
                yield return "the truck's record was never seen open: " + job.State + ", " + string.Join("; ", job.Failures);
                yield break;
            }

            const string failed = "piece creation failed. Check the server log.";
            if (calls != 1 || job.State != SpawnState.Failed || job.Failures.Count != 1 || !job.Failures[0].StartsWith(truck.Key + ": " + failed, StringComparison.Ordinal))
            {
                yield return "a job whose piece's update threw is " + job.State + " with the failures '" + string.Join("; ", job.Failures) + "', its callback called " + calls
                    + " times; expected Failed, once, with '" + truck.Key + ": " + failed + "...'";
                yield break;
            }

            for (int i = 0; i < 10; i++)
                yield return null;

            if (_table.Cluster(job.Cluster) != null || _table.Ended.Count != ended)
                yield return "the job whose anchor's update threw left " + (_table.Cluster(job.Cluster) != null ? "a record" : "an ended entry");
            int left = Mine().Count;
            if (left > 0)
                yield return "the piece whose update threw left " + left + " grids in the world";
            if (!_log.Exists(line => line.Contains(": not spawned: " + truck.Key + ": " + failed)))
                yield return "the runner logged no 'not spawned' line for the piece whose update threw";

            yield return Errors(from, "a piece's update that throws", "updating a piece of " + truck.Key, "System.NullReferenceException: ");
        }

        // The session ends with a live record. The tracker is unloaded first,
        // and the grids closed afterwards change nothing in the table.
        private IEnumerable<string> UnloadedPart()
        {
            int from = _log.Count;
            bool done = false;
            SpawnJob job = SpawnTruck(() => done = true);
            int start = _tick;
            while (!done)
            {
                if (_tick - start > MostTicksPerSpawn)
                {
                    yield return "the truck's job has not ended after " + MostTicksPerSpawn + " ticks";
                    yield break;
                }

                yield return null;
            }

            ClusterRecord record = _table.Cluster(job.Cluster);
            if (job.State != SpawnState.Done || record == null || record.Grids.Count != 1)
            {
                yield return "the truck's job is " + job.State + " and its record " + (record == null ? "is not there" : "has " + record.Grids.Count + " grids");
                yield break;
            }

            long entityId = record.Grids[0].EntityId;
            long now = _table.Now;
            int live = _table.Live.Count, ended = _table.Ended.Count;
            _tracker.Unload();
            MyAPIGateway.Entities.GetEntityById(entityId).Close();
            for (int i = 0; i < 10; i++)
                yield return null;

            TrackedGrid found;
            if (_table.Cluster(job.Cluster) != record || record.Grids.Count != 1 || _table.Find(entityId, out found) != record)
                yield return "a grid closed after the tracker was unloaded was taken out of its record";
            if (_table.Live.Count != live || _table.Ended.Count != ended || _table.Now != now)
                yield return "after the tracker was unloaded, the table went from " + live + " live, " + ended + " ended at tick " + now
                    + " to " + _table.Live.Count + ", " + _table.Ended.Count + " at " + _table.Now;

            yield return Errors(from, "grids closed after the tracker was unloaded");
        }

        // The runner unloads once the game is spawning one of two trucks at least, and
        // discarding the first truck throws: the throw is logged, and the second job is
        // cancelled all the same. The game's completion still comes for each truck it was
        // spawning, gives back the placeholder (only the completion gives back a placeholder
        // the game was given) and closes the grids. The tracker is unloaded by now, so the
        // table hears nothing of it.
        private IEnumerable<string> ThrowingDiscardAtUnloadPart()
        {
            int from = _log.Count;
            int before = PlaceholdersTaken();
            SpawnJob first = SpawnTruck(() => { });
            SpawnJob second = SpawnTruck(() => { });
            _starts.DiscardThrows.Add(first.Cluster);

            // After the runner's update in which the game was given a truck, before a step
            // could see one in the world.
            int spawning = -1;
            _afterRunner = () =>
            {
                if (spawning >= 0 || PlaceholdersTaken() <= before)
                    return;
                spawning = PlaceholdersTaken() - before;
                _runner.Unload();
            };

            int start = _tick;
            while (spawning < 0)
            {
                if (_tick - start > MostTicksPerSpawn)
                {
                    _afterRunner = null;
                    yield return "the game was given neither truck after " + MostTicksPerSpawn + " ticks: " + first.Outcomes[0] + ", " + second.Outcomes[0];
                    yield break;
                }

                yield return null;
            }

            _afterRunner = null;
            if (first.State != SpawnState.Failed || second.State != SpawnState.Failed || first.Outcomes[0] != PieceOutcome.Failed || second.Outcomes[0] != PieceOutcome.Failed)
            {
                yield return "after the runner's unload, in which discarding the first truck threw, the jobs are " + first.State + " and " + second.State
                    + " with their anchors " + first.Outcomes[0] + " and " + second.Outcomes[0] + ", expected both Failed";
                yield break;
            }

            start = _tick;
            while (PlaceholdersTaken() > before || Mine().Count > 0)
            {
                if (_tick - start > MostTicksPerSpawn)
                {
                    yield return "after the runner's unload with " + spawning + " trucks being spawned, " + (PlaceholdersTaken() - before) + " placeholders were still taken and "
                        + Mine().Count + " grids of the case in the world after " + MostTicksPerSpawn + " ticks";
                    yield break;
                }

                yield return null;
            }

            yield return Errors(from, "a discard that throws as the runner unloads", "cancelling " + Named(first) + " at the unload", Invalid + DiscardThrows);
        }

        // --- helpers ------------------------------------------------------------------------

        private static string Named(ClusterRecord record, SpawnJob job, ClusterPlan plan, Vector3D site)
        {
            if (record.Id != job.Cluster)
                return "the live record has the id " + record.Id + ", the job " + job.Cluster;
            if (record.Theme != FarmTheme || record.Seed != FarmSeed || record.Site != site)
                return "the record names " + record.Theme + " with seed " + record.Seed + " at " + record.Site + ", expected " + FarmTheme + " with seed " + FarmSeed + " at " + site;
            if (record.Structure != plan.Pieces[0].Structure.Key || record.Centre != plan.Centre || record.Radius != plan.Radius)
                return "the record's anchor, centre or radius is not the plan's";
            if (record.Placing)
                return "the record is still being placed after its job ended";
            return null;
        }

        // One grid for each grid of each added piece, as the plan and the pieces' measures have them.
        private string HasItsGrids(ClusterRecord record, SpawnJob job, ClusterPlan plan)
        {
            var expected = new HashSet<string>();
            for (int p = 0; p < plan.Pieces.Count; p++)
            {
                if (job.Outcomes[p] != PieceOutcome.Added)
                    continue;
                List<GridMeasure> measures = plan.Pieces[p].Structure.Piece.Grids;
                for (int g = 0; g < measures.Count; g++)
                {
                    if (measures[g].Blocks > 0)
                        expected.Add(p + "/" + g);
                }
            }

            var seen = new HashSet<string>();
            foreach (TrackedGrid grid in record.Grids)
            {
                string name = "the record's grid " + grid.EntityId + " (piece " + grid.Piece + ", grid " + grid.Grid + ")";
                if (!expected.Contains(grid.Piece + "/" + grid.Grid) || !seen.Add(grid.Piece + "/" + grid.Grid))
                    return name + " is not one of the grids the plan's added pieces have, or comes twice";

                PlannedPiece piece = plan.Pieces[grid.Piece];
                GridMeasure measure = piece.Structure.Piece.Grids[grid.Grid];
                if (grid.Structure != piece.Structure.Key || grid.Ownable != measure.Ownable)
                    return name + " has the structure " + grid.Structure + " and ownable " + grid.Ownable + ", its piece " + piece.Structure.Key + " and " + measure.Ownable;

                var entity = MyAPIGateway.Entities.GetEntityById(grid.EntityId) as IMyCubeGrid;
                if (entity == null || entity.MarkedForClose)
                    return name + " is not in the world";

                TrackedGrid found;
                if (_table.Find(grid.EntityId, out found) != record || found != grid)
                    return "Find of " + name + " does not give its record";

                // It is nearer its own place than any other grid's of its piece.
                double own = Vector3D.Distance(entity.WorldMatrix.Translation, (measure.ToPiece * piece.World).Translation);
                List<GridMeasure> measures = piece.Structure.Piece.Grids;
                for (int g = 0; g < measures.Count; g++)
                {
                    if (g != grid.Grid && measures[g].Blocks > 0 && Vector3D.Distance(entity.WorldMatrix.Translation, (measures[g].ToPiece * piece.World).Translation) < own)
                        return name + " stands nearer to grid " + g + " of its piece than to its own place";
                }
            }

            return seen.Count == expected.Count ? null : "the record has " + record.Grids.Count + " grids, the plan's added pieces " + expected.Count;
        }

        private static bool OtherOwnable(ClusterRecord record, TrackedGrid but)
        {
            return record.Grids.Exists(grid => grid != but && grid.Ownable);
        }

        // A block of the grid that the spawn gave an owner.
        private MyCubeBlock OwnedBlock(long entityId)
        {
            var grid = MyAPIGateway.Entities.GetEntityById(entityId) as IMyCubeGrid;
            if (grid == null)
                return null;

            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks);
            foreach (IMySlimBlock block in blocks)
            {
                if (block.FatBlock != null && block.FatBlock.OwnerId == _founder)
                    return (MyCubeBlock)block.FatBlock;
            }

            return null;
        }

        // The table has no record of the job's cluster and no more ended entries, and none of its grids is in the world.
        private string NothingOf(SpawnJob job, int ended, string what)
        {
            if (job.State != SpawnState.Failed)
                return what + " is " + job.State;
            if (_table.Cluster(job.Cluster) != null)
                return what + " left a record in the table";
            if (_table.Ended.Count != ended)
                return what + " left an ended entry: " + _table.Ended.Count + ", " + ended + " before";
            if (_table.Live.Count != 0)
                return what + ": the table has " + _table.Live.Count + " live records";
            int left = Mine().Count;
            return left == 0 ? null : what + " left " + left + " grids in the world";
        }

        // The truck alone as a cluster of its own, at the next spot it can stand on.
        private SpawnJob SpawnTruck(Action done)
        {
            PlannedPiece piece = TruckPiece(-1);
            var plan = new ClusterPlan { Site = _frame.Origin, Centre = piece.World.Translation, Up = _frame.Up, Radius = 10 };
            plan.Pieces.Add(piece);
            SpawnJob job = _runner.Spawn(plan, _founder, ended => done());
            _jobs.Add(job);
            return job;
        }

        // A truck at the next spot it can stand on; it hangs on the anchor, or is the anchor.
        private PlannedPiece TruckPiece(int parent)
        {
            StructureDef truck = Structure(Truck);
            for (int tries = 0; tries <= 200; tries++)
            {
                var spot = new Vector2D(200 * (_spots % 10) - 900, 200 * (_spots / 10) - 900);
                _spots++;
                Standing standing = PieceStand.At(_terrain, _frame, truck, spot, 0, false);
                if (standing.Failure == null)
                {
                    return new PlannedPiece
                    {
                        Structure = truck,
                        Kind = parent < 0 ? PieceKind.Anchor : PieceKind.Scatter,
                        Parent = parent,
                        World = standing.World,
                        Spot = spot,
                        Footprint = standing.Footprint,
                        Bottom = standing.Bottom,
                    };
                }
            }

            throw new InvalidOperationException("no spot near the site takes the truck");
        }

        // As the runner names a job: its cluster, its structure and its seed.
        private static string Named(SpawnJob job)
        {
            return "cluster " + job.Cluster + ", the structure '" + Structure(Truck).Key + "' with seed 0";
        }

        // The runner logged these errors since the line given, and no other: for each a pair
        // of what the line starts with after the prefix, and what follows its " failed: ".
        private string Errors(int from, string what, params string[] expected)
        {
            var errors = new List<string>();
            for (int i = from; i < _log.Count; i++)
            {
                _looked.Add(i);
                if (_log[i].StartsWith(ErrorPrefix, StringComparison.Ordinal))
                    errors.Add(_log[i]);
            }

            var wanted = new List<string>();
            bool found = errors.Count == expected.Length / 2;
            for (int i = 0; i + 1 < expected.Length; i += 2)
            {
                string head = ErrorPrefix + expected[i], tail = " failed: " + expected[i + 1];
                wanted.Add(head + " ..." + tail);
                found &= errors.Exists(line => line.StartsWith(head, StringComparison.Ordinal) && line.Contains(tail));
            }

            return found ? null : "after " + what + ", the runner logged " + errors.Count + " errors: " + string.Join(" / ", errors) + "; expected " + string.Join(" / ", wanted);
        }

        private static StructureDef Structure(string prefab)
        {
            foreach (StructureDef structure in ScrapyardSession.Content.Structures.Values)
            {
                if (structure.Prefab == prefab)
                    return structure;
            }

            throw new InvalidOperationException("no structure uses the prefab '" + prefab + "'");
        }

        private static int PlaceholdersTaken()
        {
            int taken = 0;
            for (int i = 0; i < PlaceholderPool.Count; i++)
            {
                if (MyDefinitionManager.Static.GetPrefabDefinition(PlaceholderPool.NameOf(i)).Initialized)
                    taken++;
            }

            return taken;
        }

        // The grids that were not in the world when the case began.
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

        // Ends what may still run, so that nothing arrives after the sweep. Returns how many grids were left.
        private int CleanUp()
        {
            _afterRunner = null;
            EndBridge();
            foreach (SpawnJob job in _jobs)
                job.Cancel();
            if (_tracker != null)
                _tracker.Unload();
            if (_runner != null)
                _runner.Unload();
            return Sweep();
        }

        private int Sweep()
        {
            List<IMyCubeGrid> mine = Mine();
            foreach (IMyCubeGrid grid in mine)
                grid.Close();
            return mine.Count;
        }

        // What the case's jobs start their pieces through: the session's kind of factory, but
        // it throws for the third piece of one cluster, and holds back the arrival of the
        // pieces of others while it is told to.
        private sealed class Starts : IPieceFactory
        {
            private readonly IPieceFactory _real;

            public Starts(IPieceFactory real)
            {
                _real = real;
            }

            /// <summary>The cluster whose third piece's start throws; -1: none.</summary>
            public long ThrowFor = -1;

            /// <summary>The clusters whose pieces are shown as still working while they are in the world.</summary>
            public readonly HashSet<long> Held = new HashSet<long>();

            /// <summary>The clusters whose pieces throw when they are discarded, after the real discard.</summary>
            public readonly HashSet<long> DiscardThrows = new HashSet<long>();

            public IPieceHandle Start(PlannedPiece piece, long owner, PieceTag tag)
            {
                if (tag.Cluster == ThrowFor && tag.Piece == 2)
                    throw new InvalidOperationException(StartThrows);
                return new HeldHandle(this, tag.Cluster, _real.Start(piece, owner, tag));
            }
        }

        private sealed class HeldHandle : IPieceHandle
        {
            private readonly Starts _starts;
            private readonly long _cluster;
            private readonly IPieceHandle _real;

            public HeldHandle(Starts starts, long cluster, IPieceHandle real)
            {
                _starts = starts;
                _cluster = cluster;
                _real = real;
            }

            public PieceProgress Progress
            {
                get
                {
                    PieceProgress progress = _real.Progress;
                    return progress == PieceProgress.InWorld && _starts.Held.Contains(_cluster) ? PieceProgress.Working : progress;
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
                if (_starts.DiscardThrows.Contains(_cluster))
                    throw new InvalidOperationException(TrackingTest.DiscardThrows);
            }
        }

        // The planet, until its third call, and an exception from then on.
        private sealed class FailingTerrain : ITerrain
        {
            private readonly ITerrain _real;
            private int _calls;

            public FailingTerrain(ITerrain real)
            {
                _real = real;
            }

            public double SampleStep
            {
                get { return _real.SampleStep; }
            }

            public Vector3D UpAt(Vector3D point)
            {
                Call();
                return _real.UpAt(point);
            }

            public Vector3D SurfaceAt(Vector3D point)
            {
                Call();
                return _real.SurfaceAt(point);
            }

            private void Call()
            {
                if (++_calls >= 3)
                    throw new InvalidOperationException(TerrainThrows);
            }
        }
    }
}
