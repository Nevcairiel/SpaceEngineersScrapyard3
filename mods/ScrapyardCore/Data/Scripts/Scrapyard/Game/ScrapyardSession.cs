using System;
using System.Globalization;
using Sandbox.ModAPI;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game.Commands;
using Scrapyard.Game.Content;
using Scrapyard.Game.Prefabs;
using Scrapyard.Game.Spawning;
using Scrapyard.Game.Tracking;
using VRage.Game;
using VRage.Game.Components;
using VRage.Utils;

namespace Scrapyard.Game
{
    /// <summary>The core mod's entry point in a game session.</summary>
    [MySessionComponentDescriptor(MyUpdateOrder.BeforeSimulation)]
    public class ScrapyardSession : MySessionComponentBase
    {
        private const string LogPrefix = "Scrapyard: ";

        // An exception caught in every update is logged again after this many updates.
        private const long RelogUpdates = 3600;

        // What an update's guard has logged: an exception that comes in every update is
        // logged when it changes, or once in RelogUpdates, with how often it came meanwhile.
        private sealed class Guard
        {
            private readonly string _what;
            private string _last;
            private long _loggedAt;
            private int _caught;

            public Guard(string what)
            {
                _what = what;
            }

            public void Caught(Exception e, long update)
            {
                _caught++;
                string text = e.GetType().Name + ": " + e.Message;
                if (text == _last && update - _loggedAt < RelogUpdates)
                    return;

                MyLog.Default.WriteLineAndConsole(LogPrefix + "error: " + _what + " failed" + (_caught > 1 ? " " + _caught + " times since: " : ": ") + e);
                _last = text;
                _loggedAt = update;
                _caught = 0;
            }
        }

        /// <summary>The content of all loaded mods. Null on a client and outside a session.</summary>
        public static ContentRegistry Content { get; private set; }

        /// <summary>Loads and unloads prefab files for everyone in the engine. Null on a client and outside a session.</summary>
        public static PrefabLoader Prefabs { get; private set; }

        /// <summary>Knows the clusters in the world and their grids. Null on a client and outside a session.</summary>
        public static ClusterTracker Tracking { get; private set; }

        /// <summary>Brings planned clusters into the world. Null on a client and outside a session.</summary>
        public static SpawnRunner Spawns { get; private set; }

        /// <summary>Runs the admins' chat commands. Null on a client and outside a session.</summary>
        public static CommandServer Commands { get; private set; }

        // Where a player types; null on a dedicated server.
        private CommandClient _client;
        private bool _listening;

        // Set at unload. Should the game keep the handler all the same, it must do nothing in the next session.
        private bool _unloaded;

        private long _updates;
        private readonly Guard _trackerGuard = new Guard("the tracker's update");
        private readonly Guard _spawnsGuard = new Guard("the spawns' update");

        public override void LoadData()
        {
            MyLog.Default.WriteLineAndConsole(LogPrefix + "core loaded");

            if (!MyAPIGateway.Utilities.IsDedicated)
                _client = new CommandClient();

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

            Tracking = new ClusterTracker(new ClusterTable(), id => MyAPIGateway.Players.TryGetSteamId(id) != 0);
            Spawns = new SpawnRunner(new PieceFactory(Prefabs, placeholders, Tracking), Tracking);
            Commands = new CommandServer(Content, new GameFactions(), Spawns, MyAPIGateway.Session.IsUserAdmin);

            MyObjectBuilder_SessionSettings settings = MyAPIGateway.Session.SessionSettings;
            foreach (string warning in GameSetup.Warnings(settings.TrashRemovalEnabled, settings.StationVoxelSupport, settings.ResetOwnership, settings.EnableSelectivePhysicsUpdates))
                MyLog.Default.WriteLineAndConsole(LogPrefix + "warning: " + warning);
        }

        // A command from a client on the server, or a line of the server's answer on a
        // client. A machine that is both gets only commands this way: its own answers are
        // shown without being sent.
        private void Received(ushort channel, byte[] data, ulong sender, bool fromServer)
        {
            if (_unloaded)
                return;

            try
            {
                if (Commands != null)
                    Commands.Receive(data, sender, (ticket, line) => Reply(sender, ticket, line));
                else if (fromServer && _client != null)
                    _client.Received(data);
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole(LogPrefix + "error: a command failed: " + e);
            }
        }

        // May be called ticks after the command, and after the one who gave it has left.
        private void Reply(ulong to, string ticket, string line)
        {
            if (_client != null && to == MyAPIGateway.Multiplayer.MyId)
                _client.Show(line);
            // Never to this machine itself: the game would hand the line to the handler above as a command.
            else if (to != 0 && to != MyAPIGateway.Multiplayer.MyId)
                MyAPIGateway.Multiplayer.SendMessageTo(CommandServer.Channel, CommandWire.Pack(ticket ?? CommandClient.NoTicket, line), to);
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
            // The game takes message handlers only on its update thread. An update is on it for certain.
            if (!_listening)
            {
                MyAPIGateway.Multiplayer.RegisterSecureMessageHandler(CommandServer.Channel, Received);
                _listening = true;
            }

            // The tracker first: the runner's jobs see the table of this tick. An exception
            // out of the session's update ends the server, so each is caught for itself, and
            // one that throws does not keep the other from its update.
            _updates++;
            try
            {
                if (Tracking != null)
                    Tracking.Update();
            }
            catch (Exception e)
            {
                _trackerGuard.Caught(e, _updates);
            }

            try
            {
                if (Spawns != null)
                    Spawns.Update();
            }
            catch (Exception e)
            {
                _spawnsGuard.Caught(e, _updates);
            }
        }

        protected override void UnloadData()
        {
            _unloaded = true;
            if (_client != null)
                _client.Unload();
            _client = null;
            Commands = null;

            // Before the runner, so that the grids its cancelled jobs close change no table.
            try
            {
                if (Tracking != null)
                    Tracking.Unload();
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole(LogPrefix + "error: the tracker could not be unloaded: " + e);
            }

            Tracking = null;
            try
            {
                if (Spawns != null)
                    Spawns.Unload();
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole(LogPrefix + "error: the spawns could not be unloaded: " + e);
            }

            Spawns = null;
            Content = null;
            Prefabs = null;

            // Last, and guarded: off the update thread the game throws, and the rest above must not be left undone for it.
            try
            {
                if (_listening)
                    MyAPIGateway.Multiplayer.UnregisterSecureMessageHandler(CommandServer.Channel, Received);
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole(LogPrefix + "error: the message handler could not be taken out: " + e);
            }

            _listening = false;
        }
    }
}
