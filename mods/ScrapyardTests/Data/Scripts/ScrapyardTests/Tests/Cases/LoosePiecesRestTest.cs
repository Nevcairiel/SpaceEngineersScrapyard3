using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Spawning;
using Scrapyard.Game;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Spawning;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Spawns a dumpster ten times, each on ground that has had no dynamic grid near it, so
    /// that the planet has no collision shape there when the dumpster comes, and each at
    /// another point of the ten ticks in which the planet looks for dynamic grids. None may
    /// sink into the ground, be thrown away by it or lose a block, and most must have come
    /// with no ground under them, or the case shows nothing. Without the hold of
    /// <see cref="PieceHandle.Hold"/> a third of them sank, and
    /// one in ten was thrown some metres.
    /// </summary>
    public sealed class LoosePiecesRestTest : IGameTest, IAbandonableGameTest
    {
        private const string Prefab = "(NPC-SY) Dumpster #01";
        private const string LogPrefix = "ScrapyardTests: loose-pieces-rest: ";
        private const int Attempts = 10;
        private const int WatchedTicks = 180;
        private const int MostTicksToSpawn = 900;

        // After this many ticks without a dynamic grid the physics of the earlier cases' places is gone.
        private const int TicksBefore = 150;

        // The limits. Measured with the hold, 50 dumpsters: never lower than 0.01 m, moved
        // 0.38 m at most (one that slid on a slope), turned 2.2° at most.
        private const double MostSunk = 0.05, MostMoved = 1, MostTurned = 15;

        // So many of the dumpsters must have had no collision under them in the tick they were first seen.
        private const int FewestWithoutGround = Attempts / 2;

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        private readonly HashSet<long> _before = new HashSet<long>();
        private readonly List<string> _wrong = new List<string>();
        private IEnumerator<string> _run;
        private MyPlanet _planet;
        private PlanetTerrain _terrain;
        private long _founder;
        private int _tick, _places, _withoutGround;

        public string Name
        {
            get { return "loose-pieces-rest"; }
        }

        public int TimeoutTicks
        {
            get { return TicksBefore + Attempts * (MostTicksToSpawn + WatchedTicks + 20) + 500; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            _tick = context.Tick;
            try
            {
                if (_run == null)
                    _run = Run().GetEnumerator();
                if (_run.MoveNext())
                {
                    if (_run.Current == null)
                        return GameTestStatus.Running;
                    _wrong.Add(_run.Current);
                }
            }
            catch (Exception e)
            {
                _wrong.Add(e.ToString());
            }

            Sweep();
            if (_wrong.Count == 0)
                return GameTestStatus.Passed;

            context.Message = _wrong[0] + (_wrong.Count > 1 ? " (and " + (_wrong.Count - 1) + " more; every dumpster has a line in the game's log)" : "");
            return GameTestStatus.Failed;
        }

        public void Abandon()
        {
            Sweep();
        }

        // Gives null to be called again in the next tick, or what makes going on pointless.
        // What is over a limit goes to _wrong, and the case goes on with the next dumpster.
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

            if (_planet == null)
            {
                yield return "no planet in the test world";
                yield break;
            }

            if (ScrapyardSession.Spawns == null)
            {
                yield return "the session has no spawn runner";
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

            _founder = founder.Value;
            _terrain = new PlanetTerrain(_planet);
            for (int i = 0; i < TicksBefore; i++)
                yield return null;

            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                foreach (string step in Dumpster(structure, attempt))
                    yield return step;

                Sweep();
                yield return null;
            }

            MyLog.Default.WriteLineAndConsole(LogPrefix + _withoutGround + " of " + Attempts + " came with no collision of the planet under them");
            if (_withoutGround < FewestWithoutGround)
                _wrong.Add("only " + _withoutGround + " of " + Attempts + " dumpsters came where the planet had no collision yet, so the case shows too little");
        }

        // Whether a ray through the piece's pivot meets the planet's collision.
        private static bool GroundAt(MatrixD world)
        {
            var hits = new List<IHitInfo>();
            MyAPIGateway.Physics.CastRay(world.Translation + world.Up * 10, world.Translation - world.Up * 10, hits);
            return hits.Exists(hit => hit.HitEntity is MyVoxelBase);
        }

        private IEnumerable<string> Dumpster(StructureDef structure, int attempt)
        {
            string name = "dumpster " + attempt;

            // A place of its own, two kilometres from the last: the planet makes its
            // collision shape a kilometre at a time.
            MapFrame frame = null;
            Standing standing = default(Standing);
            Vector2D spot = Vector2D.Zero;
            bool found = false;
            while (!found)
            {
                double angle = 0.035 * _places++;
                var direction = new Vector3D(Math.Cos(angle), 0.3 * Math.Sin(angle * 7), Math.Sin(angle));
                frame = new MapFrame(_terrain, _planet.WorldMatrix.Translation + Vector3D.Normalize(direction) * _planet.AverageRadius);
                for (int i = 0; i < 25 && !found; i++)
                {
                    spot = new Vector2D(40 * (i % 5) - 80, 40 * (i / 5) - 80);
                    standing = PieceStand.At(_terrain, frame, structure, spot, 0, false);
                    found = standing.Failure == null;
                }

                if (_places > 100 * Attempts)
                {
                    yield return name + ": no ground for it was found";
                    yield break;
                }
            }

            var plan = new ClusterPlan { Site = frame.Origin, Centre = frame.Origin, Up = frame.Up };
            plan.Pieces.Add(new PlannedPiece { Structure = structure, Kind = PieceKind.Anchor, World = standing.World, Spot = spot, Footprint = standing.Footprint, Bottom = standing.Bottom });

            // Another point of the planet's ten ticks each time.
            for (int i = 0; i <= attempt % 10; i++)
                yield return null;

            bool done = false;
            SpawnJob job = ScrapyardSession.Spawns.Spawn(plan, _founder, ended => done = true);
            int start = _tick;
            bool seen = false;
            while (!done)
            {
                if (_tick - start > MostTicksToSpawn)
                {
                    job.Cancel();
                    yield return name + ": not spawned after " + MostTicksToSpawn + " ticks";
                    yield break;
                }

                yield return null;
                if (!seen && Mine().Count > 0)
                {
                    seen = true;
                    if (!GroundAt(standing.World))
                        _withoutGround++;
                }
            }

            if (job.State != SpawnState.Done)
            {
                yield return name + ": the job is " + job.State + ": " + string.Join("; ", job.Failures);
                yield break;
            }

            List<IMyCubeGrid> came = Mine();
            if (came.Count != 1)
            {
                yield return name + ": " + came.Count + " grids came";
                yield break;
            }

            IMyCubeGrid grid = came[0];
            GridMeasure measure = structure.Piece.Grids[0];
            int blocksThen = Blocks(grid);
            double lowest = 0;
            for (int i = 0; i < WatchedTicks && !grid.Closed; i++)
            {
                yield return null;
                if (!grid.Closed)
                    lowest = Math.Min(lowest, Vector3D.Dot((MatrixD.Invert(measure.ToPiece) * grid.WorldMatrix).Translation - standing.World.Translation, standing.World.Up));
            }

            if (grid.Closed)
            {
                _wrong.Add(name + ": its grid is gone");
                yield break;
            }

            List<IMyCubeGrid> now = Mine();
            int blocksNow = 0;
            foreach (IMyCubeGrid part in now)
                blocksNow += Blocks(part);

            MatrixD piece = MatrixD.Invert(measure.ToPiece) * grid.WorldMatrix;
            double moved = Vector3D.Distance(piece.Translation, standing.World.Translation);
            double turned = Math.Acos(MathHelper.Clamp(Vector3D.Dot(Vector3D.Normalize(piece.Up), standing.World.Up), -1, 1)) * 180 / Math.PI;
            string line = name + ": lowest " + (-lowest).ToString("0.00", Invariant) + " m under its place, after " + WatchedTicks + " ticks moved "
                + moved.ToString("0.00", Invariant) + " m and turned " + turned.ToString("0.0", Invariant) + "°, " + now.Count + " grids, blocks " + blocksThen + " then " + blocksNow;
            MyLog.Default.WriteLineAndConsole(LogPrefix + line);

            if (-lowest > MostSunk)
                _wrong.Add(name + ": it sank " + (-lowest).ToString("0.00", Invariant) + " m under its place");
            if (moved > MostMoved || turned > MostTurned)
                _wrong.Add(name + ": it moved " + moved.ToString("0.00", Invariant) + " m and turned " + turned.ToString("0.0", Invariant) + "°");
            if (now.Count != 1 || blocksNow != blocksThen)
                _wrong.Add(name + ": it had " + blocksThen + " blocks in one grid and has " + blocksNow + " in " + now.Count);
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

        private void Sweep()
        {
            foreach (IMyCubeGrid grid in Mine())
                grid.Close();
        }
    }
}
