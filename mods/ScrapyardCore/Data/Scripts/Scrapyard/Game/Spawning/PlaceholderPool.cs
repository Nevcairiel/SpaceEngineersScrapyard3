using System;
using System.Globalization;
using Sandbox.Definitions;
using VRage.Game;

namespace Scrapyard.Game.Spawning
{
    /// <summary>
    /// The engine's placeholder prefabs. The game spawns a prefab by its name, so a piece's
    /// builders are put into a free placeholder and spawned under that name; a content
    /// prefab's own definition is never changed. Game thread only.
    /// </summary>
    public sealed class PlaceholderPool
    {
        /// <summary>How many placeholders the core mod ships, and so how many pieces can be in creation at once.</summary>
        public const int Count = 30;

        private readonly string[] _names = new string[Count];
        private readonly MyPrefabDefinition[] _placeholders = new MyPrefabDefinition[Count];
        private readonly bool[] _taken = new bool[Count];

        /// <summary>Finds the placeholder prefabs among the game's definitions.</summary>
        public PlaceholderPool()
            : this(NameOf)
        {
        }

        /// <summary>With placeholders of other names, by index. For the in-game tests.</summary>
        internal PlaceholderPool(Func<int, string> nameOf)
        {
            for (int i = 0; i < Count; i++)
            {
                _names[i] = nameOf(i);
                _placeholders[i] = MyDefinitionManager.Static.GetPrefabDefinition(_names[i]);
                if (_placeholders[i] == null)
                    Missing++;
            }
        }

        /// <summary>How many of the placeholders the game doesn't have. Above 0 the core mod's Data/Prefabs folder is incomplete.</summary>
        public int Missing { get; private set; }

        public int Free
        {
            get
            {
                int free = 0;
                for (int i = 0; i < Count; i++)
                {
                    if (IsFree(i))
                        free++;
                }

                return free;
            }
        }

        /// <summary>"Scrapyard Placeholder 01" for index 0, up to "Scrapyard Placeholder 30".</summary>
        public static string NameOf(int index)
        {
            return "Scrapyard Placeholder " + (index + 1).ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Puts the builders into a free placeholder and returns its name, or null when none
        /// is free. Every name returned is given back with <see cref="Return"/>.
        /// </summary>
        public string Take(MyObjectBuilder_CubeGrid[] grids)
        {
            // Without grids the game would not take the builders, and a spawn of the placeholder would fail on its worker.
            if (grids == null || grids.Length == 0)
                throw new ArgumentException("a placeholder needs grids");

            for (int i = 0; i < Count; i++)
            {
                if (!IsFree(i))
                    continue;

                // The definition keeps this very array; the game copies each grid when it spawns.
                _placeholders[i].InitLazy(new MyObjectBuilder_PrefabDefinition { CubeGrids = grids });
                _taken[i] = true;
                return _names[i];
            }

            return null;
        }

        // A placeholder that holds builders though this pool didn't fill it is in use by another pool in this world.
        private bool IsFree(int index)
        {
            return _placeholders[index] != null && !_taken[index] && !_placeholders[index].Initialized;
        }

        /// <summary>Makes the placeholder drop its builders and frees it for the next piece.</summary>
        public void Return(string name)
        {
            for (int i = 0; i < Count; i++)
            {
                if (!_taken[i] || _names[i] != name)
                    continue;

                // Free first: should the unload throw, a placeholder the game still holds as
                // filled is not free all the same (IsFree asks), and one it emptied is.
                // MyPrefabDefinition.Unload only clears fields (read), so it does not throw.
                _taken[i] = false;
                _placeholders[i].Unload();
                return;
            }
        }
    }
}
