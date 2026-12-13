using System.Collections.Generic;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Game;
using Scrapyard.Game.Prefabs;
using VRage.Game;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Proves the game calls the prefab measuring rests on: the example mods' prefabs and
    /// container types are known to the game, and a prefab's grids can be read, freed and
    /// read again. Then the same through the engine's own reader.
    /// </summary>
    public sealed class PrefabDataTest : IGameTest
    {
        private const string Hangar = "(NPC-SY) Hangar #01";

        // Every prefab the example mods name, with the number of its grids.
        private static readonly Dictionary<string, int> Grids = new Dictionary<string, int>
        {
            { Hangar, 1 },
            { "(NPC-SY) Wheelbarrow", 1 },
            { "(NPC-SY) Silo #01", 1 },
            { "(NPC-SY) Silo #02", 1 },
            { "(NPC-SY) Water Tower #01", 1 },
            { "(NPC-SY) Water Tower #02", 1 },
            { "(NPC-SY) Fence #01", 1 },
            { "(NPC-SY) Fence #02", 1 },
            { "(NPC-SY) Dumpster #01", 1 },
            { "(NPC-SY) Dumpster #02", 1 },
            { "(NPC-SY) Feed Trough", 1 },
            { "(NPC-SY) Farm Crush", 1 },
            { "(NPC-SY) Tower Crane #04", 4 },
            { "(NPC-SY) Excavator #01", 5 },
            { "(NPC-SY) KCLang Truck #03", 1 },
            { "(NPC-SY) Combine Harvester 01", 6 },
            { "(NPC-SY) Rail Bridge 1A", 18 },
            { "P24_Alien1", 1 },
        };

        private static readonly string[] ContainerTypes =
        {
            "(NPC-SY)CargoContainer-LootContainer",
            "(NPC-SY)Locker-LootContainer",
            "(NPC-SY)O2H2-LootContainer",
        };

        // The testing mod's container type with an empty <Items />.
        private const string WithoutItems = "ScrapyardTests-WithoutItems";

        public string Name
        {
            get { return "prefabs-readable"; }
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
            MyDefinitionManager definitions = MyDefinitionManager.Static;

            foreach (KeyValuePair<string, int> expected in Grids)
            {
                MyPrefabDefinition prefab = definitions.GetPrefabDefinition(expected.Key);
                if (prefab == null)
                    return "the game has no prefab '" + expected.Key + "'";

                MyObjectBuilder_CubeGrid[] grids = prefab.CubeGrids;
                int count = grids == null ? 0 : grids.Length;
                if (count != expected.Value)
                    return "prefab '" + expected.Key + "' has " + count + " grids, expected " + expected.Value;
            }

            if (definitions.GetPrefabDefinition("no such prefab") != null)
                return "a prefab was returned for a name that no prefab has";

            MyPrefabDefinition hangar = definitions.GetPrefabDefinition(Hangar);
            hangar.Unload();
            if (hangar.Initialized)
                return "the hangar is still marked as read after Unload";
            if (hangar.CubeGrids == null || hangar.CubeGrids.Length != 1 || !hangar.Initialized)
                return "the hangar could not be read again after Unload";

            string remote = CheckRemoteControl(hangar.CubeGrids[0]);
            if (remote != null)
                return remote;

            foreach (string container in ContainerTypes)
            {
                if (definitions.GetContainerTypeDefinition(container) == null)
                    return "the game has no container type '" + container + "'";
            }

            MyContainerTypeDefinition bare = definitions.GetContainerTypeDefinition(WithoutItems);
            if (bare == null || bare.Items == null || bare.Items.Length != 0)
                return "the testing mod's container type '" + WithoutItems + "' is " + (bare == null ? "not there" : bare.Items == null ? "there with null items" : "there with " + bare.Items.Length + " items")
                    + ", expected there with an empty list of items";

            if (definitions.GetContainerTypeDefinition("no-such-container") != null)
                return "a container type was returned for a name that none has";

            return CheckGameData();
        }

        private static string CheckGameData()
        {
            var game = new GameData(ScrapyardSession.Prefabs);

            if (game.ReadPrefab("no such prefab") != null)
                return "GameData read a prefab that doesn't exist";

            // Freed first, so that it is this reader that makes the game load it.
            MyPrefabDefinition craneDefinition = MyDefinitionManager.Static.GetPrefabDefinition("(NPC-SY) Tower Crane #04");
            craneDefinition.Unload();
            PrefabData crane = game.ReadPrefab("(NPC-SY) Tower Crane #04");
            int statics = 0, small = 0, links = 0, remotes = 0, cockpits = 0;
            for (int g = 0; g < crane.Grids.Count; g++)
            {
                GridData grid = crane.Grids[g];
                if (grid.Static)
                    statics++;
                if (!grid.Large)
                    small++;

                foreach (BlockData block in grid.Blocks)
                {
                    if (!block.Known)
                        return "the crane has a block the game doesn't know: " + block.Type + "/" + block.Subtype;
                    if (block.Role == BlockRole.RemoteControl)
                        remotes++;
                    if (block.Role == BlockRole.Cockpit)
                        cockpits++;
                    if (block.TopBlockId == null)
                        continue;

                    links++;
                    if (!IsOnAnotherGrid(crane, g, block.TopBlockId.Value))
                        return "the crane's " + block.Type + " on grid " + g + " holds a block that is on no other grid";
                }
            }

            string counted = "grids=" + crane.Grids.Count + " static=" + statics + " small=" + small + " links=" + links + " remotes=" + remotes + " cockpits=" + cockpits;
            if (counted != "grids=4 static=1 small=2 links=3 remotes=1 cockpits=1")
                return "the crane was read as " + counted;

            BlockData remote = Find(crane.Grids[0], BlockRole.RemoteControl);
            if (remote == null || !crane.Grids[0].Static || !remote.Functional || !remote.HasComputer)
                return "the crane's Remote Control is not a working block on its static grid";
            BlockData cockpit = Find(crane.Grids[1], BlockRole.Cockpit);
            if (cockpit == null || !cockpit.Functional || !cockpit.ShipControl)
                return "the crane's cockpit is not a working, controlling one on its second grid";

            // As the file has them.
            string remoteRead = Describe(remote);
            if (remoteRead != "RemoteControl/LargeBlockRemoteControl 'Remote Control' at [X:-1, Y:1, Z:1] size [X:1, Y:1, Z:1] Backward/Up main=False")
                return "the crane's Remote Control was read as " + remoteRead;
            string cockpitRead = Describe(cockpit);
            if (cockpitRead != "Cockpit/LargeBlockCockpitIndustrial '' at [X:-1, Y:1, Z:1] size [X:1, Y:1, Z:1] Left/Up main=False")
                return "the crane's cockpit was read as " + cockpitRead;

            // Already loaded by the checks above, so not this reader's to free.
            PrefabData outpost = game.ReadPrefab("P24_Alien1");
            if (outpost.Grids.Count != 1 || !outpost.Grids[0].Static || !outpost.Grids[0].Large || outpost.Grids[0].Blocks.Count != 100)
                return "the outpost was not read as one static large grid of 100 blocks";
            foreach (BlockData block in outpost.Grids[0].Blocks)
            {
                if (block.Role != BlockRole.None)
                    return "the outpost has a block with a role: " + block.Type;
                if (!block.Known)
                    return "the outpost has a block the game doesn't know: " + block.Type + "/" + block.Subtype;
            }

            // The outpost was saved tilted; an upright one would not test the frame.
            if (outpost.Grids[0].Saved.Up.Y > 0.99)
                return "the outpost's grid was read as upright";

            bool readBefore = craneDefinition.Initialized;
            game.FreePrefab("(NPC-SY) Tower Crane #04");
            if (!readBefore || craneDefinition.Initialized)
                return "FreePrefab did not unload the crane, which it had made the game load";

            game.FreePrefab("P24_Alien1");
            if (!MyDefinitionManager.Static.GetPrefabDefinition("P24_Alien1").Initialized)
                return "FreePrefab unloaded the outpost, which was loaded before it was read";

            if (!game.HasBlockType("CargoContainer", null) || !game.HasBlockType("CargoContainer", "LargeBlockSmallContainer")
                || !game.HasBlockType("MyObjectBuilder_RemoteControl", null) || !game.HasBlockType(null, "LargeBlockSmallContainer"))
                return "GameData doesn't know a block type the game has";
            if (game.HasBlockType("CargoContaner", null) || game.HasBlockType("CargoContainer", "Nope") || game.HasBlockType(null, "Nope"))
                return "GameData knows a block type the game doesn't have";

            ContainerTypeState with = game.ContainerType(ContainerTypes[0]);
            ContainerTypeState without = game.ContainerType(WithoutItems);
            ContainerTypeState missing = game.ContainerType("no-such-container");
            if (with != ContainerTypeState.WithItems || without != ContainerTypeState.WithoutItems || missing != ContainerTypeState.Missing)
                return "GameData says " + with + " for '" + ContainerTypes[0] + "', " + without + " for '" + WithoutItems + "' and " + missing + " for a name none has; expected WithItems, WithoutItems and Missing";

            return null;
        }

        private static string Describe(BlockData block)
        {
            return block.Type + "/" + block.Subtype + " '" + block.Name + "' at " + block.Min + " size " + block.Size
                + " " + block.Forward + "/" + block.Up + " main=" + block.Main;
        }

        private static BlockData Find(GridData grid, BlockRole role)
        {
            foreach (BlockData block in grid.Blocks)
            {
                if (block.Role == role)
                    return block;
            }

            return null;
        }

        private static bool IsOnAnotherGrid(PrefabData prefab, int grid, long entityId)
        {
            for (int g = 0; g < prefab.Grids.Count; g++)
            {
                if (g == grid)
                    continue;

                foreach (BlockData block in prefab.Grids[g].Blocks)
                {
                    if (block.EntityId == entityId)
                        return true;
                }
            }

            return false;
        }

        // The game's own test of "functional", on a block as a prefab holds it.
        private static string CheckRemoteControl(MyObjectBuilder_CubeGrid grid)
        {
            foreach (MyObjectBuilder_CubeBlock block in grid.CubeBlocks)
            {
                if (!(block is MyObjectBuilder_RemoteControl))
                    continue;

                MyCubeBlockDefinition definition;
                if (!MyDefinitionManager.Static.TryGetCubeBlockDefinition(block.GetId(), out definition))
                    return "the hangar's Remote Control has no block definition";
                if (!new MyComponentStack(definition, 1, 1).IsFunctional)
                    return "a fully built Remote Control is not functional";
                if (new MyComponentStack(definition, 0.01f, 0.01f).IsFunctional)
                    return "a Remote Control that is hardly built is functional";

                return null;
            }

            return "the hangar has no Remote Control";
        }
    }
}
