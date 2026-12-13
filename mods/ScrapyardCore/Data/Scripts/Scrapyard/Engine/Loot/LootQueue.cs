using System;
using System.Collections.Generic;
using System.Globalization;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;

namespace Scrapyard.Engine.Loot
{
    /// <summary>
    /// Fills the containers of spawned clusters, a few each tick: the clusters in the order
    /// they were added, the pieces of a cluster in the order of their index in the plan, and
    /// the blocks of a piece in the order they were listed.
    /// <para>
    /// A cluster is taken when its spawn job has ended with its anchor in the world, and is
    /// not touched before the tracker's window for own splits is over: the parts of an own
    /// split are sorted into the record within <see cref="TrackingSettings.OwnSplitFrames"/>
    /// ticks of their piece's arrival, and the job may end in the very tick its last piece
    /// arrived. A head that waits, or whose record is still being placed, holds up the
    /// clusters behind it.
    /// </para>
    /// <para>
    /// Each tick has <see cref="LootSettings.ContainersPerTick"/> units, shared by all
    /// clusters. Beginning a piece costs one, whatever comes of it: its rule set is found,
    /// its grids listed and its loot rolled, all in one go. Each block of the roll that is to
    /// be emptied or filled costs one, also one the table passes over; a datapad belongs to
    /// its block's unit. Taking out a cluster whose record is gone costs one. So the budget
    /// bounds the number of blocks and pieces per tick, not the time: one piece's listing and
    /// roll are done in one go however many blocks it has. A piece and a cluster that are
    /// done leave at once, also when the last unit is spent.
    /// </para>
    /// <para>
    /// Every cluster has one generator, made from its plan's loot seed, and one set of used
    /// stories, both handed to every roll of its pieces. The queue draws nothing itself.
    /// </para>
    /// <para>
    /// Before every listing, emptying, filling and datapad the table is asked whether the
    /// grid is still the cluster's, under that piece, and not claimed; a block that fails
    /// that is left as it is. The record's own list of grids is copied before any call out,
    /// and never sorted.
    /// </para>
    /// <para>
    /// Nothing of the queue is saved. <see cref="Add"/>, <see cref="Update"/> and
    /// <see cref="Unload"/> never throw; a world call that throws is logged and its block
    /// left, and a log that is missing or throws loses its line and nothing else.
    /// </para>
    /// </summary>
    public sealed class LootQueue
    {
        // A piece to be filled: its index in the plan and its structure.
        private struct PieceRef
        {
            public int Index;
            public StructureDef Structure;
        }

        // A grid of a piece, copied out of the record.
        private struct GridRef
        {
            public long EntityId;
            public int Grid;
        }

        // A cluster in the queue and how far it has come.
        private sealed class Due
        {
            public long Id;

            // The table's tick when it was added.
            public long Added;

            public ThemeDef Theme;

            // The anchor's structure, for the whole cluster, also when its grids are gone.
            public StructureDef Anchor;

            public readonly List<PieceRef> Pieces = new List<PieceRef>();

            // The next of Pieces to begin.
            public int Next;

            public Random Random;
            public readonly Dictionary<string, HashSet<int>> Used = new Dictionary<string, HashSet<int>>();

            // The container types whose error line was written for this cluster.
            public readonly HashSet<string> Reported = new HashSet<string>(StringComparer.Ordinal);

            // The piece begun last: its plan index, the blocks of its roll that are to be
            // emptied or filled, the next of them, and the datapads among those still to do.
            // The piece is done when At has reached the end of Work.
            public int Piece = -1;
            public readonly List<BlockLoot> Work = new List<BlockLoot>();
            public int At;
            public int DatapadsToDo;

            // A roll of it ever gave a block to empty or fill: only then is its line written.
            public bool HadWork;

            public int Filled;
            public int Emptied;
            public int Left;
            public int Datapads;
            public int DatapadsLeftOut;
        }

        private readonly ContentRegistry _content;
        private readonly ClusterTable _table;
        private readonly ILootWorld _world;
        private readonly LootSettings _settings;
        private readonly Action<string> _log;

        // First in, first out; the head is the only cluster worked on.
        private readonly List<Due> _queue = new List<Due>();

        private bool _unloaded;

        // An update is under way: one called from within it does nothing.
        private bool _updating;

