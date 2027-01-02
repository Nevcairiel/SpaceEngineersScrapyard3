using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.ModAPI;
using Scrapyard.Engine;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Loot;
using Scrapyard.Engine.Signals;
using Scrapyard.Engine.Settings;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game.Authoring;
using Scrapyard.Game.Commands;
using Scrapyard.Game.Content;
using Scrapyard.Game.Directing;
using Scrapyard.Game.Loot;
using Scrapyard.Game.Prefabs;
using Scrapyard.Game.Signals;
using Scrapyard.Game.Settings;
using Scrapyard.Game.Spawning;
using Scrapyard.Game.Tracking;
using VRage.Game;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using VRage.Utils;

namespace Scrapyard.Game
{
    /// <summary>The core mod's entry point in a game session.</summary>
    [MySessionComponentDescriptor(MyUpdateOrder.BeforeSimulation | MyUpdateOrder.AfterSimulation)]
    public sealed partial class ScrapyardSession : MySessionComponentBase
    {
        private const string LogPrefix = "Scrapyard: ";

        /// <summary>The content of all loaded mods. Null on a client and outside a session.</summary>
        public static ContentRegistry Content { get; private set; }

        /// <summary>Loads and unloads prefab files for everyone in the engine. Null on a client and outside a session.</summary>
        public static PrefabLoader Prefabs { get; private set; }

        /// <summary>Knows the clusters in the world and their grids. Null on a client, outside a session and before BeforeStart.</summary>
        public static ClusterTracker Tracking { get; private set; }

        /// <summary>Brings planned clusters into the world. Null on a client, outside a session and before BeforeStart.</summary>
        public static SpawnRunner Spawns { get; private set; }

        /// <summary>Fills the containers of the clusters the runner spawned. Null as <see cref="Spawns"/> is.</summary>
        public static LootQueue Loot { get; private set; }

        /// <summary>Runs the admins' chat commands. Null on a client, outside a session and before BeforeStart.</summary>
        public static CommandServer Commands { get; private set; }

        /// <summary>
        /// Places clusters near the players. Null as <see cref="Spawns"/> is, and also when the
        /// saved table could not be read or the director could not start.
        /// </summary>
        public static Director Director { get; private set; }

        /// <summary>What an admin's command gets on a server where the engine could not start.</summary>
        public const string NotRunning = "the Scrapyard engine is not running in this session; the server's log says why";

        // The session is the server's.
        private bool _server;

        // Made in LoadData, given to the runner in BeforeStart.
        private PlaceholderPool _placeholders;

        // The saved table's text when it could not be read at load: each save of this session keeps it.
        private string _unread;

        // The director's players and planets; given back at unload.
        private GameDirectorWorld _world;

        private SignalScan _signals;
        // Made with the settings.
        private SaveAsWatch _saveAs;
        internal SettingsService SettingsService { get; private set; }
        internal SettingsFile Settings => SettingsService?.File;
        internal GridsCheck GridClearance { get; private set; }
        private WorldSettings World => SettingsService.Active;
        private SignalLink _link;
        private SignalHud _hud;
        private bool _scanLogged;

        // The playerless game case checks the installed handlers through the actual session.
        internal bool CommandsListening { get { return _listening; } }
        internal bool SignalsListening { get { return _link != null && _link.Listening; } }
        internal bool HasSignalClient { get { return _hud != null || (_link != null && _link.Client != null); } }
        internal bool SignalsEnabled => _link.Server.Enabled;
        internal long SignalRejections { get { return _link.Server.Rejected; } }
        internal long SignalReplies { get { return _link.Replies; } }
        internal int SignalRegistrations { get { return _link.Server.Registrations; } }
        internal int LocalRefusals { get; private set; }

        // Where a player types; null on a dedicated server.
        private CommandClient _client;
        private AuthoringTool _tool;
        private ToolHud _toolHud;
        private ToolControls _controls;
        private readonly Guard _toolGuard = new Guard("authoring tool");
        private bool _listening;

        // Set at unload. Should the game keep the handler all the same, it must do nothing in the next session.
        private bool _unloaded;

