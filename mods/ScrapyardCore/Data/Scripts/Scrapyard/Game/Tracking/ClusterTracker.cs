using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Utils;

namespace Scrapyard.Game.Tracking
{
    /// <summary>
    /// Feeds the cluster table from the game: which grids arrived for which cluster, and
    /// what becomes of them. It listens to every tracked grid for its close, its split and
    /// a change of its owners, and stops listening when the table lets the grid go. Game
    /// thread only, but for the ownership event, which the game may raise on a worker.
    /// <para>
    /// A change of owners is only noted, and asked in the next <see cref="Update"/>; a
    /// close or a split changes the table at once. So a close or a split holds the table's
    /// ends (<see cref="ClusterTable.HoldEnds"/>) until the release at the end of the next
    /// update, after the owners noted meanwhile were asked: a cluster ends on the state all
    /// of it left together, not on a claim that was given up before the close. Grids A and
    /// B of a cluster, B the player's; B given back, and A closed before the next update:
    /// at once, the cluster would end on B's old claim. A cluster that really ends by a
    /// close or a split ends in the next update, not inside the game's event.
    /// </para>
    /// <para>
    /// The game tells of a change of owners only after the simulation (read,
    /// MyCubeGridOwnershipManager.ChangeBlockOwnership schedules RecalculateOwnersThreadSafe
    /// OnceAfterSimulation), so B may be given back after the game's pass, and A closed
    /// then too, with nothing noted of B by the next update. So a close or a split also
    /// notes the cluster's other grids, to be asked in that update. Asked on the update
    /// thread, a grid whose owners are still to be recalculated recalculates them on the
    /// spot (read, MyCubeGrid.SmallOwners), so the answer is the new owners.
    /// </para>
    /// </summary>
    public sealed class ClusterTracker
    {
        // What the tracker keeps of a grid it listens to.
        private sealed class Watched
        {
            public IMyCubeGrid Grid;

            /// <summary>The table's tick when it arrived.</summary>
            public long Arrived;

            /// <summary>It spawned with fewer blocks than its prefab has, so parts may come loose of the engine's own making.</summary>
            public bool OwnSplit;
        }

        private const string LogPrefix = "Scrapyard: ";

        private readonly Func<long, bool> _isPlayer;
        private readonly long _memoryTicks;
        private readonly int _ownSplitFrames;
        private readonly Dictionary<long, ClusterPlan> _expected = new Dictionary<long, ClusterPlan>();
        private readonly Dictionary<long, Watched> _watched = new Dictionary<long, Watched>();

        // The grids whose owners are to be asked in the next update. The ownership event
        // adds to it from any thread, so it is only touched under the lock.
        private readonly object _lock = new object();
        private HashSet<long> _ask = new HashSet<long>();
        private HashSet<long> _asking = new HashSet<long>();
        private bool _unloaded;

        /// <summary>
        /// <paramref name="isPlayer"/> says whether an identity belongs to a player. The
        /// session gives <c>id => MyAPIGateway.Players.TryGetSteamId(id) != 0</c>.
        /// <para>
        /// The tracker listens to every grid the table knows already, as to one that is
        /// past the updates in which parts of the engine's own making come loose. A grid
        /// that is not in the world is dropped from the table: nothing would tell of its
        /// end. A table that was loaded is matched to the world before (<see cref="Load"/>).
        /// </para>
        /// </summary>
        public ClusterTracker(ClusterTable table, Func<long, bool> isPlayer,
            long memoryTicks = TrackingSettings.EndedClusterMemoryTicks, int ownSplitFrames = TrackingSettings.OwnSplitFrames)
        {
            _memoryTicks = memoryTicks;
            _ownSplitFrames = ownSplitFrames;
            Table = table;
            _isPlayer = isPlayer;
            table.GridDropped = Dropped;

            // A copy of each list: a drop may end a cluster.
            try
            {
                foreach (ClusterRecord record in new List<ClusterRecord>(table.Live))
                {
                    foreach (TrackedGrid tracked in record.Grids.ToArray())
                    {
                        var grid = MyAPIGateway.Entities.GetEntityById(tracked.EntityId) as IMyCubeGrid;
                        if (grid == null || grid.MarkedForClose)
                            table.Remove(tracked.EntityId);
                        else
                            Watch(grid, tracked, false);
                    }
                }
            }
            catch (Exception)
            {
                // A tracker that is not made must not stay on the grids it began to listen to.
                Unload();
                throw;
            }
        }

        public ClusterTable Table { get; private set; }