        /// <param name="content">Its rule sets and datapad sets are read when a piece is begun.</param>
        /// <param name="settings">Read at every <see cref="Add"/> and <see cref="Update"/>.</param>
        /// <param name="log">Gets whole lines with the "Scrapyard: " prefix. Null: the lines are lost.</param>
        public LootQueue(ContentRegistry content, ClusterTable table, ILootWorld world, LootSettings settings, Action<string> log)
        {
            _content = content;
            _table = table;
            _world = world;
            _settings = settings;
            _log = log;
        }

        /// <summary>The clusters in the queue, waiting or begun.</summary>
        public int Pending
        {
            get { return _queue.Count; }
        }

        /// <summary>Whether the cluster is in the queue. Nothing is remembered of a cluster that is done.</summary>
        public bool IsPending(long cluster)
        {
            return Find(cluster) != null;
        }

        /// <summary>
        /// A cluster's spawn job has ended. The cluster is taken when the plan has pieces and
        /// its anchor is in the world, also for a job that was cancelled; with every piece in
        /// the world, by its index in the plan. Nothing happens for a cluster in the queue
        /// already (its tick and its progress stay), while loot is off, and after
        /// <see cref="Unload"/>.
        /// </summary>
        public void Add(long cluster, ClusterPlan plan, IList<PieceOutcome> outcomes)
        {
            try
            {
                if (_unloaded || _settings.ContainersPerTick <= 0 || plan == null || outcomes == null)
                    return;
                if (plan.Pieces.Count == 0 || outcomes.Count == 0 || outcomes[0] != PieceOutcome.Added || Find(cluster) != null)
                    return;

                var due = new Due
                {
                    Id = cluster,
                    Added = _table.Now,
                    Theme = plan.Theme,
                    Anchor = plan.Pieces[0].Structure,
                    Random = new Random(Seeds.Mix(plan.LootSeed)),
                };
                int count = Math.Min(plan.Pieces.Count, outcomes.Count);
                for (int i = 0; i < count; i++)
                {
                    if (outcomes[i] == PieceOutcome.Added)
                        due.Pieces.Add(new PieceRef { Index = i, Structure = plan.Pieces[i].Structure });
                }

                // Reading the arguments may have called back: unloaded, or the same id added meanwhile.
                if (_unloaded || Find(cluster) != null)
                    return;
                _queue.Add(due);
            }
            catch (Exception e)
            {
                Log("Scrapyard: error: loot: taking cluster " + Whole(cluster) + " failed: " + OneLine(TextOf(e)));
            }
        }

        /// <summary>
        /// Once per tick, after the tracker's and the runner's: works on the clusters in the
        /// order they came, with the units of one tick. While loot is off nothing happens and
        /// what is pending waits. Nothing after <see cref="Unload"/>, nor when called from
        /// within an update.
        /// </summary>
        public void Update()
        {
            if (_unloaded || _updating)
                return;

            _updating = true;
            try
            {
                Run();
            }
            catch (Exception e)
            {
                Log("Scrapyard: error: loot: the update failed: " + OneLine(TextOf(e)));
            }
            finally
            {
                _updating = false;
            }
        }

        /// <summary>
        /// Drops every cluster without a line and switches the queue off for good: a second
        /// call, <see cref="Add"/> and <see cref="Update"/> do nothing afterwards. Called from
        /// within a world call or the log, the update under way stops when that call returns
        /// or throws, and says and counts nothing more.
        /// </summary>
        public void Unload()
        {
            _unloaded = true;
            _queue.Clear();
        }

        private Due Find(long cluster)
        {
            foreach (Due due in _queue)
            {
                if (due.Id == cluster)
                    return due;
            }

            return null;
        }

        // The tick's work. Each step costs a unit and is begun only with one left, but for
        // a piece or a cluster that is done, which leaves at once.
        private void Run()
        {
            int budget = _settings.ContainersPerTick;
            if (budget <= 0)
                return;

            while (!_unloaded && _queue.Count > 0)
            {
                Due due = _queue[0];
                if (due.At >= due.Work.Count && due.Next >= due.Pieces.Count)
                {
                    Leave(due, false);
                    continue;
                }

                // Gone exactly when the table has no live record under its id: a held end is
                // no end yet. It is taken out also while it waits.
                ClusterRecord record = _table.Cluster(due.Id);
                if (record == null)
                {
                    if (budget == 0)
                        return;
                    budget--;
                    Leave(due, true);
                    continue;
                }

                if (_table.Now - due.Added <= TrackingSettings.OwnSplitFrames || record.Placing)
                    return;
                if (budget == 0)
                    return;

                budget--;
                if (due.At < due.Work.Count)
                    Block(due);
                else
                    Begin(due, record);
            }
        }

