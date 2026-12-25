using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using VRageMath;

namespace Scrapyard.Engine.Prefabs
{
    /// <summary>Works out a structure's piece frame, footprint and pivot from its prefab.</summary>
    public static class PieceMeasurer
    {
        /// <summary>How far the pivot may lie outside the footprint box before it is reported, in metres.</summary>
        public const float PivotTolerance = 0.01f;

        /// <summary>
        /// Measures the prefab as the structure will spawn it. <paramref name="removed"/> holds,
        /// with one entry for every grid, the indexes of the blocks processing removes; null
        /// when it removes none. <paramref name="cleared"/> is alike for the blocks whose
        /// inventories it empties, which changes nothing else of the measure. What is wrong
        /// is added to <paramref name="problems"/>; with an error among them the result is null.
        /// </summary>
        public static PieceMeasure Measure(PrefabData prefab, StructureDef structure, IList<ICollection<int>> removed, IList<ICollection<int>> cleared,
            List<PieceProblem> problems)
        {
            return MeasureCore(prefab, structure, removed, cleared, problems, false);
        }

        // A live group is already in the world. Keep its actual static flags (including
        // small static decks). Only the placement bounds exclude helpers. A rotation that an
        // earlier measure of the group found is used as it is.
        public static PieceMeasure Live(PrefabData group, StructureDef frame, List<PieceProblem> problems,
            IList<ICollection<int>> removed = null, MatrixD? rotation = null)
        {
            return MeasureCore(group, frame, removed, null, problems, true, rotation);
        }

        private static PieceMeasure MeasureCore(PrefabData prefab, StructureDef structure, IList<ICollection<int>> removed,
            IList<ICollection<int>> cleared, List<PieceProblem> problems, bool live, MatrixD? found = null)
        {
            if (prefab.Grids.Count == 0)
                return Error(problems, "the prefab has no grid");

            var piece = new PieceMeasure();
            int[] parents = GridLinks.Parents(prefab, removed);
            var types = new SortedSet<string>(StringComparer.Ordinal);
            int unknown = 0, removedBlocks = 0;
            string firstUnknown = null;

            for (int g = 0; g < prefab.Grids.Count; g++)
            {
                GridData grid = prefab.Grids[g];
                ICollection<int> gone = removed == null ? null : removed[g];
                ICollection<int> emptied = cleared == null ? null : cleared[g];
                var measure = new GridMeasure
                {
                    Large = grid.Large,
                    Static = grid.Static,
                    Parent = parents[g],
                    LocalBox = GridBoxes.Of(grid, gone),
                    BlocksInFile = grid.Blocks.Count,
                };

                for (int b = 0; b < grid.Blocks.Count; b++)
                {
                    BlockData block = grid.Blocks[b];
                    if (gone != null && gone.Contains(b))
                    {
                        measure.Removed.Add(b);
                        removedBlocks++;
                        continue;
                    }

                    if (emptied != null && emptied.Contains(b))
                        measure.Cleared.Add(b);

                    if (!block.Known)
                    {
                        unknown++;
                        firstUnknown = firstUnknown ?? block.Type + "/" + block.Subtype;
                    }
                    else
                    {
                        measure.Blocks++;
                        measure.Ownable |= block.HasComputer;
                        types.Add(block.Type + "/" + block.Subtype);
                    }
                }

                // A grid with no block left doesn't spawn: what the game doesn't know goes with it.
                if (measure.Blocks == 0)
                {
                    measure.Cleared.Clear();
                    measure.Removed.Clear();
                    for (int b = 0; b < grid.Blocks.Count; b++)
                        measure.Removed.Add(b);
                }

                piece.Blocks += measure.Blocks;
                piece.Grids.Add(measure);
            }

            piece.BlockTypes.AddRange(types);
            if (piece.Blocks == 0)
            {
                if (removedBlocks == 0)
                {
                    return Error(problems, unknown == 0
                        ? "the prefab has no blocks"
                        : "the prefab has no block the game knows (the first is '" + firstUnknown + "'). A block mod may be missing");
                }

                return Error(problems, unknown == 0
                    ? "its processing rules remove every block of the prefab"
                    : "its processing rules remove every block of the prefab that the game knows; it holds " + unknown
                        + " more that the game doesn't know (the first is '" + firstUnknown + "')");
            }

            if (unknown > 0)
            {
                Warning(problems, "the prefab holds " + unknown + (unknown == 1 ? " block" : " blocks") + " the game doesn't know (the first is '"
                    + firstUnknown + "'); they are left out. A block mod may be missing");
            }

            if (live)
            {
                foreach (GridMeasure grid in piece.Grids) piece.HasStatic |= grid.Static;
            }
            else if (!SetStatics(prefab, structure, removed, piece, problems))
                return null;

            if (!live)
            {
                piece.FileMain = OrientationPick.MainGrid(prefab);
                var components = GridLinks.Components(prefab, removed);
                if (piece.HasStatic) piece.Components = components;
                if (components != null)
                {
                    var surviving = new HashSet<int>();
                    for (int i = 0; i < components.Length; i++)
                        if (piece.Grids[i].Blocks > 0) surviving.Add(components[i]);
                    piece.FileGroups = surviving.Count;
                }
            }
            MatrixD rotation = found ?? Rotation(prefab, structure, piece, problems, live);
            // The frame turns against the blocks: they turn in it, and it stays level.
            if (structure.Pose != null)
                rotation = MatrixD.Transpose(PoseTurn(structure.Pose)) * rotation;
            SetBoxesAndFrame(prefab, structure, removed, piece, rotation, problems);
            return piece;
        }

