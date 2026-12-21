using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using VRageMath;

namespace Scrapyard.Engine.Tracking
{
    /// <summary>
    /// The clusters in the world: which grids belong to which, which clusters still count,
    /// and where clusters have ended of late. It also holds the engine's clock, a count of
    /// updates that is saved with the table.
    /// <para>
    /// A grid counts when it has a block that can have an owner and no player owns one. One
    /// stripped of its owners no longer counts (<see cref="SetOwned"/>). A
    /// cluster counts while a grid of it counts, and ends, for good, when none does and it
    /// is no longer being placed. In a cluster that never had an ownable grid every grid
    /// counts (design §5.1).
    /// </para>
    /// <para>
    /// A change looks at its cluster for its end at once, unless the ends are held
    /// (<see cref="HoldEnds"/>): then each cluster it may have ended is looked at once
    /// when they are released. The tracker holds them while it takes facts that come in a
    /// batch, which in another order would end a cluster on half of them.
    /// </para>
    /// <para>
    /// The two callbacks are called with the table in its final state for what they report,
    /// so a handler may call back into the table. A handler that throws does not leave the
    /// table half changed: every grid is still reported, the end still looked for and
    /// raised, and the first exception leaves the method that made the change afterwards.
    /// </para>
    /// <para>
    /// Two things the table does not guard against, as nothing of the engine does them:
    /// <see cref="Open"/> with the id of a cluster that has ended or was discarded makes a
    /// new live record under that id (the tracker opens a record only for the job it was
    /// told of, whose id was taken here); and once <see cref="NextId"/> has reached
    /// <c>long.MaxValue</c>, which only a hand-edited save can bring about,
    /// <see cref="TakeId"/> gives that id every time.
    /// </para>
    /// </summary>
    public sealed class ClusterTable
    {
        private struct Entry
        {
            public ClusterRecord Record;
            public TrackedGrid Grid;
        }

        private readonly List<ClusterRecord> _live = new List<ClusterRecord>();
        private readonly List<EndedCluster> _ended = new List<EndedCluster>();
        private readonly Dictionary<long, ClusterRecord> _clusters = new Dictionary<long, ClusterRecord>();
        private readonly Dictionary<long, Entry> _grids = new Dictionary<long, Entry>();

        // While the ends are held: the clusters a change left without a grid that counts,
        // in the order of the changes.
        private readonly List<ClusterRecord> _held = new List<ClusterRecord>();
        private bool _holding;

        public ClusterTable()
        {
            NextId = 1;
        }

        /// <summary>
        /// A table from saved state. Only <see cref="TableText"/> calls this. The records
        /// are taken as they are, with their grids, but no cluster is being placed, and one
        /// with an ownable grid is not of unownable grids only. The next id is at least one
        /// above every record's. Throws for a cluster id or an entity id that comes twice.
        /// </summary>
        public ClusterTable(long now, long nextId, IList<ClusterRecord> records, IList<EndedCluster> ended)
        {
            Now = now;
            NextId = Math.Max(nextId, 1);
            foreach (ClusterRecord record in records)
            {
                if (_clusters.ContainsKey(record.Id))
                    throw new ArgumentException("cluster " + record.Id + " comes twice", "records");
                foreach (TrackedGrid grid in record.Grids)
                {
                    if (_grids.ContainsKey(grid.EntityId))
                        throw new ArgumentException("grid " + grid.EntityId + " comes twice", "records");
                    _grids[grid.EntityId] = new Entry { Record = record, Grid = grid };
                    if (grid.Ownable)
                        record.OnlyUnownable = false;
                }

                record.Placing = false;
                _live.Add(record);
                _clusters[record.Id] = record;
                KeepAbove(record.Id);
            }

            // Oldest first, as Tick expects. What the engine wrote is in that order already.
            _ended.AddRange(ended);
            for (int i = 1; i < _ended.Count; i++)
            {
                if (_ended[i - 1].Ended <= _ended[i].Ended)
                    continue;
                _ended.Sort((a, b) => a.Ended.CompareTo(b.Ended));
                break;
            }
        }

