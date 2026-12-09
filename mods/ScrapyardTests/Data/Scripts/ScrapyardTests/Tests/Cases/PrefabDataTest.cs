using System.Collections.Generic;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using VRage.Game;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Proves the game calls the prefab measuring rests on: the example mods' prefabs and
    /// container types are known to the game, and a prefab's grids can be read, freed and
    /// read again.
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

            if (definitions.GetContainerTypeDefinition("no-such-container") != null)
                return "a container type was returned for a name that none has";

            return null;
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