        // Begins the next piece: its rule set, its grids' blocks, its roll. What the roll
        // empties or fills is done block by block in the next steps.
        private void Begin(Due due, ClusterRecord record)
        {
            PieceRef piece = due.Pieces[due.Next++];
            due.Piece = piece.Index;
            due.Work.Clear();
            due.At = 0;
            due.DatapadsToDo = 0;

            string key = ValueResolver.LootFor(piece.Structure, due.Anchor, due.Theme);
            if (key == null)
                return;

            LootRuleSet rules;
            if (!_content.LootRuleSets.TryGetValue(key, out rules))
            {
                // Validated content cannot give this.
                Error(due, Where(piece.Index), "finding its loot rule set: the content has no loot rule set '" + key + "'");
                return;
            }

            // Copied before anything is called out: a call may change the record's list.
            var grids = new List<GridRef>();
            foreach (TrackedGrid grid in record.Grids)
            {
                if (grid.Piece == piece.Index && !grid.Claimed)
                    grids.Add(new GridRef { EntityId = grid.EntityId, Grid = grid.Grid });
            }

            grids.Sort(ByPrefab);

            var blocks = new List<LootBlock>();
            foreach (GridRef grid in grids)
            {
                if (!Ours(due, grid.EntityId))
                    continue;

                // A grid's blocks count only when its listing returned.
                var listed = new List<LootBlock>();
                try
                {
                    _world.Blocks(grid.EntityId, listed);
                }
                catch (Exception e)
                {
                    // Unloaded from within the call: the cluster is dropped and nothing is said.
                    if (_unloaded)
                        return;
                    Error(due, Where(piece.Index) + ", grid " + Whole(grid.EntityId), "listing its blocks: " + TextOf(e));
                    if (_unloaded)
                        return;
                    continue;
                }

                if (_unloaded)
                    return;
                blocks.AddRange(listed);
            }

            PieceLoot loot = LootRoll.Of(rules, blocks, _content.DatapadSets, due.Used, due.Random);
            foreach (BlockLoot block in loot.Blocks)
            {
                if (block.Action == LootAction.Untouched)
                    continue;

                due.Work.Add(block);
                if (block.Datapad != null)
                    due.DatapadsToDo++;
            }

            if (due.Work.Count > 0)
                due.HadWork = true;
        }

        // The grids of a prefab by their index, the parts of an own split after them by entity id.
        private static int ByPrefab(GridRef a, GridRef b)
        {
            bool aPart = a.Grid < 0, bPart = b.Grid < 0;
            if (aPart != bPart)
                return aPart ? 1 : -1;
            if (!aPart && a.Grid != b.Grid)
                return a.Grid.CompareTo(b.Grid);
            return a.EntityId.CompareTo(b.EntityId);
        }

        // The next block of the piece: emptied or filled, with its datapad after a fill. Its
        // counts are kept before anything is logged.
        private void Block(Due due)
        {
            BlockLoot loot = due.Work[due.At++];
            LootBlock block = loot.Block;
            DatapadEntry datapad = loot.Datapad;
            if (datapad != null)
                due.DatapadsToDo--;

            if (!Ours(due, block.Grid))
            {
                LeftAs(due, datapad);
                return;
            }

            bool fill = loot.Action == LootAction.Filled;
            string tried = fill ? "filling it from '" + loot.Container + "'" : "emptying it";
            LootResult result;
            try
            {
                result = fill ? _world.Fill(block, loot.Container) : _world.Empty(block);
            }
            catch (Exception e)
            {
                if (_unloaded)
                    return;
                LeftAs(due, datapad);
                Error(due, Where(due.Piece, block), tried + ": " + TextOf(e));
                return;
            }

            if (_unloaded)
                return;

            switch (result.Outcome)
            {
                case LootOutcome.Done:
                    if (!fill)
                    {
                        due.Emptied++;
                        return;
                    }

                    due.Filled++;
                    if (datapad != null)
                        AddDatapad(due, block, datapad);
                    return;

                case LootOutcome.NothingGenerated:
                    // Emptied by the fill. An empty block gets no datapad. Not an answer to
                    // emptying: such a block is taken as left.
                    if (fill)
                    {
                        due.Emptied++;
                        if (datapad != null)
                            due.DatapadsLeftOut++;
                    }
                    else
                    {
                        LeftAs(due, datapad);
                    }

                    return;

                case LootOutcome.NoContainerType:
                    LeftAs(due, datapad);
                    // Noted before the log is called, so that nothing the log does repeats it.
                    if (fill && due.Reported.Add(loot.Container ?? ""))
                        Log("Scrapyard: error: loot: cluster " + Whole(due.Id) + ": no usable container type '" + OneLine(loot.Container) + "'");
                    return;

                case LootOutcome.Failed:
                    LeftAs(due, datapad);
                    Error(due, Where(due.Piece, block), tried + ": " + (result.Error ?? "it failed without a reason"));
                    return;

                default:
                    // Gone or claimed: nothing was touched.
                    LeftAs(due, datapad);
                    return;
            }
        }

