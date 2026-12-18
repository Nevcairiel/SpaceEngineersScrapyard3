using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Common.ObjectBuilders.Definitions;
using Sandbox.Game;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Loot;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Loot;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Spawning;
using VRage.Game;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// The first half of the proof that loot is not continued after a load. A hangar is
    /// spawned through a runner of the case's own on the session's tracker and table, with a
    /// queue of the case's own that the session never hears of; the case stops the queue the
    /// moment it has added ice and a story to Freight2, with Freight3 still as the prefab
    /// gave it. The hangar and its record are left in the session's table for the save, and
    /// what the second session is to find is noted outside the world. The case does not save:
    /// the last case of the session does.
    /// </summary>
    public sealed class LootNotAfterLoadFirstTest : IGameTest, IAbandonableGameTest
    {
        // The notes for the second half; a block's notes are named by its label.
        public const string Prefix = "loot-not-after-load.";
        public const string ClusterNote = Prefix + "cluster";
        public const string GridNote = Prefix + "grid";

        // The hangar's three inventories: a label, the place, type and subtype.
        internal static readonly string[] Labels = { "freight2", "freight3", "turret" };
        internal static readonly Vector3I[] Mins = { LootCase.Freight2At, LootCase.Freight3At, LootCase.TurretAt };
        internal static readonly string[] Types = { "CubeBlock", "CubeBlock", "InteriorTurret" };
        internal static readonly string[] Subtypes = { "Freight2", "Freight3", "LargeInteriorTurret" };

        // The two stories of the case's set: several lines, characters of the Basic
        // Multilingual Plane only, which the XML sector file keeps too.
        internal static readonly string[] Titles = { "Loot-not-after-load: the first story", "Loot-not-after-load: the second story" };
        internal static readonly string[] Bodies = { "Day 7.\nThe crates are half packed.\nWe leave at dawn.", "Day 8.\n\nThe convoy did not come.\nMüller is still waiting." };

        private const string Mod = "ScrapyardTests";
        private const int MostTicksForLoot = 120;
        private const int MostTicksToLeave = 120;

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        private readonly HashSet<long> _before = new HashSet<long>();

        // The grids before the case were all taken: only then are the others the case's to close.
        private bool _counted;
        private IEnumerator<string> _run;
        private int _tick;

        private SpawnRunner _runner;
        private LootQueue _queue;
        private SpawnJob _job;
        private readonly List<string> _lines = new List<string>();

        // Set once the case has failed: why, and when it began to leave.
        private bool _leaving;
        private string _failure;
        private int _leftAt;

        // What the last sweep while leaving threw; reported only if grids are still left at the deadline.
        private string _sweepFailure;

        public string Name
        {
            get { return "loot-not-after-load-first"; }
        }

        public int TimeoutTicks
        {
            get { return LootCase.MostTicksToSpawn + MostTicksForLoot + MostTicksToLeave + 100; }
        }

        // Per tick, after the session's update with its tracker: the case's runner, its queue,
        // then its step, which so sees what the queue did in this tick.
        public GameTestStatus Update(GameTestContext context)
        {
            _tick = context.Tick;
            if (!_leaving)
            {
                try
                {
                    if (_runner != null)
                        _runner.Update();
                    if (_queue != null)
                        _queue.Update();
                    if (_run == null)
                        _run = Run().GetEnumerator();
                    bool more = _run.MoveNext();
                    if (more && _run.Current == null)
                        return GameTestStatus.Running;
                    _failure = more ? _run.Current : null;
                }
                catch (Exception e)
                {
                    _failure = e.ToString();
                }

                // Cleared, never disposed: the game's rewriter miscounts an iterator disposed
                // while it waits at a yield.
                _run = null;

                // The hangar and its record stay for the second session.
                if (_failure == null)
                    return GameTestStatus.Passed;
                _leaving = true;
                _leftAt = _tick;
                Close();
                return GameTestStatus.Running;
            }

            if (!Left())
                return GameTestStatus.Running;
            context.Message = _failure;
            return GameTestStatus.Failed;
        }

        // The first stage of leaving, as a failure in the update begins it; once leaving,
        // it has run. The second stage waits ticks for the grids to go, which this one
        // call cannot.
        public void Abandon()
        {
            if (!_leaving)
                Close();
        }

        // Each step gives null to be called again in the next tick, or what is wrong. Ends when all is well.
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

            _counted = true;
            if (planet == null)
            {
                yield return "no planet in the test world";
                yield break;
            }

            if (ScrapyardSession.Prefabs == null || ScrapyardSession.Tracking == null || ScrapyardSession.Loot == null)
            {
                yield return "the session has no prefab loader, tracker or loot queue";
                yield break;
            }

            long? founder = new GameFactions().FounderOf("SCRAP");
            if (founder == null || founder == 0)
            {
                yield return "the world has no faction SCRAP with a founder";
                yield break;
            }

            // A registry of the case's own: one rule that fills both Freight blocks with ice,
            // each with one of the set's two stories.
            var content = new ContentRegistry(new ContentLog());
            var stories = new DatapadSet { Mod = Mod, Id = "LootNotAfterLoadStories" };
            for (int i = 0; i < Titles.Length; i++)
                stories.Entries.Add(new DatapadEntry { Title = Titles[i], Body = Bodies[i] });
            var rules = new LootRuleSet { Mod = Mod, Id = "LootNotAfterLoad" };
            rules.Rules.Add(new LootRule
            {
                Number = 1,
                Container = LootCase.IceType,
                Blocks = new List<BlockMatch>
                {
                    new BlockMatch { Type = "CubeBlock", Subtype = "Freight2" },
                    new BlockMatch { Type = "CubeBlock", Subtype = "Freight3" },
                },
                Fraction = 1,
                Datapads = new DatapadDrop { From = stories.Key, Chance = 1, Count = new IntRange(2, 2) },
            });
            content.DatapadSets.Add(stories.Key, stories);
            content.LootRuleSets.Add(rules.Key, rules);

            string wrong;
            StructureDef hangar = LootCase.HangarStructure(out wrong);
            if (hangar == null)
            {
                yield return wrong;
                yield break;
            }

            hangar.Loot = rules.Key;
            var terrain = new PlanetTerrain(planet);
            MapFrame frame;
            PlannedPiece piece;
            wrong = LootCase.Site(planet, terrain, TestSites.LootFirst, hangar, out frame, out piece);
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            LootCase.Note(Name, "the hangar stands at spot " + piece.Spot + " of the first site");

            // On the session's tracker, which the session updates; nothing of the session's
            // runner or queue takes part.
            ClusterTable table = ScrapyardSession.Tracking.Table;
            _queue = new LootQueue(content, table, new GameLootWorld(LootCase.IsPlayer, _lines.Add), new LootSettings { ContainersPerTick = 1 }, _lines.Add);
            _runner = new SpawnRunner(new PieceFactory(ScrapyardSession.Prefabs, new PlaceholderPool(), ScrapyardSession.Tracking), ScrapyardSession.Tracking, _queue);

            var plan = new ClusterPlan { Site = frame.Origin, Centre = frame.Origin, Up = frame.Up, Radius = 10 };
            plan.Pieces.Add(piece);
            bool done = false, due = false, sessionDue = true;
            long added = -1;
            _job = _runner.Spawn(plan, founder.Value, ended =>
            {
                done = true;
                added = table.Now;
                due = _queue.IsPending(ended.Cluster);
                sessionDue = ScrapyardSession.Loot.IsPending(ended.Cluster);
            });
            int start = _tick;
            while (!done)
            {
                if (_tick - start > LootCase.MostTicksToSpawn)
                {
                    yield return "the hangar's job has not ended after " + LootCase.MostTicksToSpawn + " ticks: " + _job.State + " (" + string.Join("; ", _job.Failures) + ")";
                    yield break;
                }

                yield return null;
            }

            long id = _job.Cluster;
            ClusterRecord record = table.Cluster(id);
            if (_job.State != SpawnState.Done || record == null || record.Placing || record.Grids.Count != 1 || record.Grids[0].Piece != 0)
            {
                yield return "the hangar's job is " + _job.State + " (" + string.Join("; ", _job.Failures) + "), its record " + (record == null ? "is not there" : "is "
                    + (record.Placing ? "being placed" : "placed") + " with " + record.Grids.Count + " grids") + "; expected done, placed, with the hangar's one grid";
                yield break;
            }

            if (!due || sessionDue)
            {
                yield return "in the job's callback the cluster " + id + " was " + (due ? "" : "not ") + "pending in the case's queue and " + (sessionDue ? "" : "not ") + "in the session's";
                yield break;
            }

            LootCase.Note(Name, "cluster " + id + ": its job ended at table tick " + added + " (T)");
            var slims = new IMySlimBlock[Labels.Length];
            for (int i = 0; i < Labels.Length; i++)
            {
                slims[i] = LootCase.Find(record, Mins[i], Types[i], Subtypes[i]);
                if (slims[i] == null)
                {
                    yield return "the hangar's grid lacks " + Types[i] + "/" + Subtypes[i] + " at " + Mins[i];
                    yield break;
                }
            }

            // Until the queue's first change the three hold what the prefab gives; then the
            // case looks at that first change, in the tick of the queue's update that made it.
            // On every tick it looks, the session's queue does not have the cluster.
            var prefab = new[] { LootCase.Freight2Prefab, LootCase.Freight3Prefab, LootCase.TurretPrefab };
            var contents = new string[Labels.Length];
            while (true)
            {
                if (ScrapyardSession.Loot == null || ScrapyardSession.Loot.IsPending(id))
                {
                    yield return "at T+" + (table.Now - added) + " the session's queue " + (ScrapyardSession.Loot == null ? "is gone" : "has the cluster " + id) + ", which only the case's queue may have";
                    yield break;
                }

                bool same = true;
                for (int i = 0; i < Labels.Length; i++)
                {
                    contents[i] = LootCase.Contents(LootCase.Inventory(slims[i]));
                    same &= contents[i] == prefab[i];
                }

                if (!same)
                    break;
                if (!_queue.IsPending(id) || _tick - start > LootCase.MostTicksToSpawn + MostTicksForLoot)
                {
                    yield return "at T+" + (table.Now - added) + " the hangar's three inventories hold what the prefab gives, and the cluster is " + (_queue.IsPending(id) ? "" : "no longer ") + "pending in the case's queue";
                    yield break;
                }

                yield return null;
            }

            long at = table.Now - added;
            LootCase.Note(Name, "T+" + at + ", after the queue's update: Freight2 " + contents[0] + ", Freight3 " + contents[1] + ", the turret " + contents[2]);
            string filled = Filled(LootCase.Inventory(slims[0]));
            if (filled != null || contents[1] != prefab[1] || contents[2] != prefab[2] || !_queue.IsPending(id))
            {
                yield return "the first change of the queue, at T+" + at + ": Freight2 " + (filled ?? "filled") + ", Freight3 " + contents[1] + ", the turret " + contents[2] + ", the cluster "
                    + (_queue.IsPending(id) ? "" : "not ") + "pending; expected Freight2 with what the prefab gave, ice and a story, the others as the prefab gave them, and the cluster pending";
                yield break;
            }

            if (at != 4)
            {
                yield return "the queue filled Freight2 at T+" + at + ", expected T+4";
                yield break;
            }

            // Stopped here: Freight3 is never filled in this session. With the queue unloaded,
            // the whole log of the case's queue and world is empty, an unload's line included.
            _queue.Unload();
            _runner.Unload();
            _queue = null;
            _runner = null;
            LootCase.Note(Name, "the whole log of the case's queue and world: " + (_lines.Count == 0 ? "no line" : string.Join(" | ", _lines)));
            if (_lines.Count > 0)
            {
                yield return "the case's queue and world wrote " + _lines.Count + " lines: " + string.Join(" | ", _lines) + "; expected none";
                yield break;
            }

            // The hangar's grid is the only one the case leaves in the world.
            IMyCubeGrid grid = slims[0].CubeGrid;
            List<IMyCubeGrid> mine = LootCase.Mine(_before);
            if (mine.Count != 1 || mine[0].EntityId != grid.EntityId)
            {
                yield return "the case would leave " + mine.Count + " grids in the world (" + string.Join(", ", mine.ConvertAll(each => each.EntityId.ToString(Invariant))) + "), expected the hangar's grid " + grid.EntityId + " alone";
                yield break;
            }

            SessionNotes.Set(ClusterNote, id.ToString(Invariant));
            SessionNotes.Set(GridNote, grid.EntityId.ToString(Invariant));
            for (int i = 0; i < Labels.Length; i++)
            {
                SessionNotes.Set(Note(Labels[i], "min"), Mins[i].X.ToString(Invariant) + "," + Mins[i].Y.ToString(Invariant) + "," + Mins[i].Z.ToString(Invariant));
                SessionNotes.Set(Note(Labels[i], "type"), Types[i]);
                SessionNotes.Set(Note(Labels[i], "subtype"), Subtypes[i]);
                SessionNotes.Set(Note(Labels[i], "block"), slims[i].FatBlock.EntityId.ToString(Invariant));
                SessionNotes.Set(Note(Labels[i], "contents"), contents[i]);
            }

            LootCase.Note(Name, "cluster " + id + " and its grid " + grid.EntityId + " left for the save, with the queue stopped and unloaded");
        }

        /// <summary>The name of a block's note: "loot-not-after-load.freight2.min".</summary>
        internal static string Note(string label, string what)
        {
            return Prefix + label + "." + what;
        }

        /// <summary>
        /// Null when Freight2 holds the two stacks its prefab gives, ice above 0, and one
        /// datapad whose title and text are one of the set's stories, whole, and nothing else;
        /// else what it holds.
        /// </summary>
        internal static string Filled(MyInventory inventory)
        {
            var rest = new List<MyPhysicalInventoryItem>();
            int ice = 0, stories = 0;
            foreach (MyPhysicalInventoryItem item in inventory.GetItems())
            {
                string type = LootCase.TypeOf(item);
                var pad = item.Content as MyObjectBuilder_Datapad;
                int story = pad == null ? -1 : Array.IndexOf(Titles, pad.Name);
                if (type == "Ore/Ice" && item.Amount > 0)
                    ice++;
                else if (type == "Datapad/Datapad" && item.Amount == 1 && story >= 0 && pad.Data == Bodies[story])
                    stories++;
                else
                    rest.Add(item);
            }

            return ice == 1 && stories == 1 && LootCase.Contents(rest) == LootCase.Freight2Prefab ? null : "holds " + LootCase.Contents(inventory);
        }

        // On a failure: the job cancelled, the case's runner and queue unloaded, its grids closed.
        private void Close()
        {
            var steps = new List<Action>
            {
                () =>
                {
                    if (_job != null)
                        _job.Cancel();
                },
                () =>
                {
                    if (_runner != null)
                        _runner.Unload();
                },
                () =>
                {
                    if (_queue != null)
                        _queue.Unload();
                },
                () =>
                {
                    if (_counted)
                        LootCase.Sweep(_before);
                },
            };
            try
            {
                Calls.Each(steps.Count, i => steps[i]());
            }
            catch (Exception e)
            {
                _failure += "; closing the case's grids threw: " + e;
            }
        }

        // True once no grid of the case is left in the world, or at the deadline. While some
        // are, or they could not be listed, they are swept again each tick.
        private bool Left()
        {
            if (!_counted)
                return true;

            int left;
            try
            {
                _sweepFailure = null;
                if (LootCase.Mine(_before).Count > 0)
                    LootCase.Sweep(_before);
                left = LootCase.Mine(_before).Count;
            }
            catch (Exception e)
            {
                _sweepFailure = e.ToString();
                left = -1;
            }

            if (left == 0)
                return true;
            if (_tick - _leftAt <= MostTicksToLeave)
                return false;

            _failure += "; " + MostTicksToLeave + " ticks after the case began to leave, " + (left < 0 ? "the case's grids could not be listed and swept" : left + " grids of the case were still in the world")
                + (_sweepFailure == null ? "" : " (the last sweep threw: " + _sweepFailure + ")");
            return true;
        }
    }

    /// <summary>
    /// The second half, on the world saved with the hangar's loot half done: the record and
    /// its grid are there, each block where it was, each inventory as it was noted, and so it
    /// stays through the ticks the case watches, with the session's queue empty. The notes
    /// say Freight2 was filled and Freight3 and the turret not. Then the grid is closed and
    /// the record ends. No id is taken.
    /// </summary>
    public sealed class LootNotAfterLoadSecondTest : IGameTest
    {
        private const int WatchedTicks = 120;
        private const int MostTicksToLeave = 60;

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        private IEnumerator<string> _run;
        private int _tick;

        // The noted grid, read first by the steps; the leaving finds the grid to close anew.
        private long _grid;

        // Set once the case's steps have ended: why it failed, or null; when it began to
        // leave; the grid it closes while it leaves (0: none), and what the last try threw.
        private bool _leaving;
        private string _failure;
        private int _leftAt;
        private long _closing;
        private string _closeFailure;

        public string Name
        {
            get { return "loot-not-after-load-second"; }
        }

        public int TimeoutTicks
        {
            get { return WatchedTicks + MostTicksToLeave + 100; }
        }

        // The steps, then the leaving, on success and on failure alike: the hangar's grid,
        // once it is known to be the hangar's, is closed again each tick until it is gone or
        // the deadline has passed; on success the record must then have ended.
        public GameTestStatus Update(GameTestContext context)
        {
            _tick = context.Tick;
            if (!_leaving)
            {
                try
                {
                    if (_run == null)
                        _run = Run().GetEnumerator();
                    if (_run.MoveNext() && _run.Current == null)
                        return GameTestStatus.Running;
                    _failure = _run.Current;
                }
                catch (Exception e)
                {
                    _failure = e.ToString();
                }

                // Cleared, never disposed: the game's rewriter miscounts an iterator disposed
                // while it waits at a yield.
                _run = null;
                _leaving = true;
                _leftAt = _tick;
                try
                {
                    string why;
                    _closing = Hangar(out why);
                    if (why != null)
                        Fail(why);
                }
                catch (Exception e)
                {
                    Fail("finding the hangar's grid to close threw, and it was left in the world: " + e);
                }
            }

            if (!Left())
                return GameTestStatus.Running;
            context.Message = _failure;
            return _failure == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        private IEnumerable<string> Run()
        {
            string gridNote = SessionNotes.Get(LootNotAfterLoadFirstTest.GridNote);
            if (gridNote == null || !long.TryParse(gridNote, NumberStyles.Integer, Invariant, out _grid))
            {
                yield return "the first session did not note the hangar's grid";
                yield break;
            }

            string clusterNote = SessionNotes.Get(LootNotAfterLoadFirstTest.ClusterNote);
            int count = LootNotAfterLoadFirstTest.Labels.Length;
            var mins = new Vector3I[count];
            var types = new string[count];
            var blocks = new long[count];
            var noted = new string[count];
            long cluster = 0;
            string unread = clusterNote == null || !long.TryParse(clusterNote, NumberStyles.Integer, Invariant, out cluster) ? LootNotAfterLoadFirstTest.ClusterNote : null;
            for (int i = 0; i < count && unread == null; i++)
                unread = Block(LootNotAfterLoadFirstTest.Labels[i], out mins[i], out types[i], out blocks[i], out noted[i]);
            if (unread != null)
            {
                yield return "the first session's note " + unread + " is missing or cannot be read";
                yield break;
            }

            // What the first session saw: Freight2 filled, the others as the prefab gave them.
            if (noted[1] != LootCase.Freight3Prefab || noted[2] != LootCase.TurretPrefab)
            {
                yield return "the notes say Freight3 held " + noted[1] + " and the turret " + noted[2] + ", expected what the prefab gives: " + LootCase.Freight3Prefab + " and " + LootCase.TurretPrefab;
                yield break;
            }

            if (ScrapyardSession.Tracking == null || ScrapyardSession.Loot == null)
            {
                yield return "the session has no tracker or loot queue";
                yield break;
            }

            ClusterTable table = ScrapyardSession.Tracking.Table;
            ClusterRecord record = table.Cluster(cluster);
            if (record == null || record.Placing || !table.Counts(record) || !record.Grids.Exists(grid => grid.EntityId == _grid && grid.Piece == 0))
            {
                yield return "after the load the record " + cluster + " is " + (record == null ? "not live" : (record.Placing ? "being placed" : "placed") + ", " + (table.Counts(record) ? "counts" : "does not count")
                    + " and " + (record.Grids.Exists(grid => grid.EntityId == _grid && grid.Piece == 0) ? "has" : "lacks") + " the grid " + _grid + " under piece 0");
                yield break;
            }

            var hangar = MyAPIGateway.Entities.GetEntityById(_grid) as IMyCubeGrid;
            if (hangar == null || hangar.MarkedForClose)
            {
                yield return "the hangar's grid " + _grid + " is not in the loaded world";
                yield break;
            }

            var slims = new IMySlimBlock[count];
            for (int i = 0; i < count; i++)
            {
                IMySlimBlock slim = hangar.GetCubeBlock(mins[i]);
                if (slim == null || slim.Min != mins[i] || LootCase.TypeOf(slim) != types[i] || slim.FatBlock == null || slim.FatBlock.EntityId != blocks[i])
                {
                    yield return "after the load the hangar has at " + mins[i] + " " + (slim == null ? "nothing" : LootCase.TypeOf(slim) + " with the block id " + (slim.FatBlock == null ? "none" : slim.FatBlock.EntityId.ToString(Invariant)))
                        + ", expected " + types[i] + " with the block id " + blocks[i];
                    yield break;
                }

                slims[i] = slim;
            }

            // The note of Freight2 is its live contents, checked below: it holds what the prefab
            // gave, ice and a story.
            string filled = LootNotAfterLoadFirstTest.Filled(LootCase.Inventory(slims[0]));
            if (filled != null)
            {
                yield return "after the load Freight2 " + filled + ", expected what the prefab gave, ice and one of the case's stories, whole";
                yield break;
            }

            // On entry and through the ticks that follow: nothing changes, and the session's
            // queue has nothing.
            for (int i = 0; i <= WatchedTicks; i++)
            {
                if (i > 0)
                    yield return null;

                string wrong = Same(table, cluster, record, hangar, slims, noted);
                if (wrong != null)
                {
                    yield return i + " ticks after the case began, " + wrong;
                    yield break;
                }
            }

            LootCase.Note(Name, "through " + WatchedTicks + " ticks the inventories stayed as noted: Freight2 " + noted[0] + ", Freight3 " + noted[1] + ", the turret " + noted[2]);
        }

        // The hangar's grid to close: the noted grid, or else the grid under piece 0 of the
        // noted cluster's record. It is closed only when it is a grid tracked under that
        // record, or, with the record gone, a grid with the noted Freight2 and Freight3 at
        // their places. 0 when there is nothing to close; with why it was left, when there is
        // a grid that cannot be identified as the hangar's.
        private long Hangar(out string why)
        {
            why = null;
            long grid = 0, cluster = 0;
            string gridNote = SessionNotes.Get(LootNotAfterLoadFirstTest.GridNote), clusterNote = SessionNotes.Get(LootNotAfterLoadFirstTest.ClusterNote);
            bool gridKnown = gridNote != null && long.TryParse(gridNote, NumberStyles.Integer, Invariant, out grid);
            bool clusterKnown = clusterNote != null && long.TryParse(clusterNote, NumberStyles.Integer, Invariant, out cluster);

            ClusterTable table = ScrapyardSession.Tracking == null ? null : ScrapyardSession.Tracking.Table;
            ClusterRecord record = clusterKnown && table != null ? table.Cluster(cluster) : null;
            if (!gridKnown && record != null)
            {
                List<TrackedGrid> under = record.Grids.FindAll(each => each.Piece == 0);
                if (under.Count == 1)
                {
                    grid = under[0].EntityId;
                    gridKnown = true;
                }
            }

            if (!gridKnown)
            {
                why = "the hangar's grid could not be identified, neither by the grid note nor by the record of the noted cluster, and was left in the world";
                return 0;
            }

            IMyEntity entity = MyAPIGateway.Entities.GetEntityById(grid);
            if (entity == null)
                return 0;
            var cube = entity as IMyCubeGrid;
            if (cube == null)
            {
                why = "the entity " + grid + " taken for the hangar's grid is no grid, and was left in the world";
                return 0;
            }

            if (record != null)
            {
                TrackedGrid tracked;
                if (table.Find(grid, out tracked) != record)
                {
                    why = "the grid " + grid + " taken for the hangar's is not tracked under the record " + cluster + ", and was left in the world";
                    return 0;
                }

                return grid;
            }

            for (int i = 0; i < 2; i++)
            {
                Vector3I min;
                string type, contents;
                long block;
                string unread = Block(LootNotAfterLoadFirstTest.Labels[i], out min, out type, out block, out contents);
                IMySlimBlock slim = unread == null ? cube.GetCubeBlock(min) : null;
                if (slim == null || slim.Min != min || LootCase.TypeOf(slim) != type || slim.FatBlock == null || slim.FatBlock.EntityId != block)
                {
                    why = "with the record " + cluster + " gone, the grid " + grid + " taken for the hangar's " + (unread != null ? "cannot be checked (the note " + unread + " cannot be read)" : "lacks the noted " + type + " at " + min)
                        + ", and was left in the world";
                    return 0;
                }
            }

            return grid;
        }

        // True once the hangar's grid is gone, closed again each tick until then, or at the
        // deadline. On success the record must have ended by the session tracker's update
        // after the close.
        private bool Left()
        {
            if (_closing == 0)
                return true;

            bool gone;
            try
            {
                _closeFailure = null;
                IMyEntity grid = MyAPIGateway.Entities.GetEntityById(_closing);
                gone = grid == null;
                if (grid != null && !grid.MarkedForClose)
                    grid.Close();
            }
            catch (Exception e)
            {
                _closeFailure = e.ToString();
                gone = false;
            }

            if (gone && _tick > _leftAt)
            {
                string cluster = SessionNotes.Get(LootNotAfterLoadFirstTest.ClusterNote);
                long id;
                if (_failure == null && long.TryParse(cluster ?? "", NumberStyles.Integer, Invariant, out id) && ScrapyardSession.Tracking != null && ScrapyardSession.Tracking.Table.Cluster(id) != null)
                    Fail("closing the hangar's grid, the cluster's only one, left the record " + id + " live");
                else if (_failure == null)
                    LootCase.Note(Name, "the hangar's grid " + _closing + " is gone and the record has ended");
                return true;
            }

            if (_tick - _leftAt <= MostTicksToLeave)
                return false;

            Fail(MostTicksToLeave + " ticks after the case began to leave, the hangar's grid " + _closing + " was still in the world" + (_closeFailure == null ? "" : " (the last close threw: " + _closeFailure + ")"));
            return true;
        }

        private void Fail(string why)
        {
            _failure = _failure == null ? why : _failure + "; " + why;
        }

        // A block's notes: its place, "Type/Subtype", fat block id and contents. Null, or the
        // name of the note that is missing or cannot be read.
        private static string Block(string label, out Vector3I min, out string type, out long block, out string contents)
        {
            min = Vector3I.Zero;
            type = null;
            block = 0;
            contents = SessionNotes.Get(LootNotAfterLoadFirstTest.Note(label, "contents"));
            string minNote = SessionNotes.Get(LootNotAfterLoadFirstTest.Note(label, "min"));
            string[] parts = minNote == null ? new string[0] : minNote.Split(',');
            int x = 0, y = 0, z = 0;
            if (parts.Length != 3 || !int.TryParse(parts[0], NumberStyles.Integer, Invariant, out x) || !int.TryParse(parts[1], NumberStyles.Integer, Invariant, out y)
                || !int.TryParse(parts[2], NumberStyles.Integer, Invariant, out z))
                return LootNotAfterLoadFirstTest.Note(label, "min");
            min = new Vector3I(x, y, z);

            string typeNote = SessionNotes.Get(LootNotAfterLoadFirstTest.Note(label, "type")), subtypeNote = SessionNotes.Get(LootNotAfterLoadFirstTest.Note(label, "subtype"));
            if (typeNote == null || subtypeNote == null)
                return LootNotAfterLoadFirstTest.Note(label, typeNote == null ? "type" : "subtype");
            type = typeNote + "/" + subtypeNote;

            string blockNote = SessionNotes.Get(LootNotAfterLoadFirstTest.Note(label, "block"));
            if (blockNote == null || !long.TryParse(blockNote, NumberStyles.Integer, Invariant, out block))
                return LootNotAfterLoadFirstTest.Note(label, "block");
            return contents == null ? LootNotAfterLoadFirstTest.Note(label, "contents") : null;
        }

        // Null when the record and its grid are as they were, each inventory as noted, and
        // the session's queue empty; else what is not.
        private static string Same(ClusterTable table, long cluster, ClusterRecord record, IMyCubeGrid hangar, IMySlimBlock[] slims, string[] noted)
        {
            if (table.Cluster(cluster) != record)
                return "the record " + cluster + " is no longer the one of the load";
            if (hangar.MarkedForClose)
                return "the hangar's grid is closing";
            for (int i = 0; i < slims.Length; i++)
            {
                string now = slims[i].FatBlock == null || slims[i].FatBlock.MarkedForClose ? "(gone)" : LootCase.Contents(LootCase.Inventory(slims[i]));
                if (now != noted[i])
                    return LootNotAfterLoadFirstTest.Labels[i] + " holds " + now + ", noted " + noted[i];
            }

            LootQueue loot = ScrapyardSession.Loot;
            if (loot == null || loot.Pending != 0 || loot.IsPending(cluster))
                return "the session's queue " + (loot == null ? "is gone" : "has " + loot.Pending + " clusters" + (loot.IsPending(cluster) ? ", this one among them" : ""));
            return null;
        }
    }
}
