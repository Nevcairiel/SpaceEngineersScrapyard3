using System.Collections.Generic;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Definitions;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Prefabs;
using Scrapyard.Game.Spawning;
using Scrapyard.Game.Tracking;
using VRage.Game;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Proves what a piece is spawned from, without spawning: the builders made from a
    /// structure's prefab are its measured grids with the processing done and the prefab
    /// left as it was, and the placeholder prefabs take such builders and give them up again.
    /// </summary>
    public sealed class PlaceholdersTest : IGameTest
    {
        private static readonly string[] Prefabs =
        {
            "(NPC-SY) KCLang Truck #03", "(NPC-SY) Hangar #01", "(NPC-SY) Fence #01", "(NPC-SY) Rail Bridge 1A", "(NPC-SY) Combine Harvester 01",
        };

        public string Name
        {
            get { return "placeholders-hold"; }
        }

        public int TimeoutTicks
        {
            get { return 1; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            context.Message = Check();
            return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        // Returns what is wrong, or null.
        private static string Check()
        {
            PrefabLoader loader = ScrapyardSession.Prefabs;
            BuiltPiece last = null;
            foreach (string prefab in Prefabs)
            {
                StructureDef structure = Structure(prefab);
                if (structure == null)
                    return "no structure uses the prefab '" + prefab + "'";

                MyPrefabDefinition definition = MyDefinitionManager.Static.GetPrefabDefinition(prefab);
                MyObjectBuilder_CubeGrid[] grids = loader.Acquire(prefab);
                if (grids == null)
                    return "the prefab '" + prefab + "' has no grids";

                try
                {
                    BuiltPiece built = PieceBuilder.Build(structure, grids);
                    string wrong = CheckBuilt(structure, grids, built) ?? CheckStale(structure, grids) ?? CheckChanged(structure, grids);
                    if (wrong != null)
                        return prefab + ": " + wrong;

                    // The prefab's own definition is only read.
                    if (definition.CubeGrids != grids)
                        return prefab + ": its definition has other builders after the build";
                    last = built;
                }
                finally
                {
                    loader.Release(prefab);
                }
            }

            return CheckPool(last.Grids) ?? CheckNoPool(last.Grids);
        }

        private static StructureDef Structure(string prefab)
        {
            foreach (StructureDef structure in ScrapyardSession.Content.Structures.Values)
            {
                if (structure.Prefab == prefab)
                    return structure;
            }

            return null;
        }

        private static string CheckBuilt(StructureDef structure, MyObjectBuilder_CubeGrid[] grids, BuiltPiece built)
        {
            if (built.Failure != null)
                return "the build failed: " + built.Failure;

            PieceMeasure measure = structure.Piece;
            int original = built.PrefabIndex[built.Reference];
            if (Scrapyard.Engine.Authoring.LivePiece.SpawnReference(measure) != original ||
                built.ReferenceToPiece != measure.Grids[original].ToPiece)
                return "live selection disagrees with the builder's reference";
            int next = 0, reference = -1, most = 0;
            for (int g = 0; g < measure.Grids.Count; g++)
            {
                GridMeasure grid = measure.Grids[g];
                if (grids[g].CubeBlocks.Count != grid.BlocksInFile)
                    return "grid " + g + " of the prefab has " + grids[g].CubeBlocks.Count + " blocks after the build, " + grid.BlocksInFile + " were measured";
                if (grid.Blocks == 0)
                    continue;

                if (next >= built.Grids.Length)
                    return "the build has " + built.Grids.Length + " grids, fewer than the measure has with blocks left";

                MyObjectBuilder_CubeGrid made = built.Grids[next];
                int left = grid.BlocksInFile - grid.Removed.Count;
                bool holes = grid.Blocks < grid.BlocksInFile;
                if (made == grids[g])
                    return "grid " + g + " is the prefab's own builder, not a copy";
                if (made.CubeBlocks.Count != left)
                    return "grid " + g + " has " + made.CubeBlocks.Count + " blocks, expected " + left;
                if (made.IsStatic != grid.Static)
                    return "grid " + g + " is " + (made.IsStatic ? "" : "not ") + "static, against its measure";
                if (built.LostBlocks[next] != holes)
                    return "grid " + g + " is " + (built.LostBlocks[next] ? "" : "not ") + "marked as having lost blocks, with " + grid.Blocks + " of " + grid.BlocksInFile + " left";
                if (holes ? made.ConveyorLines != null : (made.ConveyorLines == null) != (grids[g].ConveyorLines == null))
                    return "grid " + g + " has the wrong conveyor lines for " + grid.Removed.Count + " removed blocks";
                if (made.Name != null || made.LocalCoordSys != 0)
                    return "grid " + g + " kept its entity name or its coordinate system";

                foreach (MyObjectBuilder_CubeBlock block in made.CubeBlocks)
                {
                    var terminal = block as MyObjectBuilder_TerminalBlock;
                    if (block is MyObjectBuilder_RemoteControl)
                        return "grid " + g + " still has a Remote Control";
                    if (terminal != null && terminal.CustomName == "DeleteThisBlock")
                        return "grid " + g + " still has a block named DeleteThisBlock";
                }

                if (left > most)
                {
                    most = left;
                    reference = next;
                    if (built.Reference == next && !built.ReferenceToPiece.EqualsFast(ref grid.ToPiece))
                        return "the reference grid's matrix is not that of grid " + g;
                }

                next++;
            }

            if (next != built.Grids.Length)
                return "the build has " + built.Grids.Length + " grids, the measure " + next + " with blocks left";
            if (built.Reference != reference)
                return "the reference grid is " + built.Reference + ", expected " + reference;
            return null;
        }

        // A prefab that is not the one that was measured.
        private static string CheckStale(StructureDef structure, MyObjectBuilder_CubeGrid[] grids)
        {
            GridMeasure first = structure.Piece.Grids[0];
            var changed = new PieceMeasure();
            changed.Grids.AddRange(structure.Piece.Grids);
            changed.Grids[0] = new GridMeasure
            {
                Static = first.Static,
                ToPiece = first.ToPiece,
                Blocks = first.Blocks,
                BlocksInFile = first.BlocksInFile + 1,
                Removed = first.Removed,
            };

            var stale = new StructureDef { Id = structure.Id, Mod = structure.Mod, Prefab = structure.Prefab, Piece = changed };
            BuiltPiece built = PieceBuilder.Build(stale, grids);
            string expected = "the prefab '" + structure.Prefab + "' is not as it was measured at load (grid 1 has " + first.BlocksInFile + " blocks, "
                + (first.BlocksInFile + 1) + " were measured). Restart the session";
            if (built.Failure != expected)
                return "a changed prefab gave '" + built.Failure + "', expected '" + expected + "'";
            if (built.Grids != null)
                return "a failed build has grids";
            return null;
        }

        // What the example prefabs don't have: a grid that processing empties, a grid made
        // static by its structure, and what a file can carry from the world it was saved in.
        private static string CheckChanged(StructureDef structure, MyObjectBuilder_CubeGrid[] grids)
        {
            PieceMeasure measure = structure.Piece;

            // The prefab as a careless save would leave it. Build must not need the loader's own array.
            var saved = new MyObjectBuilder_CubeGrid[grids.Length];
            for (int g = 0; g < grids.Length; g++)
            {
                var grid = (MyObjectBuilder_CubeGrid)grids[g].Clone();
                grid.LinearVelocity = new VRage.SerializableVector3(1, 2, 3);
                grid.AngularVelocity = new VRage.SerializableVector3(1, 2, 3);
                grid.IsUnsupportedStation = true;
                grid.IsNpcSpawnedGrid = true;
                grid.IsRespawnGrid = true;
                grid.Immune = true;
                grid.CreatePhysics = false;
                grid.DestructibleBlocks = false;
                grid.JumpDriveDirection = new VRageMath.Vector3D(1, 0, 0);
                grid.JumpRemainingTime = 5;
                foreach (MyObjectBuilder_CubeBlock block in grid.CubeBlocks)
                {
                    var cockpit = block as MyObjectBuilder_Cockpit;
                    if (cockpit != null)
                        cockpit.Pilot = new MyObjectBuilder_Character();
                    var gear = block as MyObjectBuilder_LandingGear;
                    if (gear != null)
                    {
                        gear.IsLocked = true;
                        gear.AttachedEntityId = 5;
                    }
                }

                saved[g] = grid;
            }

            // Every grid's static flag the other way round, and the last grid emptied if there are several.
            int emptied = measure.Grids.Count > 1 ? measure.Grids.Count - 1 : -1;
            var changed = new PieceMeasure();
            for (int g = 0; g < measure.Grids.Count; g++)
            {
                GridMeasure grid = measure.Grids[g];
                var copy = new GridMeasure { Static = !grid.Static, ToPiece = grid.ToPiece, Blocks = grid.Blocks, BlocksInFile = grid.BlocksInFile, Removed = grid.Removed };
                if (g == emptied)
                {
                    copy.Blocks = 0;
                    copy.Removed = new List<int>();
                    for (int b = 0; b < grid.BlocksInFile; b++)
                        copy.Removed.Add(b);
                }

                changed.Grids.Add(copy);
            }

            BuiltPiece built = PieceBuilder.Build(new StructureDef { Id = structure.Id, Mod = structure.Mod, Prefab = structure.Prefab, Piece = changed }, saved);
            if (built.Failure != null)
                return "the changed build failed: " + built.Failure;

            // The grids with blocks left, in order; with the last one gone the reference is counted anew.
            int original = built.PrefabIndex[built.Reference];
            if (Scrapyard.Engine.Authoring.LivePiece.SpawnReference(measure) != original ||
                built.ReferenceToPiece != measure.Grids[original].ToPiece)
                return "live selection disagrees with the builder's reference";
            int next = 0, reference = -1, most = 0;
            for (int g = 0; g < measure.Grids.Count; g++)
            {
                GridMeasure grid = measure.Grids[g];
                if (grid.Blocks == 0 || g == emptied)
                    continue;

                if (next >= built.Grids.Length)
                    return "the changed build has too few grids";
                MyObjectBuilder_CubeGrid made = built.Grids[next];
                if (made.IsStatic == grid.Static)
                    return "grid " + g + " did not take the static flag of its measure";
                if (made.IsUnsupportedStation || made.IsNpcSpawnedGrid || made.IsRespawnGrid || made.Immune || !made.CreatePhysics || !made.DestructibleBlocks)
                    return "grid " + g + " kept a flag of the world it was saved in";
                if (made.JumpDriveDirection != null || made.JumpRemainingTime != null)
                    return "grid " + g + " kept its jump";
                if ((VRageMath.Vector3)made.LinearVelocity != VRageMath.Vector3.Zero || (VRageMath.Vector3)made.AngularVelocity != VRageMath.Vector3.Zero)
                    return "grid " + g + " kept its velocity";

                foreach (MyObjectBuilder_CubeBlock block in made.CubeBlocks)
                {
                    var cockpit = block as MyObjectBuilder_Cockpit;
                    if (cockpit != null && cockpit.Pilot != null)
                        return "grid " + g + " kept a pilot";
                    var gear = block as MyObjectBuilder_LandingGear;
                    if (gear != null && (gear.IsLocked || gear.AttachedEntityId != null))
                        return "grid " + g + " kept a locked landing gear";
                }

                int left = made.CubeBlocks.Count;
                if (left > most)
                {
                    most = left;
                    reference = next;
                }

                next++;
            }

            if (next != built.Grids.Length)
                return "the changed build has " + built.Grids.Length + " grids, expected " + next + (emptied >= 0 ? " without the emptied one" : "");
            if (built.Reference != reference)
                return "the changed build's reference grid is " + built.Reference + ", expected " + reference;
            return null;
        }

        // Without a single placeholder a piece fails at once and says why; it would wait for ever.
        private static string CheckNoPool(MyObjectBuilder_CubeGrid[] grids)
        {
            var pool = new PlaceholderPool(i => "Scrapyard no such placeholder " + i);
            if (pool.Missing != PlaceholderPool.Count || pool.Free != 0)
                return "a pool without prefabs misses " + pool.Missing + " and has " + pool.Free + " free";
            if (pool.Take(grids) != null)
                return "a pool without prefabs gave a placeholder";

            var tracker = new ClusterTracker(new ClusterTable(), id => false);
            try
            {
                var factory = new PieceFactory(ScrapyardSession.Prefabs, pool, tracker);
                IPieceHandle piece = factory.Start(new PlannedPiece { Structure = Structure(Prefabs[0]), World = VRageMath.MatrixD.Identity }, 0, new PieceTag());
                if (piece.Progress != PieceProgress.Failed || piece.Failure != "the engine's placeholder prefabs are missing, so nothing can be spawned")
                    return "a piece without placeholders is " + piece.Progress + ": " + piece.Failure;
            }
            finally
            {
                tracker.Unload();
            }

            return null;
        }

        private static string CheckPool(MyObjectBuilder_CubeGrid[] grids)
        {
            var pool = new PlaceholderPool();
            if (pool.Missing != 0)
                return pool.Missing + " placeholder prefabs are missing";
            if (pool.Free != PlaceholderPool.Count)
                return "a new pool has " + pool.Free + " free placeholders";

            var names = new HashSet<string>();
            string first = null;
            for (int i = 0; i < PlaceholderPool.Count; i++)
            {
                string name = pool.Take(grids);
                if (name == null || !names.Add(name))
                    return "take " + i + " gave '" + name + "'";
                first = first ?? name;

                MyPrefabDefinition placeholder = MyDefinitionManager.Static.GetPrefabDefinition(name);
                if (placeholder == null || !placeholder.Initialized || placeholder.CubeGrids != grids)
                    return "the placeholder '" + name + "' does not hold the builders it was given";
            }

            if (pool.Free != 0 || pool.Take(grids) != null)
                return "a pool with every placeholder taken gave another";

            pool.Return(first);
            if (MyDefinitionManager.Static.GetPrefabDefinition(first).Initialized)
                return "a returned placeholder still holds builders";
            if (pool.Free != 1)
                return "after one return " + pool.Free + " placeholders are free";
            if (pool.Take(grids) != first)
                return "the returned placeholder was not given out again";

            foreach (string name in names)
                pool.Return(name);
            if (pool.Free != PlaceholderPool.Count)
                return "after every return " + pool.Free + " placeholders are free";

            for (int i = 0; i < PlaceholderPool.Count; i++)
            {
                if (MyDefinitionManager.Static.GetPrefabDefinition(PlaceholderPool.NameOf(i)).Initialized)
                    return "the placeholder '" + PlaceholderPool.NameOf(i) + "' still holds builders after every return";
            }

            // A placeholder that another pool of this world has filled is not given out.
            var other = new PlaceholderPool();
            string theirs = other.Take(grids);
            bool skipped = pool.Free == PlaceholderPool.Count - 1 && pool.Take(grids) != theirs;
            foreach (string name in names)
                pool.Return(name);
            other.Return(theirs);
            return skipped ? null : "a placeholder in use by another pool was given out";
        }
    }
}
