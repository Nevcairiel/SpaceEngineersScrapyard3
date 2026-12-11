using System;
using System.Collections.Generic;
using Sandbox.Definitions;
using Scrapyard.Engine.Prefabs;
using VRage.Game;

namespace Scrapyard.Game.Prefabs
{
    /// <summary>
    /// The one place that makes the game load a prefab's file and lets it drop it again.
    /// A file stays loaded while anyone uses a prefab of it.
    /// </summary>
    public sealed class PrefabLoader
    {
        // One lock around load, count and unload, so a load and an unload never overlap.
        private readonly object _lock = new object();

        // How many uses each prefab file has. The game loads and unloads by file.
        private readonly Dictionary<string, int> _uses = new Dictionary<string, int>();

        // Files in use that the loader made the game load: none of their prefabs was loaded before. Only these are unloaded.
        private readonly HashSet<string> _loadedHere = new HashSet<string>();

        /// <summary>
        /// The prefab's grid builders, loaded if need be. Null: no such prefab, or it has no
        /// grids. Throws <see cref="PrefabUnreadable"/> when its file can't be read. Every
        /// call that returns grids is paired with one <see cref="Release"/>. Safe on any thread.
        /// </summary>
        public MyObjectBuilder_CubeGrid[] Acquire(string name)
        {
            MyPrefabDefinition prefab = name == null ? null : MyDefinitionManager.Static.GetPrefabDefinition(name);
            if (prefab == null)
                return null;

            lock (_lock)
            {
                string file = prefab.PrefabPath;
                if (file == null)
                {
                    // Filled from a file the game doesn't name here; it is never unloaded, so it needs no count.
                    MyObjectBuilder_CubeGrid[] unnamed = Read(prefab);
                    return unnamed == null || unnamed.Length == 0 ? null : unnamed;
                }

                int uses;
                _uses.TryGetValue(file, out uses);

                // Reading one prefab of a file loads every prefab of that file that has grids,
                // and gives each new builders. Not while one of them is in use.
                bool loads = !prefab.Initialized;
                if (loads && uses > 0)
                    throw new PrefabUnreadable("it is not loaded while another prefab of its file is in use: it has no grids, or someone else unloaded it");

                bool others = loads && IsLoaded(file);
                MyObjectBuilder_CubeGrid[] grids;
                try
                {
                    grids = Read(prefab);
                }
                catch (PrefabUnreadable)
                {
                    // The game may have filled some of the file's prefabs before it failed.
                    if (loads && !others)
                        Unload(file);
                    throw;
                }

                // Someone else's if any prefab of the file was loaded before.
                if (loads && !others)
                    _loadedHere.Add(file);

                if (grids == null || grids.Length == 0)
                {
                    // Nothing to release later, so what was loaded for this goes now.
                    if (uses == 0 && _loadedHere.Remove(file))
                        Unload(file);
                    return null;
                }

                _uses[file] = uses + 1;
                return grids;
            }
        }

        /// <summary>Ends one use. The file is unloaded with its last use, unless it was loaded before the first.</summary>
        public void Release(string name)
        {
            MyPrefabDefinition prefab = name == null ? null : MyDefinitionManager.Static.GetPrefabDefinition(name);
            if (prefab == null || prefab.PrefabPath == null)
                return;

            lock (_lock)
            {
                int uses;
                if (!_uses.TryGetValue(prefab.PrefabPath, out uses))
                    return;

                if (uses > 1)
                {
                    _uses[prefab.PrefabPath] = uses - 1;
                    return;
                }

                _uses.Remove(prefab.PrefabPath);
                if (_loadedHere.Remove(prefab.PrefabPath))
                    Unload(prefab.PrefabPath);
            }
        }

        private static MyObjectBuilder_CubeGrid[] Read(MyPrefabDefinition prefab)
        {
            try
            {
                // Returned as one reference: the property reads the field again on every call.
                return prefab.CubeGrids;
            }
            catch (Exception e)
            {
                throw new PrefabUnreadable(e.GetType().Name + ": " + e.Message);
            }
        }

        // Whether any prefab of the file is loaded.
        private static bool IsLoaded(string file)
        {
            foreach (MyPrefabDefinition other in MyDefinitionManager.Static.GetPrefabDefinitions().Values)
            {
                if (other.Initialized && other.PrefabPath == file)
                    return true;
            }

            return false;
        }

        // By file, as the game loads. When two mods ship a prefab of one name, the game fills
        // the one definition from whichever file is read; that one is not found here and
        // stays loaded.
        private static void Unload(string file)
        {
            foreach (MyPrefabDefinition other in MyDefinitionManager.Static.GetPrefabDefinitions().Values)
            {
                if (other.PrefabPath == file)
                    other.Unload();
            }
        }
    }
}
