using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using Scrapyard.Engine;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Spawning;
using Scrapyard.Game.Tracking;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// The runner's block budget: in one tick it starts pieces, over all its jobs, only while
    /// the blocks started before them in that tick are under
    /// <see cref="SpawnSettings.BlocksPerTick"/>, so the tick ends at most one piece over.
    /// A runner of the case's own starts its pieces through a factory of the case's that
    /// spawns nothing and records what it was asked to start in which tick; the pieces are of
    /// structures made up with known block counts. Such a case runs in the game because a
    /// runner needs the game's tracker.
    /// </summary>
    public sealed class RunnerBlockBudgetTest : IGameTest, IAbandonableGameTest
    {
        private const string LogPrefix = "ScrapyardTests: runner-block-budget: ";

        // The case ends itself, cleaned up, after this many ticks, and says in which part.
        // The harness's timeout above it is the last resort: it cleans up through Abandon,
        // but its message names no part.
        private const int Deadline = 300;

        private IEnumerator<string> _run;
        private int _tick;
        private ClusterTable _table;
        private ClusterTracker _tracker;
        private SpawnRunner _runner;
        private Starts _starts;
        private readonly List<SpawnJob> _jobs = new List<SpawnJob>();
        private readonly List<string> _log = new List<string>();

        // The part under way, for the deadline's message.
        private string _part = "setting up";

        public string Name
        {
            get { return "runner-block-budget"; }
        }

        public int TimeoutTicks
        {
            get { return Deadline + 100; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            _tick = context.Tick;
            try
            {
                if (_tick >= Deadline)
                {
                    context.Message = "the case did not end within its own deadline of " + Deadline + " ticks, in the part '" + _part + "'; the starts were "
                        + (_starts == null ? "none" : Ticks()) + "; the jobs: " + JobStates();
                }
                else
                {
                    if (_tracker != null)
                        _tracker.Update();
                    if (_run == null)
                        _run = Run().GetEnumerator();
                    if (_starts != null)
                        _starts.Tick = _tick;
                    bool more = _run.MoveNext();
                    if (_runner != null)
                        _runner.Update();

                    if (!more)
                    {
                        // The runner's log after its final update and its unload too.
                        _run = null;
                        CleanUp();
                        context.Message = RunnerErrors();
                        return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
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

            string errors = RunnerErrors();
            if (errors != null)
                context.Message += "; " + errors;

            return GameTestStatus.Failed;
        }

        public void Abandon()
        {
            CleanUp();
        }

        // Each step gives null to be called again in the next tick, or what is wrong. A job
        // spawned in a step is first stepped by the runner's update in the same tick.
        private IEnumerable<string> Run()
        {
            if (ScrapyardSession.Prefabs == null)
            {
                yield return "the session has no prefab loader";
                yield break;
            }

            _table = new ClusterTable();
            _tracker = new ClusterTracker(_table, id => false);
            _starts = new Starts();
            _runner = new SpawnRunner(new PieceFactory(ScrapyardSession.Prefabs, new PlaceholderPool(), _tracker), _starts, _tracker, line => _log.Add(line));
            int budget = SpawnSettings.BlocksPerTick;

            // An anchor of the whole budget, and a second job's anchor that is ready in the
            // same tick and must wait for the next.
            _part = "two anchors";
            int first = _tick;
            Spawn(Piece("Anchor" + budget, budget), null);
            Spawn(Piece("Anchor100", 100), null);
            yield return null;
            yield return null;
            string wrong = Expect("an anchor of " + budget + " blocks and another of 100", first, new[] { new[] { budget }, new[] { 100 } });
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            // An anchor over the budget is started all the same: the first piece of a tick
            // whatever its size.
            _part = "an anchor over the budget";
            first = _tick + 1;
            yield return null;
            Spawn(Piece("Anchor1500", 1500), null);
            yield return null;
            wrong = Expect("an anchor of 1500 blocks", first, new[] { new[] { 1500 } });
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            // Two jobs whose anchors come in the first tick; in the second their pieces of
            // 700, 400 and 100 blocks are ready, and the 100 waits: the 400 took the tick
            // over the budget.
            _part = "two jobs with pieces of 700, 400 and 100 blocks";
            first = _tick + 1;
            yield return null;
            Spawn(Piece("Anchor10", 10), Piece("Piece700", 700));
            Spawn(Piece("Anchor10", 10), Piece("Piece400", 400), Piece("Piece100", 100));
            for (int i = 0; i < 3; i++)
                yield return null;
            wrong = Expect("two jobs with pieces of 700, 400 and 100 blocks", first, new[] { new[] { 10, 10 }, new[] { 700, 400 }, new[] { 100 } });
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            // The rule, over every tick the case ran: a piece was started only while the
            // blocks started before it in its tick were under the budget.
            var started = new Dictionary<int, int>();
            foreach (Start start in _starts.All)
            {
                int before;
                started.TryGetValue(start.Tick, out before);
                if (before >= budget)
                    yield return "in tick " + start.Tick + " a piece of " + start.Blocks + " blocks was started after " + before + " blocks, at or over the budget of " + budget;
                started[start.Tick] = before + start.Blocks;
            }

            // Every job ended with its pieces in. Whether the runner wrote a line of an error
            // is looked at after its unload, in the clean-up.
            _part = "the jobs' ends";
            yield return null;
            foreach (SpawnJob job in _jobs)
            {
                if (job.State != SpawnState.Done)
                    yield return "a job of the case is " + job.State + ": " + string.Join("; ", job.Failures);
            }

            MyLog.Default.WriteLineAndConsole(LogPrefix + "blocks started per tick: " + Ticks());

            wrong = ADirectorThatThrows();
            if (wrong != null)
                yield return wrong;

            // A smaller world budget must change the actual starts across jobs.
            _runner.Unload();
            _runner = new SpawnRunner(new PieceFactory(ScrapyardSession.Prefabs, new PlaceholderPool(), _tracker),
                _starts, _tracker, _log.Add, settings: new Engine.Settings.WorldSettings { BlocksPerTick = 7, PieceTimeoutTicks = 3 });
            _part = "custom budget";
            first = _tick + 1;
            yield return null;
            Spawn(Piece("Seven", 7), null);
            Spawn(Piece("One", 1), null);
            yield return null;
            yield return null;
            wrong = Expect("custom budget", first, new[] { new[] { 7 }, new[] { 1 } });
            if (wrong != null) yield return wrong;
            yield return null;

            _part = "custom timeout";
            _starts.Stall = true;
            Spawn(Piece("Stalled", 1), null);
            SpawnJob stalled = _jobs[_jobs.Count - 1];
            yield return null; // start
            for (int i = 0; i < 3; i++) yield return null;
            if (stalled.State != SpawnState.Running)
                yield return "the runner timed out a piece before its three working ticks elapsed";
            yield return null;
            if (stalled.State != SpawnState.Failed || stalled.Failures.Count != 1 ||
                !stalled.Failures[0].Contains("not created in time"))
                yield return "the runner did not time out its piece on the fourth working tick";
        }

        // The director shares the tick's terrain samples with the plans. How many it took
        // before it threw is not known, so the plans get none in that tick, and all of them
        // in the next. A director's own update lets nothing out that its world throws.
        private string ADirectorThatThrows()
        {
            _part = "a director that throws";
            var level = new Level();
            var runner = new SpawnRunner(new PieceFactory(ScrapyardSession.Prefabs, new PlaceholderPool(), _tracker), _starts, _tracker, _log.Add);
            try
            {
                ContentRegistry content = ScrapyardSession.Content;
                runner.PlanAndSpawn(ClusterRoll.Roll(content, content.Themes["ScrapyardExample/Farm"], new PlanetInfo { Generator = "EarthLike", HasAtmosphere = true }, 110),
                    level, new Vector3D(0, 300, 0), 0, null);

                int thrown = 0;
                var others = new List<Exception>();
                Func<int, int> director = budget =>
                {
                    if (++thrown == 1)
                        throw new InvalidOperationException("the case's director throws");
                    return 0;
                };
                var caught = new List<Exception>();
                Action update = () => ScrapyardSession.UpdateEngine(null, director, runner, others.Add, caught.Add, others.Add);

                update();
                if (caught.Count != 1 || others.Count != 0)
                    return "a director that throws gave " + caught.Count + " errors of its own and " + others.Count + " of others";
                if (level.Samples != 0 || runner.PlanningCount != 1)
                    return "in the tick the director threw the plan took " + level.Samples + " samples";

                update();
                if (caught.Count != 1 || others.Count != 0 || level.Samples == 0)
                    return "in the tick after, the plan took " + level.Samples + " samples, with " + (caught.Count - 1 + others.Count) + " errors";
                return null;
            }
            finally
            {
                runner.Unload();
            }
        }

        // Level ground that counts how often it is asked.
        private sealed class Level : ITerrain
        {
            public int Samples;

            public double SampleStep
            {
                get { return 5; }
            }

            public Vector3D UpAt(Vector3D point)
            {
                return Vector3D.Up;
            }

            public Vector3D SurfaceAt(Vector3D point)
            {
                Samples++;
                return new Vector3D(point.X, 300, point.Z);
            }
        }

        // The starts from the tick given on, tick by tick, are these block counts, in this order.
        private string Expect(string what, int from, int[][] ticks)
        {
            var expected = new List<string>();
            var found = new List<string>();
            for (int i = 0; i < ticks.Length; i++)
            {
                expected.Add("tick " + (from + i) + ": " + string.Join(" ", ticks[i]));
                var blocks = new List<int>();
                foreach (Start start in _starts.All)
                {
                    if (start.Tick == from + i)
                        blocks.Add(start.Blocks);
                }

                found.Add("tick " + (from + i) + ": " + string.Join(" ", blocks));
            }

            foreach (Start start in _starts.All)
            {
                if (start.Tick >= from + ticks.Length)
                    found.Add("tick " + start.Tick + ": " + start.Blocks);
            }

            string a = string.Join(", ", expected);
            string b = string.Join(", ", found);
            return a == b ? null : what + ": the starts were " + b + "; expected " + a + " (budget " + _runner.BlocksPerTick + " a tick)";
        }

        private string JobStates()
        {
            var states = new List<string>();
            foreach (SpawnJob job in _jobs)
                states.Add(job.State + " (" + string.Join(" ", job.Outcomes) + ")");
            return states.Count == 0 ? "none" : string.Join(", ", states);
        }

        private string Ticks()
        {
            var ticks = new List<string>();
            int tick = -1;
            var blocks = new List<int>();
            foreach (Start start in _starts.All)
            {
                if (start.Tick != tick && blocks.Count > 0)
                {
                    ticks.Add(tick + ": " + string.Join("+", blocks));
                    blocks.Clear();
                }

                tick = start.Tick;
                blocks.Add(start.Blocks);
            }

            if (blocks.Count > 0)
                ticks.Add(tick + ": " + string.Join("+", blocks));
            return string.Join(", ", ticks);
        }

        // A cluster of the anchor and pieces that hang on it, spawned through the case's runner.
        private void Spawn(StructureDef anchor, params StructureDef[] others)
        {
            var plan = new ClusterPlan { Site = Vector3D.Zero, Centre = Vector3D.Zero, Up = Vector3D.Up, Radius = 10 };
            plan.Pieces.Add(new PlannedPiece { Structure = anchor, Kind = PieceKind.Anchor, World = MatrixD.Identity });
            if (others != null)
            {
                foreach (StructureDef structure in others)
                {
                    if (structure != null)
                        plan.Pieces.Add(new PlannedPiece { Structure = structure, Kind = PieceKind.Scatter, Parent = -1, World = MatrixD.Identity });
                }
            }

            _jobs.Add(_runner.Spawn(plan, 0, null));
        }

        private static StructureDef Piece(string id, int blocks)
        {
            return new StructureDef { Mod = "ScrapyardTests", Id = id, Piece = new PieceMeasure { Blocks = blocks } };
        }

        // Unloads the tracker and the runner, each whatever the other threw; the first
        // exception leaves afterwards.
        private void CleanUp()
        {
            var steps = new Action[]
            {
                () =>
                {
                    if (_tracker != null)
                        _tracker.Unload();
                    _tracker = null;
                },
                () =>
                {
                    if (_runner != null)
                        _runner.Unload();
                    _runner = null;
                },
            };
            Calls.Each(steps.Length, i => steps[i]());
        }

        // The lines of an error the runner wrote over the whole case, its unload included.
        // Null: none.
        private string RunnerErrors()
        {
            var errors = _log.FindAll(line => line.StartsWith("Scrapyard: error:", StringComparison.Ordinal));
            return errors.Count == 0 ? null : "the runner wrote: " + string.Join(" | ", errors);
        }

        private struct Start
        {
            public int Tick;
            public int Blocks;
        }

        // Spawns nothing: each piece it is asked to start is in the world at the next look.
        private sealed class Starts : IPieceFactory
        {
            public int Tick;
            public bool Stall;
            public readonly List<Start> All = new List<Start>();

            public IPieceHandle Start(PlannedPiece piece, long owner, PieceTag tag)
            {
                All.Add(new Start { Tick = Tick, Blocks = piece.Structure.Piece.Blocks });
                return new Handle { Progress = Stall ? PieceProgress.Working : PieceProgress.InWorld };
            }
        }

        private sealed class Handle : IPieceHandle
        {
            public PieceProgress Progress { get; set; }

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
