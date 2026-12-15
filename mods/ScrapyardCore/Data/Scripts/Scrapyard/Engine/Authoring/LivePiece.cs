using System;
using System.Collections.Generic;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Reports;
using Scrapyard.Engine.Tracking;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    /// <summary>One read of a grid. Blocks are in grid coordinates. World is the actual grid frame.</summary>
    public sealed class LiveGrid
    {
        public long Id;
        public string Name;
        public MatrixD World;
        public Vector3D Linear, Angular;
        public readonly GridData Data = new GridData();
        public readonly HashSet<Vector3I> Wheels = new HashSet<Vector3I>();
    }

    public sealed class LiveGroup
    {
        public readonly List<LiveGrid> Grids = new List<LiveGrid>();
        public long Hit;
        public Vector3I Cell;
        public string Block;

        public bool Contains(long id)
        {
            foreach (var grid in Grids) if (grid.Id == id) return true;
            return false;
        }
    }

    public enum FrameSource { Tracked, Live, LiveOverride }

    /// <summary>Resolved snapshot for one operation. Only the identity is retained between calls.</summary>
    public sealed class LivePiece
    {
        public const int MaxGrids = 64, MaxBlocks = 8192;
        public PiecePose Pose { get; private set; }
        public MatrixD World { get; private set; }
        public FrameSource Source { get; private set; }
        public string Name { get; private set; }
        public string Key { get; private set; }
        public string Warning { get; private set; }
        public bool Moving { get; private set; }
        public long Reference { get; private set; }
        public long Cluster { get; private set; }
        public int Piece { get; private set; }
        public long Hit { get; private set; }
        public Vector3I Cell { get; private set; }
        public string Block { get; private set; }
        public int Count => _ids.Length;
        private long[] _ids;
        private int[] _indices;

        public long Member(int index) => _ids[index];

        internal static string Label(string text)
        {
            return ReportText.Safe(text == null || text.Length <= 128 ? text : text.Substring(0, char.IsHighSurrogate(text[126]) ? 126 : 127) + "\u2026");
        }

        // Match the first strictly largest surviving builder, including unknown blocks.
        public static int SpawnReference(PieceMeasure measure)
        {
            int best = -1, most = 0;
            for (int i = 0; i < measure.Grids.Count; i++)
            {
                var grid = measure.Grids[i];
                if (grid == null || grid.Blocks <= 0) continue;
                int count = grid.BlocksInFile - grid.Removed.Count;
                if (count > most) { most = count; best = i; }
            }
            return best;
        }

        public static string Resolve(LiveGroup group, string use, ContentRegistry content, ClusterTable table, out LivePiece result)
        {
            result = null;
            if (content == null || table == null) return "Content or tracking unavailable.";
            if (group == null || group.Grids.Count == 0 || group.Grids.Count > MaxGrids || group.Hit == 0)
                return "Missing or oversized mechanical group.";
            var piece = new LivePiece { Hit = group.Hit, Cell = group.Cell, Block = Label(group.Block) };
            string failure = piece.Read(group, use, content, table);
            if (failure != null) return failure;
            MatrixD world;
            failure = PiecePose.Recover(piece.Pose, "Piece", out world);
            if (failure != null) return failure;
            piece.World = world;
            result = piece;
            return null;
        }

        private string Read(LiveGroup group, string use, ContentRegistry content, ClusterTable table)
        {
            var grids = group.Grids;
            _ids = new long[grids.Count];
            _indices = new int[grids.Count];
            foreach (var grid in grids) if (grid == null) return "Missing grid.";
            grids.Sort((a, b) => a.Id.CompareTo(b.Id));
            bool anyStatic = false;
            int blocks = 0;
            ClusterRecord record = null;
            for (int j = 0; j < grids.Count; j++)
            {
                var grid = grids[j];
                if (grid.Id == 0 || (j > 0 && _ids[j - 1] == grid.Id)) return "Invalid or duplicate grid ID.";
                _ids[j] = grid.Id;
                MatrixD rigid;
                if (!PiecePose.Rigid(grid.World, out rigid) || !grid.Linear.IsValid() || !grid.Angular.IsValid())
                    return "Invalid pose or motion on grid " + grid.Id + ".";
                grid.World = rigid;
                if (grid.Data.Blocks.Count == 0 || grid.Data.Blocks.Count > MaxBlocks - blocks)
                    return "Empty grid or more than 8192 blocks at grid " + grid.Id + ".";
                blocks += grid.Data.Blocks.Count;
                anyStatic |= grid.Data.Static;
                Moving |= grid.Linear.LengthSquared() > 0.01 || grid.Angular.LengthSquared() > 0.0001;
                TrackedGrid row;
                var found = table.Find(grid.Id, out row);
                if (j == 0) record = found;
                if (found != record) return "Mixed tracking on grid " + grid.Id + ".";
                if (found == null) continue;
                if (row.Grid < 0 || row.Piece < 0 || string.IsNullOrEmpty(row.Structure))
                    return "Detached or unidentified tracked grid " + grid.Id + ".";
                if (j == 0) { Cluster = record.Id; Piece = row.Piece; Key = row.Structure; }
                if (row.Piece != Piece || row.Structure != Key) return "Grid " + grid.Id + " belongs to a different tracked piece.";
                _indices[j] = row.Grid;
            }
            if (!group.Contains(Hit)) return "The selected grid left the group.";

            string requested = null;
            if (use != null)
            {
                if (string.IsNullOrWhiteSpace(use)) return "Supply a structure ID.";
                string error;
                requested = ContentLookup.Key(content.Structures, use, "structure", out error, content.Log, Kinds.Structure);
                if (requested == null) return Label(error);
            }
            if (record != null)
            {
                if (record.Placing) return "Wait for the tracked cluster to finish spawning.";
                if (requested != null && requested != Key) return "The tracked frame belongs to " + Label(Key) + ".";
                StructureDef structure;
                if (!content.Structures.TryGetValue(Key, out structure) || structure.Piece == null)
                    return "Missing tracked definition or measure for " + Label(Key) + ".";
                return Tracked(grids, record, structure, anyStatic);
            }

            Key = requested;
            var frame = Key == null ? new StructureDef() : content.Structures[Key];
            if (Key != null && frame.Piece == null) return "No measure for " + Label(Key) + ".";
            var data = new PrefabData();
            foreach (var grid in grids)
            {
                var snapshot = grid.Data;
                snapshot.Saved = grid.World;
                snapshot.Saved.Translation -= grids[0].World.Translation;
                snapshot.Blocks.Sort(CompareBlocks);
                for (int j = 0; j < snapshot.Blocks.Count; j++)
                {
                    if (!snapshot.Blocks[j].Known || (j > 0 && snapshot.Blocks[j - 1].Min == snapshot.Blocks[j].Min))
                        return "Unknown or overlapping live block on grid " + grid.Id + ".";
                }
                data.Grids.Add(snapshot);
            }
            var problems = new List<PieceProblem>();
            var live = PieceMeasurer.Live(data, frame, problems);
            if (live == null) return "Cannot measure this live group.";
            int main = OrientationPick.MainGrid(data);
            Source = Key == null ? FrameSource.Live : FrameSource.LiveOverride;
            Name = Label(grids[main].Name);
            Warning = "Live frame includes helper blocks. They can shift the box.";
            if (problems.Count != 0) Warning += " " + Label(problems[0].Text);
            Reference = grids[main].Id;
            Pose = new PiecePose(live, main, grids[main].World, anyStatic || frame.ForceStatic || (frame.Piece != null && frame.Piece.HasStatic));
            return null;
        }

        private string Tracked(List<LiveGrid> grids, ClusterRecord record, StructureDef def, bool anyStatic)
        {
            var measure = def.Piece;
            int reference = SpawnReference(measure);
            var seen = new HashSet<int>();
            for (int j = 0; j < grids.Count; j++)
            {
                int index = _indices[j];
                var grid = grids[j];
                var original = index < measure.Grids.Count ? measure.Grids[index] : null;
                if (original == null || original.Blocks <= 0 || original.Large != grid.Data.Large || !seen.Add(index))
                    return "Grid " + grid.Id + " does not match " + Label(Key) + " at prefab index " + index + ".";
                if (index == reference)
                {
                    Reference = grid.Id;
                    Pose = new PiecePose(measure, index, grid.World, anyStatic || def.ForceStatic);
                }
            }
            for (int j = 0; j < measure.Grids.Count; j++)
                if (measure.Grids[j] == null || (measure.Grids[j].Blocks > 0 && !seen.Contains(j)))
                    return "Missing prefab grid " + j + " of " + Label(Key) + ".";
            foreach (var row in record.Grids)
                if (row.Piece == Piece && Array.IndexOf(_ids, row.EntityId) < 0)
                    return "Tracked grid " + row.EntityId + " is outside the mechanical group.";
            if (Pose == null) return "Missing spawn reference for " + Label(Key) + ".";
            Source = FrameSource.Tracked;
            Name = Label(Key);
            return null;
        }

        private static int CompareBlocks(BlockData a, BlockData b)
        {
            int x = a.Min.X.CompareTo(b.Min.X);
            int y = a.Min.Y.CompareTo(b.Min.Y);
            return x != 0 ? x : y != 0 ? y : a.Min.Z.CompareTo(b.Min.Z);
        }

        // Retain identifiers only. The frame, velocities and block data are sampled again.
        internal LivePiece Identity()
        {
            return new LivePiece
            {
                _ids = _ids, _indices = _indices, Hit = Hit, Cell = Cell, Block = Block,
                Key = Key, Reference = Reference, Cluster = Cluster, Piece = Piece, Source = Source
            };
        }

        internal bool SameMapping(LivePiece other)
        {
            if (other == null || Source != other.Source || Key != other.Key || Reference != other.Reference
                || Cluster != other.Cluster || Piece != other.Piece || Count != other.Count) return false;
            for (int i = 0; i < Count; i++)
                if (_ids[i] != other._ids[i] || _indices[i] != other._indices[i]) return false;
            return true;
        }
    }
}
