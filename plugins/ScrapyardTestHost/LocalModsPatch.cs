using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NLog;
using Sandbox.Engine.Multiplayer;
using Sandbox.Engine.Networking;
using Torch.Managers.PatchManager;
using VRage.Game;

namespace ScrapyardTestHost
{
    /// <summary>
    /// Lets a dedicated server load local mods, which the game otherwise refuses
    /// ("Local mods are not allowed in multiplayer").
    /// </summary>
    [PatchShim]
    public static class LocalModsPatch
    {
        private static readonly Logger Log = LogManager.GetCurrentClassLogger();

        private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // Checks and downloads the world's mods; gives up on the first local mod.
        private static readonly MethodInfo Download =
            typeof(MyWorkshop).GetMethod("DownloadWorldModsBlockingInternal", Any)
            ?? throw new Exception("MyWorkshop.DownloadWorldModsBlockingInternal not found");

        // The mod list the server announces to players; adds up each mod's Workshop size,
        // which a local mod doesn't have.
        private static readonly MethodInfo AnnounceMods =
            typeof(MyDedicatedServerBase).GetProperty("Mods", Any)?.GetSetMethod(true)
            ?? throw new Exception("MyDedicatedServerBase.Mods setter not found");

        // Local mods taken out of the list for the duration of the download step, with the
        // places they came from. The step runs on one thread at a time.
        [ThreadStatic]
        private static List<KeyValuePair<int, MyObjectBuilder_Checkpoint.ModItem>> _hidden;

        public static void Patch(PatchContext ctx)
        {
            ctx.GetPattern(Download).Prefixes.Add(Method(nameof(DownloadPrefix)));
            ctx.GetPattern(Download).Suffixes.Add(Method(nameof(DownloadSuffix)));
            ctx.GetPattern(AnnounceMods).Prefixes.Add(Method(nameof(AnnounceModsPrefix)));
        }

        // Local mods (no Workshop id) are hidden from the download step and put back when it
        // is done. It has to be the same list: the step attaches each Workshop mod's
        // download data to the entries of the list it is given, and the game reads the mods'
        // folders from there afterwards.
        public static void DownloadPrefix(List<MyObjectBuilder_Checkpoint.ModItem> mods)
        {
            _hidden = null;
            if (mods == null)
                return;

            var hidden = new List<KeyValuePair<int, MyObjectBuilder_Checkpoint.ModItem>>();
            for (int i = 0; i < mods.Count; i++)
            {
                if (IsLocal(mods[i]))
                    hidden.Add(new KeyValuePair<int, MyObjectBuilder_Checkpoint.ModItem>(i, mods[i]));
            }

            if (hidden.Count == 0)
                return;

            mods.RemoveAll(IsLocal);
            _hidden = hidden;
            foreach (var entry in hidden)
                Log.Info("ScrapyardTestHost: letting local mod '" + entry.Value.Name + "' through");
        }

        // Puts the local mods back where they were, so the load order is unchanged.
        public static void DownloadSuffix(List<MyObjectBuilder_Checkpoint.ModItem> mods)
        {
            var hidden = _hidden;
            _hidden = null;
            if (hidden == null || mods == null)
                return;

            foreach (var entry in hidden)
                mods.Insert(Math.Min(entry.Key, mods.Count), entry.Value);
        }

        // Players joining would not be told about the local mods. That is fine here: nobody
        // joins a test run.
        public static void AnnounceModsPrefix(ref List<MyObjectBuilder_Checkpoint.ModItem> value)
        {
            if (value != null)
                value = WithoutLocal(value);
        }

        private static bool IsLocal(MyObjectBuilder_Checkpoint.ModItem mod)
        {
            return mod.PublishedFileId == 0;
        }

        private static List<MyObjectBuilder_Checkpoint.ModItem> WithoutLocal(List<MyObjectBuilder_Checkpoint.ModItem> mods)
        {
            return mods.Where(mod => !IsLocal(mod)).ToList();
        }

        private static MethodInfo Method(string name)
        {
            return typeof(LocalModsPatch).GetMethod(name, BindingFlags.Static | BindingFlags.Public)
                ?? throw new Exception("LocalModsPatch." + name + " not found");
        }
    }
}