        /// <summary>
        /// What the session stores the table's text under, a world variable. The game saves
        /// the variables in the world's Sandbox.sbc, so the table is as old as the last save.
        /// </summary>
        public const string Variable = "Scrapyard.Table";

        /// <summary>A text that could not be read is kept under this, by the session that could not read it.</summary>
        public const string UnreadVariable = "Scrapyard.Table.Unread";

        // How much of a text that can't be read the log shows.
        private const int ShownCharacters = 200;

        /// <summary>The table as the session saves it under <see cref="Variable"/>.</summary>
        public string Text()
        {
            return TableText.Write(Table);
        }

        /// <summary>
        /// The table of a saved text, matched to the world that was loaded: the grids that
        /// are not in it are dropped, the claims are set, and the clusters left without what
        /// holds them have ended. Nothing hears of those ends: the table has no handler yet.
        /// <para>
        /// <paramref name="text"/> null: a world the engine was never saved in, an empty
        /// table and no message. The game keeps the world variables in one dictionary for
        /// the whole process and gives a new world, or a save without variables, the
        /// dictionary of the world before (read, <c>MyScriptManager.Init</c>); the session
        /// takes the engine's variables out of it when it unloads, so such a world gives
        /// null here too, not the table of another world.
        /// </para>
        /// <para>
        /// A text that can't be read, or a world whose <paramref name="inWorld"/> throws,
        /// gives an empty table, an error through <paramref name="log"/>, and the text in
        /// <paramref name="unread"/>, which is null otherwise. A <paramref name="claimed"/>
        /// that throws for a grid counts it as not claimed, with an error: the tracker asks
        /// every grid again in its first update. Never throws.
        /// </para>
        /// </summary>
        public static ClusterTable Load(string text, Func<long, bool> inWorld, Func<long, bool> claimed, Action<string> log, out string unread)
        {
            unread = null;
            if (text == null)
                return new ClusterTable();

            string error;
            string problem;
            ClusterTable table = TableText.Read(text, out error);
            if (table == null)
                problem = "can't be read (" + error + ")";
            else
            {
                // The world's answers are game calls.
                Func<long, bool> asked = entityId =>
                {
                    try
                    {
                        return claimed(entityId);
                    }
                    catch (Exception e)
                    {
                        Log(log, LogPrefix + "error: asking a saved grid for its owners failed: " + e);
                        return false;
                    }
                };

                try
                {
                    table.Loaded(inWorld, asked);
                    return table;
                }
                catch (Exception e)
                {
                    problem = "was read, but asking the loaded world for its grids failed (" + e + ")";
                }
            }

            unread = text;

            // On one line: the text's own line feeds are shown as \n.
            string start = text.Length <= ShownCharacters ? text : text.Substring(0, ShownCharacters);
            Log(log, LogPrefix + "error: the saved cluster table " + problem + "; " + text.Length + " characters, starting '"
                + start.Replace("\r", "\\r").Replace("\n", "\\n") + "'. The engine starts with no clusters; the old text is kept in the world as " + UnreadVariable);
            return new ClusterTable();
        }

        // A log that throws loses the line, not the load.
        private static void Log(Action<string> log, string line)
        {
            try
            {
                log(line);
            }
            catch (Exception)
            {
            }
        }

        /// <summary>A job was made for the cluster: its anchor's arrival opens the record from this plan.</summary>
        public void Expect(long cluster, ClusterPlan plan)
        {
            if (!_unloaded)
                _expected[cluster] = plan;
        }

        /// <summary>
        /// The piece's grids are in the world. By the prefab's grid index: null where a grid
        /// of the prefab was left out. <paramref name="ownSplits"/>: the grid spawned with
        /// fewer blocks than its prefab has. Called inside the game's completion of a spawn,
        /// so it throws nothing.
        /// </summary>
        public void Arrived(PieceTag tag, PlannedPiece piece, IMyCubeGrid[] grids, bool[] ownSplits)
        {
            try
            {
                // A cluster whose job was cancelled, or a tracker that was unloaded.
                ClusterPlan plan;
                if (_unloaded || !_expected.TryGetValue(tag.Cluster, out plan))
                    return;

                if (tag.Piece == 0)
                    Table.Open(tag.Cluster, plan);

                for (int i = 0; i < grids.Length; i++)
                {
                    IMyCubeGrid grid = grids[i];
                    if (grid == null || grid.MarkedForClose)
                        continue;

                    var tracked = new TrackedGrid
                    {
                        EntityId = grid.EntityId,
                        Piece = tag.Piece,
                        Grid = i,
                        Structure = piece.Structure.Key,
                        Ownable = piece.Structure.Piece.Grids[i].Ownable,
                    };
                    Table.Add(tag.Cluster, tracked);
                    Watch(grid, tracked, ownSplits[i]);
                }
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole(LogPrefix + "error: tracking the grids of a piece that arrived failed: " + e);
            }
        }

