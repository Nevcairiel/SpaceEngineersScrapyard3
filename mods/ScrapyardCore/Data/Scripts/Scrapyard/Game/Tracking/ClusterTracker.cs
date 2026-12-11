using System;
using System.Collections.Generic;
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
        /// </summary>
        public ClusterTracker(ClusterTable table, Func<long, bool> isPlayer)
        {
            Table = table;
            _isPlayer = isPlayer;
            table.GridDropped = Dropped;
        }

        public ClusterTable Table { get; private set; }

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
        /// owners changed, and those that came since the last update, whether a player owns
        /// a block of them.
        /// </summary>
        public void Update()
        {
            if (_unloaded)
                return;

            Table.Tick();
            HashSet<long> asking;
            lock (_lock)
            {
                asking = _ask;
                _ask = _asking;
            }

            _asking = asking;
            try
            {
                foreach (long entityId in asking)
                {
                    // Each for itself: a grid that throws is not asked again for ever, and
                    // keeps none of the others from being asked.
                    try
                    {
                        // Closed or let go since the event: there is nothing to ask.
                        Watched watched;
                        if (!_watched.TryGetValue(entityId, out watched) || watched.Grid.MarkedForClose)
                            continue;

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

        // Raised by the game inside Close(), with the grid still in the world.
        private void Closing(IMyEntity entity)
        {
            try
            {
                if (!_unloaded)
                    Table.Remove(entity.EntityId);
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

                if (!watched.OwnSplit || Table.Now - watched.Arrived > TrackingSettings.OwnSplitFrames)
                {
                    Table.Untrack(original.EntityId);
                    return;
                }

                // The part first: a placed cluster whose ownable blocks all went to the part
                // would end between the two the other way round.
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

                // The spawn gave every block that can have an owner one, so a grid with no
                // owner has no such block.
                Table.SetOwnable(original.EntityId, HasOwner(original));
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole(LogPrefix + "error: tracking the split of a grid failed: " + e);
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
            List<long> owners = grid.SmallOwners;
            if (owners == null)
                return false;

            foreach (long owner in owners)
            {
                if (_isPlayer(owner))
                    return true;
            }

            return false;
        }
    }
}
