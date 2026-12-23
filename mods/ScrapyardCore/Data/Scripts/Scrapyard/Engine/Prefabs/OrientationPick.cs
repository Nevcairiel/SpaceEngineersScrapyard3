using System;
using System.Collections.Generic;
using VRageMath;

namespace Scrapyard.Engine.Prefabs
{
    /// <summary>Where a piece's up and forward come from.</summary>
    public enum OrientationSource
    {
        /// <summary>The structure's own Up and Forward.</summary>
        Override,

        /// <summary>A cockpit, a Remote Control or a flight block of the prefab.</summary>
        Block,

        /// <summary>The main grid's own axes: the prefab has no such block.</summary>
        MainGrid
    }

    /// <summary>
    /// Which block or grid of a prefab says which way it stands. The main grid is asked
    /// first; within the grids asked, the block is the one the game takes when it spawns a
    /// prefab "with its first cockpit towards a direction".
    /// </summary>
    public sealed class OrientationPick
    {
        /// <summary>Candidates whose directions are closer than this are taken as facing the same way.</summary>
        public const double SameWithinDegrees = 0.5;

        /// <summary>Never <see cref="OrientationSource.Override"/>.</summary>
        public OrientationSource Source;

        public int Grid;

        /// <summary>The block's index in its grid; -1 when the grid itself is the source.</summary>
        public int Block = -1;

        /// <summary>The orientation in the prefab file's coordinates, without a position.</summary>
        public MatrixD Rotation;

        /// <summary>Another block was as good a choice and faces another way.</summary>
        public bool Ambiguous;

        /// <summary>
        /// The static grid with the most blocks; in a prefab without a static grid, the grid
        /// with the most blocks. Blocks are counted as the file has them. On a tie the first
        /// grid; -1 for a prefab without grids.
        /// </summary>
        public static int MainGrid(PrefabData prefab)
        {
            int main = -1;
            for (int g = 0; g < prefab.Grids.Count; g++)
            {
                GridData grid = prefab.Grids[g];
                if (main == -1)
                {
                    main = g;
                    continue;
                }

                GridData best = prefab.Grids[main];
                if (grid.Static != best.Static ? grid.Static : grid.Blocks.Count > best.Blocks.Count)
                    main = g;
            }

            return main;
        }

        /// <summary>Null for a prefab without grids.</summary>
        public static OrientationPick From(PrefabData prefab)
        {
            int main = MainGrid(prefab);
            if (main == -1)
                return null;

            var all = new List<int>();
            for (int g = 0; g < prefab.Grids.Count; g++)
                all.Add(g);

            return AmongBlocksOf(prefab, new[] { main })
                ?? AmongBlocksOf(prefab, all)
                ?? new OrientationPick { Source = OrientationSource.MainGrid, Grid = main, Rotation = RotationOf(prefab.Grids[main]) };
        }

        /// <summary>
        /// Forward turned clockwise about up by an angle in degrees, in the axes it is turned
        /// in. Quarter turns are exact and have a plain zero instead of a signed one.
        /// </summary>
        public static Vector3 YawForward(float yaw)
        {
            double radians = yaw * Math.PI / 180;
            return Vector3.Normalize(new Vector3((float)Math.Round(Math.Sin(radians), 6) + 0f, 0,
                (float)-Math.Round(Math.Cos(radians), 6) + 0f));
        }

        /// <summary>
        /// The rotation a grid was saved with. A saved matrix that is no orientation (a broken
        /// file) is taken as upright.
        /// </summary>
        public static MatrixD RotationOf(GridData grid)
        {
            MatrixD rotation = MatrixD.CreateWorld(Vector3D.Zero, grid.Saved.Forward, grid.Saved.Up);
            return rotation.IsValid() && Math.Abs(rotation.Up.LengthSquared() - 1) < 1e-6 ? rotation : MatrixD.Identity;
        }

        private struct Candidate
        {
            public int Grid, Block;
            public BlockData Data;
        }

        // The game's rule over the blocks of the given grids, in file order; null when it finds no block.
        private static OrientationPick AmongBlocksOf(PrefabData prefab, IList<int> grids)
        {
            var cockpits = new List<Candidate>();
            var remotes = new List<Candidate>();
            Candidate? flight = null;

            foreach (int g in grids)
            {
                List<BlockData> blocks = prefab.Grids[g].Blocks;
                for (int b = 0; b < blocks.Count; b++)
                {
                    BlockData block = blocks[b];
                    if (!block.Known)
                        continue;

                    var candidate = new Candidate { Grid = g, Block = b, Data = block };
                    if (block.Role == BlockRole.Cockpit && block.Functional)
                        cockpits.Add(candidate);
                    else if (block.Role == BlockRole.RemoteControl)
                        remotes.Add(candidate);
                    else if (block.Role == BlockRole.FlightMovement && flight == null)
                        flight = candidate;
                }
            }

            // The main cockpit first, then those a grid can be steered from. A seat is only
            // taken when there is no Remote Control.
            Candidate? cockpit = Best(cockpits, c => (c.Data.Main ? 2 : 0) + (c.Data.ShipControl ? 1 : 0));
            if (cockpit != null && (cockpit.Value.Data.ShipControl || remotes.Count == 0))
                return Picked(prefab, cockpit.Value, cockpits, c => c.Data.Main == cockpit.Value.Data.Main && c.Data.ShipControl == cockpit.Value.Data.ShipControl);

            Candidate? remote = Best(remotes, c => c.Data.Main ? 1 : 0);
            if (remote != null)
                return Picked(prefab, remote.Value, remotes, c => c.Data.Main == remote.Value.Data.Main);

            return flight == null ? null : Picked(prefab, flight.Value, new List<Candidate>(), c => false);
        }

        // The first of those with the highest rank.
        private static Candidate? Best(List<Candidate> candidates, Func<Candidate, int> rank)
        {
            Candidate? best = null;
            foreach (Candidate candidate in candidates)
            {
                if (best == null || rank(candidate) > rank(best.Value))
                    best = candidate;
            }

            return best;
        }

        private static OrientationPick Picked(PrefabData prefab, Candidate winner, List<Candidate> sameKind, Func<Candidate, bool> asGood)
        {
            var pick = new OrientationPick
            {
                Source = OrientationSource.Block,
                Grid = winner.Grid,
                Block = winner.Block,
                Rotation = RotationOf(prefab.Grids[winner.Grid], winner.Data),
            };

            foreach (Candidate other in sameKind)
            {
                if ((other.Grid != winner.Grid || other.Block != winner.Block) && asGood(other)
                    && !SameWay(pick.Rotation, RotationOf(prefab.Grids[other.Grid], other.Data)))
                    pick.Ambiguous = true;
            }

            return pick;
        }

        // The block's own orientation on its grid, then the grid's in the file.
        private static MatrixD RotationOf(GridData grid, BlockData block)
        {
            // Up and forward along one axis is no orientation; such a block counts as not turned.
            MatrixD onGrid = Base6Directions.GetAxis(block.Forward) == Base6Directions.GetAxis(block.Up)
                ? MatrixD.Identity
                : MatrixD.CreateWorld(Vector3D.Zero, Base6Directions.GetVector(block.Forward), Base6Directions.GetVector(block.Up));
            return onGrid * RotationOf(grid);
        }

        private static bool SameWay(MatrixD a, MatrixD b)
        {
            double limit = Math.Cos(MathHelper.ToRadians(SameWithinDegrees));
            return Vector3D.Dot(a.Forward, b.Forward) >= limit && Vector3D.Dot(a.Up, b.Up) >= limit;
        }
    }
}