        // Right after a fill that was done; the table is asked again first. The block stays
        // filled and the story used, whatever comes of it.
        private void AddDatapad(Due due, LootBlock block, DatapadEntry datapad)
        {
            if (!Ours(due, block.Grid))
            {
                due.DatapadsLeftOut++;
                return;
            }

            bool added;
            try
            {
                added = _world.AddDatapad(block, datapad.Title, datapad.Body);
            }
            catch (Exception e)
            {
                if (_unloaded)
                    return;
                due.DatapadsLeftOut++;
                Error(due, Where(due.Piece, block), "adding the datapad '" + datapad.Title + "': " + TextOf(e));
                return;
            }

            if (_unloaded)
                return;
            if (added)
                due.Datapads++;
            else
                due.DatapadsLeftOut++;
        }

        // A block that did not get what the roll meant for it, and its datapad with it.
        private static void LeftAs(Due due, DatapadEntry datapad)
        {
            due.Left++;
            if (datapad != null)
                due.DatapadsLeftOut++;
        }

        // Whether the grid is still the cluster's, under the piece begun last, and not claimed.
        private bool Ours(Due due, long grid)
        {
            ClusterRecord record = _table.Cluster(due.Id);
            if (record == null)
                return false;

            TrackedGrid tracked;
            return _table.Find(grid, out tracked) == record && tracked.Piece == due.Piece && !tracked.Claimed;
        }

        // Out of the queue, then its line. A cluster whose record went counts the rest of the
        // piece under way from what was kept at its roll; pieces not begun count nothing.
        private void Leave(Due due, bool ended)
        {
            _queue.Remove(due);
            if (ended)
            {
                due.Left += due.Work.Count - due.At;
                due.DatapadsLeftOut += due.DatapadsToDo;
                due.At = due.Work.Count;
                due.DatapadsToDo = 0;
            }

            if (!due.HadWork)
                return;

            string line = "Scrapyard: loot: cluster " + Whole(due.Id) + ": " + Whole(due.Filled) + " filled, " + Whole(due.Emptied) + " emptied, "
                + Whole(due.Left) + " left, " + Whole(due.Datapads) + " datapads";
            if (due.DatapadsLeftOut > 0)
                line += ", " + Whole(due.DatapadsLeftOut) + " datapads left out";
            // Taken out only with work outstanding: a cluster that is done leaves as done first.
            if (ended)
                line += ", ended before its loot was done";
            Log(line);
        }

        // "piece 3"
        private static string Where(int piece)
        {
            return "piece " + Whole(piece);
        }

        // "piece 3, grid 10, block 1001"
        private static string Where(int piece, LootBlock block)
        {
            return Where(piece) + ", grid " + Whole(block.Grid) + ", block " + Whole(block.Block);
        }

        // "Scrapyard: error: loot: cluster 5, piece 3, grid 10, block 1001: emptying it: why", in one line.
        private void Error(Due due, string where, string what)
        {
            Log("Scrapyard: error: loot: cluster " + Whole(due.Id) + ", " + where + ": " + OneLine(what));
        }

        // A log that is missing or throws loses the line and nothing else. Nothing is said
        // after Unload, also not by a call under way when it came.
        private void Log(string line)
        {
            try
            {
                if (_log != null && !_unloaded)
                    _log(line);
            }
            catch (Exception)
            {
            }
        }

        // An exception's whole text, for an error line. Never throws.
        private static string TextOf(Exception e)
        {
            try
            {
                return e.ToString();
            }
            catch (Exception)
            {
                return e.GetType().Name + " (its text could not be read)";
            }
        }

        // A text as one line: its line breaks become spaces.
        private static string OneLine(string text)
        {
            if (text == null)
                return null;
            return text.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
        }

        private static string Whole(long value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }
    }
}