        /// <summary>
        /// The cluster's job has ended, however. <paramref name="anchorSeen"/>: a step of the
        /// job saw the anchor in the world. A cluster whose job never saw it is thrown away
        /// without an ended entry: its anchor was closed with the job.
        /// </summary>
        public void Ended(long cluster, bool anchorSeen)
        {
            if (_unloaded)
                return;

            _expected.Remove(cluster);
            if (anchorSeen)
                Table.Placed(cluster);
            else
                Table.Discard(cluster);
        }

        /// <summary>
        /// Once per tick, before the runner: counts the tick, and asks the grids whose
        /// owners changed, those that came since the last update, and the other grids of a
        /// cluster that lost one by a close or a split, whether a player owns a block of them. A grid noted that is marked for close by now leaves the table.
        /// Then it releases the ends held over the asking and since the last update, by a
        /// close or a split: each cluster left without a grid that counts ends now.
        /// </summary>
        public void Update()
        {
            if (_unloaded)
                return;

            Table.Tick(_memoryTicks);
            HashSet<long> asking;
            lock (_lock)
            {
                asking = _ask;
                _ask = _asking;
            }

            _asking = asking;

            // The answers are one batch with the closes and splits since the last update,
            // whose ends are held already: each cluster ends on all of them, not on the
            // first. Grids A and B of a cluster, B the player's, then B given back and A
            // taken: in the order A, B the cluster would end on B's old claim.
            Table.HoldEnds();
            try
            {
                foreach (long entityId in asking)
                {
                    // Each for itself: a grid that throws is not asked again for ever, and
                    // keeps none of the others from being asked.
                    try
                    {
                        // Let go since the event, or closed and taken out by its close: there
                        // is nothing to ask.
                        Watched watched;
                        if (!_watched.TryGetValue(entityId, out watched))
                            continue;

                        // Marked for close, and still watched: its only close notification
                        // came before the tracker listened. It is gone from the world.
                        if (watched.Grid.MarkedForClose)
                        {
                            Table.Remove(entityId);
                            continue;
                        }

                        Table.SetClaimed(entityId, Claimed(watched.Grid));
                    }
                    catch (Exception e)
                    {
                        MyLog.Default.WriteLineAndConsole(LogPrefix + "error: asking a grid for its owners failed: " + e);
                    }
                }
            }
            finally
            {
                asking.Clear();
                ReleaseEnds();
            }
        }

        /// <summary>No event of the game changes the table afterwards.</summary>
        public void Unload()
        {
            _unloaded = true;
            foreach (Watched watched in _watched.Values)
                Unsubscribe(watched.Grid);
            _watched.Clear();
            _expected.Clear();

            // The ends a close or a split held since the last update are not left held.
            ReleaseEnds();
        }

        // An end's handler that throws loses its own call, not the update.
        private void ReleaseEnds()
        {
            try
            {
                Table.ReleaseEnds();
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole(LogPrefix + "error: ending the clusters left without a grid that counts failed: " + e);
            }
        }

        // Listens to a grid the table has just taken. One it did not take is left alone.
        private void Watch(IMyCubeGrid grid, TrackedGrid tracked, bool ownSplit)
        {
            TrackedGrid known;
            if (_watched.ContainsKey(grid.EntityId) || Table.Find(grid.EntityId, out known) == null || known != tracked)
                return;

            _watched[grid.EntityId] = new Watched { Grid = grid, Arrived = Table.Now, OwnSplit = ownSplit };
            grid.OnMarkForClose += Closing;
            grid.OnGridSplit += Split;
            grid.OnBlockOwnershipChanged += OwnersChanged;

            // A new grid is asked once, whatever its events did before it was listened to.
            lock (_lock)
                _ask.Add(grid.EntityId);
        }

        private void Unsubscribe(IMyCubeGrid grid)
        {
            grid.OnMarkForClose -= Closing;
            grid.OnGridSplit -= Split;
            grid.OnBlockOwnershipChanged -= OwnersChanged;
        }

        // The table no longer tracks the grid, for whatever reason.
        private void Dropped(long entityId)
        {
            Watched watched;
            if (!_watched.TryGetValue(entityId, out watched))
                return;

            _watched.Remove(entityId);
            Unsubscribe(watched.Grid);
        }