        private static bool SetStatics(PrefabData prefab, StructureDef structure, IList<ICollection<int>> removed, PieceMeasure piece, List<PieceProblem> problems)
        {
            if (structure.ForceStatic)
            {
                int unheld = 0;
                foreach (GridMeasure grid in piece.Grids)
                {
                    if (grid.Parent == -1 && grid.Blocks > 0)
                        unheld++;
                }

                int root = GridLinks.Base(prefab, removed);
                if (root == -1)
                {
                    Error(problems, "ForceStatic: the prefab has " + unheld + " grids that no other grid holds"
                        + (removed == null ? "" : " once its processing rules are applied") + ", so it is not clear which one is the base. Make the base grid a station in the prefab itself");
                    return false;
                }

                if (!piece.Grids[root].Large)
                {
                    Error(problems, "ForceStatic: the prefab's base grid is a small grid, and a small grid can't be static");
                    return false;
                }

                piece.Grids[root].Static = true;
            }

            for (int g = 0; g < piece.Grids.Count; g++)
            {
                GridMeasure grid = piece.Grids[g];
                if (grid.Blocks == 0 || !grid.Static)
                    continue;

                if (!grid.Large)
                {
                    Error(problems, "grid " + (g + 1) + " of the prefab is a small grid that is set static, and a small grid can't be static");
                    return false;
                }

                piece.HasStatic = true;
            }

            return true;
        }

        /// <summary>
        /// How a pose turns the blocks in the level frame of their piece, with right +X, up +Y
        /// and forward -Z: from where they are as built to where they lie.
        /// </summary>
        public static MatrixD PoseTurn(PoseDef pose)
        {
            double sin, cos;
            SinCos(pose.Roll, out sin, out cos);
            // To the right side: up goes to the right.
            var roll = new MatrixD(cos, -sin, 0, sin, cos, 0, 0, 0, 1);
            SinCos(pose.Pitch, out sin, out cos);
            // Nose up: forward goes up, and up goes to the back.
            var pitch = new MatrixD(1, 0, 0, 0, cos, sin, 0, -sin, cos);
            SinCos(pose.Yaw, out sin, out cos);
            // Clockwise from above: forward goes to the right.
            var yaw = new MatrixD(cos, 0, sin, 0, 1, 0, -sin, 0, cos);
            // Added to nothing, a signed zero becomes a plain one.
            return roll * pitch * yaw + new MatrixD();
        }

