using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using Scrapyard.Engine;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Reports;
using VRage.Utils;
using VRageMath;
using Scrapyard.Game.Authoring;
using VRage.Game;
using VRage.Game.ModAPI;

namespace Scrapyard.Game
{
    public sealed partial class ScrapyardSession
    {
        private SelectionAccess _selectionAccess;
        private readonly AuthoringRevocation _revocation;
        private SelectionService _selection;
        private LootServer _lootServer;
        private LootClient _lootClient;
        private GroundService _ground;
        private GroundServer _groundServer;
        private GroundClient _groundClient;
        private PasteObserver _paste;
        private readonly Guard _selectionGuard = new Guard("authoring selection");

        // The local path has no caller-supplied identity and never consults the signal peer.
        internal SelectionOwner LocalAuthor() => _selectionAccess?.Local();
        internal SelectionOwner GuestAuthor(ulong sender, Guid key) => _selectionAccess?.Guest(sender, key);
        internal SelectionService Selection => _selection;

        private static ulong HostPlayer()
        {
            if (!MyAPIGateway.Session.IsServer || MyAPIGateway.Utilities.IsDedicated) return 0;
            var player = MyAPIGateway.Session.LocalHumanPlayer;
            return player == null || player.IsBot ? 0 : player.SteamUserId;
        }

        internal static IMyPlayer LivePlayer(ulong id)
        {
            var local = MyAPIGateway.Session.LocalHumanPlayer;
            if (id == HostPlayer()) return local;
            var players = new List<IMyPlayer>();
            MyAPIGateway.Players.GetPlayers(players, p => p.SteamUserId == id && !p.IsBot);
            return players.Count == 1 ? players[0] : null;
        }

        private void StartSelectionAccess()
        {
            _selectionAccess = new SelectionAccess(HostPlayer,
                () => MyAPIGateway.Session.IsServer && MyAPIGateway.Session.OnlineMode != MyOnlineModeEnum.OFFLINE,
                LivePlayer, MyAPIGateway.Session.IsUserAdmin, sender => _link?.Server?.ReportsFor(sender));
        }

        private void StartSelection()
        {
            StartSelectionAccess();
            var world = new SelectionWorld(_selectionAccess, _world, Content);
            _selection = new SelectionService(world, Content, Tracking.Table);
            _ground = new GroundService(_selection, world.GroundAt, World, _selectionAccess.Connected)
            {
                Fault = ex => _selectionGuard.Caught(ex, _updates)
            };
        }

        private MeasureClient _measureClient;
        private MeasureServer _measureServer;
        private MeasureView _measureView;
        private MeasureHud _measureHud;
        private readonly Guard _previewGuard = new Guard("drawing measurements");
        internal bool HasMeasureView => _measureView != null || _measureHud != null;

        // Local input failures must not stall guest work or per-tick access revocation.
        internal static void UpdateMeasurements(MeasureClient client, MeasureServer server,
            Action<Exception> clientCaught, Action<Exception> serverCaught)
        {
            try { client?.Update(); }
            catch (Exception e) { clientCaught(e); }
            try { server?.Update(); }
            catch (Exception e) { serverCaught(e); }
        }

        private void DrawMeasurement()
        {
            if (_controls?.Active != AuthorTool.Measure || _measureView == null || !_toolHud.PreviewVisible || !_measureView.Active) return;
            if (_measureHud == null) _measureHud = new MeasureHud();
            _measureHud.Draw(_measureView, _client.AlertBounds, _toolHud.Strip, _toolHud.Details);
        }

        private void StopMeasurementView()
        {
            try { _measureView?.Unload(); }
            catch (Exception e) { _previewGuard.Caught(e, _updates); }
            _measureView = null;
            _measureHud = null;
        }

        private static SelectionRay? CameraRay()
        {
            var camera = MyAPIGateway.Session.Camera;
            if (camera == null) return null;
            var view = camera.WorldMatrix;
            return new SelectionRay(view.Translation, view.Forward);
        }

        private MeasureResult DirectMeasurement(MeasureRequest request)
        {
            if (_unloaded || !_server || _measureServer == null || _selection == null)
                return MeasureResult.Failed(MeasureError.NoTracking);
            return _measureServer.Local(LocalAuthor(), request);
        }