        // Raised by the game inside Close(), with the grid still in the world. The grid
        // leaves the table at once; whether its cluster has ended is decided in the next
        // update, after the owners noted until then, and those of the cluster's other
        // grids, were asked.
        private void Closing(IMyEntity entity)
        {
            try
            {
                if (_unloaded)
                    return;

                TrackedGrid tracked;
                ClusterRecord record = Table.Find(entity.EntityId, out tracked);
                Table.HoldEnds();
                Table.Remove(entity.EntityId);
                if (record != null)
                    AskOthers(record);
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole(LogPrefix + "error: tracking the close of a grid failed: " + e);
            }
        }

        // Raised on the original, after the part is in the world, with the owners of both
        // current. A part that came loose in the first updates of a grid that spawned with
        // blocks removed is the engine's own doing and belongs to the piece; any other split
        // ends the tracking of the original, and its part is never tracked (design §8).
        // Either way the ends are held until the next update, and the cluster's other grids
        // are asked in it, as for a close.
        private void Split(IMyCubeGrid original, IMyCubeGrid part)
        {
            try
            {
                Watched watched;
                TrackedGrid tracked;
                if (_unloaded || !_watched.TryGetValue(original.EntityId, out watched))
                    return;
                ClusterRecord record = Table.Find(original.EntityId, out tracked);
                if (record == null)
                    return;

                // A change of owners may be pending for another grid of the cluster.
                Table.HoldEnds();
                if (!watched.OwnSplit || !TrackingSettings.WithinSplitWindow(Table.Now, watched.Arrived, _ownSplitFrames))
                {
                    Table.Untrack(original.EntityId);
                    AskOthers(record);
                    return;
                }

                // The game has made every part before it tells of the first (read,
                // MyCubeGrid.CreateSplits), so the original has lost the blocks of all of
                // them already: with the ownable blocks in the part told of last, the
                // cluster would end on the parts before it. The ends wait for the next
                // update, which has every part and asks the parts' owners anyway.
                // A part another handler closed already (the game raises entity-added
                // for it before the split handlers, and the close notification once) is
                // not taken: the tracker would never hear of its close.
                if (!part.MarkedForClose)
                {
                    var loose = new TrackedGrid
                    {
                        EntityId = part.EntityId,
                        Piece = tracked.Piece,
                        Grid = -1,
                        Structure = tracked.Structure,
                        Ownable = HasOwner(part),
                    };
                    Table.Add(record.Id, loose);
                    Watch(part, loose, false);
                }

                // The spawn gave every block that can have an owner one, so a grid with no
                // owner has no such block.
                Table.SetOwnable(original.EntityId, HasOwner(original));
                AskOthers(record);
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole(LogPrefix + "error: tracking the split of a grid failed: " + e);
            }
        }

        // A close or a split held the cluster's ends: its grids still watched are asked in
        // the next update, before the release, whether the game has told of their owners
        // by then or not.
        private void AskOthers(ClusterRecord record)
        {
            lock (_lock)
            {
                foreach (TrackedGrid grid in record.Grids)
                {
                    if (_watched.ContainsKey(grid.EntityId))
                        _ask.Add(grid.EntityId);
                }
            }
        }

        // May be raised on a worker of the game's parallel update: notes the grid and nothing else.
        private void OwnersChanged(IMyCubeGrid grid)
        {
            try
            {
                lock (_lock)
                    _ask.Add(grid.EntityId);
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole(LogPrefix + "error: noting an ownership change failed: " + e);
            }
        }

        /// <summary>
        /// Whether a part of an own split, or what is left of its original, is ownable. It
        /// stands on the spawn having given every block that can have an owner one, so the
        /// spawn's owner must be a real identity: with owner 0 the spawn sets no owner (the
        /// blocks keep the prefab's, which the world rarely has), with the world's
        /// ResetOwnership every owner is 0, and either way both halves count as unownable.
        /// It is not the measure's rule (a block with a Computer component): a block that has
        /// an owner without a Computer makes a part ownable whose grid, unsplit, was
        /// measured as not.
        /// </summary>
        private static bool HasOwner(IMyCubeGrid grid)
        {
            List<long> owners = grid.SmallOwners;
            return owners != null && owners.Count > 0;
        }

        private bool Claimed(IMyCubeGrid grid)
        {
            return Claimed(grid, _isPlayer);
        }

        /// <summary>Whether a player owns a block of the grid: an owner of any of its blocks is one.</summary>
        public static bool Claimed(IMyCubeGrid grid, Func<long, bool> isPlayer)
        {
            List<long> owners = grid.SmallOwners;
            if (owners == null)
                return false;

            foreach (long owner in owners)
            {
                if (isPlayer(owner))
                    return true;
            }

            return false;
        }
    }
}
