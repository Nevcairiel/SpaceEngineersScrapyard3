using System;
using System.Globalization;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Spawning;
using Scrapyard.Game.Content;
using Scrapyard.Game.Prefabs;
using Scrapyard.Game.Spawning;
using VRage.Game.Components;
using VRage.Utils;

namespace Scrapyard.Game
{
    /// <summary>The core mod's entry point in a game session.</summary>
    [MySessionComponentDescriptor(MyUpdateOrder.BeforeSimulation)]
    public class ScrapyardSession : MySessionComponentBase
    {
        private const string LogPrefix = "Scrapyard: ";

        /// <summary>The content of all loaded mods. Null on a client and outside a session.</summary>
        public static ContentRegistry Content { get; private set; }

        /// <summary>Loads and unloads prefab files for everyone in the engine. Null on a client and outside a session.</summary>
        public static PrefabLoader Prefabs { get; private set; }

        /// <summary>Brings planned clusters into the world. Null on a client and outside a session.</summary>
        public static SpawnRunner Spawns { get; private set; }

        public override void LoadData()
        {
            MyLog.Default.WriteLineAndConsole(LogPrefix + "core loaded");

            // Only the server decides what is spawned, so only it needs the content.
            if (!MyAPIGateway.Session.IsServer)
                return;

            DateTime start = DateTime.UtcNow;
            Prefabs = new PrefabLoader();
            Content = ContentLoader.Load(new GameContentFiles(), new GameData(Prefabs));
            double seconds = (DateTime.UtcNow - start).TotalSeconds;
            foreach (ContentMessage message in Content.Log.Messages)
                MyLog.Default.WriteLineAndConsole(LogPrefix + message);
            MyLog.Default.WriteLineAndConsole(Content.Summary);
            MyLog.Default.WriteLineAndConsole(LogPrefix + "content loaded in " + seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s, " + Content.PrefabsRead + " prefabs read");

            var placeholders = new PlaceholderPool();
            if (placeholders.Missing > 0)
            {
                MyLog.Default.WriteLineAndConsole(LogPrefix + "error: " + placeholders.Missing + " of the engine's " + PlaceholderPool.Count
                    + " placeholder prefabs are missing (Data/Prefabs/ScrapyardPlaceholders.sbc of the core mod). "
                    + (placeholders.Missing == PlaceholderPool.Count ? "Nothing can be spawned" : "Fewer pieces can be spawned at once"));
            }

            Spawns = new SpawnRunner(Prefabs, placeholders);
        }

        public override void BeforeStart()
        {
            if (Content == null)
                return;

            // Not in LoadData: the game creates the factions that mods define after it.
            int before = Content.Log.Messages.Count;
            OwnerCheck.Apply(Content, new GameFactions());
            if (Content.Log.Messages.Count == before)
                return;

            for (int i = before; i < Content.Log.Messages.Count; i++)
                MyLog.Default.WriteLineAndConsole(LogPrefix + Content.Log.Messages[i]);

            // The summary written at load no longer holds.
            MyLog.Default.WriteLineAndConsole(Content.Summary);
        }

        public override void UpdateBeforeSimulation()
        {
            if (Spawns != null)
                Spawns.Update();
        }

        protected override void UnloadData()
        {
            if (Spawns != null)
                Spawns.Unload();
            Spawns = null;
            Content = null;
            Prefabs = null;
        }
    }
}
