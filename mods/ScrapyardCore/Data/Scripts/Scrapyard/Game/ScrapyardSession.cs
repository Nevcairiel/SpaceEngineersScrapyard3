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
    [MySessionComponentDescriptor(MyUpdateOrder.NoUpdate)]
    public class ScrapyardSession : MySessionComponentBase
    {
        private const string LogPrefix = "Scrapyard: ";

        /// <summary>The content of all loaded mods. Null on a client and outside a session.</summary>
        public static ContentRegistry Content { get; private set; }

        /// <summary>Loads and unloads prefab files for everyone in the engine. Null on a client and outside a session.</summary>
        public static PrefabLoader Prefabs { get; private set; }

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

        protected override void UnloadData()
        {
            Content = null;
            Prefabs = null;
        }
    }
}
