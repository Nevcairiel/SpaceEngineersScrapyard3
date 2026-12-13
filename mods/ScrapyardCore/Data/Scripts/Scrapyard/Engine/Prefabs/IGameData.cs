using System;

namespace Scrapyard.Engine.Prefabs
{
    /// <summary>What the engine asks the game about prefabs and definitions.</summary>
    public interface IGameData
    {
        /// <summary>
        /// Null when the game has no prefab of this name. A prefab without grids has an empty
        /// list. Throws <see cref="PrefabUnreadable"/> when the prefab's file can't be read.
        /// </summary>
        PrefabData ReadPrefab(string name);

        /// <summary>Lets the game drop what <see cref="ReadPrefab"/> made it load.</summary>
        void FreePrefab(string name);

        /// <summary>
        /// Whether the game has a container type of this name, and whether it holds items. A
        /// definition whose items are null counts as without items.
        /// </summary>
        ContainerTypeState ContainerType(string name);

        /// <summary>
        /// Whether the game has such a block. The type may be written with or without
        /// "MyObjectBuilder_". A null subtype means any block of the type, a null type any
        /// block with the subtype.
        /// </summary>
        bool HasBlockType(string type, string subtype);
    }

    /// <summary>What the game has under a container type's name.</summary>
    public enum ContainerTypeState
    {
        /// <summary>No container type of this name.</summary>
        Missing,
        /// <summary>A container type that holds no items, so it fills nothing.</summary>
        WithoutItems,
        WithItems,
    }

    public sealed class PrefabUnreadable : Exception
    {
        public PrefabUnreadable(string message)
            : base(message)
        {
        }
    }
}