        private long _updates;
        private readonly Guard _trackerGuard = new Guard("the tracker's update");
        private readonly Guard _spawnsGuard = new Guard("the spawns' update");
        private readonly Guard _directorGuard = new Guard("the director's update");
        private readonly Guard _lootGuard = new Guard("the loot's update");
        private readonly Guard _signalGuard = new Guard("the signal discovery scan");
        private readonly Guard _linkGuard = new Guard("signal registration and delivery");
        private readonly Guard _receiveGuard = new Guard("receiving signals");
        private readonly Guard _alertGuard = new Guard("command alert");
        private readonly Guard _drawGuard = new Guard("drawing signals");
        private readonly Guard _listenGuard = new Guard("registering the command handler");

        // Made once, not in every update.
        private readonly Action<Exception> _trackerCaught;
        private readonly Action<Exception> _directorCaught;
        private readonly Action<Exception> _spawnsCaught;
        private readonly Action<Exception> _lootCaught;
        private readonly Action<Exception> _measureClientCaught, _measureServerCaught;

        // The director's update, while there is a director.
        private Func<int, int> _directorUpdate;

        public ScrapyardSession()
        {
            foreach (var guard in new[] { _trackerGuard, _spawnsGuard, _directorGuard, _lootGuard, _signalGuard,
                _linkGuard, _receiveGuard, _drawGuard, _listenGuard, _reportsGuard, _selectionGuard, _previewGuard, _alertGuard, _toolGuard })
                guard.Write = Important;
            _trackerCaught = e => _trackerGuard.Caught(e, _updates);
            _directorCaught = e => _directorGuard.Caught(e, _updates);
            _spawnsCaught = e => _spawnsGuard.Caught(e, _updates);
            _lootCaught = e => _lootGuard.Caught(e, _updates);
            _measureClientCaught = e =>
            {
                _controls?.Hide();
                _toolGuard.Caught(e, _updates);
            };
            _measureServerCaught = e => _selectionGuard.Caught(e, _updates);
            _revocation = new AuthoringRevocation(id => MyAPIGateway.Session.IsUserAdmin(id),
                id => _lootServer?.Revoke(id), id => _groundServer?.Revoke(id),
                id => _measureServer?.Revoke(id), _measureServerCaught);
        }