        private void StartMeasureClient()
        {
            _measureClient = new MeasureClient(_server ? (Func<MeasureRequest, MeasureResult>)DirectMeasurement : null,
                () => _reportsListening ? _link?.Client?.Connection ?? Guid.Empty : Guid.Empty,
                () => MyAPIGateway.Session.LocalHumanPlayer,
                () => _local.LocalPlayerId != 0 && MyAPIGateway.Session.IsUserAdmin(_local.LocalPlayerId),
                CameraRay, bytes => MyAPIGateway.Multiplayer.SendMessageToServer(ReportWire.Channel, bytes, true),
                _client.Display, MyClipboardHelper.SetClipboard,
                text => MyAPIGateway.Utilities.ShowNotification(text, 5000, "White"), () =>
                {
                    _lootClient?.CancelCopy();
                    _groundClient?.CancelCopy();
                    _reportClient.Cancel();
                });
            _controls = new ToolControls(_measureClient, _tool.Focus);
            _paste = new PasteObserver(_controls);
            try { _paste.Start(); }
            catch (Exception e) { _controls.TrackingFault(); _toolGuard.Caught(e, _updates); }
            _groundClient = new GroundClient(new SelectionWorld(null, null, null),
                _server ? (Func<GroundTicket, bool>)(ticket => !_unloaded && _groundServer != null && _groundServer.Local(ticket)) : null,
                () => _reportsListening ? _link?.Client?.Connection ?? Guid.Empty : Guid.Empty,
                () => MyAPIGateway.Session.LocalHumanPlayer,
                () => !_unloaded && _local.LocalPlayerId != 0 && MyAPIGateway.Session.IsUserAdmin(_local.LocalPlayerId),
                CameraRay, bytes => MyAPIGateway.Multiplayer.SendMessageToServer(ReportWire.Channel, bytes, true),
                _client.Display, MyClipboardHelper.SetClipboard,
                () => { _lootClient?.CancelCopy(); _measureClient.CancelCopy(); _reportClient.Cancel(); },
                () => _measureClient.Request(null, null), _tool.Focus);
            _lootClient = new LootClient(
                _server ? (Func<byte[], bool>)(bytes => !_unloaded && _lootServer != null && _lootServer.Local(bytes)) : null,
                () => _reportsListening ? _link?.Client?.Connection ?? Guid.Empty : Guid.Empty,
                () => MyAPIGateway.Session.LocalHumanPlayer,
                () => !_unloaded && _local.LocalPlayerId != 0 && MyAPIGateway.Session.IsUserAdmin(_local.LocalPlayerId),
                CameraRay, bytes => MyAPIGateway.Multiplayer.SendMessageToServer(ReportWire.Channel, bytes, true),
                _client.Display, MyClipboardHelper.SetClipboard, LootRead.Matches,
                () => { _groundClient.CancelCopy(); _measureClient.CancelCopy(); _reportClient.Cancel(); });
            _lootClient.Bind = view => new LootBinding(view);
            _client.BindAuthoring(_groundClient, _measureClient, _reportClient, _lootClient);
            _measureView = new MeasureView(_measureClient, PreviewBinding.Bind);
        }

        private void StartMeasureServer()
        {
            Commands.AccessLost = _revocation.Revoke;
            // Even a server without tracking can authenticate a guest and explain why it cannot measure.
            if (_selectionAccess == null) StartSelectionAccess();
            _measureServer = new MeasureServer(_selection, id => _link?.Server?.ReportsFor(id),
                MyAPIGateway.Session.IsUserAdmin, id => Commands != null && Commands.FirstRefusal(id), GuestAuthor,
                (id, bytes) => !_unloaded && _reportsListening &&
                    MyAPIGateway.Multiplayer.SendMessageTo(ReportWire.Channel, bytes, id, true),
                ex => _selectionGuard.Caught(ex, _updates));
            _groundServer = new GroundServer(_ground, _measureServer, _selectionAccess, id => _link?.Server?.ReportsFor(id),
                MyAPIGateway.Session.IsUserAdmin, id => Commands != null && Commands.FirstRefusal(id),
                (id, bytes) => !_unloaded && _reportsListening &&
                    MyAPIGateway.Multiplayer.SendMessageTo(ReportWire.Channel, bytes, id, true),
                ex => _selectionGuard.Caught(ex, _updates));
            if (_groundClient != null) _groundServer.Direct = _groundClient.Direct;
            _lootServer = new LootServer(_selection, _measureServer, _selectionAccess,
                () => new LootRead((SelectionWorld)_selection.World, id => MyAPIGateway.Players.TryGetSteamId(id) != 0),
                id => Loot.IsPending(id), SendReport, ex => _selectionGuard.Caught(ex, _updates));
            if (_lootClient != null) _lootServer.Direct = _lootClient.Direct;
            _measureServer.TraceHit = (action, role) =>
            {
                if (_log != null && _log.Debug)
                    Service("Scrapyard: measure " + (action == MeasureAction.From ? "Parent" : action.ToString()) +
                        " hit grid " + role.Hit +
                        (role.Cell.HasValue ? " cell " + role.Cell + " block " + role.Block : " (grid only)") +
                        " reference " + role.Reference);
            };
            if (_measureClient != null)
            {
                _measureServer.LocalLoss = _measureClient.Lost;
                _measureClient.AfterLocal = _measureServer.FlushLoss;
            }
        }

        private void StopSelection()
        {
            try { _lootServer?.Unload(); }
            catch (Exception e) { _selectionGuard.Caught(e, _updates); }
            _lootServer = null;
            try { _measureServer?.Unload(); }
            catch (Exception e) { _selectionGuard.Caught(e, _updates); }
            _measureServer = null;
            try
            {
                if (_groundServer != null) _groundServer.Unload();
                else _ground?.Unload();
            }
            catch (Exception e) { _selectionGuard.Caught(e, _updates); }
            _groundServer = null;
            _ground = null;
            try { _selection?.Unload(); }
            catch (Exception e) { _selectionGuard.Caught(e, _updates); }
            _selection = null;
            _selectionAccess = null;
        }
    }
}
