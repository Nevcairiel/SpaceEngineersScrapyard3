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
        public readonly HashSet<Vector3I> SolidCells = new HashSet<Vector3I>();
        public readonly Dictionary<Vector3I, BoundingBoxD> RoundWheels = new Dictionary<Vector3I, BoundingBoxD>();
        // Retain protrusions separately. Joining them would invent empty
        // corners on a tilted grid. These never change the exported frame.
        public readonly List<BoundingBoxD> Models = new List<BoundingBoxD>();

        public void AddModel(BlockData block, BoundingBoxD model)
        {
            var cells = GridBoxes.OfBlock(Data, block);
            if (model.Min.X >= cells.Min.X && model.Max.X <= cells.Max.X &&
                model.Min.Y >= cells.Min.Y && model.Max.Y <= cells.Max.Y &&
                model.Min.Z >= cells.Min.Z && model.Max.Z <= cells.Max.Z) return;
            Models.Add(model);
        }

        public BoundingBoxD? SupportBounds()
        {
            var cells = GridBoxes.Of(Data, null);
            if (!cells.HasValue) return null;
            var box = new BoundingBoxD(cells.Value.Min, cells.Value.Max);
            foreach (var model in Models) box.Include(model);
            foreach (var model in RoundWheels.Values) box.Include(model);
            return box;
        }
    }

    public sealed class LiveGroup
    {
        public readonly List<LiveGrid> Grids = new List<LiveGrid>();
        public long Hit;
        public Vector3I? Cell;
        public string Block;

        public bool Contains(long id)
        {
            foreach (var grid in Grids) if (grid.Id == id) return true;
            return false;
        }
    }

    public enum FrameSource { Tracked, Live, LiveOverride, PrefabGroup }
    public enum FrameNotice { None, LiveHelpers, ProcessedGroup, OtherGroupsRespawn }

    /// <summary>Resolved snapshot for one operation. Only the identity is retained between calls.</summary>
    public sealed class LivePiece
    {
        public const int MaxGrids = 64, MaxBlocks = 8192;
        public PiecePose Pose { get; private set; }
        public MatrixD World { get; private set; }
        public FrameSource Source { get; private set; }
        public string Name { get; private set; }
        // Key can name a slot. OwnerKey identifies provenance even for a
        // vehicle included in a prefab that has no standalone slot of its own.
        public string Key { get; private set; }
        public string OwnerKey { get; private set; }
        public int Component { get; private set; } = -1;
        public int PrefabGrids { get; private set; }
        public int PrefabGroups { get; private set; }
        public string HitName { get; private set; }
        public string ReferenceName { get; private set; }
        public FrameNotice Notice { get; private set; }
        // Tracked, with a structure that has a turned pose. Which one this piece
        // stands in isn't recorded, so it is read as the piece as built.
        public bool HasPoses { get; private set; }
        public bool IsPart => Source == FrameSource.PrefabGroup;
        public string Warning { get; private set; }
        public bool Moving { get; private set; }
        public long Reference { get; private set; }
        public long Cluster { get; private set; }
        public int Piece { get; private set; }
        public long Hit { get; private set; }
        public Vector3I? Cell { get; private set; }
        public string Block { get; private set; }
        public int Count => _ids.Length;
        private long[] _ids;
        private int[] _indices;

        public long Member(int index) => _ids[index];

        public FrameProblem Problem { get; private set; }
        public FrameCheck Check { get; private set; }
        internal static string Label(string text)
        {
            if (text == null) return "(unnamed)";
            return ReportText.Safe(text.Length <= 128 ? text : text.Substring(0, char.IsHighSurrogate(text[126]) ? 126 : 127) + "\u2026");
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

        // A static base is stable when a larger cart drives away or a rotor turns.
        // Compare known blocks after processing. Ties keep prefab order.
        public static int MeasurementReference(PieceMeasure measure)
        {
            int best = -1, most = 0;
            for (int i = 0; i < measure.Grids.Count; i++)
            {
                var grid = measure.Grids[i];
                if (grid != null && grid.Static && grid.Blocks > most)
                {
                    best = i;
                    most = grid.Blocks;
                }
            }
            return best < 0 ? SpawnReference(measure) : best;
        }

        public static string Resolve(LiveGroup group, string use, ContentRegistry content, ClusterTable table, out LivePiece result, bool suggest = false)
        {
            return ResolveForSelection(group, use, content, table, out result, suggest)?.Detail;
        }

        internal static MeasureError ResolveForSelection(LiveGroup group, string use, ContentRegistry content,
            ClusterTable table, out LivePiece result, bool suggest = false)
        {
            result = null;
            if (content == null || table == null) return MeasureError.NoContent;
            if (group != null && group.Grids.Count > MaxGrids) return MeasureError.GridLimit;
            if (group == null || group.Grids.Count == 0 || group.Hit == 0) return MeasureError.NoGroup;
            var piece = new LivePiece { Hit = group.Hit, Cell = group.Cell, Block = group.Cell.HasValue ? Label(group.Block) : null };
            var failure = piece.Read(group, use, content, table, suggest);
            if (failure != null) return failure;
            MatrixD world;
            string poseError = PiecePose.Recover(piece.Pose, "Piece", out world);
            if (poseError != null) return MeasureError.Other(poseError);
            piece.World = world;
            result = piece;
            return null;
        }

        // Only automatic support needs the gravity point before helper removal.
        internal string SupportPoint(LiveGroup group, ContentRegistry content, out Vector3D point)
        {
            var measure = Pose.Measure;
            var world = World;
            if (Source == FrameSource.LiveOverride && Check.Excluded > 0)
            {
                var original = new PrefabData();
                foreach (var grid in group.Grids) original.Grids.Add(grid.Data);
                // With the helpers counted, a copy may look like another build. Keep the facing found.
                measure = PieceMeasurer.Live(original, content.Structures[Key], new List<PieceProblem>(),
                    rotation: World.GetOrientation());
                point = Vector3D.Zero;
                if (measure == null) return MeasureDetail.OriginalSupport;
                string error = PiecePose.Recover(measure.Grids[Pose.Reference].ToPiece, Pose.GridWorld, "Live support", out world);
                if (error != null) return error;
            }
            point = world.Translation - Vector3D.TransformNormal(measure.PivotShift, world);
            return null;
        }

        // The freshly read pair is used only for this measurement.
        internal void IgnoreGroundLift()
        {
            if (Check == null) return;
            Check.Lift = 0;
            if (Check.Suggestion && !Check.Different && Check.Groups <= 1) Check = null;
        }

        private MeasureError Read(LiveGroup group, string use, ContentRegistry content, ClusterTable table, bool suggest)
        {
            var grids = group.Grids;
            _ids = new long[grids.Count];
            _indices = new int[grids.Count];
            foreach (var grid in grids) if (grid == null) return MeasureError.MissingGrid;
            grids.Sort((a, b) => a.Id.CompareTo(b.Id));
            bool anyStatic = false;
            int blocks = 0;
            ClusterRecord record = null;
            for (int j = 0; j < grids.Count; j++)
            {
                var grid = grids[j];
                if (grid.Id == 0 || (j > 0 && _ids[j - 1] == grid.Id)) return MeasureError.DuplicateGrid;
                _ids[j] = grid.Id;
                if (grid.Id == Hit) HitName = Label(grid.Name);
                MatrixD rigid;
                if (!PiecePose.Rigid(grid.World, out rigid) || !grid.Linear.IsValid() || !grid.Angular.IsValid())
                    return MeasureError.InvalidMotion(grid.Id);
                grid.World = rigid;
                if (grid.Data.Blocks.Count == 0 || grid.Data.Blocks.Count > MaxBlocks - blocks)
                    return MeasureError.BlockCount(grid.Data.Blocks.Count == 0, grid.Id);
                blocks += grid.Data.Blocks.Count;
                anyStatic |= grid.Data.Static;
                Moving |= grid.Linear.LengthSquared() > 0.01 || grid.Angular.LengthSquared() > 0.0001;
                TrackedGrid row;
                var found = table.Find(grid.Id, out row);
                if (j == 0) record = found;
                if (found != record)
                    return found == null || record == null
                        ? MeasureError.PartialTracking
                        : MeasureError.JoinedSpawns;
                if (found == null) continue;
                if (row.Grid == -1) return MeasureError.Detached(row.Structure);
                if (row.Grid < 0 || row.Piece < 0 || string.IsNullOrEmpty(row.Structure))
                    return MeasureError.UnknownTrackedGrid(grid.Id);
                if (j == 0) { Cluster = record.Id; Piece = row.Piece; OwnerKey = row.Structure; }
                if (row.Piece != Piece || row.Structure != OwnerKey) return MeasureError.DifferentPiece(grid.Id);
                _indices[j] = row.Grid;
            }
            if (!group.Contains(Hit)) return MeasureError.HitLeft;

            if (record != null)
            {
                if (record.Placing) return MeasureError.StillSpawning;
                StructureDef structure;
                if (!content.Structures.TryGetValue(OwnerKey, out structure) || structure.Piece == null)
                    return MeasureError.MissingDefinition(OwnerKey);
                var failure = Tracked(grids, record, structure, anyStatic);
                if (failure != null) return failure;
                if (IsPart && use != null)
                    return MeasureError.EmbeddedOverride(OwnerKey);
            }

            if (use != null)
            {
                if (string.IsNullOrWhiteSpace(use)) return MeasureError.MissingId;
                string error;
                string requested = ContentLookup.Key(content.Structures, use, "structure", out error, content.Log, Kinds.Structure);
                if (requested == null) return MeasureError.Other(Label(error));
                if (record != null && requested != OwnerKey) return MeasureError.WrongFrame(OwnerKey);
                Key = requested;
            }
            if (record != null && !IsPart) return null;
            return Live(grids, content, anyStatic, suggest);
        }

        private MeasureError Live(List<LiveGrid> grids, ContentRegistry content, bool anyStatic, bool suggest)
        {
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
                        return MeasureError.InvalidBlock(grid.Id);
                }
                data.Grids.Add(snapshot);
            }
            var problems = new List<PieceProblem>();
            int main = OrientationPick.MainGrid(data);
            if (Key != null) Check = new FrameCheck();
            string candidate = Key == null && !IsPart && suggest ? FrameCheck.Match(content, grids[main].Name) : null;
            var frame = Key == null ? new StructureDef() : content.Structures[Key];
            if (Key != null && frame.Piece == null) return MeasureError.MissingMeasure(Key);
            var live = Key == null ? PieceMeasurer.Live(data, frame, problems)
                : FrameCheck.Process(data, main, frame, content, problems, Check);
            if (live == null) return MeasureError.NoLiveMeasure;
            if (candidate != null && MeasureRequest.Text(candidate, 1024))
            {
                var proposed = content.Structures[candidate];
                var advice = new FrameCheck { Suggestion = true, Hint = candidate };
                var corrected = proposed.Piece == null ? null :
                    FrameCheck.Process(data, main, proposed, content, new List<PieceProblem>(), advice);
                advice.CompareOverride(live, corrected, main);
                if (advice.Different || advice.Groups > 1)
                    Check = advice;
            }
            Name = ReferenceName = Label(grids[main].Name);
            if (IsPart)
            {
                Notice = FrameNotice.ProcessedGroup;
                Warning = "This group spawns with " + Label(OwnerKey) +
                    " at its prefab position. Processing can change its orientation and bounds. Split the prefab, reload, spawn and measure again to export.";
            }
            else
            {
                Source = Key == null ? FrameSource.Live : FrameSource.LiveOverride;
                Notice = FrameNotice.LiveHelpers;
                Warning = Key == null ? "Helper blocks can shift the live bounds." :
                    Check.Excluded > 0 ? "Support uses the original build, including excluded blocks." :
                    "Live placement uses the named structure's rules.";
            }
            if (problems.Count != 0)
            {
                Problem = problems[0].Frame;
                Warning += " " + Label(problems[0].Text);
            }
            Reference = grids[main].Id;
            Pose = new PiecePose(live, main, grids[main].World, anyStatic || frame.ForceStatic || (frame.Piece != null && frame.Piece.HasStatic));
            return null;
        }

        private MeasureError Tracked(List<LiveGrid> grids, ClusterRecord record, StructureDef def, bool anyStatic)
        {
            var measure = def.Piece;
            int reference = MeasurementReference(measure);
            if (reference < 0) return MeasureError.MissingReference(OwnerKey);
            var components = measure.Grids[reference].Static ? measure.Components : null;
            if (components != null && components.Length != measure.Grids.Count) return MeasureError.InvalidComponents;

            var seen = new HashSet<int>();
            for (int j = 0; j < grids.Count; j++)
            {
                int index = _indices[j];
                var grid = grids[j];
                var original = index < measure.Grids.Count ? measure.Grids[index] : null;
                if (original == null || original.Blocks <= 0 || original.Large != grid.Data.Large || !seen.Add(index))
                    return MeasureError.GridMismatch(grid.Id, OwnerKey, index);
                if (original.Static && !grid.Data.Static)
                    return MeasureError.ConvertedBase;
                if (components != null)
                {
                    if (j == 0) Component = components[index];
                    if (Component != components[index]) return MeasureError.JoinedGroups;
                }
                if (index == reference)
                {
                    Reference = grid.Id;
                    ReferenceName = Label(grid.Name);
                    Pose = new PiecePose(measure, index, grid.World, anyStatic || def.ForceStatic);
                }
            }

            // ClusterTracker assigns -1 only to splits from builders which
            // lost blocks. A unique static source can be identified without
            // inspecting any sibling in the world. The fragment is never a pick.
            var basis = measure.Grids[reference];
            bool onlyBaseLostBlocks = basis.Blocks < basis.BlocksInFile;
            for (int j = 0; j < measure.Grids.Count; j++)
            {
                var original = measure.Grids[j];
                if (original == null) return MeasureError.MissingPrefabGrid(j, OwnerKey);
                if (original.Blocks <= 0) continue;
                if (j != reference && original.Blocks < original.BlocksInFile) onlyBaseLostBlocks = false;
                PrefabGrids++;
                if (components != null && components[j] == j) PrefabGroups++;
                if ((components == null || components[j] == Component) && !seen.Contains(j))
                    return MeasureError.MissingPrefabGrid(j, OwnerKey);
            }

            var failure = CheckRecord(record, measure, reference, components, seen, onlyBaseLostBlocks, grids);
            if (failure != null) return failure;
            if (components != null && components[reference] != Component)
            {
                Source = FrameSource.PrefabGroup;
                return null;
            }
            if (Pose == null) return MeasureError.MissingReference(OwnerKey);
            Source = FrameSource.Tracked;
            HasPoses = def.HasTurnedPose;
            Key = OwnerKey;
            Name = Label(Key);
            if (PrefabGroups > 1)
            {
                Notice = FrameNotice.OtherGroupsRespawn;
                Warning = "The other groups spawn at their original prefab positions, even if moved or removed here.";
            }
            return null;
        }

        private MeasureError CheckRecord(ClusterRecord record, PieceMeasure measure, int reference, int[] components,
            HashSet<int> seen, bool onlyBaseLostBlocks, List<LiveGrid> grids)
        {
            var basis = measure.Grids[reference];
            // Other components may no longer be present. Their surviving rows
            // must still have unambiguous original indices and identities.
            var entities = new HashSet<long>();
            var indices = new HashSet<int>();
            int fragments = 0;
            foreach (var row in record.Grids)
            {
                if (row.Piece != Piece) continue;
                int index = row.Grid;
                if (row.Structure != OwnerKey || row.EntityId == 0 || !entities.Add(row.EntityId))
                    return MeasureError.ConflictingRecord(row.EntityId);
                if (index == -1)
                {
                    fragments++;
                    if (!onlyBaseLostBlocks || PrefabGroups <= 1 || fragments >= basis.Blocks)
                        return MeasureError.UnknownFragment;
                    continue;
                }
                if (index < 0 || index >= measure.Grids.Count || measure.Grids[index].Blocks <= 0 || !indices.Add(index))
                    return MeasureError.InvalidIndex(row.EntityId);
                if ((components == null || components[index] == Component) && Array.IndexOf(_ids, row.EntityId) < 0)
                    return MeasureError.OutsideGroup(row.EntityId);
            }
            if (fragments > 0)
            {
                if (!indices.Contains(reference)) return MeasureError.MissingBase;
                int position = Array.IndexOf(_indices, reference);
                if (position >= 0 && grids[position].Data.Blocks.Count > basis.Blocks - fragments)
                    return MeasureError.MismatchedFragments;
            }
            return seen.IsSubsetOf(indices) ? null : MeasureError.TrackingChanged;
        }

        private static int CompareBlocks(BlockData a, BlockData b)
        {
            int x = a.Min.X.CompareTo(b.Min.X);
            int y = a.Min.Y.CompareTo(b.Min.Y);
            return x != 0 ? x : y != 0 ? y : a.Min.Z.CompareTo(b.Min.Z);
        }

        // Retain identifiers only. The frame, velocities and block data are sampled again.
        // Remote drafts compare member order within a server trial. Prefab
        // indices and provenance never travel back as selection authority.
        internal static LivePiece Received(long[] ids, long hit, long reference, FrameSource source,
            FrameNotice notice, bool hasPoses, string name, string hitName, string referenceName)
        {
            return new LivePiece
            {
                _ids = ids, _indices = new int[ids.Length], Hit = hit, Reference = reference,
                Source = source, Notice = notice, HasPoses = hasPoses, Name = name, HitName = hitName, ReferenceName = referenceName
            };
        }

        internal LivePiece Identity()
        {
            return new LivePiece
            {
                _ids = _ids, _indices = _indices, Hit = Hit, Cell = Cell, Block = Block,
                Name = Name, HitName = HitName, ReferenceName = ReferenceName, Notice = Notice, HasPoses = HasPoses, PrefabGroups = PrefabGroups,
                Key = Key, OwnerKey = OwnerKey, Component = Component, Reference = Reference,
                Cluster = Cluster, Piece = Piece, Source = Source
            };
        }

        // Consult only the retained group's rows. Other prefab groups may have moved or gone.
        internal SelectionLoss MappingLoss(ClusterTable table)
        {
            for (int i = 0; i < Count; i++)
            {
                TrackedGrid row;
                var record = table.Find(_ids[i], out row);
                if (record == null)
                {
                    if (OwnerKey != null) return SelectionLoss.TrackingEnded;
                }
                else if (record.Id != Cluster || record.Placing || row.Grid != _indices[i] ||
                    row.Piece != Piece || row.Structure != OwnerKey)
                    return SelectionLoss.Changed;
            }
            return SelectionLoss.None;
        }

        internal bool SameMapping(LivePiece other)
        {
            if (other == null || Source != other.Source || Key != other.Key || Reference != other.Reference
                || OwnerKey != other.OwnerKey || Component != other.Component
                || Cluster != other.Cluster || Piece != other.Piece || Count != other.Count) return false;
            for (int i = 0; i < Count; i++)
                if (_ids[i] != other._ids[i] || _indices[i] != other._indices[i]) return false;
            return true;
        }
    }
}
