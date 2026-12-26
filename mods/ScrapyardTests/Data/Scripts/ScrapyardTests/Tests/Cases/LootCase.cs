using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.Common.ObjectBuilders.Definitions;
using Sandbox.Game.Entities;
using Sandbox.Game;
using Sandbox.ModAPI;
using Scrapyard.Engine;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Loot;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Prefabs;
using Scrapyard.Game.Spawning;
using VRage;
using VRage.Game;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.ObjectBuilders;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// What the loot cases share: the example's hangar, where its inventories are and what the
    /// prefab gives them, the two sites, a grid of the case's own to place blocks on, the
    /// contents of an inventory as text to compare, and the sweep of the case's grids.
    /// </summary>
    internal static class LootCase
    {
        public const string Hangar = "(NPC-SY) Hangar #01";

        /// <summary>Gives only ice.</summary>
        public const string IceType = "(NPC-SY)O2H2-LootContainer";

        /// <summary>27 kinds of item.</summary>
        public const string CargoType = "(NPC-SY)CargoContainer-LootContainer";

        /// <summary>The hangar's inventories in its prefab's grid, which keeps its coordinates in the world.</summary>
        public static readonly Vector3I Freight2At = new Vector3I(-8, 1, 11);
        public static readonly Vector3I Freight3At = new Vector3I(-7, 1, 11);
        public static readonly Vector3I TurretAt = new Vector3I(-3, 1, 9);

        /// <summary>
        /// What the hangar's prefab gives those three, as <see cref="Contents"/> writes it: fixed
        /// items and amounts in the prefab file, no container type.
        /// </summary>
        public const string Freight2Prefab = "[AmmoMagazine/RapidFireAutomaticRifleGun_Mag_50rd 3; ConsumableItem/Medkit 1]";
        public const string Freight3Prefab = "[AmmoMagazine/RapidFireAutomaticRifleGun_Mag_50rd 3]";
        public const string TurretPrefab = "[AmmoMagazine/RapidFireAutomaticRifleGun_Mag_50rd 10]";

        /// <summary>The magazine that all three hold in the prefab.</summary>
        public const string Magazine = "RapidFireAutomaticRifleGun_Mag_50rd";

        /// <summary>One that the hangar's turret is made for: its constraint doesn't let the prefab's own through.</summary>
        public const string TurretMagazine = "AntiPersonnelTurret_Mag";

        public const int MostTicksToSpawn = 900;

        // The ground the case's hangar stands on: steeper and rougher than a building of the
        // example's may stand on, still flat enough that its floor is above the ground.
        private const float MaxSlope = 20;
        private const float MaxHeightVariation = 6;

        // The spots tried near a site, in a row, far enough apart that a hangar stands on each
        // by itself. The ground of the test world is rough: each case's site was picked so
        // that one of these takes the hangar.
        private const int Spots = 5;
        private const double Apart = 60;

        /// <summary>A line for the game log of what a case saw, for the notes.</summary>
        public static void Note(string name, string line)
        {
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: " + name + ": " + line);
        }

        /// <summary>As the session asks it.</summary>
        public static bool IsPlayer(long identity)
        {
            return MyAPIGateway.Players.TryGetSteamId(identity) != 0;
        }

        /// <summary>
        /// The hangar as a structure of the case's own, measured in the case as the engine
        /// measures content: no processing, and limits for the ground of its own. Nothing of
        /// the session's content is read or changed; a case may give it loot of its own.
        /// Null, and why, when the prefab cannot be read or measured.
        /// </summary>
        public static StructureDef HangarStructure(out string wrong)
        {
            return HangarStructure(new ProcessingRuleSet(), out wrong);
        }

        /// <summary>
        /// As the other, with the processing rules of the case's own, brought into the
        /// measure by the engine's own routines as content's are.
        /// </summary>
        public static StructureDef HangarStructure(ProcessingRuleSet processing, out string wrong)
        {
            return Structure("LootHangar", Hangar, processing, out wrong);
        }

        /// <summary>As <see cref="HangarStructure(ProcessingRuleSet, out string)"/>, for any prefab.</summary>
        public static StructureDef Structure(string id, string name, ProcessingRuleSet processing, out string wrong)
        {
            var structure = new StructureDef { Id = id, Mod = "ScrapyardTests", Prefab = name, MaxSlope = MaxSlope, MaxHeightVariation = MaxHeightVariation };
            var game = new GameData(ScrapyardSession.Prefabs);
            try
            {
                PrefabData prefab = game.ReadPrefab(name);
                if (prefab == null)
                {
                    wrong = "the game has no prefab '" + name + "'";
                    return null;
                }

                var problems = new List<PieceProblem>();
                structure.Piece = PieceMeasurer.Measure(prefab, structure, BlockRemoval.For(prefab, processing.RemoveBlocks), BlockRemoval.For(prefab, processing.ClearInventories), problems);
                if (structure.Piece == null)
                {
                    wrong = "the prefab '" + name + "' could not be measured: " + string.Join("; ", problems.ConvertAll(problem => problem.Text));
                    return null;
                }
            }
            finally
            {
                game.FreePrefab(name);
            }

            wrong = null;
            return structure;
        }

        /// <summary>
        /// The first spot near the site in that direction from the planet's centre that the
        /// structure stands on: the site's frame and the structure planned there as an anchor.
        /// Null, or why no spot took it.
        /// </summary>
        public static string Site(MyPlanet planet, PlanetTerrain terrain, Vector3D direction, StructureDef structure, out MapFrame frame, out PlannedPiece anchor)
        {
            frame = new MapFrame(terrain, planet.WorldMatrix.Translation + Vector3D.Normalize(direction) * planet.AverageRadius);
            anchor = null;
            var failures = new List<string>();
            for (int spots = 0; spots < Spots; spots++)
            {
                var spot = new Vector2D(Apart * spots, 0);
                Standing standing = PieceStand.At(terrain, frame, structure, spot, 0, false);
                if (standing.Failure != null)
                {
                    failures.Add(spot + ": " + standing.Failure);
                    continue;
                }

                anchor = new PlannedPiece
                {
                    Structure = structure,
                    Kind = PieceKind.Anchor,
                    World = standing.World,
                    Spot = spot,
                    Footprint = standing.Footprint,
                    Bottom = standing.Bottom,
                };
                return null;
            }

            return "no spot of " + Spots + " near the site takes '" + structure.Prefab + "': " + string.Join("; ", failures);
        }

        /// <summary>
        /// Spawns the hangar planned by <see cref="Site"/> alone through the case's runner and
        /// gives its record once its job is done and the tracker has asked its grids, or says
        /// what is wrong.
        /// </summary>
        public static IEnumerable<string> SpawnHangar(SpawnRunner runner, ClusterTable table, MapFrame frame, PlannedPiece piece, long founder,
            Func<int> tick, List<SpawnJob> jobs, Action<ClusterRecord> spawned)
        {
            var plan = new ClusterPlan { Site = frame.Origin, Centre = frame.Origin, Up = frame.Up, Radius = 10 };
            plan.Pieces.Add(piece);
            bool done = false;
            SpawnJob job = runner.Spawn(plan, founder, ended => done = true);
            jobs.Add(job);
            int start = tick();
            while (!done)
            {
                if (tick() - start > MostTicksToSpawn)
                {
                    yield return "the job of '" + piece.Structure.Prefab + "' has not ended after " + MostTicksToSpawn + " ticks: " + job.State + " (" + string.Join("; ", job.Failures) + ")";
                    yield break;
                }

                yield return null;
            }

            // The update after the job's end, in which the tracker has asked the grids.
            yield return null;
            ClusterRecord record = table.Cluster(job.Cluster);
            if (job.State != SpawnState.Done || record == null)
            {
                yield return "the job of '" + piece.Structure.Prefab + "' is " + job.State + " (" + string.Join("; ", job.Failures) + "), its record " + (record == null ? "is not there" : "is");
                yield break;
            }

            spawned(record);
        }

        /// <summary>The block of that type and subtype at that place on one of the record's grids that are in the world, or null.</summary>
        public static IMySlimBlock Find(ClusterRecord record, Vector3I min, string type, string subtype)
        {
            return Find(record, -1, min, type, subtype);
        }

        /// <summary>
        /// As the other, on the grids of one piece only, or of every piece with -1: two pieces
        /// of one structure in a cluster have their blocks at the same places.
        /// </summary>
        public static IMySlimBlock Find(ClusterRecord record, int piece, Vector3I min, string type, string subtype)
        {
            foreach (TrackedGrid tracked in record.Grids)
            {
                if (piece >= 0 && tracked.Piece != piece)
                    continue;
                var grid = MyAPIGateway.Entities.GetEntityById(tracked.EntityId) as IMyCubeGrid;
                if (grid == null || grid.MarkedForClose)
                    continue;
                IMySlimBlock slim = grid.GetCubeBlock(min);
                if (slim != null && slim.Min == min && TypeOf(slim) == type + "/" + subtype && slim.FatBlock != null)
                    return slim;
            }

            return null;
        }

        /// <summary>"CubeBlock/Freight2"</summary>
        public static string TypeOf(IMySlimBlock slim)
        {
            MyDefinitionId id = slim.BlockDefinition.Id;
            return BlockRemoval.TypeName(id.TypeId.ToString()) + "/" + id.SubtypeName;
        }

        /// <summary>The entry of the listing at that place, or null.</summary>
        public static LootBlock Entry(List<LootBlock> listing, Vector3I min)
        {
            foreach (LootBlock block in listing)
            {
                if (block.Min == min)
                    return block;
            }

            return null;
        }

        /// <summary>The block's first inventory as the game has it.</summary>
        public static MyInventory Inventory(IMySlimBlock slim, int index = 0)
        {
            return (MyInventory)slim.FatBlock.GetInventory(index);
        }

        // One item for each kind of inventory the cases use: what a constraint lets through of
        // these tells it from another.
        private static readonly MyDefinitionId[] Probes =
        {
            new MyDefinitionId(typeof(MyObjectBuilder_Ore), "Ice"),
            new MyDefinitionId(typeof(MyObjectBuilder_Ore), "Stone"),
            new MyDefinitionId(typeof(MyObjectBuilder_Ingot), "Iron"),
            new MyDefinitionId(typeof(MyObjectBuilder_Component), "SteelPlate"),
            new MyDefinitionId(typeof(MyObjectBuilder_AmmoMagazine), Magazine),
            new MyDefinitionId(typeof(MyObjectBuilder_AmmoMagazine), TurretMagazine),
        };

        /// <summary>
        /// The block's inventories as text to compare, whatever they hold: how many there are,
        /// and of each its limits, its flags and which of a few items its constraint lets through.
        /// </summary>
        public static string Limits(IMySlimBlock slim)
        {
            int count = slim.FatBlock.InventoryCount;
            var text = new StringBuilder();
            text.Append(count).Append(count == 1 ? " inventory" : " inventories");
            for (int i = 0; i < count; i++)
            {
                MyInventory inventory = Inventory(slim, i);
                text.Append(" [").Append(inventory.MaxVolume).Append(" m³, ").Append(inventory.MaxMass).Append(" kg, ")
                    .Append(inventory.MaxItemCount).Append(" items, ").Append(inventory.GetFlags()).Append(", takes");
                foreach (MyDefinitionId probe in Probes)
                {
                    if (inventory.CheckConstraint(probe))
                        text.Append(' ').Append(probe.SubtypeName);
                }

                text.Append(']');
            }

            return text.ToString();
        }

        /// <summary>
        /// A copy of what the inventory holds as text, one entry per item in its order: type,
        /// subtype and amount, and for a datapad its title and whole text, escaped so that the
        /// copy stays one comparable line.
        /// </summary>
        public static string Contents(MyInventory inventory)
        {
            return Contents(inventory.GetItems());
        }

        /// <summary>
        /// Whether the inventory holds what it held before, as <see cref="Contents"/> wrote it,
        /// and ice above 0 in one stack of its own besides; nothing else.
        /// </summary>
        public static bool WithIce(MyInventory inventory, string before)
        {
            var ice = new List<MyPhysicalInventoryItem>();
            var rest = new List<MyPhysicalInventoryItem>();
            foreach (MyPhysicalInventoryItem item in inventory.GetItems())
                (TypeOf(item) == "Ore/Ice" ? ice : rest).Add(item);
            return ice.Count == 1 && ice[0].Amount > 0 && Contents(rest) == before;
        }

        /// <summary>As the other, for some of an inventory's items, in the order given.</summary>
        public static string Contents(List<MyPhysicalInventoryItem> items)
        {
            var text = new StringBuilder();
            foreach (MyPhysicalInventoryItem item in items)
            {
                if (text.Length > 0)
                    text.Append("; ");
                text.Append(BlockRemoval.TypeName(item.Content.TypeId.ToString())).Append('/').Append(item.Content.SubtypeName).Append(' ').Append(item.Amount.ToString());
                var datapad = item.Content as MyObjectBuilder_Datapad;
                if (datapad != null)
                    text.Append(" '").Append(Escaped(datapad.Name)).Append("' '").Append(Escaped(datapad.Data)).Append('\'');
            }

            return "[" + text + "]";
        }

        /// <summary>"Ore/Ice"</summary>
        public static string TypeOf(MyPhysicalInventoryItem item)
        {
            return BlockRemoval.TypeName(item.Content.TypeId.ToString()) + "/" + item.Content.SubtypeName;
        }

        /// <summary>Whether the inventory holds ice above 0 and nothing else.</summary>
        public static bool IceAlone(MyInventory inventory)
        {
            List<MyPhysicalInventoryItem> items = inventory.GetItems();
            return items.Count == 1 && TypeOf(items[0]) == "Ore/Ice" && items[0].Amount > 0;
        }

        // Backslashes, quotes, semicolons and line ends written out, so that no text can look
        // like the copy's own separators.
        private static string Escaped(string text)
        {
            if (text == null)
                return "(null)";
            return text.Replace("\\", "\\\\").Replace("'", "\\'").Replace(";", "\\;").Replace("\r", "\\r").Replace("\n", "\\n");
        }

        /// <summary>A new item of the type and subtype.</summary>
        public static MyObjectBuilder_PhysicalObject Item(Type type, string subtype)
        {
            return (MyObjectBuilder_PhysicalObject)MyObjectBuilderSerializer.CreateNewObject(new MyDefinitionId(type, subtype));
        }

        /// <summary>
        /// A static large grid of the case's own, in the air: a slab of armour five blocks wide
        /// and deep at Y 0, and one armour block at (2,1,0) to carry a block at (2,2,0). Blocks
        /// are placed on it with <see cref="Place"/>.
        /// </summary>
        public static IMyCubeGrid MakeGrid(Vector3D at, Vector3D up, string name)
        {
            return Make(Slab(at, up, name));
        }

        /// <summary>The data of the grid <see cref="MakeGrid"/> makes, for a case to add blocks to before it is made with <see cref="Make"/>.</summary>
        public static MyObjectBuilder_CubeGrid Slab(Vector3D at, Vector3D up, string name)
        {
            Vector3D along = Vector3D.Normalize(Vector3D.Cross(up, Vector3D.Right));
            Vector3D forward = Vector3D.Normalize(Vector3D.Cross(up, along));
            var grid = new MyObjectBuilder_CubeGrid
            {
                GridSizeEnum = MyCubeSize.Large,
                IsStatic = true,
                CreatePhysics = true,
                PersistentFlags = MyPersistentEntityFlags2.InScene | MyPersistentEntityFlags2.CastShadows,
                PositionAndOrientation = new MyPositionAndOrientation(at, forward, up),
                DisplayName = name,
            };

            for (int x = 0; x < 5; x++)
            {
                for (int z = 0; z < 5; z++)
                    grid.CubeBlocks.Add(Block(typeof(MyObjectBuilder_CubeBlock), "LargeBlockArmorBlock", new Vector3I(x, 0, z)));
            }

            grid.CubeBlocks.Add(Block(typeof(MyObjectBuilder_CubeBlock), "LargeBlockArmorBlock", new Vector3I(2, 1, 0)));
            return grid;
        }

        /// <summary>Makes the grid from its data, with new entity ids, and adds it to the world.</summary>
        public static IMyCubeGrid Make(MyObjectBuilder_CubeGrid grid)
        {
            MyAPIGateway.Entities.RemapObjectBuilder(grid);
            var made = MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(grid) as IMyCubeGrid;
            if (made == null)
                throw new InvalidOperationException("the grid '" + grid.DisplayName + "' was not made");
            return made;
        }

        /// <summary>Places a block on the grid with <see cref="IMyCubeGrid.AddBlock"/>; build and integrity as given, 1 for a finished block.</summary>
        public static IMySlimBlock Place(IMyCubeGrid grid, Type type, string subtype, Vector3I min, float built = 1)
        {
            MyObjectBuilder_CubeBlock block = Block(type, subtype, min);
            block.BuildPercent = built;
            block.IntegrityPercent = built;
            IMySlimBlock slim = grid.AddBlock(block, false);
            if (slim == null)
                throw new InvalidOperationException("the block " + subtype + " could not be placed at " + min);
            return slim;
        }

        /// <summary>The data of a new block of the type and subtype at that place, facing as the grid does.</summary>
        public static MyObjectBuilder_CubeBlock Block(Type type, string subtype, Vector3I min)
        {
            var block = (MyObjectBuilder_CubeBlock)MyObjectBuilderSerializer.CreateNewObject(new MyDefinitionId(type, subtype));
            block.Min = min;
            block.BlockOrientation = new SerializableBlockOrientation(Base6Directions.Direction.Forward, Base6Directions.Direction.Up);
            return block;
        }

        /// <summary>The grids that were not in the world when the case began.</summary>
        public static List<IMyCubeGrid> Mine(HashSet<long> before)
        {
            var mine = new List<IMyCubeGrid>();
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities, entity => entity is IMyCubeGrid);
            foreach (IMyEntity entity in entities)
            {
                if (!before.Contains(entity.EntityId) && !entity.MarkedForClose)
                    mine.Add((IMyCubeGrid)entity);
            }

            return mine;
        }

        /// <summary>
        /// Closes every grid that was not in the world when the case began, each whatever a
        /// close before it threw. Returns how many there were.
        /// </summary>
        public static int Sweep(HashSet<long> before)
        {
            List<IMyCubeGrid> mine = Mine(before);
            Calls.Each(mine.Count, i => mine[i].Close());
            return mine.Count;
        }
    }
}
