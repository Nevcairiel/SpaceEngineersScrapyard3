using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Signals;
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
    /// The first half of the proof that the session's cluster table is saved with the world
    /// and comes back. Through the session's runner and in the session's table: the Farm is
    /// spawned and left standing, a truck is spawned and removed again, and a record of the
    /// case's own making names a grid that no entity is. What the second session is to find
    /// is noted outside the world. The case does not save: the last case of the session does.
    /// </summary>
    public sealed class TableSavedFirstTest : IGameTest, IAbandonableGameTest
    {
        // The notes for the second half.
        public const string FarmIdNote = "table-saved.farm-id";
        public const string FarmTextNote = "table-saved.farm-text";
        public const string FarmGridsNote = "table-saved.farm-grids";
        public const string TruckIdNote = "table-saved.truck-id";
        public const string TruckCentreNote = "table-saved.truck-centre";
        public const string MadeIdNote = "table-saved.made-id";
        public const string MadeCentreNote = "table-saved.made-centre";
        public const string NowNote = "table-saved.now";

        private const string Truck = "(NPC-SY) KCLang Truck #03";
        private const string FarmTheme = "ScrapyardExample/Farm";
        private const int FarmSeed = 110;
        private const int MostTicksForFarm = 3000;
        private const int MostTicksPerSpawn = 900;

        // The Farm at the first site of the recorded plans, with their seed.
        private static readonly Vector3D FarmDirection = TestSites.Farm;

        // The truck where cluster-claimed spawns its own; the ground there takes it.
        private static readonly Vector3D TruckDirection = TestSites.Truck;

        // The record of the case's own making stands nowhere: only its centre is needed.
        private static readonly Vector3D MadeDirection = new Vector3D(-0.2, -0.95, 0.1);

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        private readonly HashSet<long> _before = new HashSet<long>();
        private IEnumerator<string> _run;
        private MyPlanet _planet;
        private PlanetTerrain _terrain;
        private long _founder;
        private int _tick;

        public string Name
        {
            get { return "table-saved-first"; }
        }

        public int TimeoutTicks
        {
            get { return MostTicksForFarm + MostTicksPerSpawn + 500; }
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

            // The Farm stays for the second session; on a failure nothing of the case does.
            if (context.Message == null)
                return GameTestStatus.Passed;
            Sweep();
            return GameTestStatus.Failed;
        }

        public void Abandon()
        {
            Sweep();
        }

        // Gives null to be called again in the next tick, or what is wrong. Ends when all is well.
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

            _founder = founder.Value;
            _terrain = new PlanetTerrain(_planet);
            ClusterTable table = ScrapyardSession.Tracking.Table;

            // --- the Farm, which stays ---
            ThemeDef theme;
            if (!ScrapyardSession.Content.Themes.TryGetValue(FarmTheme, out theme))
            {
                yield return "the example content has no theme " + FarmTheme;
                yield break;
            }

            Vector3D site = OnPlanet(_planet, FarmDirection);
            var planning = new PlanJob(ClusterRoll.Roll(ScrapyardSession.Content, theme, _terrain.Info, FarmSeed), _terrain, site);
            while (planning.Step(int.MaxValue) == PlanState.Running)
            {
            }

            if (planning.State != PlanState.Planned)
            {
                yield return "the Farm was not planned: " + planning.Rejection;
                yield break;
            }

            SpawnJob farmJob = null;
            foreach (string step in Spawned(planning.Plan, "the Farm", MostTicksForFarm, job => farmJob = job))
                yield return step;
            if (farmJob == null)
                yield return "the job of the Farm gave no result";

            // One update later: the job's end comes in the runner's update, before that
            // frame's after-simulation, where the game looks for parts that come loose of the
            // last piece's grids and the tracker adds them to the record.
            yield return null;
            ClusterRecord farm = table.Cluster(farmJob.Cluster);
            if (farm == null || farm.Placing || farm.Grids.Count < 2)
            {
                yield return "the Farm's record " + (farm == null ? "is not live" : farm.Placing ? "is still being placed" : "has " + farm.Grids.Count + " grids")
                    + " after its job was done";
                yield break;
            }

            if (farm.Discovered)
            {
                yield return "the new Farm was already discovered";
                yield break;
            }
            var roster = new List<SignalPlayer>();
            new GamePlayers().Roster(roster);
            if (roster.Count != 0)
            {
                yield return "the unattended world has a connected player";
                yield break;
            }
            // Simulate a visit to this Farm alone, with world signals still off.
            roster.Add(new SignalPlayer(1, farm.Centre));
            SignalScan.Discover(farm, roster, new SignalSettings().DiscoveryRange);
            if (!farm.Discovered)
            {
                yield return "a visit at the Farm's centre did not discover it";
                yield break;
            }
            var grids = new List<string>();
            foreach (TrackedGrid grid in farm.Grids)
                grids.Add(grid.EntityId.ToString(Invariant));
            SessionNotes.Set(FarmIdNote, farm.Id.ToString(Invariant));
            SessionNotes.Set(FarmTextNote, TextOf(table, farm));
            SessionNotes.Set(FarmGridsNote, string.Join(",", grids));

            // --- a truck that is removed again: an ended entry ---
            StructureDef truck = Structure(Truck);
            var frame = new MapFrame(_terrain, OnPlanet(_planet, TruckDirection));
            PlannedPiece piece = Standing(frame, truck);
            if (piece == null)
            {
                yield return "no spot near the truck's site takes the truck";
                yield break;
            }

            var truckPlan = new ClusterPlan { Site = frame.Origin, Centre = piece.World.Translation, Up = frame.Up, Radius = 10 };
            truckPlan.Pieces.Add(piece);
            SpawnJob truckJob = null;
            foreach (string step in Spawned(truckPlan, "the truck", MostTicksPerSpawn, job => truckJob = job))
                yield return step;
            if (truckJob == null)
                yield return "the job of the truck gave no result";

            ClusterRecord truckRecord = table.Cluster(truckJob.Cluster);
            if (truckRecord == null || truckRecord.Grids.Count != 1)
            {
                yield return "the truck's record " + (truckRecord == null ? "is not live" : "has " + truckRecord.Grids.Count + " grids") + " after its job was done";
                yield break;
            }

            MyAPIGateway.Entities.GetEntityById(truckRecord.Grids[0].EntityId).Close();
            yield return null;
            if (table.Cluster(truckJob.Cluster) != null || !EndedAt(table, truckRecord.Centre))
            {
                yield return "the truck's cluster has not ended after its grid was closed";
                yield break;
            }

            SessionNotes.Set(TruckIdNote, truckJob.Cluster.ToString(Invariant));
            SessionNotes.Set(TruckCentreNote, Text(truckRecord.Centre));

            // --- a record whose grid will not be in the loaded world ---
            long made = table.TakeId();
            Vector3D centre = OnPlanet(_planet, MadeDirection);
            var madePlan = new ClusterPlan { Site = centre, Centre = centre, Up = Vector3D.Normalize(centre - _planet.PositionComp.GetPosition()), Radius = 20, Seed = 7 };
            madePlan.Pieces.Add(new PlannedPiece { Structure = truck, Kind = PieceKind.Anchor });
            long nobody = Nobody();
            table.Open(made, madePlan);
            table.Add(made, new TrackedGrid { EntityId = nobody, Piece = 0, Grid = 0, Structure = truck.Key, Ownable = true });
            table.Placed(made);
            ClusterRecord madeRecord = table.Cluster(made);
            if (madeRecord == null || madeRecord.Grids.Count != 1 || !table.Counts(madeRecord))
            {
                yield return "the record of the case's own making " + (madeRecord == null ? "is not live" : "does not count") + " after it was placed";
                yield break;
            }

            SessionNotes.Set(MadeIdNote, made.ToString(Invariant));
            SessionNotes.Set(MadeCentreNote, Text(centre));
            SessionNotes.Set(NowNote, table.Now.ToString(Invariant));
        }

        // Spawns the plan through the session's runner and gives its job once it is done, or says what is wrong.
        private IEnumerable<string> Spawned(ClusterPlan plan, string what, int mostTicks, Action<SpawnJob> spawned)
        {
            bool done = false;
            SpawnJob job = ScrapyardSession.Spawns.Spawn(plan, _founder, ended => done = true);
            int start = _tick;
            while (!done)
            {
                if (_tick - start > mostTicks)
                {
                    job.Cancel();
                    yield return "the job of " + what + " has not ended after " + mostTicks + " ticks";
                    yield break;
                }

                yield return null;
            }

            if (job.State != SpawnState.Done)
            {
                yield return "the job of " + what + " is " + job.State + ": " + string.Join("; ", job.Failures);
                yield break;
            }

            spawned(job);
        }

        // The truck at the first spot near the frame's origin it can stand on.
        private PlannedPiece Standing(MapFrame frame, StructureDef truck)
        {
            for (int i = 0; i < 25; i++)
            {
                var spot = new Vector2D(40 * (i % 5) - 80, 40 * (i / 5) - 80);
                Standing standing = PieceStand.At(_terrain, frame, truck, spot, 0, false);
                if (standing.Failure == null)
                    return new PlannedPiece { Structure = truck, Kind = PieceKind.Anchor, World = standing.World, Spot = spot, Footprint = standing.Footprint, Bottom = standing.Bottom };
            }

            return null;
        }

        // An entity id that no entity has.
        private static long Nobody()
        {
            long id = 0x5C4A70000000001L;
            while (MyAPIGateway.Entities.GetEntityById(id) != null)
                id++;
            return id;
        }

        /// <summary>
        /// A record as TableText writes it, in a text that TableText reads: the table's first
        /// two lines, the clock and the next id, then the record's own lines.
        /// </summary>
        public static string TextOf(ClusterTable table, ClusterRecord record)
        {
            string[] lines = TableText.Write(table).Split('\n');
            var text = new StringBuilder();
            text.Append(lines[0]).Append('\n').Append(lines[1]).Append('\n');
            string head = "cluster|" + record.Id.ToString(Invariant) + "|";
            for (int i = 2; i < lines.Length; i++)
            {
                if (!lines[i].StartsWith(head, StringComparison.Ordinal))
                    continue;

                text.Append(lines[i]).Append('\n');
                for (int j = i + 1; j < lines.Length && lines[j].StartsWith("grid|", StringComparison.Ordinal); j++)
                    text.Append(lines[j]).Append('\n');
                break;
            }

            return text.ToString();
        }

        /// <summary>The record's own lines of a text of <see cref="TextOf"/>: what follows the clock's line.</summary>
        public static string RecordLines(string text)
        {
            int first = text.IndexOf('\n');
            int second = first < 0 ? -1 : text.IndexOf('\n', first + 1);
            return second < 0 ? "" : text.Substring(second + 1);
        }

        /// <summary>Whether the table has an ended entry with exactly this centre.</summary>
        public static bool EndedAt(ClusterTable table, Vector3D centre)
        {
            foreach (EndedCluster ended in table.Ended)
            {
                if (ended.Centre == centre)
                    return true;
            }

            return false;
        }

        /// <summary>A point as a note: three numbers that read back bit for bit.</summary>
        public static string Text(Vector3D point)
        {
            return point.X.ToString("G17", Invariant) + " " + point.Y.ToString("G17", Invariant) + " " + point.Z.ToString("G17", Invariant);
        }

        public static Vector3D Point(string text)
        {
            string[] parts = text.Split(' ');
            return new Vector3D(double.Parse(parts[0], Invariant), double.Parse(parts[1], Invariant), double.Parse(parts[2], Invariant));
        }

        public static Vector3D OnPlanet(MyPlanet planet, Vector3D direction)
        {
            return planet.PositionComp.GetPosition() + Vector3D.Normalize(direction) * planet.AverageRadius;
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

    /// <summary>
    /// The second half, on the world the first session saved: the Farm's record is there as
    /// it was, over grids that are in the world and listened to; the truck's cluster and the
    /// record whose grid is not in the world have ended, the latter at the load; the clock
    /// and the ids go on. Then what a load does with a text it can't read, and the Farm's end
    /// when its grids are closed. Every grid of the Farm is removed again.
    /// </summary>
    public sealed class TableSavedSecondTest : IGameTest, IAbandonableGameTest
    {
        private const string ErrorLine = "Scrapyard: error: the saved cluster table can't be read (";
        private const string UnmatchedLine = "Scrapyard: error: the saved cluster table was read, but asking the loaded world for its grids failed (";
        private const string OwnersLine = "Scrapyard: error: asking a saved grid for its owners failed: ";

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        private IEnumerator<string> _run;
        private readonly List<long> _farmGrids = new List<long>();

        public string Name
        {
            get { return "table-saved-second"; }
        }

        public int TimeoutTicks
        {
            get { return 100; }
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

            // What is left of the Farm, whatever the outcome.
            foreach (long entityId in _farmGrids)
            {
                IMyEntity entity = MyAPIGateway.Entities.GetEntityById(entityId);
                if (entity != null && !entity.MarkedForClose)
                    entity.Close();
            }

            return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        // What is left of the Farm, as the update closes it at the end.
        public void Abandon()
        {
            foreach (long entityId in _farmGrids)
            {
                IMyEntity entity = MyAPIGateway.Entities.GetEntityById(entityId);
                if (entity != null && !entity.MarkedForClose)
                    entity.Close();
            }
        }

        private IEnumerable<string> Run()
        {
            string farmId = SessionNotes.Get(TableSavedFirstTest.FarmIdNote), farmText = SessionNotes.Get(TableSavedFirstTest.FarmTextNote);
            string farmGrids = SessionNotes.Get(TableSavedFirstTest.FarmGridsNote), truckId = SessionNotes.Get(TableSavedFirstTest.TruckIdNote);
            string truckCentre = SessionNotes.Get(TableSavedFirstTest.TruckCentreNote), madeId = SessionNotes.Get(TableSavedFirstTest.MadeIdNote);
            string madeCentre = SessionNotes.Get(TableSavedFirstTest.MadeCentreNote), noted = SessionNotes.Get(TableSavedFirstTest.NowNote);
            string saved = SessionNotes.Get(HalfClusterSavedFirstTest.SavedNowNote), lastId = SessionNotes.Get(HalfClusterSavedFirstTest.LastIdNote);
            if (farmId == null || farmText == null || farmGrids == null || truckId == null || truckCentre == null || madeId == null || madeCentre == null || noted == null)
            {
                yield return "the first session did not note all the table-saved case needs";
                yield break;
            }

            if (saved == null || lastId == null)
            {
                yield return "the first session did not note the clock of its save and the last id taken before it";
                yield break;
            }

            foreach (string grid in farmGrids.Split(','))
                _farmGrids.Add(long.Parse(grid, Invariant));

            if (ScrapyardSession.Tracking == null)
            {
                yield return "the session has no tracker";
                yield break;
            }

            ClusterTable table = ScrapyardSession.Tracking.Table;
            long farm = long.Parse(farmId, Invariant), truck = long.Parse(truckId, Invariant), made = long.Parse(madeId, Invariant);
            long notedNow = long.Parse(noted, Invariant), savedNow = long.Parse(saved, Invariant), lastTaken = long.Parse(lastId, Invariant);

            // --- the next id was saved. Nothing has taken an id in this session yet, and the
            // last one taken before the save belongs to no record, so a table that rebuilt its
            // next id from its records would give one at or below it. ---
            if (table.NextId != lastTaken + 1)
                yield return "the table's next id after the load is " + table.NextId + ", expected " + (lastTaken + 1) + ", one above the last id taken before the save, which no record has";

            // --- the Farm is there as it was, and every grid of it is listened to ---
            ClusterRecord record = table.Cluster(farm);
            if (record == null)
            {
                yield return "no live record has the Farm's id " + farm + "; the table has " + table.Live.Count + " live records";
                yield break;
            }

            if (!record.Discovered)
            {
                yield return "the Farm lost its discovery state across the restart";
                yield break;
            }
            string expected = TableSavedFirstTest.RecordLines(farmText), found = TableSavedFirstTest.RecordLines(TableSavedFirstTest.TextOf(table, record));
            if (found != expected)
            {
                yield return "the Farm's record is not as it was saved: " + FirstDifference(expected, found);
                yield break;
            }

            if (record.Placing)
            {
                yield return "the Farm's record is being placed after the load";
                yield break;
            }

            foreach (TrackedGrid grid in record.Grids)
            {
                var entity = MyAPIGateway.Entities.GetEntityById(grid.EntityId) as IMyCubeGrid;
                TrackedGrid known;
                if (entity == null || entity.MarkedForClose)
                {
                    yield return "the Farm's grid " + grid.EntityId + " is not in the loaded world";
                    yield break;
                }

                if (table.Find(grid.EntityId, out known) != record || known != grid)
                {
                    yield return "Find of the Farm's grid " + grid.EntityId + " does not give its record";
                    yield break;
                }
            }

            // --- the truck's cluster had ended before the save ---
            if (table.Cluster(truck) != null)
                yield return "the truck's cluster " + truck + " is live after the load";
            if (!TableSavedFirstTest.EndedAt(table, TableSavedFirstTest.Point(truckCentre)))
                yield return "no ended entry lies at the truck's centre after the load";

            // --- the record whose grid is not in the world ended at the load ---
            if (table.Cluster(made) != null)
                yield return "the record " + made + ", whose grid is in no world, is live after the load";
            Vector3D madeAt = TableSavedFirstTest.Point(madeCentre);
            int madeEnded = -1;
            for (int i = 0; i < table.Ended.Count; i++)
            {
                if (table.Ended[i].Centre == madeAt)
                    madeEnded = i;
            }

            if (madeEnded < 0)
            {
                yield return "no ended entry lies at the centre of the record whose grid is in no world";
                yield break;
            }

            // At the load the clock is the save's, which was noted as the save was made.
            long ended = table.Ended[madeEnded].Ended;
            if (ended != savedNow)
            {
                yield return "the record whose grid is in no world ended at tick " + ended + ", expected the load's, which is the save's: " + savedNow
                    + " (noted with the record " + notedNow + "); the clock is at " + table.Now;
                yield break;
            }

            // --- the clock goes on from the save (the next id is checked above) ---
            long now = table.Now;
            if (now < savedNow)
                yield return "the clock is at " + now + " after the load, the save was at " + savedNow;
            yield return null;
            if (table.Now <= now)
                yield return "the clock did not count on: " + now + ", then " + table.Now;

            // --- a text that can't be read ---
            foreach (string step in Unreadable(farmText, farm))
                yield return step;

            // --- the Farm's grids, closed one at a time: each leaves the record at once, which
            // shows it is listened to, and the last ends it, in the tracker's next update
            // (a close holds the table's ends until then). The ownable ones last, so the
            // record counts until then. The same Farm was spawned and ended at this centre by
            // earlier cases, so the ended entries there are counted, not looked for. ---
            var order = new List<TrackedGrid>(record.Grids.FindAll(grid => !grid.Ownable));
            order.AddRange(record.Grids.FindAll(grid => grid.Ownable));
            if (order.Count == 0 || !order[order.Count - 1].Ownable)
            {
                yield return "the loaded Farm has no ownable grid";
                yield break;
            }

            int endedBefore = EndedAt(table, record.Centre);
            for (int i = 0; i < order.Count; i++)
            {
                TrackedGrid grid = order[i];
                MyAPIGateway.Entities.GetEntityById(grid.EntityId).Close();
                TrackedGrid gone;
                if (record.Grids.Contains(grid) || table.Find(grid.EntityId, out gone) != null)
                {
                    yield return "closing the loaded Farm's grid " + grid.EntityId + " did not take it out of the record: it is not listened to";
                    yield break;
                }

                bool last = i == order.Count - 1;
                if (!last && table.Cluster(farm) != record)
                {
                    yield return "the loaded Farm ended when its grid " + grid.EntityId + " was closed, with " + record.Grids.Count + " grids and an ownable one left";
                    yield break;
                }
            }

            yield return null;
            if (table.Cluster(farm) != null)
                yield return "the loaded Farm is live in the update after its last grid was closed";
            int endedAfter = EndedAt(table, record.Centre);
            if (endedAfter != endedBefore + 1)
                yield return "the ended entries at the Farm's centre went from " + endedBefore + " to " + endedAfter + " when it ended, expected one more";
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

        // SavedTable.Load with the Farm's text whole, cut in half, an old table, null, and a world that throws.
        private IEnumerable<string> Unreadable(string farmText, long farm)
        {
            var log = new List<string>();
            string unread;
            ClusterTable whole = SavedTable.Load(farmText, id => true, id => false, log.Add, out unread);
            if (whole == null || whole.Cluster(farm) == null || log.Count != 0 || unread != null)
            {
                yield return "Load of the Farm's text gave " + Described(whole, log, unread) + ", expected the Farm's record and nothing logged";
                yield break;
            }

            // A cut at the end of a line would leave a whole text.
            string cut = farmText.Substring(0, farmText.Length / 2);
            if (cut.EndsWith("\n", StringComparison.Ordinal))
                cut = cut.Substring(0, cut.Length - 1);
            ClusterTable table = SavedTable.Load(cut, id => true, id => false, log.Add, out unread);
            if (!Empty(table) || log.Count != 1 || !log[0].StartsWith(ErrorLine, StringComparison.Ordinal)
                || log[0].IndexOf(cut.Length.ToString(Invariant) + " characters", StringComparison.Ordinal) < 0 || unread != cut)
            {
                yield return "Load of the Farm's text cut in half gave " + Described(table, log, unread) + ", expected an empty table, one line '" + ErrorLine + "...' with its length, and the cut text as unread";
                yield break;
            }

            log.Clear();
            const string old = "scrapyard-table|1\nnow|100|8\ncluster|3|A/Farm|A/Barn|42|1|2|3|4|5|6|60|90|0\ngrid|10|0|0|A/Barn|1\n";
            table = SavedTable.Load(old, id => true, id => false, log.Add, out unread);
            if (!Empty(table) || table.NextId != 1 || log.Count != 1 || !log[0].StartsWith(ErrorLine, StringComparison.Ordinal)
                || log[0].IndexOf("version 1, this engine reads version 2", StringComparison.Ordinal) < 0 || unread != old)
            {
                yield return "Load of a version 1 table gave " + Described(table, log, unread) + ", expected a fresh table, one version error and the original text as unread";
                yield break;
            }

            log.Clear();
            table = SavedTable.Load(null, id => true, id => false, log.Add, out unread);
            if (!Empty(table) || log.Count != 0 || unread != null)
            {
                yield return "Load of null gave " + Described(table, log, unread) + ", expected an empty table and nothing else";
                yield break;
            }

            // The world's answers are game calls. A world that throws when asked for a grid
            // can't be matched: as a text that can't be read, in other words.
            log.Clear();
            table = SavedTable.Load(farmText, id => { throw new InvalidOperationException("the case's world throws"); }, id => false, log.Add, out unread);
            if (!Empty(table) || log.Count != 1 || !log[0].StartsWith(UnmatchedLine, StringComparison.Ordinal) || log[0].IndexOf("the case's world throws", StringComparison.Ordinal) < 0
                || unread != farmText)
            {
                yield return "Load of the Farm's text in a world that throws gave " + Described(table, log, unread) + ", expected an empty table, one line '" + UnmatchedLine
                    + "...' with the exception, and the text as unread";
                yield break;
            }

            // Owners that can't be asked of one grid: the grid counts as not claimed, and the table is kept.
            log.Clear();
            long asked = whole.Cluster(farm).Grids[0].EntityId;
            table = SavedTable.Load(farmText, id => true, id =>
            {
                if (id == asked)
                    throw new InvalidOperationException("the case's owners throw");
                return false;
            }, log.Add, out unread);
            ClusterRecord kept = table == null ? null : table.Cluster(farm);
            TrackedGrid grid;
            if (kept == null || kept.Grids.Count != whole.Cluster(farm).Grids.Count || table.Find(asked, out grid) != kept || grid.Claimed || unread != null
                || log.Count != 1 || !log[0].StartsWith(OwnersLine, StringComparison.Ordinal) || log[0].IndexOf("the case's owners throw", StringComparison.Ordinal) < 0)
            {
                yield return "Load of the Farm's text with owners that throw for one grid gave " + Described(table, log, unread) + ", expected the Farm's record whole with that grid not claimed, one line '"
                    + OwnersLine + "...' with the exception, and no unread text";
            }
        }

        private static bool Empty(ClusterTable table)
        {
            return table != null && table.Live.Count == 0 && table.Ended.Count == 0 && table.Now == 0;
        }

        private static string Described(ClusterTable table, List<string> log, string unread)
        {
            return (table == null ? "no table" : "a table of " + table.Live.Count + " live and " + table.Ended.Count + " ended at tick " + table.Now) + ", " + log.Count
                + " lines logged ('" + string.Join("' / '", log) + "') and " + (unread == null ? "no unread text" : "an unread text of " + unread.Length + " characters");
        }

        private static string FirstDifference(string expected, string found)
        {
            string[] a = expected.Split('\n'), b = found.Split('\n');
            for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
            {
                string x = i < a.Length ? a[i] : "(none)", y = i < b.Length ? b[i] : "(none)";
                if (x != y)
                    return "line " + (i + 1) + " of the record is '" + y + "', it was saved as '" + x + "'";
            }

            return "the texts differ";
        }
    }
}
