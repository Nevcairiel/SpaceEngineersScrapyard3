using System;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.UnitTests.Prefabs
{
    /// <summary>
    /// Builds a prefab for a test. Grids stand upright at the origin unless said otherwise;
    /// every block is known, one cell large and functional.
    /// </summary>
    public sealed class PrefabBuilder
    {
        private readonly PrefabData _prefab;
        private GridData _grid;
        private long _nextId = 1000;

        public PrefabBuilder(string name)
        {
            _prefab = new PrefabData { Name = name };
        }

        public PrefabBuilder Grid(bool large = true, bool isStatic = false, MatrixD? saved = null)
        {
            _grid = new GridData { Large = large, Static = isStatic, Saved = saved ?? MatrixD.Identity };
            _prefab.Grids.Add(_grid);
            return this;
        }

        /// <summary>A block on the grid added last. <paramref name="set"/> changes anything else about it.</summary>
        public PrefabBuilder Block(string type, string subtype, int x, int y, int z, Action<BlockData> set = null)
        {
            var block = new BlockData { Type = type, Subtype = subtype, Min = new Vector3I(x, y, z), EntityId = _nextId++ };
            if (set != null)
                set(block);
            _grid.Blocks.Add(block);
            return this;
        }

        /// <summary>A block without an id of its own, as most blocks of a real file are.</summary>
        public PrefabBuilder Armor(int x, int y, int z)
        {
            return Block("CubeBlock", _grid.Large ? "LargeBlockArmorBlock" : "SmallBlockArmorBlock", x, y, z, b => b.EntityId = 0);
        }

        public PrefabBuilder Remote(int x, int y, int z, Action<BlockData> set = null)
        {
            return Block("RemoteControl", _grid.Large ? "LargeBlockRemoteControl" : "SmallBlockRemoteControl", x, y, z, b =>
            {
                b.Role = BlockRole.RemoteControl;
                b.HasComputer = true;
                if (set != null)
                    set(b);
            });
        }

        /// <summary>A cockpit a grid can be steered from; a seat is one with <c>ShipControl</c> set to false.</summary>
        public PrefabBuilder Cockpit(int x, int y, int z, Action<BlockData> set = null)
        {
            return Block("Cockpit", _grid.Large ? "LargeBlockCockpit" : "SmallBlockCockpit", x, y, z, b =>
            {
                b.Role = BlockRole.Cockpit;
                b.ShipControl = true;
                b.HasComputer = true;
                if (set != null)
                    set(b);
            });
        }

        /// <summary>A rotor base on one grid and its top on another, with ids that match.</summary>
        public PrefabBuilder Link(int fromGrid, int toGrid, Vector3I fromCell = default(Vector3I), Vector3I toCell = default(Vector3I))
        {
            long top = _nextId++;
            _prefab.Grids[fromGrid].Blocks.Add(new BlockData
            {
                Type = "MotorStator", Subtype = "LargeStator", Min = fromCell, EntityId = _nextId++, TopBlockId = top, HasComputer = true,
            });
            _prefab.Grids[toGrid].Blocks.Add(new BlockData { Type = "MotorRotor", Subtype = "LargeRotor", Min = toCell, EntityId = top });
            return this;
        }

        public PrefabData Build()
        {
            return _prefab;
        }
    }
}
