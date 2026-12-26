using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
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
    /// A dynamic piece that never gets ground under it: a dumpster spawned high over the test
    /// planet by a runner and log of the case's own. The hold keeps it where it came for 60
    /// ticks, then lets it go with one warning, and it falls. Without the limit it would hang
    /// there for ever. Its grid is removed again.
    /// </summary>
    public sealed class HoldLetsGoTest : IGameTest, IAbandonableGameTest
    {
        private const string Prefab = "(NPC-SY) Dumpster #01";
        private const string LogPrefix = "ScrapyardTests: hold-lets-go: ";
        private const int MostTicksToSpawn = 900;

        // As PieceHandle has it, and how long the fall is watched.
        private const int HoldTicks = 60;
        private const int FallTicks = 60;

        // Far over the ten metres in which the hold looks for ground, and over any that the
        // dumpster could reach while it is watched.
        private const double Height = 300;

        // One tick's fall from rest is 3 mm. Without the hold taking its speed it would fall
        // farther with every tick between two updates.
        private const double MostHeldOff = 0.01;
        private const double LeastFallen = 1;

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        private readonly HashSet<long> _before = new HashSet<long>();
        private readonly List<string> _log = new List<string>();
        private IEnumerator<string> _run;
        private ClusterTracker _tracker;
        private SpawnRunner _runner;
        private SpawnJob _job;
        private int _tick;

        public string Name
        {
            get { return "hold-lets-go"; }
        }

        public int TimeoutTicks
        {
            get { return MostTicksToSpawn + HoldTicks + FallTicks + 300; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            _tick = context.Tick;
            try
            {
                if (_run == null)
                    _run = Run().GetEnumerator();
                if (!_run.MoveNext())
                {
                    context.Message = CleanUp() > 1 ? "more than the dumpster was left in the world at the end" : null;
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
            MyPlanet planet = null;
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities);
            foreach (IMyEntity entity in entities)
            {
                if (entity is MyPlanet)
                    planet = (MyPlanet)entity;
                if (entity is IMyCubeGrid)
                    _before.Add(entity.EntityId);
            }

            if (planet == null)
            {
                yield return "no planet in the test world";
                yield break;
            }

            long? founder = new GameFactions().FounderOf("SCRAP");
            if (founder == null || founder == 0)
            {
                yield return "the world has no faction SCRAP with a founder";
                yield break;
            }

            StructureDef structure = null;
            foreach (StructureDef candidate in ScrapyardSession.Content.Structures.Values)
            {
                if (candidate.Prefab == Prefab)
                    structure = candidate;
            }

            if (structure == null || structure.Piece == null || structure.Piece.HasStatic || structure.Piece.Grids.Count != 1)
            {
                yield return "the example content has no structure of the prefab '" + Prefab + "' that is one dynamic grid";
                yield break;
            }

            var terrain = new PlanetTerrain(planet);
            var frame = new MapFrame(terrain, planet.WorldMatrix.Translation + Vector3D.Normalize(TestSites.Truck) * planet.AverageRadius);
            Standing standing = PieceStand.At(terrain, frame, structure, Vector2D.Zero, 0, false);
            if (!standing.World.IsValid())
            {
                yield return "the ground at the site could not be read";
                yield break;
            }

            MatrixD world = standing.World;
            world.Translation += frame.Up * Height;
            Vector3D place = (structure.Piece.Grids[0].ToPiece * world).Translation;

            _tracker = new ClusterTracker(new ClusterTable(), id => false);
            var factory = new PieceFactory(ScrapyardSession.Prefabs, new PlaceholderPool(), _tracker);
            _runner = new SpawnRunner(factory, factory, _tracker, _log.Add);
            var plan = new ClusterPlan { Site = frame.Origin, Centre = frame.Origin, Up = frame.Up, Radius = 10 };
            plan.Pieces.Add(new PlannedPiece { Structure = structure, Kind = PieceKind.Anchor, World = world, Footprint = standing.Footprint, Bottom = standing.Bottom });
            _job = _runner.Spawn(plan, founder.Value, ended => { });

            // The grid comes in one of the game's completions, before this case's step.
            int start = _tick;
            while (Mine().Count == 0)
            {
                if (_tick - start > MostTicksToSpawn)
                {
                    yield return "the dumpster did not come in " + MostTicksToSpawn + " ticks: " + _job.State + ", " + string.Join("; ", _job.Failures);
                    yield break;
                }

                Step();
                yield return null;
            }

            IMyCubeGrid grid = Mine()[0];

            // Each update of the runner puts the grid back once and counts one tick. Measured
            // before it, with what the grid moved since the last.
            double farthest = 0;
            for (int held = 1; held <= HoldTicks; held++)
            {
                farthest = Math.Max(farthest, Vector3D.Distance(grid.WorldMatrix.Translation, place));
                Step();
                if (Warnings().Count > 0)
                {
                    yield return "the hold let go in its tick " + held + " of " + HoldTicks + ": " + Warnings()[0];
                    yield break;
                }

                if (farthest > MostHeldOff)
                {
                    yield return "in tick " + held + " of the hold the dumpster was " + farthest.ToString("0.0000", Invariant) + " m from its place";
                    yield break;
                }

                yield return null;
            }

            Step();
            string expected = "Scrapyard: warning: let go of '" + Prefab + "' after " + HoldTicks + " ticks, though no ground was found under all of it";
            if (Warnings().Count != 1 || !Warnings()[0].StartsWith(expected, StringComparison.Ordinal))
            {
                yield return "in the tick after the hold's " + HoldTicks + " the log has the warnings '" + string.Join(" / ", Warnings()) + "', expected one that starts '" + expected + "'";
                yield break;
            }

            if (_job.State != SpawnState.Done)
                yield return "the job of a piece that was let go is " + _job.State + ": " + string.Join("; ", _job.Failures);

            for (int i = 0; i < FallTicks; i++)
            {
                yield return null;
                Step();
            }

            double fallen = Vector3D.Dot(place - grid.WorldMatrix.Translation, frame.Up);
            MyLog.Default.WriteLineAndConsole(LogPrefix + "held for " + HoldTicks + " ticks, at most " + farthest.ToString("0.0000", Invariant) + " m off its place; "
                + fallen.ToString("0.00", Invariant) + " m lower " + FallTicks + " ticks after it was let go");
            if (grid.MarkedForClose || fallen < LeastFallen)
                yield return "after it was let go the dumpster " + (grid.MarkedForClose ? "is gone" : "fell only " + fallen.ToString("0.00", Invariant) + " m in " + FallTicks + " ticks");
            if (Warnings().Count != 1)
                yield return "the hold warned " + Warnings().Count + " times";
            List<string> errors = _log.FindAll(line => line.StartsWith("Scrapyard: error: ", StringComparison.Ordinal));
            if (errors.Count > 0)
                yield return "the runner logged " + string.Join(" / ", errors);
        }

        // As the session has it, the tracker before the runner.
        private void Step()
        {
            _tracker.Update();
            _runner.Update();
        }

        private List<string> Warnings()
        {
            return _log.FindAll(line => line.StartsWith("Scrapyard: warning: ", StringComparison.Ordinal));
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

        // Ends what may still run and closes the case's grids. Returns how many there were.
        private int CleanUp()
        {
            if (_job != null)
                _job.Cancel();
            if (_tracker != null)
                _tracker.Unload();
            if (_runner != null)
                _runner.Unload();
            List<IMyCubeGrid> mine = Mine();
            foreach (IMyCubeGrid grid in mine)
                grid.Close();
            return mine.Count;
        }
    }
}
