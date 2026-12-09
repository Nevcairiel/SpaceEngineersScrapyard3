using System;
using System.Collections.Generic;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Scrapyard.Engine.Prefabs;
using VRage.Game;
using VRageMath;

namespace Scrapyard.Game.Prefabs
{
    /// <summary>Reads prefabs and definitions from the game's definition manager.</summary>
    public sealed class GameData : IGameData
    {
        private const string TypePrefix = "MyObjectBuilder_";

        // Prefab files that were not loaded before this object read a prefab of theirs.
        private readonly HashSet<string> _filesLoadedHere = new HashSet<string>();

        // The game's blocks as "Type", "/Subtype" and "Type/Subtype"; filled when first asked.
        private HashSet<string> _blockTypes;

        public PrefabData ReadPrefab(string name)
        {
            MyPrefabDefinition prefab = MyDefinitionManager.Static.GetPrefabDefinition(name);
            if (prefab == null)
                return null;

            try
            {
                // Reading one prefab of a file loads every prefab of that file.
                if (!prefab.Initialized && prefab.PrefabPath != null)
                    _filesLoadedHere.Add(prefab.PrefabPath);

                var data = new PrefabData { Name = name };
                MyObjectBuilder_CubeGrid[] grids = prefab.CubeGrids;
                if (grids == null)
                    return data;

                foreach (MyObjectBuilder_CubeGrid grid in grids)
                    data.Grids.Add(Grid(grid));
                return data;
            }
            catch (Exception e)
            {
                throw new PrefabUnreadable(e.Message);
            }
        }

        public void FreePrefab(string name)
        {
            MyPrefabDefinition prefab = MyDefinitionManager.Static.GetPrefabDefinition(name);
            if (prefab == null || prefab.PrefabPath == null || !_filesLoadedHere.Remove(prefab.PrefabPath))
                return;

            foreach (MyPrefabDefinition other in MyDefinitionManager.Static.GetPrefabDefinitions().Values)
            {
                if (other.Initialized && other.PrefabPath == prefab.PrefabPath)
                    other.Unload();
            }
        }

        public bool HasContainerType(string name)
        {
            return MyDefinitionManager.Static.GetContainerTypeDefinition(name) != null;
        }

        public bool HasBlockType(string type, string subtype)
        {
            if (_blockTypes == null)
            {
                _blockTypes = new HashSet<string>();
                foreach (MyDefinitionBase definition in MyDefinitionManager.Static.GetAllDefinitions())
                {
                    if (!(definition is MyCubeBlockDefinition))
                        continue;

                    string blockType = TypeName(definition.Id.TypeId.ToString());
                    string blockSubtype = definition.Id.SubtypeName ?? "";
                    _blockTypes.Add(blockType);
                    _blockTypes.Add("/" + blockSubtype);
                    _blockTypes.Add(blockType + "/" + blockSubtype);
                }
            }

            return _blockTypes.Contains((type == null ? "" : TypeName(type)) + (subtype == null ? "" : "/" + subtype));
        }

        private static string TypeName(string type)
        {
            return type.StartsWith(TypePrefix, StringComparison.Ordinal) ? type.Substring(TypePrefix.Length) : type;
        }

        private static GridData Grid(MyObjectBuilder_CubeGrid grid)
        {
            var data = new GridData
            {
                Large = grid.GridSizeEnum == MyCubeSize.Large,
                Static = grid.IsStatic,
                Saved = grid.PositionAndOrientation.HasValue ? grid.PositionAndOrientation.Value.GetMatrix() : MatrixD.Identity,
            };

            foreach (MyObjectBuilder_CubeBlock block in grid.CubeBlocks)
                data.Blocks.Add(Block(block, grid.GridSizeEnum));
            return data;
        }

        private static BlockData Block(MyObjectBuilder_CubeBlock block, MyCubeSize gridSize)
        {
            var data = new BlockData
            {
                Type = TypeName(block.TypeId.ToString()),
                Subtype = block.SubtypeName ?? "",
                Min = block.Min,
                Forward = block.BlockOrientation.Forward,
                Up = block.BlockOrientation.Up,
                EntityId = block.EntityId,
            };

            var terminal = block as MyObjectBuilder_TerminalBlock;
            if (terminal != null)
                data.Name = terminal.CustomName;

            var remote = block as MyObjectBuilder_RemoteControl;
            if (remote != null)
            {
                data.Role = BlockRole.RemoteControl;
                data.Main = remote.IsMainRemoteControl;
            }
            else if (block is MyObjectBuilder_Cockpit)
            {
                data.Role = BlockRole.Cockpit;
                data.Main = ((MyObjectBuilder_Cockpit)block).IsMainCockpit;
            }
            else if (block is MyObjectBuilder_FlightMovementBlock)
            {
                data.Role = BlockRole.FlightMovement;
            }

            var holder = block as MyObjectBuilder_MechanicalConnectionBlock;
            if (holder != null)
            {
                var motor = block as MyObjectBuilder_MotorBase;
                long? top = holder.TopBlockId ?? (motor == null ? null : motor.RotorEntityId);
                data.TopBlockId = top == 0 ? null : top;
            }

            MyCubeBlockDefinition definition;
            if (!MyDefinitionManager.Static.TryGetCubeBlockDefinition(block.GetId(), out definition) || definition.CubeSize != gridSize)
            {
                data.Known = false;
                data.Functional = false;
                return data;
            }

            data.Size = definition.Size;
            data.HasComputer = definition.ContainsComputer();
            data.Functional = new MyComponentStack(definition, block.IntegrityPercent, block.BuildPercent).IsFunctional;

            var controller = definition as MyShipControllerDefinition;
            data.ShipControl = controller != null && controller.EnableShipControl;
            return data;
        }
    }
}
