using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.UnitTests.Prefabs
{
    /// <summary>The game's prefabs and definitions, as a test says they are.</summary>
    public sealed class FakeGameData : IGameData
    {
        private const string TypePrefix = "MyObjectBuilder_";

        private readonly Dictionary<string, PrefabData> _prefabs = new Dictionary<string, PrefabData>();
        private readonly HashSet<string> _unreadable = new HashSet<string>();
        private readonly HashSet<string> _failing = new HashSet<string>();
        private readonly HashSet<string> _containers = new HashSet<string>();
        private readonly HashSet<string> _emptyContainers = new HashSet<string>();
        private readonly HashSet<string> _blocks = new HashSet<string>();

        /// <summary>
        /// For tests that are not about prefabs: every prefab name gives one dynamic large
        /// grid, and every container type and block type exists.
        /// </summary>
        public bool AnyPrefab;

        /// <summary>Every container type and block type exists, whatever the prefabs are.</summary>
        public bool AnyDefinition;

        /// <summary>Blocks that the prefab of <see cref="AnyPrefab"/> holds next to its armour block, as "Type/Subtype".</summary>
        public readonly List<string> AnyPrefabBlocks = new List<string>();

        /// <summary>The names asked for, in order.</summary>
        public readonly List<string> Read = new List<string>();
        public readonly List<string> Freed = new List<string>();

        /// <summary>
        /// A fake with <see cref="AnyPrefab"/>, whose prefab holds every block type the
        /// content's loot rules name, so that those rules find their blocks.
        /// </summary>
        public static FakeGameData For(params string[] contentXml)
        {
            var game = new FakeGameData { AnyPrefab = true };
            foreach (string xml in contentXml)
            {
                foreach (Match block in Regex.Matches(xml ?? "", "<Block\\b[^>]*>"))
                {
                    Match type = Regex.Match(block.Value, "\\bType=\"([^\"]*)\"");
                    Match subtype = Regex.Match(block.Value, "\\bSubtype=\"([^\"]*)\"");
                    string entry = TypeName(type.Groups[1].Value) + "/" + subtype.Groups[1].Value;
                    if (type.Success && !game.AnyPrefabBlocks.Contains(entry))
                        game.AnyPrefabBlocks.Add(entry);
                }
            }

            return game;
        }

        public FakeGameData With(PrefabData prefab)
        {
            _prefabs[prefab.Name] = prefab;
            return this;
        }

        /// <summary>A prefab the game knows, but whose file can't be read.</summary>
        public FakeGameData WithUnreadable(string name)
        {
            _unreadable.Add(name);
            return this;
        }

        /// <summary>A prefab that makes the adapter fail in a way it is not meant to.</summary>
        public FakeGameData WithFailing(string name)
        {
            _failing.Add(name);
            return this;
        }

        /// <summary>A container type that holds items.</summary>
        public FakeGameData WithContainer(string name)
        {
            _containers.Add(name);
            return this;
        }

        /// <summary>A container type the game has without items, also with <see cref="AnyPrefab"/> or <see cref="AnyDefinition"/>.</summary>
        public FakeGameData WithEmptyContainer(string name)
        {
            _emptyContainers.Add(name);
            return this;
        }

        public FakeGameData WithBlock(string type, string subtype)
        {
            type = TypeName(type);
            _blocks.Add(type);
            _blocks.Add("/" + subtype);
            _blocks.Add(type + "/" + subtype);
            return this;
        }

        public PrefabData ReadPrefab(string name)
        {
            Read.Add(name);
            if (_unreadable.Contains(name))
                throw new PrefabUnreadable("the file is broken.");
            if (_failing.Contains(name))
                throw new InvalidOperationException("boom");

            PrefabData prefab;
            if (_prefabs.TryGetValue(name, out prefab))
                return prefab;
            return AnyPrefab ? Any(name) : null;
        }

        public void FreePrefab(string name)
        {
            Freed.Add(name);
        }

        public ContainerTypeState ContainerType(string name)
        {
            if (_emptyContainers.Contains(name))
                return ContainerTypeState.WithoutItems;
            return AnyPrefab || AnyDefinition || _containers.Contains(name) ? ContainerTypeState.WithItems : ContainerTypeState.Missing;
        }

        public bool HasBlockType(string type, string subtype)
        {
            return AnyPrefab || AnyDefinition || _blocks.Contains((type == null ? "" : TypeName(type)) + (subtype == null ? "" : "/" + subtype));
        }

        private PrefabData Any(string name)
        {
            var grid = new GridData { Large = true };
            grid.Blocks.Add(new BlockData { Type = "CubeBlock", Subtype = "LargeBlockArmorBlock", EntityId = 1 });
            for (int i = 0; i < AnyPrefabBlocks.Count; i++)
            {
                string[] parts = AnyPrefabBlocks[i].Split('/');
                grid.Blocks.Add(new BlockData { Type = parts[0], Subtype = parts[1], Min = new Vector3I(i + 1, 0, 0), EntityId = i + 2 });
            }

            var prefab = new PrefabData { Name = name };
            prefab.Grids.Add(grid);
            return prefab;
        }

        private static string TypeName(string type)
        {
            return type.StartsWith(TypePrefix, StringComparison.Ordinal) ? type.Substring(TypePrefix.Length) : type;
        }
    }
}