        // An id in use is not given out later.
        private void KeepAbove(long id)
        {
            if (id >= NextId && id < long.MaxValue)
                NextId = id + 1;
        }

        /// <summary>The engine's time: how many updates the table has counted in this world.</summary>
        public long Now { get; private set; }

        /// <summary>The id the next cluster gets.</summary>
        public long NextId { get; private set; }

        /// <summary>
        /// The clusters that have not ended, in the order they were opened. The table's own
        /// list: go over a copy where a cluster may end meanwhile.
        /// </summary>
        public IList<ClusterRecord> Live
        {
            get { return _live; }
        }

        /// <summary>The clusters that ended within the memory, oldest first.</summary>
        public IList<EndedCluster> Ended
        {
            get { return _ended; }
        }

        /// <summary>Called with the entity id of a grid that is no longer tracked, for any reason.</summary>
        public Action<long> GridDropped;

        /// <summary>
        /// Called with a cluster that has ended, after its ended entry was made. Nothing in
        /// the mod listens to it yet; the tests do.
        /// </summary>
        public Action<ClusterRecord> ClusterEnded;

        /// <summary>
        /// An id for a new cluster. Never the same twice in a world, but for the limit: at
        /// <c>long.MaxValue</c> it is given again each time.
        /// </summary>
        public long TakeId()
        {
            // The limit is out of any world's reach; a damaged save can start there.
            return NextId < long.MaxValue ? NextId++ : NextId;
        }

        /// <summary>One update has passed. Forgets the ended clusters that are older than the memory.</summary>
        public void Tick(long memoryTicks = TrackingSettings.EndedClusterMemoryTicks)
        {
            if (Now < long.MaxValue)
                Now++;
            // Oldest first, as the clock only goes forward.
            int old = 0;
            while (old < _ended.Count && Now - _ended[old].Ended > memoryTicks)
                old++;
            if (old > 0)
                _ended.RemoveRange(0, old);
        }

        /// <summary>
        /// The record of a cluster whose anchor has arrived. It is being placed until
        /// <see cref="Placed"/> is called, and does not end before that. For an id that a live
        /// cluster has, that cluster's record is returned as it is. The table keeps no list of
        /// the ids that have ended or were discarded: such an id gets a new live record.
        /// </summary>
        public ClusterRecord Open(long id, ClusterPlan plan)
        {
            ClusterRecord record;
            if (_clusters.TryGetValue(id, out record))
                return record;

            // An id that was not taken from here is not given out later either.
            KeepAbove(id);

            StructureDef anchor = plan.Pieces.Count > 0 ? plan.Pieces[0].Structure : null;
            record = new ClusterRecord
            {
                Id = id,
                Theme = plan.Theme != null ? plan.Theme.Key : null,
                Structure = anchor != null ? anchor.Key : null,
                Seed = plan.Seed,
                Site = plan.Site,
                Centre = plan.Centre,
                Radius = plan.Radius,
                Spawned = Now,
                Placing = true,
                OnlyUnownable = true,
            };
            _live.Add(record);
            _clusters[id] = record;
            return record;
        }

        /// <summary>
        /// A grid of a cluster is in the world. Nothing happens when the cluster is not a
        /// live one, or when the grid is tracked already.
        /// </summary>
        public void Add(long cluster, TrackedGrid grid)
        {
            ClusterRecord record;
            if (!_clusters.TryGetValue(cluster, out record) || _grids.ContainsKey(grid.EntityId))
                return;

            record.Grids.Add(grid);
            _grids[grid.EntityId] = new Entry { Record = record, Grid = grid };
            if (grid.Ownable)
                record.OnlyUnownable = false;
            // The first ownable grid of a placed cluster can come claimed.
            Look(record);
        }

        /// <summary>The cluster's job has ended: from now on it ends when no grid of it counts.</summary>
        public void Placed(long cluster)
        {
            ClusterRecord record;
            if (!_clusters.TryGetValue(cluster, out record))
                return;

            record.Placing = false;
            Look(record);
        }