        public override void LoadData()
        {
            // The game marks a component loaded only after its LoadData returns, and unloads
            // only one that is (read, MySession.LoadComponent, UnloadDataConditional). What
            // was made before a throw would stay for the process: a chat handler, an open log
            // and the statics. Taken down here as at the session's end.
            try
            {
                Important(LogPrefix + "core loaded");

                if (!MyAPIGateway.Utilities.IsDedicated)
                {
                    _client = new CommandClient(() => _updates);
                    _tool = new AuthoringTool();
                    _toolHud = new ToolHud();
                }

                // Only the server decides what is spawned, so only it needs the content.
                if (!MyAPIGateway.Session.IsServer)
                {
                    StartReports();
                    StartSignals(null);
                    return;
                }

                _server = true;
                OpenLog();
                StartReports();
                SettingsService = new SettingsService(
                    GameSettingsFile.Load(line => Important(LogPrefix + line)),
                    () => Director == null ? (bool?)null : Director.Enabled, enabled => Director.Enabled = enabled,
                    () => _link?.Server?.Enabled, enabled => _link.Server.SetEnabled(enabled));
                _saveAs = new SaveAsWatch(MyAPIGateway.Session.CurrentPath);
                _log.Debug = World.Debug;
                SettingsService.LogStatus = () => _log.Problem == null ? "" : ". " + _log.Problem;
                SettingsService.DebugChanged = enabled => _log.Debug = enabled;
                string action = Settings.Created ? "created" : Settings.Bytes == null ? "failed to load" : "read";
                Important(LogPrefix + "settings: " + action + " " + SettingsResolution.FileName
                    + ", world overrides=" + Settings.Overrides + (Settings.ExceptionType == null ? "" : " (" + Settings.ExceptionType + ")"));
                foreach (ContentMessage message in Settings.Resolution.Log.Messages)
                    Important(LogPrefix + "settings: " + message);

                DateTime start = DateTime.UtcNow;
                Prefabs = new PrefabLoader();
                Content = ContentLoader.Load(new GameContentFiles(), new GameData(Prefabs), World.StaticBurial);
                double seconds = (DateTime.UtcNow - start).TotalSeconds;
                foreach (ContentMessage message in Content.Log.Messages)
                    Important(LogPrefix + message);
                Important(Content.Summary);
                Important(LogPrefix + "content loaded in " + seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s, " + Content.PrefabsRead + " prefabs read");

                _placeholders = new PlaceholderPool();
                if (_placeholders.Missing > 0)
                {
                    _startup.Error("Scrapyard", null, "Prefabs", null, "Missing placeholder prefabs. Check the core mod.");
                    Important(LogPrefix + "error: " + _placeholders.Missing + " of the engine's " + PlaceholderPool.Count
                        + " placeholder prefabs are missing (Data/Prefabs/ScrapyardPlaceholders.sbc of the core mod). "
                        + (_placeholders.Missing == PlaceholderPool.Count ? "Nothing can be spawned" : "Fewer grids can be spawned at once"));
                }

                MyObjectBuilder_SessionSettings settings = MyAPIGateway.Session.SessionSettings;
                foreach (string warning in GameSetup.Warnings(settings.TrashRemovalEnabled, settings.StationVoxelSupport, settings.ResetOwnership, settings.EnableSelectivePhysicsUpdates))
                {
                    _startup.Warning("Scrapyard", null, "Game settings", null, warning);
                    Important(LogPrefix + "warning: " + warning);
                }
            }
            catch (Exception e)
            {
                Important(LogPrefix + "error: loading failed: " + e);

                // The load's own exception is the one that leaves: a teardown that throws
                // too is written to the game's log, which the closed world log may no longer be.
                try
                {
                    UnloadData();
                }
                catch (Exception unload)
                {
                    try { MyLog.Default.WriteLineAndConsole(LogPrefix + "error: unloading after the failed load failed: " + unload); }
                    catch (Exception) { }
                }

                throw;
            }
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
                Important(LogPrefix + "error: a command failed: " + e);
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
            Reply(sender, ticket, CommandWire.Error(NotRunning));
        }

        // May be called ticks after the command, and after the one who gave it has left.
        private void Reply(ulong to, string ticket, string line)
        {
            if (to == 0 && ticket == null && line == CommandServer.AdminsOnly)
                LocalRefusals++;
            if (_client != null && to == MyAPIGateway.Multiplayer.MyId)
                _client.Accept(ticket ?? CommandClient.NoTicket, line);
            // Never to this machine itself: the game would hand the line to the handler above as a command.
            else if (to != 0 && to != MyAPIGateway.Multiplayer.MyId)
                MyAPIGateway.Multiplayer.SendMessageTo(CommandServer.Channel, CommandWire.Pack(ticket ?? CommandClient.NoTicket, line), to);
        }

        public override void BeforeStart()
        {
            if (Content == null)
                return;

            bool tableRead = false;
            try
            {
                // Not in LoadData: the game creates the factions that mods define after it.
                int before = Content.Log.Messages.Count;
                OwnerCheck.Apply(Content, new GameFactions());
                if (Content.Log.Messages.Count != before)
                {
                    for (int i = before; i < Content.Log.Messages.Count; i++)
                        Important(LogPrefix + Content.Log.Messages[i]);

                    // The summary written at load no longer holds.
                    Important(Content.Summary);
                }

                // Not in LoadData either: the saved grids are in the world from here on, and the
                // table is matched to them (run). Nothing uses the runner or the
                // commands before the first update.

                // As an object: GetVariable<string> says nothing of a value of another type.
                object saved;
                if (!MyAPIGateway.Utilities.GetVariable(SavedTable.Variable, out saved))
                    saved = null;
                string text = SavedTable.TextOf(saved, line => Important(line), out tableRead);

                Func<long, bool> isPlayer = id => MyAPIGateway.Players.TryGetSteamId(id) != 0;

                // Asked only of a grid that InWorld found.
                Func<long, bool> claimed = id => ClusterTracker.Claimed((IMyCubeGrid)MyAPIGateway.Entities.GetEntityById(id), isPlayer);
                ClusterTable table = SavedTable.Load(text, InWorld, claimed, line => Important(line), out _unread);
                Tracking = new ClusterTracker(table, isPlayer, World.EndedClusterMemoryTicks, World.OwnSplitFrames);
                Tracking.Write = Important;
                if (!tableRead || _unread != null) _startup.Error("Scrapyard", null, "Tracking", null, "Cannot read the saved cluster table. Check the server log.");
                StartSignals(table);

                // The loot of every cluster the runner spawns; nothing of it is saved.
                Action<string> log = Service;
                Loot = new LootQueue(Content, Tracking.Table, new GameLootWorld(isPlayer, log), World.Loot, log, World.OwnSplitFrames);
                var factory = new PieceFactory(Prefabs, _placeholders, Tracking);
                Spawns = new SpawnRunner(factory, factory, Tracking, Service, Loot, World);

                // The director before the command server, which answers for it; in a guard of
                // its own, so that one that cannot start leaves the commands without it.
                StartDirector(tableRead && _unread == null);
                if (tableRead && _unread == null)
                {
                    try { StartSelection(); }
                    catch (Exception e) { _selectionGuard.Caught(e, _updates); StopSelection(); }
                }
                Commands = new CommandServer(Content, new GameFactions(), Spawns, Tracking, MyAPIGateway.Session.IsUserAdmin, Director, _world, Loot.IsPending, SettingsService);
                Commands.Write = Important;
                StartMeasureServer();
                _validated = true;
                if (_link == null) Important(LogPrefix + "warning: join notices unavailable without signal registration");
            }
            catch (Exception e)
            {
                // Without a tracker nothing is saved over the world's table, which stays as it was.
                Important(LogPrefix + "error: the engine could not start; it spawns and tracks nothing in this session: " + e);
                Important(LogPrefix + "warning: join notices unavailable because startup failed");
                Commands = null;
                UnloadEngine();
                _unread = null;
            }
        }

        private void StartSignals(ClusterTable table)
        {
            var settings = table == null ? null : World.Signals;
            try
            {
                _link = new SignalLink(settings, Content, MyAPIGateway.Utilities.IsDedicated, new GameSignalTransport(),
                    Service, e => _receiveGuard.Caught(e, _updates));
                if (_reportServer != null) _link.Server?.ConnectReports(_reportServer);
            }
            catch (Exception e)
            {
                _linkGuard.Caught(e, _updates);
            }
            if (table != null)
                _signals = new SignalScan(table, settings, new GamePlayers().Roster, _link == null ? null : _link.Server);
        }

        // After the tracker and the runner, before the commands, in a guard of its own: a
        // director that cannot start leaves them running. Not on a table that could not be
        // read: what it places would be checked against clusters it does not know.
        private void StartDirector(bool tableRead)
        {
            if (Tracking == null || Spawns == null)
                return;

            if (!tableRead)
            {
                Important(LogPrefix + "director: not started, as the saved cluster table could not be read");
                return;
            }

            try
            {
                Action<string> log = Service;
                var settings = World.Director;
                GridClearance = new GridsCheck(settings.MinGridClearance);
                _world = new GameDirectorWorld(Important);
                var checks = new List<ISiteCheck> { GridClearance, new SafeZonesCheck(), new WaterCheck(PlanetWater.HighestRadius) };
                Director = new Director(Content, Tracking.Table, _world, new GameFactions(), checks, Spawns.Spawn, settings, new Random(), log);
                Director.Enabled = World.DirectorEnabled;
                Director.TraceEnabled = () => World.Debug;
                _directorUpdate = Director.Update;
                Important(LogPrefix + "director: started, " + (Director.Enabled ? "on" : "off") + ", " + _world.PlanetCount + " planets");
            }
            catch (Exception e)
            {
                _startup.Error("Scrapyard", null, "Director", null, "Director unavailable. Check the server log.");
                Important(LogPrefix + "error: the director could not start; the engine runs without it in this session: " + e);
                UnloadDirector();
            }
        }

        // Each in its guard, so that the one that fails leaves the other given back.
        private void UnloadDirector()
        {
            try
            {
                if (Director != null)
                    Director.Unload();
            }
            catch (Exception e)
            {
                Important(LogPrefix + "error: the director could not be unloaded: " + e);
            }

            Director = null;
            GridClearance = null;
            _directorUpdate = null;
            try
            {
                if (_world != null)
                    _world.Unload();
            }
            catch (Exception e)
            {
                Important(LogPrefix + "error: the director's world could not be unloaded: " + e);
            }

            _world = null;
        }

        // At the session's end and when the start fails half way. Each part in a guard of its
        // own and its static cleared whatever the one before did.
        private void UnloadEngine()
        {
            // Selection borrows the director's world and tracking table, including during startup.
            StopSelection();
            UnloadDirector();

            try
            {
                if (_link != null)
                    _link.Unload();
            }
            catch (Exception e)
            {
                Important(LogPrefix + "error: unloading signals failed: " + e);
            }
            _link = null;
            _hud = null;
            _signals = null;
            _scanLogged = false;

            // Before the runner, so that the grids its cancelled jobs close change no table.
            try
            {
                if (Tracking != null)
                    Tracking.Unload();
            }
            catch (Exception e)
            {
                Important(LogPrefix + "error: the tracker could not be unloaded: " + e);
            }

            Tracking = null;
            try
            {
                if (Spawns != null)
                    Spawns.Unload();
            }
            catch (Exception e)
            {
                Important(LogPrefix + "error: the spawns could not be unloaded: " + e);
            }

            Spawns = null;

            // Last: the runner hands it no job at its unload. What is still due is dropped.
            try
            {
                if (Loot != null)
                    Loot.Unload();
            }
            catch (Exception e)
            {
                Important(LogPrefix + "error: the loot could not be unloaded: " + e);
            }

            Loot = null;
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
        /// engine is set in the world, and nothing at another time. In a Save As world storage
        /// is already the new world's here, and gets the settings.
        /// </summary>
        public override void SaveData()
        {
            try
            {
                if (_saveAs != null && _saveAs.Saved(MyAPIGateway.Session.CurrentPath, MyAPIGateway.Session.Name))
                    SettingsService.Carry();
            }
            catch (Exception e)
            {
                Important(LogPrefix + "error: saving the settings with the new world failed: " + e);
            }

            if (Tracking == null)
                return;

            // An exception out of here would fail the whole save. That save keeps the table
            // of the one before it.
            try
            {
                MyAPIGateway.Utilities.SetVariable(SavedTable.Variable, Tracking.Text());
                if (_unread != null)
                    MyAPIGateway.Utilities.SetVariable(SavedTable.UnreadVariable, _unread);
            }
            catch (Exception e)
            {
                Important(LogPrefix + "error: saving the cluster table failed; this save holds the table of the one before it: " + e);
            }
        }

        // The game calls it in the frame of a Save As, after the dialog and before anything
        // else can save, also while it is paused.
        private void KeepName()
        {
            if (_saveAs == null) return;
            try
            {
                string name = _saveAs.NewName(MyAPIGateway.Session.Name);
                if (name == null) return;
                MyAPIGateway.Session.Name = name;
                Important(LogPrefix + "settings: the world keeps the name of its folder, '" + name + "', as its settings go by it");
            }
            catch (Exception e)
            {
                Important(LogPrefix + "error: keeping the name of the new world failed: " + e);
            }
        }

        public override void HandleInput()
        {
            if (_unloaded) return;
            KeepName();
            if (_controls == null) return;
            try
            {
                bool dismissing;
                try { dismissing = _paste.Observe(); }
                catch { _controls.TrackingFault(); throw; }
                _controls.Sample(_tool.Buttons(_controls.Switching, dismissing));
            }
            catch (Exception e) { _controls.Hide(); _toolGuard.Caught(e, _updates); }
        }

        // The game can stop between HandleInput and UpdateBeforeSimulation.
        public override void UpdatingStopped() => _controls?.Stop();

        public override void UpdateBeforeSimulation()
        {
            if (_unloaded)
                return;
            _updates++;
            _log?.Update(_updates);
            try { _lootClient?.Update(); }
            catch (Exception e) { _toolGuard.Caught(e, _updates); }
            try { _lootServer?.Update(); }
            catch (Exception e) { _selectionGuard.Caught(e, _updates); }
            try { _groundClient?.Update(); }
            catch (Exception e) { _toolGuard.Caught(e, _updates); }
            try { _groundServer?.Update(); }
            catch (Exception e) { _selectionGuard.Caught(e, _updates); }
            try { _tool?.Update(); }
            catch (Exception e) { _toolGuard.Caught(e, _updates); }
            ListenForReports();
            // The game takes message handlers only on its update thread. An update is on it for certain.
            if (!_listening)
            {
                try
                {
                    MyAPIGateway.Multiplayer.RegisterSecureMessageHandler(CommandServer.Channel, Received);
                    _listening = true;
                }
                catch (Exception e)
                {
                    _listenGuard.Caught(e, _updates);
                }
            }

            try
            {
                if (_link != null)
                    _link.Update();
            }
            catch (Exception e)
            {
                _linkGuard.Caught(e, _updates);
            }

            UpdateReports();
            // The local host is independent of report and signal registration.
            UpdateMeasurements(_measureClient, _measureServer, _measureClientCaught, _measureServerCaught);
            if (_selection != null && _selection.Count != 0 && _updates % 60 == 0)
            {
                try { _selection.Sweep(); }
                catch (Exception e) { _selectionGuard.Caught(e, _updates); }
            }
            try { _measureView?.Update(_updates); }
            catch (Exception e) { _previewGuard.Caught(e, _updates); }
            UpdateEngine(Tracking, _directorUpdate, Spawns, _trackerCaught, _directorCaught, _spawnsCaught, Loot, _lootCaught);

            if (_signals == null)
                return;
            try
            {
                if (_signals.Update() && !_scanLogged)
                {
                    _scanLogged = true;
                    Important(LogPrefix + "signals: first discovery scan complete");
                }
            }
            catch (Exception e)
            {
                _signalGuard.Caught(e, _updates);
            }
        }

        public override void Draw()
        {
            if (_unloaded) return;
            try { _client?.DrawAlert(_updates); }
            catch (Exception e) { _alertGuard.Caught(e, _updates); }
            try
            {
                if (_controls != null)
                {
                    GroundPanel shown;
                    bool drawn = _toolHud.Draw(_controls, _measureClient, _measureView, _groundClient,
                        _tool.LastInput, _client.AlertBounds, out shown);
                    _controls.Presented(drawn, shown, _tool.LastInput.BindingRevision);
                }
            }
            catch (Exception e) { _controls?.Suspend(); _toolGuard.Caught(e, _updates); }
            try { DrawMeasurement(); }
            catch (Exception e) { _previewGuard.Caught(e, _updates); }

            if (_link == null || _link.Client == null || _link.Client.Enabled != true)
                return;
            try
            {
                if (_hud == null)
                    _hud = new SignalHud();
                _hud.Draw(_updates, _link.Client);
            }
            catch (Exception e)
            {
                _drawGuard.Caught(e, _updates);
            }
        }

        /// <summary>
        /// One tick of the engine, as the session runs it (the in-game cases run it too): the
        /// tracker first, so that the director and the runner's jobs see the table of this
        /// tick. The director gets the runner's sample limit (the built-in default if the
        /// runner is absent) and returns the work it did. The runner's plans get the
        /// remaining budget. A part that is null is
        /// skipped. An exception out of the session's update ends the server, so each part is
        /// caught for itself and handed to its own <c>caught</c>, and one that throws does
        /// not keep the others from their update. The loot queue goes last, after the runner,
        /// caught for itself.
        /// </summary>
        public static void UpdateEngine(ClusterTracker tracker, Func<int, int> director, SpawnRunner runner,
            Action<Exception> trackerCaught, Action<Exception> directorCaught, Action<Exception> runnerCaught,
            LootQueue loot = null, Action<Exception> lootCaught = null)
        {
            try
            {
                if (tracker != null)
                    tracker.Update();
            }
            catch (Exception e)
            {
                trackerCaught(e);
            }

            int limit = runner?.SamplesPerTick ?? SpawnSettings.SamplesPerTick;
            int workDone = 0;
            try
            {
                if (director != null)
                    workDone = director(limit);
            }
            catch (Exception e)
            {
                // How much it did before it threw is not known: the plans get nothing in
                // this tick, and the jobs are stepped.
                workDone = limit;
                directorCaught(e);
            }

            try
            {
                if (runner != null)
                    runner.Update(workDone);
            }
            catch (Exception e)
            {
                runnerCaught(e);
            }

            try
            {
                if (loot != null)
                    loot.Update();
            }
            catch (Exception e)
            {
                lootCaught(e);
            }
        }

        protected override void UnloadData()
        {
            _unloaded = true;
            StopMeasurementView();
            StopReports();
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
                MyAPIGateway.Utilities.RemoveVariable(SavedTable.Variable);
                MyAPIGateway.Utilities.RemoveVariable(SavedTable.UnreadVariable);
            }
            catch (Exception e)
            {
                Important(LogPrefix + "error: the cluster table could not be taken out of the world's variables: " + e);
            }

            _server = false;
            try
            {
                if (_client != null)
                    _client.Unload();
            }
            catch (Exception e)
            {
                Important(LogPrefix + "error: unloading the command client failed: " + e);
            }
            try { _paste?.Unload(); }
            catch (Exception e) { _toolGuard.Caught(e, _updates); }
            _paste = null;
            try { _tool?.Unload(); }
            catch (Exception e) { _toolGuard.Caught(e, _updates); }
            _tool = null;
            _toolHud = null;
            _controls = null;
            _client = null;
            Commands = null;
            UnloadEngine();
            Content = null;
            SettingsService = null;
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
                Important(LogPrefix + "error: the message handler could not be taken out: " + e);
            }

            _listening = false;
            _log?.Dispose();
        }
    }
}
