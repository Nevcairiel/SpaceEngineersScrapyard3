using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Spawning;
using Scrapyard.Game.Tracking;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// The example's truck with the wheelbarrow pinned on it, through a runner, a tracker
    /// and a table of the case's own, and a factory that starts the wheelbarrow 90 ticks
    /// late. The job keeps the truck held until the wheelbarrow is in the world
    /// (<see cref="IPieceHandle.KeepHeld"/>): the wheelbarrow must come no sooner than the
    /// delay after the truck, the truck's grid must stand where it came in every tick until
    /// then, the job must let it go afterwards, and 300 ticks after the job ended the
    /// wheelbarrow must stand on the truck near its authored place. The same plan without the delay, at a site of
    /// its own, is spawned after it and only logged. Every grid it made is removed again.
    /// </summary>
    public sealed class HeldParentTest : IGameTest, IAbandonableGameTest
    {
        private const string TruckKey = "ScrapyardExample/(NPC-SY) KCLang Truck #03";
        private const int Seed = 5;
        private const string LogPrefix = "ScrapyardTests: held-parent: ";

        private const int Delay = 90;
        private const int WatchedTicks = 300;
        private const int MostTicksToSpawn = 900;

        // From the wheelbarrow's arrival to the job's end, at most: the job ends in the
        // runner's next step.
        private const int MostTicksToEnd = 120;

        // Two sites where the truck stands, on the curve the director's spike walked: angle
        // 2.2 + 0.035 n around the planet's axis, the third and the thirteenth.
        private const double HeldAngle = 2.305, FreeAngle = 2.655;

        // The limits. Measured in three runs, the same each time: the held truck 0.004 m off
        // its place at most before each put back; the wheelbarrow settled onto its legs,
        // 0.372 m and 10.79° off. Without the delay, at the other site, it lay at 43.3°,
        // 25.4° and once fell off the truck (88.7°, 5.5 m).
        private const double MostTruckOff = 0.05, MostChildOff = 0.45, MostChildTurned = 15;

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        private readonly HashSet<long> _before = new HashSet<long>();
        private readonly List<SpawnJob> _jobs = new List<SpawnJob>();
        private IEnumerator<string> _run;
        private MyPlanet _planet;
        private PlanetTerrain _terrain;
        private StructureDef _truck;
        private long _founder;
        private int _tick;

        private ClusterTable _table;
        private ClusterTracker _tracker;
        private SpawnRunner _runner;
        private Delayed _starts;

        public string Name
        {
            get { return "held-parent"; }
        }

        public int TimeoutTicks
        {
            get { return 2 * (MostTicksToSpawn + Delay + MostTicksToEnd + WatchedTicks + 20) + 200; }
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

                if (!more)
                {
                    _run = null;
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

        // Each step gives null to be called again in the next tick, or what is wrong.
        private IEnumerable<string> Run()
        {
            string wrong = Setup();
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            foreach (string step in Truck("held", HeldAngle, Delay))
                yield return step;
            Sweep();
            yield return null;

            foreach (string step in Truck("not held", FreeAngle, 0))
                yield return step;
            Sweep();
            yield return null;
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
            if (!ScrapyardSession.Content.Structures.TryGetValue(TruckKey, out _truck))
                return "the example content has no structure " + TruckKey;

            long? founder = new GameFactions().FounderOf("SCRAP");
            if (founder == null || founder == 0)
                return "the world has no faction SCRAP with a founder";
            _founder = founder.Value;

            _terrain = new PlanetTerrain(_planet);
            _table = new ClusterTable();
            _tracker = new ClusterTracker(_table, id => MyAPIGateway.Players.TryGetSteamId(id) != 0);
            var factory = new PieceFactory(ScrapyardSession.Prefabs, new PlaceholderPool(), _tracker);
            _starts = new Delayed(factory, () => _tick);
            _runner = new SpawnRunner(factory, _starts, _tracker, line => MyLog.Default.WriteLineAndConsole(line));
            return null;
        }

        // The truck and its wheelbarrow, the wheelbarrow started this many ticks late. Only the
        // held one is asserted.
        private IEnumerable<string> Truck(string name, double angle, int delay)
        {
            bool asserted = delay > 0;
            var direction = new Vector3D(Math.Cos(angle), 0.3 * Math.Sin(angle * 7), Math.Sin(angle));
            Vector3D site = _planet.WorldMatrix.Translation + Vector3D.Normalize(direction) * _planet.AverageRadius;
            var planning = new PlanJob(ClusterRoll.RollStructure(ScrapyardSession.Content, _truck, _terrain.Info, Seed), _terrain, site);
            while (planning.Step(int.MaxValue) == PlanState.Running)
            {
            }

            ClusterPlan plan = planning.Plan;
            if (planning.State != PlanState.Planned || plan.Pieces.Count != 2 || plan.Pieces[1].Kind != PieceKind.Pinned || plan.Pieces[1].Parent != 0)
            {
                yield return name + ": the truck with seed " + Seed + " was not planned as the truck with the wheelbarrow pinned on it: " + planning.State + " " + planning.Rejection;
                yield break;
            }

            PlannedPiece truck = plan.Pieces[0], child = plan.Pieces[1];
            if (truck.Structure.Piece.Grids.Count != 1 || child.Structure.Piece.Grids.Count != 1 || truck.Structure.Piece.HasStatic)
            {
                yield return name + ": the truck and the wheelbarrow are not one dynamic grid each";
                yield break;
            }

            _starts.Delay = delay;
            _starts.Truck = null;
            bool done = false;
            SpawnJob job = _runner.Spawn(plan, _founder, ended => done = true);
            _jobs.Add(job);
            int start = _tick;

            MatrixD truckFrom = MatrixD.Invert(truck.Structure.Piece.Grids[0].ToPiece);
            BoundingBox box = truck.Structure.Piece.Box;
            IMyCubeGrid truckGrid = null;
            int arrived = -1, blocksThen = 0;
            double worst = 0;
            while (job.Outcomes[1] != PieceOutcome.Added)
            {
                if (done || _tick - start > MostTicksToSpawn + delay)
                {
                    yield return name + ": the wheelbarrow did not come: the job is " + job.State + ": " + string.Join("; ", job.Failures);
                    yield break;
                }

                yield return null;
                if (truckGrid == null)
                {
                    List<IMyCubeGrid> mine = Mine();
                    if (mine.Count > 0)
                    {
                        truckGrid = mine[0];
                        arrived = _tick;
                        blocksThen = Blocks(truckGrid);
                    }
                }

                // As physics left it, before this tick's hold puts it back.
                if (truckGrid != null && !truckGrid.MarkedForClose)
                    worst = Math.Max(worst, Off(truckFrom * truckGrid.WorldMatrix, truck.World, box));
            }

            int childAt = _tick;
            while (!done)
            {
                if (_tick - childAt > MostTicksToEnd)
                {
                    yield return name + ": the job did not end within " + MostTicksToEnd + " ticks of the wheelbarrow's arrival: it is " + job.State + ", its pieces "
                        + string.Join(" ", job.Outcomes) + (job.Failures.Count > 0 ? " (" + string.Join("; ", job.Failures) + ")" : "") + ", " + (_tick - start) + " ticks after its start";
                    yield break;
                }

                yield return null;
            }

            // The job lets the truck go once nothing pinned on it waits.
            Recorded truckHandle = _starts.Truck;
            string held = truckHandle == null ? "never started" : truckHandle.History;
            if (asserted && (truckHandle == null || !truckHandle.EverHeld || truckHandle.LastSet))
            {
                yield return name + ": the job did not hold the truck and then let it go: its holds were " + held;
                yield break;
            }

            // What the job asked for is not enough: the truck's own handle must have taken
            // the release.
            if (asserted && truckHandle.RealKeepHeld)
            {
                yield return name + ": the job let the truck go (" + held + "), but its own handle still keeps it held";
                yield break;
            }

            // The delay happened: the wheelbarrow was started Delay ticks after the job asked
            // for it, which was no sooner than the truck's arrival.
            if (asserted && childAt - arrived < Delay)
            {
                yield return name + ": the wheelbarrow came " + (childAt - arrived) + " ticks after the truck, sooner than the delay of " + Delay;
                yield break;
            }

            for (int i = 0; i < WatchedTicks; i++)
                yield return null;

            List<IMyCubeGrid> now = Mine();
            IMyCubeGrid childGrid = now.Find(grid => grid != truckGrid);
            if (truckGrid == null || truckGrid.MarkedForClose || childGrid == null)
            {
                yield return name + ": a grid is gone";
                yield break;
            }

            MatrixD truckPiece = truckFrom * truckGrid.WorldMatrix;
            MatrixD childPiece = MatrixD.Invert(child.Structure.Piece.Grids[0].ToPiece) * childGrid.WorldMatrix;
            MatrixD relative = childPiece * MatrixD.Invert(truckPiece);
            MatrixD authored = child.World * MatrixD.Invert(truck.World);
            double childOff = Vector3D.Distance(relative.Translation, authored.Translation);
            double childTurned = Angle(relative.Up, authored.Up);
            int blocksNow = 0;
            foreach (IMyCubeGrid grid in now)
                blocksNow += Blocks(grid);

            MyLog.Default.WriteLineAndConsole(LogPrefix + name + ": the wheelbarrow came " + (childAt - arrived) + " ticks after the truck; the truck's holds " + held + "; the truck was off its place by at most "
                + F(worst) + " m until then, and " + F(Off(truckPiece, truck.World, box)) + " m " + WatchedTicks + " ticks after the job ended; the wheelbarrow then "
                + F(childOff) + " m from its authored place on the truck, turned " + F(childTurned) + "°; " + now.Count + " grids, the truck came with " + blocksThen
                + " blocks, " + blocksNow + " blocks now");

            if (!asserted)
                yield break;
            if (worst > MostTruckOff)
                yield return name + ": the truck moved " + F(worst) + " m while it was held";
            else if (childOff > MostChildOff || childTurned > MostChildTurned)
                yield return name + ": the wheelbarrow lies " + F(childOff) + " m from its place on the truck, turned " + F(childTurned) + "°";
        }

        // How far the corners of the piece's box are from where its planned place has them, at most.
        private static double Off(MatrixD piece, MatrixD planned, BoundingBox box)
        {
            double most = 0;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3D((i & 1) == 0 ? box.Min.X : box.Max.X, (i & 2) == 0 ? box.Min.Y : box.Max.Y, (i & 4) == 0 ? box.Min.Z : box.Max.Z);
                most = Math.Max(most, Vector3D.Distance(Vector3D.Transform(corner, piece), Vector3D.Transform(corner, planned)));
            }

            return most;
        }

        private static double Angle(Vector3D a, Vector3D b)
        {
            return Math.Acos(MathHelper.Clamp(Vector3D.Dot(Vector3D.Normalize(a), Vector3D.Normalize(b)), -1, 1)) * 180 / Math.PI;
        }

        private static string F(double value)
        {
            return value.ToString("0.000", Invariant);
        }

        private static int Blocks(IMyCubeGrid grid)
        {
            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks);
            return blocks.Count;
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

        private int Sweep()
        {
            List<IMyCubeGrid> mine = Mine();
            foreach (IMyCubeGrid grid in mine)
                grid.Close();
            return mine.Count;
        }

        // Ends what may still run, so that nothing arrives after the sweep. Returns how many
        // grids were left. Each step is tried whatever one before it threw; the first
        // exception leaves afterwards.
        private int CleanUp()
        {
            int left = 0;
            var steps = new List<Action>();
            foreach (SpawnJob job in _jobs)
            {
                SpawnJob each = job;
                steps.Add(() => each.Cancel());
            }

            steps.Add(() =>
            {
                if (_tracker != null)
                    _tracker.Unload();
            });
            steps.Add(() =>
            {
                if (_runner != null)
                    _runner.Unload();
            });
            steps.Add(() => left = Sweep());
            Calls.Each(steps.Count, i => steps[i]());
            return left;
        }

        // The pieces after a job's first are started Delay ticks after the job asked for them.
        // The truck's handle, the job's first piece, records what the job told it of its hold.
        private sealed class Delayed : IPieceFactory
        {
            private readonly IPieceFactory _real;
            private readonly Func<int> _now;

            public int Delay;

            /// <summary>The handle of the truck of the job started last.</summary>
            public Recorded Truck;

            public Delayed(IPieceFactory real, Func<int> now)
            {
                _real = real;
                _now = now;
            }

            public IPieceHandle Start(PlannedPiece piece, long owner, PieceTag tag)
            {
                if (tag.Piece == 0)
                {
                    Truck = new Recorded(_real.Start(piece, owner, tag));
                    return Truck;
                }

                if (Delay <= 0)
                    return _real.Start(piece, owner, tag);
                return new Late(_real, piece, owner, tag, _now, _now() + Delay);
            }
        }

        // The real handle, with each value of KeepHeld the job sets: "held, let go".
        private sealed class Recorded : IPieceHandle
        {
            private readonly IPieceHandle _real;
            private readonly List<string> _history = new List<string>();

            public Recorded(IPieceHandle real)
            {
                _real = real;
            }

            public bool EverHeld { get; private set; }

            /// <summary>The value the job set last.</summary>
            public bool LastSet { get; private set; }

            /// <summary>What the real handle says now, whatever was set.</summary>
            public bool RealKeepHeld
            {
                get { return _real.KeepHeld; }
            }

            public string History
            {
                get { return _history.Count == 0 ? "never set" : string.Join(", ", _history); }
            }

            public PieceProgress Progress
            {
                get { return _real.Progress; }
            }

            public string Failure
            {
                get { return _real.Failure; }
            }

            public bool KeepHeld
            {
                get { return _real.KeepHeld; }
                set
                {
                    if (_history.Count == 0 || _history[_history.Count - 1] != (value ? "held" : "let go"))
                        _history.Add(value ? "held" : "let go");
                    EverHeld |= value;
                    LastSet = value;
                    _real.KeepHeld = value;
                }
            }

            public void Discard()
            {
                _real.Discard();
            }
        }

        // A piece that is started when it is first asked at or after its tick; until then working.
        private sealed class Late : IPieceHandle
        {
            private readonly IPieceFactory _real;
            private readonly PlannedPiece _piece;
            private readonly long _owner;
            private readonly PieceTag _tag;
            private readonly Func<int> _now;
            private readonly int _at;
            private IPieceHandle _started;
            private bool _discarded;
            private bool _keepHeld;

            public Late(IPieceFactory real, PlannedPiece piece, long owner, PieceTag tag, Func<int> now, int at)
            {
                _real = real;
                _piece = piece;
                _owner = owner;
                _tag = tag;
                _now = now;
                _at = at;
            }

            public PieceProgress Progress
            {
                get
                {
                    if (_started == null && !_discarded && _now() >= _at)
                    {
                        _started = _real.Start(_piece, _owner, _tag);
                        _started.KeepHeld = _keepHeld;
                    }

                    return _started == null ? PieceProgress.Working : _started.Progress;
                }
            }

            public string Failure
            {
                get { return _started == null ? null : _started.Failure; }
            }

            public bool KeepHeld
            {
                get { return _keepHeld; }
                set
                {
                    _keepHeld = value;
                    if (_started != null)
                        _started.KeepHeld = value;
                }
            }

            public void Discard()
            {
                _discarded = true;
                if (_started != null)
                    _started.Discard();
            }
        }
    }
}