        // A quarter turn is exact, so that the box of a piece laid on its side has no rounding in it.
        private static void SinCos(float degrees, out double sin, out double cos)
        {
            double quarters = degrees / 90.0;
            if (quarters == Math.Floor(quarters))
            {
                int quarter = (((int)quarters % 4) + 4) % 4;
                sin = quarter == 1 ? 1 : quarter == 3 ? -1 : 0;
                cos = quarter == 0 ? 1 : quarter == 2 ? -1 : 0;
                return;
            }

            double radians = degrees * Math.PI / 180;
            sin = Math.Sin(radians);
            cos = Math.Cos(radians);
        }

        // The piece's orientation in the prefab file's coordinates.
        private static MatrixD Rotation(PrefabData prefab, StructureDef structure, PieceMeasure piece, List<PieceProblem> problems, bool live)
        {
            if (structure.Up != null && structure.Forward != null)
            {
                // Written in the main grid's block axes. Where the two are not quite square,
                // up stays as written and forward gives way: up decides what the bottom is.
                piece.Source = OrientationSource.Override;
                piece.SourceGrid = OrientationPick.MainGrid(prefab);
                Vector3D up = structure.Up.Value;
                Vector3D right = Vector3D.Cross(structure.Forward.Value, up);
                return MatrixD.CreateWorld(Vector3D.Zero, Vector3D.Cross(up, right), up)
                    * OrientationPick.RotationOf(prefab.Grids[piece.SourceGrid]);
            }

            OrientationPick pick = OrientationPick.From(prefab);
            piece.Source = pick.Source;
            piece.SourceGrid = pick.Grid;
            if (pick.Block != -1)
            {
                BlockData block = prefab.Grids[pick.Grid].Blocks[pick.Block];
                piece.SourceBlock = block.Type + "/" + block.Subtype + (block.Name == null ? "" : " '" + block.Name + "'");
                piece.FacingRemoved = piece.Grids[pick.Grid].Removed.Contains(pick.Block);
            }

            // A copy of a spawned piece has lost the block that sets the facing. If the grid is
            // the same otherwise, its definition's prefab still knows it.
            PieceMeasure saved = live ? structure.Piece : null;
            if (saved != null && saved.FacingRemoved && !piece.FacingRemoved)
            {
                int main = OrientationPick.MainGrid(prefab);
                GridMeasure basis = saved.Grids[saved.FileMain];
                // A Yaw is in the saved facing already.
                if (piece.Grids[main].Matches(basis))
                    return MatrixD.Transpose(basis.ToPiece.GetOrientation()) * OrientationPick.RotationOf(prefab.Grids[main]);
            }

            if (pick.Ambiguous)
            {
                Warning(problems, live
                    ? "Several equally good controls face different ways. Using the first. Set Up and Forward on the structure to choose."
                    : "the prefab has several blocks that are equally good to take its orientation from, and they face different ways. The first is used ("
                    + piece.SourceBlock + "). Set Up and Forward on the structure to choose", FrameProblem.Controls);
            }

            // Up stays that of the block or grid the facing comes from.
            return structure.Yaw == null ? pick.Rotation
                : MatrixD.CreateWorld(Vector3D.Zero, (Vector3D)OrientationPick.YawForward(structure.Yaw.Value), Vector3D.Up) * pick.Rotation;
        }

