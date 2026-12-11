using System.Collections.Generic;
using Sandbox.Common.ObjectBuilders;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage;
using VRage.Game;
using VRageMath;

namespace Scrapyard.Game.Spawning
{
    /// <summary>What a piece is spawned from: copies of its prefab's grids with the structure's processing done.</summary>
    public sealed class BuiltPiece
    {
        /// <summary>One for each grid of the prefab that has a block left, in the prefab's order.</summary>
        public MyObjectBuilder_CubeGrid[] Grids;

        /// <summary>For each of <see cref="Grids"/>: it spawns with fewer blocks than its prefab has, removed by processing or not known to the game.</summary>
        public bool[] LostBlocks;

        /// <summary>For each of <see cref="Grids"/>: its index in the prefab.</summary>
        public int[] PrefabIndex;

        /// <summary>The grid the game places the others by: the first of <see cref="Grids"/> with the most blocks.</summary>
        public int Reference;

        /// <summary>From that grid's own coordinates to the piece frame.</summary>
        public MatrixD ReferenceToPiece;

        /// <summary>Why nothing was built; null when it was.</summary>
        public string Failure;
    }

    /// <summary>Makes a piece's grid builders from its prefab.</summary>
    public static class PieceBuilder
    {
        /// <summary>
        /// Pure data work, safe on a worker. The given grids are the prefab's own, from
        /// <see cref="Prefabs.PrefabLoader.Acquire"/>, and are not changed. The result is the
        /// same for every spawn of the structure: it has no position, no owner and no new ids.
        /// </summary>
        public static BuiltPiece Build(StructureDef structure, MyObjectBuilder_CubeGrid[] grids)
        {
            // Blocks are removed by their place in the file, so the file must be the one that was measured.
            PieceMeasure measure = structure.Piece;
            if (grids.Length != measure.Grids.Count)
                return Stale(structure, "it has " + grids.Length + " grids, " + measure.Grids.Count + " were measured");

            for (int g = 0; g < grids.Length; g++)
            {
                if (grids[g].CubeBlocks.Count != measure.Grids[g].BlocksInFile)
                    return Stale(structure, "grid " + (g + 1) + " has " + grids[g].CubeBlocks.Count + " blocks, " + measure.Grids[g].BlocksInFile + " were measured");
            }

            var built = new List<MyObjectBuilder_CubeGrid>();
            var lost = new List<bool>();
            var index = new List<int>();
            var piece = new BuiltPiece();
            int most = 0;
            for (int g = 0; g < grids.Length; g++)
            {
                // A grid with no block left is not spawned; the game places the others without it.
                GridMeasure grid = measure.Grids[g];
                if (grid.Blocks == 0)
                    continue;

                var copy = (MyObjectBuilder_CubeGrid)grids[g].Clone();
                for (int r = grid.Removed.Count - 1; r >= 0; r--)
                    copy.CubeBlocks.RemoveAt(grid.Removed[r]);

                // Blocks the game doesn't know stay in the builder and are dropped by the game.
                bool holes = grid.Blocks < grid.BlocksInFile;

                // The lines name blocks that may be gone; the game makes them anew.
                if (holes)
                    copy.ConveyorLines = null;

                Reset(copy, grid);

                if (copy.CubeBlocks.Count > most)
                {
                    most = copy.CubeBlocks.Count;
                    piece.Reference = built.Count;
                    piece.ReferenceToPiece = grid.ToPiece;
                }

                built.Add(copy);
                lost.Add(holes);
                index.Add(g);
            }

            piece.Grids = built.ToArray();
            piece.LostBlocks = lost.ToArray();
            piece.PrefabIndex = index.ToArray();
            return piece;
        }

        private static BuiltPiece Stale(StructureDef structure, string what)
        {
            return new BuiltPiece { Failure = "the prefab '" + structure.Prefab + "' is not as it was measured at load (" + what + "). Restart the session" };
        }

        // What a prefab's file may carry from the world it was saved in.
        private static void Reset(MyObjectBuilder_CubeGrid grid, GridMeasure measure)
        {
            grid.IsStatic = measure.Static;
            grid.IsUnsupportedStation = false;
            grid.LinearVelocity = new SerializableVector3();
            grid.AngularVelocity = new SerializableVector3();

            // Saved in a jump countdown, the grid would jump when it appears.
            grid.JumpDriveDirection = null;
            grid.JumpRemainingTime = null;

            // An entity name must be the only one of its kind in the world.
            grid.Name = null;

            // With an NPC builder the flag starts the game's timer that removes the NPC's blocks.
            grid.IsNpcSpawnedGrid = false;
            grid.IsRespawnGrid = false;
            grid.LocalCoordSys = 0;
            grid.Immune = false;
            grid.CreatePhysics = true;
            grid.DestructibleBlocks = true;

            foreach (MyObjectBuilder_CubeBlock block in grid.CubeBlocks)
            {
                var cockpit = block as MyObjectBuilder_Cockpit;
                if (cockpit != null)
                    cockpit.Pilot = null;

                // The game gives ids anew but not this one: what the gear held is not there.
                var gear = block as MyObjectBuilder_LandingGear;
                if (gear != null)
                {
                    gear.IsLocked = false;
                    gear.LockMode = LandingGearMode.Unlocked;
                    gear.AttachedEntityId = null;
                    gear.MasterToSlave = null;
                    gear.GearPivotPosition = null;
                    gear.OtherPivot = null;
                }
            }
        }
    }
}
