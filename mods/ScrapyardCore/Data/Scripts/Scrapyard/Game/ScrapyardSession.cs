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
using VRage.Game.ModAPI;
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

        /// <summary>Knows the clusters in the world and their grids. Null on a client, outside a session and before BeforeStart.</summary>
        public static ClusterTracker Tracking { get; private set; }

        /// <summary>Brings planned clusters into the world. Null on a client, outside a session and before BeforeStart.</summary>
        public static SpawnRunner Spawns { get; private set; }

        /// <summary>Runs the admins' chat commands. Null on a client, outside a session and before BeforeStart.</summary>
        public static CommandServer Commands { get; private set; }

        /// <summary>What an admin's command gets on a server where the engine could not start.</summary>
        public const string NotRunning = "the Scrapyard engine is not running in this session; the server's log says why";

        // The session is the server's.
        private bool _server;

        // Made in LoadData, given to the runner in BeforeStart.
        private PlaceholderPool _placeholders;

        // The saved table's text when it could not be read at load: each save of this session keeps it.
        private string _unread;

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

            _server = true;
            DateTime start = DateTime.UtcNow;
            Prefabs = new PrefabLoader();
            Content = ContentLoader.Load(new GameContentFiles(), new GameData(Prefabs));
            double seconds = (DateTime.UtcNow - start).TotalSeconds;
            foreach (ContentMessage message in Content.Log.Messages)
                MyLog.Default.WriteLineAndConsole(LogPrefix + message);
            MyLog.Default.WriteLineAndConsole(Content.Summary);
            MyLog.Default.WriteLineAndConsole(LogPrefix + "content loaded in " + seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s, " + Content.PrefabsRead + " prefabs read");

            _placeholders = new PlaceholderPool();
            if (_placeholders.Missing > 0)
            {
                MyLog.Default.WriteLineAndConsole(LogPrefix + "error: " + _placeholders.Missing + " of the engine's " + PlaceholderPool.Count
                    + " placeholder prefabs are missing (Data/Prefabs/ScrapyardPlaceholders.sbc of the core mod). "
                    + (_placeholders.Missing == PlaceholderPool.Count ? "Nothing can be spawned" : "Fewer pieces can be spawned at once"));
            }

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
                else if (_server)
                    NotStarted(data, sender);
                else if (fromServer && _client != null)
                    _client.Received(data);
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole(LogPrefix + "error: a command failed: " + e);
            }
        }

        // A command on a server whose engine could not start in BeforeStart: an admin is told
        // so in one line, with the ticket of the command, so that it is shown as its answer.
        // Whoever is no admin gets nothing, as nothing of their message is read.
        private void NotStarted(byte[] data, ulong sender)
        {
            if (!MyAPIGateway.Session.IsUserAdmin(sender))
                return;

            string ticket, text;
            if (!CommandWire.TryUnpack(data, out ticket, out text))
                ticket = null;
            Reply(sender, ticket, NotRunning);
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
            if (Content.Log.Messages.Count != before)
            {
                for (int i = before; i < Content.Log.Messages.Count; i++)
                    MyLog.Default.WriteLineAndConsole(LogPrefix + Content.Log.Messages[i]);

                // The summary written at load no longer holds.
                MyLog.Default.WriteLineAndConsole(Content.Summary);
            }

            // Not in LoadData either: the saved grids are in the world from here on, and the
            // table is matched to them (run, phase 7 task 1). Nothing uses the runner or the
            // commands before the first update.
            try
            {
                // As an object: GetVariable<string> says nothing of a value of another type.
                object saved;
                if (!MyAPIGateway.Utilities.GetVariable(ClusterTracker.Variable, out saved))
                    saved = null;
                string text = saved as string;
                if (saved != null && text == null)
                {
                    MyLog.Default.WriteLineAndConsole(LogPrefix + "error: the saved cluster table " + ClusterTracker.Variable + " is no text but a " + saved.GetType().Name
                        + ". The engine starts with no clusters");
                }

                Func<long, bool> isPlayer = id => MyAPIGateway.Players.TryGetSteamId(id) != 0;

                // Asked only of a grid that InWorld found.
                Func<long, bool> claimed = id => ClusterTracker.Claimed((IMyCubeGrid)MyAPIGateway.Entities.GetEntityById(id), isPlayer);
                ClusterTable table = ClusterTracker.Load(text, InWorld, claimed, line => MyLog.Default.WriteLineAndConsole(line), out _unread);
                Tracking = new ClusterTracker(table, isPlayer);
                Spawns = new SpawnRunner(new PieceFactory(Prefabs, _placeholders, Tracking), Tracking);
                Commands = new CommandServer(Content, new GameFactions(), Spawns, Tracking, MyAPIGateway.Session.IsUserAdmin);
            }
            catch (Exception e)
            {
                // Without a tracker nothing is saved over the world's table, which stays as it was.
                MyLog.Default.WriteLineAndConsole(LogPrefix + "error: the engine could not start; it spawns and tracks nothing in this session: " + e);
                if (Tracking != null)
                    Tracking.Unload();
                if (Spawns != null)
                    Spawns.Unload();
                Tracking = null;
                Spawns = null;
                Commands = null;
                _unread = null;
            }
        }

        // A saved grid is in the loaded world: a grid, and not on its way out.
        private static bool InWorld(long entityId)
        {
            var grid = MyAPIGateway.Entities.GetEntityById(entityId) as IMyCubeGrid;
            return grid != null && !grid.MarkedForClose;
        }

        /// <summary>
        /// Stores the cluster table in the world, and the text that could not be read at load
        /// if there was one. Every save calls it, on the update thread, after the game has
        /// taken the world's state; a variable set here is in that save. Nothing else of the
        /// engine is set in the world, and nothing at another time.
        /// </summary>
        public override void SaveData()
        {
            if (Tracking == null)
                return;

            // An exception out of here would fail the whole save. That save keeps the table
            // of the one before it.
            try
            {
                MyAPIGateway.Utilities.SetVariable(ClusterTracker.Variable, Tracking.Text());
                if (_unread != null)
                    MyAPIGateway.Utilities.SetVariable(ClusterTracker.UnreadVariable, _unread);
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole(LogPrefix + "error: saving the cluster table failed; this save holds the table of the one before it: " + e);
            }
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
            // The game keeps the world variables in one dictionary for the whole process, and
            // a new world, or a save without variables, starts with the one of the world
            // before (read, MyScriptManager.Init). Taken out here, the next world does not
            // get this world's table. On every machine: a client that joined a server got the
            // server's dictionary with the world (read, MyMultiplayerServerBase.OnWorldRequest,
            // MySession.GetCheckpoint), and a world it makes next would start with it. On a
            // client the removal changes its own dictionary and sends nothing (read,
            // MyAPIUtilities.RemoveVariable). Every save of this world has been written by
            // now: the session's unload waits for the game's tasks, and so for a save still
            // being written, and on a dedicated server set to save at a restart makes that
            // save, before the components unload (read, MySession.Unload).
            try
            {
                MyAPIGateway.Utilities.RemoveVariable(ClusterTracker.Variable);
                MyAPIGateway.Utilities.RemoveVariable(ClusterTracker.UnreadVariable);
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole(LogPrefix + "error: the cluster table could not be taken out of the world's variables: " + e);
            }

            _server = false;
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
            _placeholders = null;
            _unread = null;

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