        private static void SetBoxesAndFrame(PrefabData prefab, StructureDef structure, IList<ICollection<int>> removed, PieceMeasure piece, MatrixD rotation,
            List<PieceProblem> problems)
        {
            // First in the piece's orientation with the file's origin; the pivot comes out of the box.
            MatrixD toOriented = MatrixD.Transpose(rotation);
            BoundingBoxD measured = BoundingBoxD.CreateInvalid();
            BoundingBoxD pivotBounds = BoundingBoxD.CreateInvalid();
            var boxes = new BoundingBoxD[prefab.Grids.Count];
            for (int g = 0; g < prefab.Grids.Count; g++)
            {
                BoundingBoxD blocks = BlocksBox(prefab.Grids[g], removed == null ? null : removed[g], Placed(prefab.Grids[g]) * toOriented, ref pivotBounds);
                boxes[g] = blocks;
                measured.Include(blocks);
            }

            Vector3D pivot = BottomCentre(pivotBounds);
            piece.PivotShift = pivot - BottomCentre(measured);
            BoundingBoxD box = measured;
            if (structure.Footprint != null)
            {
                // Written from the default pivot; the pivot moves to its own bottom centre.
                box = new BoundingBoxD(pivot + structure.Footprint.Min, pivot + structure.Footprint.Max);
                pivot = BottomCentre(box);
            }

            if (structure.Pivot != null)
                pivot += structure.Pivot.Value;

            piece.MeasuredBox = (BoundingBox)new BoundingBoxD(measured.Min - pivot, measured.Max - pivot);
            piece.Box = (BoundingBox)new BoundingBoxD(box.Min - pivot, box.Max - pivot);

            if (structure.Pivot != null && piece.Box.Distance(Vector3.Zero) > PivotTolerance)
            {
                Warning(problems, "Pivot: the pivot lies outside the footprint box. Check the signs and axes of Pivot"
                    + (structure.Footprint == null ? "" : " and Footprint") + ": y is up and -z is forward", FrameProblem.Pivot);
            }

            MatrixD fromFile = toOriented;
            fromFile.Translation = -pivot;

            for (int g = 0; g < prefab.Grids.Count; g++)
            {
                GridMeasure grid = piece.Grids[g];
                grid.ToPiece = Placed(prefab.Grids[g]) * fromFile;
                if (grid.Blocks > 0)
                    grid.Box = (BoundingBox)new BoundingBoxD(boxes[g].Min - pivot, boxes[g].Max - pivot);
            }
        }

        // The box around a grid's blocks as the matrix places them; invalid when no block is
        // left. Every block's own corners are taken: the corners of the grid's box would
        // reach further than the blocks do wherever the grid is tilted.
        private static BoundingBoxD BlocksBox(GridData grid, ICollection<int> gone, MatrixD matrix, ref BoundingBoxD pivotBounds)
        {
            BoundingBoxD box = BoundingBoxD.CreateInvalid();
            var corners = new Vector3[8];
            for (int b = 0; b < grid.Blocks.Count; b++)
            {
                BlockData block = grid.Blocks[b];
                if (!block.Known || (gone != null && gone.Contains(b)))
                    continue;

                var cells = GridBoxes.OfBlock(grid, block);
                bool round = WheelCylinder.IncludePivot(block, grid.Large, cells, matrix, ref pivotBounds);
                cells.GetCorners(corners);
                foreach (Vector3 corner in corners)
                {
                    Vector3D point = Vector3D.Transform(corner, matrix);
                    box.Include(point);
                    if (!round) pivotBounds.Include(point);
                }
            }

            return box;
        }

        // Where a grid lies in the file, with the rotation the orientation is taken from: a
        // saved matrix that is no orientation counts as upright here too.
        private static MatrixD Placed(GridData grid)
        {
            MatrixD placed = OrientationPick.RotationOf(grid);
            placed.Translation = grid.Saved.Translation;
            return placed;
        }

        private static Vector3D BottomCentre(BoundingBoxD box)
        {
            return new Vector3D((box.Min.X + box.Max.X) / 2, box.Min.Y, (box.Min.Z + box.Max.Z) / 2);
        }

        private static PieceMeasure Error(List<PieceProblem> problems, string text)
        {
            problems.Add(new PieceProblem { IsError = true, Text = text });
            return null;
        }

        private static void Warning(List<PieceProblem> problems, string text, FrameProblem frame = FrameProblem.Other)
        {
            problems.Add(new PieceProblem { Text = text, Frame = frame });
        }
    }
}