        /// <summary>
        /// Throws a cluster away that is being placed, as if it had never been: no ended
        /// entry is made. Nothing happens to a cluster that was placed.
        /// </summary>
        public void Discard(long cluster)
        {
            ClusterRecord record;
            if (!_clusters.TryGetValue(cluster, out record) || !record.Placing)
                return;

            Close(record, false);
        }

        /// <summary>
        /// The grid is gone from the world. <see cref="Untrack"/> does the same; the two
        /// differ only in the caller's reason.
        /// </summary>
        public void Remove(long entityId)
        {
            Drop(entityId);
        }

        /// <summary>
        /// The grid is no longer the cluster's: it broke apart. <see cref="Remove"/> does the
        /// same; the two differ only in the caller's reason.
        /// </summary>
        public void Untrack(long entityId)
        {
            Drop(entityId);
        }

        public void SetClaimed(long entityId, bool claimed)
        {
            Entry entry;
            if (!_grids.TryGetValue(entityId, out entry))
                return;

            entry.Grid.Claimed = claimed;
            Look(entry.Record);
        }

        /// <summary>Whether the grid has a block that can have an owner, when that has changed.</summary>
        public void SetOwnable(long entityId, bool ownable)
        {
            Entry entry;
            if (!_grids.TryGetValue(entityId, out entry))
                return;

            entry.Grid.Ownable = ownable;
            if (ownable)
                entry.Record.OnlyUnownable = false;
            Look(entry.Record);
        }

        /// <summary>
        /// Whether a block of the grid has an owner. A grid that had one and has none any
        /// more was stripped and stops counting for good, even if a block is welded back.
        /// One never seen with an owner is left as it is: its owners may not be known yet,
        /// or the world was loaded without any. An owner does not make a grid ownable.
        /// </summary>
        public void SetOwned(long entityId, bool owned)
        {
            Entry entry;
            if (!_grids.TryGetValue(entityId, out entry))
                return;

            if (owned)
            {
                entry.Grid.Owned = true;
            }
            else if (entry.Grid.Owned)
            {
                entry.Grid.Ownable = false;
                Look(entry.Record);
            }
        }

        /// <summary>
        /// From now until <see cref="ReleaseEnds"/>, no change ends a cluster: the table
        /// takes each change as it comes and notes the cluster that no longer counts.
        /// Holding them again before the release changes nothing.
        /// </summary>
        public void HoldEnds()
        {
            _holding = true;
        }

        /// <summary>
        /// Looks at each cluster noted since <see cref="HoldEnds"/>, once, for its end, with
        /// every change taken: a cluster ends only on the state the changes left together.
        /// Nothing happens when the ends are not held.
        /// </summary>
        public void ReleaseEnds()
        {
            if (!_holding)
                return;

            // Over first: a handler of an end changes the table as at any other time.
            _holding = false;
            ClusterRecord[] held = _held.ToArray();
            _held.Clear();
            Calls.Each(held.Length, i => Look(held[i]));
        }

        /// <summary>The cluster a grid belongs to, and its entry there. Null: the grid is not tracked.</summary>
        public ClusterRecord Find(long entityId, out TrackedGrid grid)
        {
            Entry entry;
            if (!_grids.TryGetValue(entityId, out entry))
            {
                grid = null;
                return null;
            }

            grid = entry.Grid;
            return entry.Record;
        }

        /// <summary>The live cluster with this id. Null: there is none.</summary>
        public ClusterRecord Cluster(long id)
        {
            ClusterRecord record;
            return _clusters.TryGetValue(id, out record) ? record : null;
        }

        /// <summary>Whether a grid of the cluster counts.</summary>
        public bool Counts(ClusterRecord record)
        {
            foreach (TrackedGrid grid in record.Grids)
            {
                if (Counts(record, grid))
                    return true;
            }
            return false;
        }

        /// <summary>Whether this grid of the cluster counts.</summary>
        public bool Counts(ClusterRecord record, TrackedGrid grid)
        {
            return record.OnlyUnownable || grid.Ownable && !grid.Claimed;
        }

