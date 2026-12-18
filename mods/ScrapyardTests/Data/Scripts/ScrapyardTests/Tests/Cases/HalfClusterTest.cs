using System;
using System.Collections.Generic;
using System.Globalization;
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
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// The first half: the world is saved between a cluster's anchor and its last
    /// piece. A hand-built plan of a fence panel, a grid with no block that can have an
    /// owner, and a truck scattered by it is spawned through the session's runner, and the
    /// world is saved in the first update in which the table has the cluster's record, while
    /// the truck is not yet in the world. This is the last case of the first session and
    /// makes its one save; it saves when it fails too, so that the second session runs.
    /// Right before the save it takes a cluster id that nothing gets, and notes it: only a
    /// saved next id is above it after the load, since no record of the save has it.
    /// </summary>
    public sealed class HalfClusterSavedFirstTest : IGameTest
    {
        // The notes for the second half, and the clock of the save and the last id taken
        // before it for table-saved.
        public const string IdNote = "half-cluster.id";
        public const string AnchorNote = "half-cluster.anchor";
        public const string SiteNote = "half-cluster.site";
        public const string SavedNowNote = "saved-now";
        public const string LastIdNote = "saved-last-id";

        private const string Fence = "(NPC-SY) Fence #01";
        private const string Truck = "(NPC-SY) KCLang Truck #03";
        private const int MostTicks = 900;

        // Places of its own, away from the other cases' and from the world's start; the
        // first whose ground takes both pieces is used.
        private static readonly Vector3D[] Directions =
        {
            new Vector3D(0.1, 0.95, 0.2),
            new Vector3D(-0.5, -0.5, 0.7),
            new Vector3D(0.7, 0.1, -0.7),
        };

        private IEnumerator<string> _run;
        private MyPlanet _planet;
        private PlanetTerrain _terrain;
        private int _tick;
        private bool _saved;

        public string Name
        {
            get { return "half-cluster-saved-first"; }
        }

        public int TimeoutTicks
        {
            get { return MostTicks + 300; }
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

            // The session's one save, also after a failure: the second session runs on it.
            if (!_saved)
            {
                _saved = true;

                // So that table-saved still checks what it can.
                if (ScrapyardSession.Tracking != null)
                    BeforeSave(ScrapyardSession.Tracking.Table);
                if (!MyAPIGateway.Session.Save())
                    context.Message = (context.Message == null ? "" : context.Message + "; and ") + "Session.Save() returned false";
            }

            return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        private IEnumerable<string> Run()
        {
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities, entity => entity is MyPlanet);
            foreach (IMyEntity entity in entities)
                _planet = (MyPlanet)entity;

            if (_planet == null)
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

            StructureDef fence = Structure(Fence), truck = Structure(Truck);
            string unfit = Unownable(fence);
            if (unfit != null)
            {
                yield return "the fence panel " + fence.Key + " " + unfit + ", so it is no anchor of one unownable grid";
                yield break;
            }

            _terrain = new PlanetTerrain(_planet);
            ClusterPlan plan = null;
            foreach (Vector3D direction in Directions)
            {
                plan = Plan(new MapFrame(_terrain, TableSavedFirstTest.OnPlanet(_planet, direction)), fence, truck);
                if (plan != null)
                    break;
            }

            if (plan == null)
            {
                yield return "no place of the case takes both the fence panel and the truck";
                yield break;
            }

            ClusterTable table = ScrapyardSession.Tracking.Table;
            SpawnJob job = ScrapyardSession.Spawns.Spawn(plan, founder.Value, null);

            // The session's update comes before the case's in a tick: the record is opened in
            // the game's callback of the anchor, and the runner's step of this tick may have
            // started the truck since.
            int start = _tick;
            ClusterRecord record;
            while ((record = table.Cluster(job.Cluster)) == null)
            {
                if (job.State != SpawnState.Running)
                {
                    yield return "the job is " + job.State + " and its record was never seen: " + string.Join("; ", job.Failures);
                    yield break;
                }

                if (_tick - start > MostTicks)
                {
                    job.Cancel();
                    yield return "the anchor's record was not opened in " + MostTicks + " ticks";
                    yield break;
                }

                yield return null;
            }

            if (job.Outcomes[1] == PieceOutcome.Added)
            {
                yield return "the truck was in the world in the first update in which the table had the record, so the save would not fall between the anchor and the truck";
                yield break;
            }

            if (record.Discovered)
            {
                yield return "the new half cluster was already discovered";
                yield break;
            }
            if (!record.Placing || record.Grids.Count != 1 || record.Grids[0].Piece != 0)
            {
                yield return "in the first update with the record, it is " + (record.Placing ? "" : "not ") + "being placed and has " + record.Grids.Count
                    + " grids, expected the anchor's alone while being placed";
                yield break;
            }

            MyLog.Default.WriteLineAndConsole("ScrapyardTests: half-cluster-saved: the save comes " + (_tick - start) + " ticks after the spawn, with the truck " + job.Outcomes[1]);
            SessionNotes.Set(IdNote, job.Cluster.ToString(CultureInfo.InvariantCulture));
            SessionNotes.Set(AnchorNote, record.Grids[0].EntityId.ToString(CultureInfo.InvariantCulture));
            SessionNotes.Set(SiteNote, TableSavedFirstTest.Text(plan.Site));
            BeforeSave(table);

            // Saved in this update, before the job's next step: the record is being placed,
            // and the truck is on its way.
            _saved = true;
            if (!MyAPIGateway.Session.Save())
                yield return "Session.Save() returned false";
        }

        // Notes the clock of the save, and takes an id that no record gets and notes it: the
        // last id taken before the save, above every record's in it.
        private static void BeforeSave(ClusterTable table)
        {
            SessionNotes.Set(SavedNowNote, table.Now.ToString(CultureInfo.InvariantCulture));
            SessionNotes.Set(LastIdNote, table.TakeId().ToString(CultureInfo.InvariantCulture));
        }

        // Null when the structure spawns one grid, static, with no block that can have an owner; else what it is.
        private static string Unownable(StructureDef structure)
        {
            if (structure.Piece == null)
                return "has no measure";
            int grids = 0;
            foreach (GridMeasure grid in structure.Piece.Grids)
            {
                if (grid.Blocks == 0)
                    continue;
                grids++;
                if (grid.Ownable)
                    return "has a block that can have an owner";
            }

            if (grids != 1)
                return "spawns " + grids + " grids";
            return structure.Piece.HasStatic ? null : "is not static";
        }

        // The fence as the anchor and the truck scattered by it, each at a spot of the frame it stands on.
        private ClusterPlan Plan(MapFrame frame, StructureDef fence, StructureDef truck)
        {
            PlannedPiece anchor = null, scattered = null;
            for (int i = 0; i < 25 && scattered == null; i++)
            {
                var spot = new Vector2D(40 * (i % 5) - 80, 40 * (i / 5) - 80);
                StructureDef structure = anchor == null ? fence : truck;
                Standing standing = PieceStand.At(_terrain, frame, structure, spot, 0, false);
                if (standing.Failure != null)
                    continue;

                var piece = new PlannedPiece
                {
                    Structure = structure,
                    Kind = anchor == null ? PieceKind.Anchor : PieceKind.Scatter,
                    Parent = anchor == null ? -1 : 0,
                    World = standing.World,
                    Spot = spot,
                    Footprint = standing.Footprint,
                    Bottom = standing.Bottom,
                };
                if (anchor == null)
                    anchor = piece;
                else
                    scattered = piece;
            }

            if (scattered == null)
                return null;

            var plan = new ClusterPlan { Site = frame.Origin, Centre = anchor.World.Translation, Up = frame.Up, Radius = 120 };
            plan.Pieces.Add(anchor);
            plan.Pieces.Add(scattered);
            return plan;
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
    }

    /// <summary>
    /// The second half, on the world saved while the cluster was being placed: its record is
    /// live and placed, of unownable grids only, counts, and has the anchor alone; the
    /// truck, should the save have caught it on its way, is not in it, and nothing is added
    /// in the ticks that follow. Closing the anchor ends the cluster. Then whatever else
    /// stands at the site is removed.
    /// </summary>
    public sealed class HalfClusterSavedSecondTest : IGameTest, IAbandonableGameTest
    {
        private const int WatchedTicks = 300;

        // Everything at the site is the case's: both pieces stand within 120 m of it.
        private const double SiteReach = 200;

        private IEnumerator<string> _run;
        private Vector3D? _site;

        public string Name
        {
            get { return "half-cluster-saved-second"; }
        }

        public int TimeoutTicks
        {
            get { return WatchedTicks + 100; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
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

            ClearSite();
            return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        public void Abandon()
        {
            ClearSite();
        }

        private IEnumerable<string> Run()
        {
            string id = SessionNotes.Get(HalfClusterSavedFirstTest.IdNote), anchor = SessionNotes.Get(HalfClusterSavedFirstTest.AnchorNote);
            string site = SessionNotes.Get(HalfClusterSavedFirstTest.SiteNote);
            if (id == null || anchor == null || site == null)
            {
                yield return "the first session did not note the cluster it saved half placed";
                yield break;
            }

            _site = TableSavedFirstTest.Point(site);
            if (ScrapyardSession.Tracking == null)
            {
                yield return "the session has no tracker";
                yield break;
            }

            ClusterTable table = ScrapyardSession.Tracking.Table;
            long cluster = long.Parse(id, CultureInfo.InvariantCulture), anchorId = long.Parse(anchor, CultureInfo.InvariantCulture);
            ClusterRecord record = table.Cluster(cluster);
            if (record == null)
            {
                yield return "no live record has the id " + cluster + " of the cluster saved half placed; the table has " + table.Live.Count + " live records";
                yield break;
            }

            string wrong = Loaded(table, record, anchorId);
            if (wrong != null)
            {
                yield return "after the load, " + wrong;
                yield break;
            }

            var anchorGrid = MyAPIGateway.Entities.GetEntityById(anchorId) as IMyCubeGrid;
            if (anchorGrid == null || anchorGrid.MarkedForClose)
            {
                yield return "the anchor's grid " + anchorId + " is not in the loaded world";
                yield break;
            }

            // No job outlives its session: nothing comes to the record any more.
            for (int i = 0; i < WatchedTicks; i++)
            {
                yield return null;
                if (table.Cluster(cluster) != record)
                {
                    yield return "the record ended " + (i + 1) + " ticks after the load";
                    yield break;
                }

                wrong = Loaded(table, record, anchorId);
                if (wrong != null)
                {
                    yield return (i + 1) + " ticks after the load, " + wrong;
                    yield break;
                }
            }

            // The anchor is the cluster's only grid: closed, the cluster has ended by the
            // session tracker's next update (a close holds the table's ends until then).
            int ended = EndedAt(table, record.Centre);
            anchorGrid.Close();
            yield return null;
            if (table.Cluster(cluster) != null || EndedAt(table, record.Centre) != ended + 1)
                yield return "closing the anchor, the cluster's only grid, " + (table.Cluster(cluster) != null ? "left the record live" : "made no ended entry at its centre") + " in the next update";
        }

        private static int EndedAt(ClusterTable table, Vector3D centre)
        {
            int count = 0;
            foreach (EndedCluster ended in table.Ended)
            {
                if (ended.Centre == centre)
                    count++;
            }

            return count;
        }

        // Null when the record is as the load should leave it; else what it is.
        private static string Loaded(ClusterTable table, ClusterRecord record, long anchorId)
        {
            if (record.Discovered)
                return "the half cluster became discovered across the restart";
            if (record.Placing)
                return "the record is being placed";
            if (!record.OnlyUnownable)
                return "the record is not of unownable grids only";
            if (!table.Counts(record))
                return "the record does not count";
            if (record.Grids.Count != 1 || record.Grids[0].EntityId != anchorId)
                return "the record has " + record.Grids.Count + " grids, expected the anchor's " + anchorId + " alone";
            return null;
        }

        // Closes the anchor and whatever else stands at the site: the truck, if the save caught it.
        private void ClearSite()
        {
            if (_site == null)
                return;

            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities, entity => entity is IMyCubeGrid);
            int closed = 0;
            foreach (IMyEntity entity in entities)
            {
                if (!entity.MarkedForClose && Vector3D.Distance(entity.WorldMatrix.Translation, _site.Value) <= SiteReach)
                {
                    entity.Close();
                    closed++;
                }
            }

            MyLog.Default.WriteLineAndConsole("ScrapyardTests: half-cluster-saved: closed " + closed + " grids at the site after the load and the anchor's close");
        }
    }
}
