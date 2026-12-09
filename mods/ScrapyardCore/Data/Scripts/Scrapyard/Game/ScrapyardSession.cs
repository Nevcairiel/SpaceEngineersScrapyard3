using Sandbox.ModAPI;
using Scrapyard.Engine.Content;
using Scrapyard.Game.Content;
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

        public override void LoadData()
        {
            MyLog.Default.WriteLineAndConsole(LogPrefix + "core loaded");

            // Only the server decides what is spawned, so only it needs the content.
            if (!MyAPIGateway.Session.IsServer)
                return;

            Content = ContentLoader.Load(new GameContentFiles());
            foreach (ContentMessage message in Content.Log.Messages)
                MyLog.Default.WriteLineAndConsole(LogPrefix + message);
            MyLog.Default.WriteLineAndConsole(Content.Summary);
        }

        protected override void UnloadData()
        {
            Content = null;
        }
    }
}
