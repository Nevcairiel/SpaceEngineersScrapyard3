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
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// The engine spawns in a session that loaded its table: a truck through the session's
    /// runner, over the table and the tracker the load made, gets a record with an id above
    /// every id the first session took, is placed and counts. The last case of the second
    /// session, after table-saved-second has checked the next id as the load left it. It does
    /// not save. Its grid is removed again.
    /// </summary>
    public sealed class SecondSessionSpawnTest : IGameTest, IAbandonableGameTest
    {
        private const string Truck = "(NPC-SY) KCLang Truck #03";
        private const int MostTicks = 900;

        // Where table-saved-first and cluster-claimed spawn their trucks, which are gone by
        // now; the ground there takes the truck.
        private static readonly Vector3D Direction = TestSites.Truck;

        private readonly HashSet<long> _before = new HashSet<long>();
        private IEnumerator<string> _run;
        private SpawnJob _job;
        private int _tick;

        public string Name
        {
            get { return "second-session-spawns"; }
        }

        public int TimeoutTicks
        {
            get { return MostTicks + 200; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            _tick = context.Tick;
            try
            {
                if (_run == null)
                    _run = Run().GetEnumerator();
                if (_run.MoveNext() && _run.Current == null)
                    return GameTestStatus.Running;
                context.Message = _run.Current;
            }
            catch (Exception e)
            {
                context.Message = e.ToString();
            }

            if (_job != null)
                _job.Cancel();
            Sweep();
            return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        public void Abandon()
        {
            if (_job != null)
                _job.Cancel();
            Sweep();
        }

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

            string lastId = SessionNotes.Get(HalfClusterSavedFirstTest.LastIdNote);
            if (lastId == null)
            {
                yield return "the first session did not note the last id it took before its save";
                yield break;
            }

            if (planet == null)
            {
                yield return "no planet in the test world";
                yield break;
            }

            if (ScrapyardSession.Spawns == null || ScrapyardSession.Tracking == null || ScrapyardSession.Content == null)
            {
                yield return "the session has no runner, tracker or content";
                yield break;
            }

            long? founder = new GameFactions().FounderOf("SCRAP");
            if (founder == null || founder == 0)
            {
                yield return "the world has no faction SCRAP with a founder";
                yield break;
            }

            StructureDef truck = null;
            foreach (StructureDef structure in ScrapyardSession.Content.Structures.Values)
            {
                if (structure.Prefab == Truck)
                    truck = structure;
            }

            if (truck == null)
            {
                yield return "no structure uses the prefab '" + Truck + "'";
                yield break;
            }

            var terrain = new PlanetTerrain(planet);
            var frame = new MapFrame(terrain, TableSavedFirstTest.OnPlanet(planet, Direction));
            PlannedPiece piece = null;
            for (int i = 0; i < 25 && piece == null; i++)
            {
                var spot = new Vector2D(40 * (i % 5) - 80, 40 * (i / 5) - 80);
                Standing standing = PieceStand.At(terrain, frame, truck, spot, 0, false);
                if (standing.Failure == null)
                    piece = new PlannedPiece { Structure = truck, Kind = PieceKind.Anchor, World = standing.World, Spot = spot, Footprint = standing.Footprint, Bottom = standing.Bottom };
            }

            if (piece == null)
            {
                yield return "no spot near the truck's site takes the truck";
                yield break;
            }

            ClusterTable table = ScrapyardSession.Tracking.Table;
            var plan = new ClusterPlan { Site = frame.Origin, Centre = piece.World.Translation, Up = frame.Up, Radius = 10 };
            plan.Pieces.Add(piece);
            bool done = false;
            _job = ScrapyardSession.Spawns.Spawn(plan, founder.Value, ended => done = true);
            int start = _tick;
            while (!done)
            {
                if (_tick - start > MostTicks)
                {
                    yield return "the truck's job has not ended after " + MostTicks + " ticks";
                    yield break;
                }

                yield return null;
            }

            // The update after the job's end, in which the session's tracker has asked the grid.
            yield return null;
            long taken = long.Parse(lastId, CultureInfo.InvariantCulture);
            ClusterRecord record = table.Cluster(_job.Cluster);
            if (_job.State != SpawnState.Done || record == null)
            {
                yield return "the truck's job is " + _job.State + " (" + string.Join("; ", _job.Failures) + "), its record " + (record == null ? "is not there" : "is");
                yield break;
            }

            if (record.Id <= taken)
                yield return "the truck's record has the id " + record.Id + ", not above " + taken + ", the last id the first session took";
            if (record.Placing || record.Grids.Count != 1 || !table.Counts(record))
                yield return "the truck's record is " + (record.Placing ? "still being placed" : "placed") + " with " + record.Grids.Count + " grids and "
                    + (table.Counts(record) ? "counts" : "does not count") + "; expected placed, with one grid, counting";
        }

        private void Sweep()
        {
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities, entity => entity is IMyCubeGrid);
            foreach (IMyEntity entity in entities)
            {
                if (!_before.Contains(entity.EntityId) && !entity.MarkedForClose)
                    entity.Close();
            }
        }
    }
}