        /// <summary>
        /// How many clusters have their centre within a distance of a point: those that
        /// count, those that are being placed, and those that ended within the memory.
        /// </summary>
        public int CountNear(Vector3D point, double radius)
        {
            double limit = radius * radius;
            int count = 0;

            // Every live cluster: one that is not being placed counts, since every change
            // that can make it stop counting looks at it and ends it (Look). Four can meet
            // one that no longer counts: a GridDropped handler, called before that look;
            // anything while the ends are held (HoldEnds), until they are released; a table
            // read from a save before Loaded; and any handler called during Loaded, which
            // looks at the records one after the other (with three saved records whose
            // grids are gone, ClusterEnded for the first sees 3). The session never meets
            // the last: SavedTable.Load runs Loaded before a handler is set. Such a
            // cluster is counted once all the same, live here or by its ended entry later.
            foreach (ClusterRecord record in _live)
            {
                if (Vector3D.DistanceSquared(record.Centre, point) <= limit)
                    count++;
            }
            foreach (EndedCluster ended in _ended)
            {
                if (Vector3D.DistanceSquared(ended.Centre, point) <= limit)
                    count++;
            }
            return count;
        }

        /// <summary>
        /// Brings a table that was read from a save to the world that was loaded: drops the
        /// grids that are not there, sets which of the others are claimed, then looks at
        /// every cluster for its end. No cluster is being placed afterwards: a job does not
        /// outlive its session.
        /// </summary>
        public void Loaded(Func<long, bool> inWorld, Func<long, bool> claimed)
        {
            // The whole table first, then the callbacks: a handler may change the table.
            ClusterRecord[] records = _live.ToArray();
            var gone = new List<long>();
            foreach (ClusterRecord record in records)
            {
                record.Placing = false;
                for (int i = record.Grids.Count - 1; i >= 0; i--)
                {
                    TrackedGrid grid = record.Grids[i];
                    if (inWorld(grid.EntityId))
                    {
                        grid.Claimed = claimed(grid.EntityId);
                        continue;
                    }

                    record.Grids.RemoveAt(i);
                    _grids.Remove(grid.EntityId);
                    gone.Add(grid.EntityId);
                }
            }

            Calls.Each(gone.Count + records.Length, i =>
            {
                if (i < gone.Count)
                    Dropped(gone[i]);
                else
                    Look(records[i - gone.Count]);
            });
        }

        private void Drop(long entityId)
        {
            Entry entry;
            if (!_grids.TryGetValue(entityId, out entry))
                return;

            entry.Record.Grids.Remove(entry.Grid);
            _grids.Remove(entityId);
            Calls.Each(2, i =>
            {
                if (i == 0)
                    Dropped(entityId);
                else
                    Look(entry.Record);
            });
        }

        // Ends the cluster when nothing holds it any more.
        private void Look(ClusterRecord record)
        {
            // A handler of GridDropped may have ended it between a change and this look.
            ClusterRecord live;
            if (!_clusters.TryGetValue(record.Id, out live) || live != record)
                return;

            if (record.Placing || Counts(record))
                return;

            // A later change of the batch may make it count again: the release decides.
            if (_holding)
            {
                if (!_held.Contains(record))
                    _held.Add(record);
                return;
            }

            _ended.Add(new EndedCluster { Centre = record.Centre, Radius = record.Radius, Ended = Now });
            Close(record, true);
        }

        // Takes the record and what is left of its grids out of the table, then reports each
        // grid and, for a cluster that has ended, its end.
        private void Close(ClusterRecord record, bool ended)
        {
            _live.Remove(record);
            _clusters.Remove(record.Id);
            TrackedGrid[] grids = record.Grids.ToArray();
            record.Grids.Clear();
            foreach (TrackedGrid grid in grids)
                _grids.Remove(grid.EntityId);
            Calls.Each(grids.Length + 1, i =>
            {
                if (i < grids.Length)
                    Dropped(grids[i].EntityId);
                else if (ended && ClusterEnded != null)
                    ClusterEnded(record);
            });
        }

        private void Dropped(long entityId)
        {
            if (GridDropped != null)
                GridDropped(entityId);
        }
    }
}
