using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Reports;
using Scrapyard.Game.Signals;
using VRage.Game.ModAPI;
using VRage.Utils;

namespace Scrapyard.Game
{
    public sealed partial class ScrapyardSession
    {
        private readonly ContentLog _startup = new ContentLog();
        private readonly Guard _reportsGuard = new Guard("report delivery");
        private SessionLog _log;
        private ReportClient _reportClient;
        private ReportServer _reportServer;
        private ReportResult _inventory;
        private bool _reportsListening, _validated;
        private readonly GameSignalTransport _local = new GameSignalTransport();

        internal int ZeroReportRefusals { get; private set; }
        internal bool ReportsListening => _reportsListening;
        internal SessionLog WorldLog => _log;

        private void Important(string line)
        {
            if (_log != null) _log.Important(line);
            else MyLog.Default.WriteLineAndConsole(line);
        }

        private void Service(string line)
        {
            if (_log != null) _log.Service(line);
            else MyLog.Default.WriteLineAndConsole(line);
        }

        private void OpenLog()
        {
            var api = MyAPIGateway.Utilities;
            var type = typeof(ScrapyardSession);
            _log = new SessionLog(line => MyLog.Default.WriteLineAndConsole(line),
                name => api.FileExistsInWorldStorage(name, type),
                name => api.ReadBinaryFileInWorldStorage(name, type),
                name => api.WriteBinaryFileInWorldStorage(name, type), DateTime.UtcNow);
        }

        private void StartReports()
        {
            if (_client != null)
            {
                _reportClient = new ReportClient(
                    data => MyAPIGateway.Multiplayer.SendMessageToServer(ReportWire.Channel, data, true),
                    () => _local.LocalPlayerId != 0 && MyAPIGateway.Session.IsUserAdmin(_local.LocalPlayerId),
                    _client.Display, MyClipboardHelper.SetClipboard,
                    text => MyAPIGateway.Utilities.ShowNotification(text, 5000, "White"));
                StartMeasureClient();
            }
            if (_server)
                _reportServer = new ReportServer(id => _link?.Server?.ReportsFor(id),
                    ReportAdmin, id => Commands != null && Commands.FirstRefusal(id),
                    StartupErrors, RenderReport, SendReport);
        }

        // Ready and queued report delivery can observe access loss without a chat refusal.
        private bool ReportAdmin(ulong id)
        {
            if (MyAPIGateway.Session.IsUserAdmin(id)) return true;
            _lootServer?.Revoke(id);
            _groundServer?.Revoke(id);
            _measureServer?.Revoke(id);
            return false;
        }

        private bool? StartupErrors()
        {
            if (!_validated) return null;
            return Content.Log.ErrorCount > 0 || SettingsService.StartupIssues.ErrorCount > 0 || _startup.ErrorCount > 0;
        }

        private bool SendReport(ulong id, byte[] data)
        {
            if (_unloaded || !_reportsListening || id == 0) return false;
            if (_reportClient != null && id == _local.LocalPlayerId)
            {
                _reportClient.Receive(data, true);
                return true;
            }
            return MyAPIGateway.Multiplayer.SendMessageTo(ReportWire.Channel, data, id, true);
        }

        private void ReceiveReport(ushort channel, byte[] bytes, ulong sender, bool fromServer)
        {
            if (_unloaded || !_reportsListening || channel != ReportWire.Channel) return;
            if (_server && sender == 0) { ZeroReportRefusals++; return; }
            try
            {
                if (LootWire.Family(bytes))
                {
                    if (_server) _lootServer?.Receive(sender, fromServer, HostPlayer(), bytes);
                    else _lootClient?.Receive(bytes, fromServer);
                    return;
                }
                if (GroundWire.Family(bytes))
                {
                    if (_server) _groundServer?.Receive(sender, fromServer, HostPlayer(), bytes);
                    else _groundClient?.Receive(bytes, fromServer);
                    return;
                }
                if (MeasureWire.Family(bytes))
                {
                    if (_server) _measureServer?.Receive(sender, fromServer, HostPlayer(), bytes);
                    else _measureClient?.Receive(bytes, fromServer);
                    return;
                }
                if (!ReportWire.Family(bytes)) return;
                if (_server) _reportServer?.Receive(sender, fromServer, _reportClient == null ? 0 : _local.LocalPlayerId, bytes);
                else _reportClient?.Receive(bytes, fromServer);
            }
            catch (Exception e) { _reportsGuard.Caught(e, _updates); }
        }

        private void ListenForReports()
        {
            if (_reportsListening) return;
            try
            {
                MyAPIGateway.Multiplayer.RegisterSecureMessageHandler(ReportWire.Channel, ReceiveReport);
                _reportsListening = true;
            }
            catch (Exception e) { _reportsGuard.Caught(e, _updates); }
        }

        private void UpdateReports()
        {
            if (!_reportsListening) return;
            // Apart: a client that throws must not stall the server's queue on a host.
            try { _reportClient?.Update(_link?.Client?.Connection ?? Guid.Empty); }
            catch (Exception e) { _reportsGuard.Caught(e, _updates); }
            try { _reportServer?.Update(); }
            catch (Exception e) { _reportsGuard.Caught(e, _updates); }
        }

        private void StopReports()
        {
            _lootClient?.Unload();
            _lootClient = null;
            try { _groundClient?.Unload(); }
            catch (Exception e) { _toolGuard.Caught(e, _updates); }
            _groundClient = null;
            try { _measureClient?.Unload(); }
            catch (Exception e) { _toolGuard.Caught(e, _updates); }
            try { _reportClient?.Unload(); }
            catch (Exception e) { _reportsGuard.Caught(e, _updates); }
            try { _reportServer?.Unload(); }
            catch (Exception e) { _reportsGuard.Caught(e, _updates); }
            if (!_reportsListening) return;
            _reportsListening = false;
            try { MyAPIGateway.Multiplayer.UnregisterSecureMessageHandler(ReportWire.Channel, ReceiveReport); }
            catch (Exception e) { _reportsGuard.Caught(e, _updates); }
        }

        internal ReportResult RenderReport(ReportRequest request)
        {
            if (!_validated || Commands == null) return ReportResult.Problem(NotRunning);
            try
            {
                switch (request.Operation)
                {
                    case ReportOperation.Diagnostics: return Diagnostics();
                    case ReportOperation.Content: return _inventory ?? (_inventory = ContentReports.Inventory(Content));
                    case ReportOperation.Errors: return ContentReports.Errors(Content.Log, SettingsService.StartupIssues, _startup);
                    case ReportOperation.Settings: return ContentReports.Settings(SettingsService, request.Name);
                    case ReportOperation.Theme: return Inspection.Show(Content, CommandField.Theme, request.Name, null);
                    case ReportOperation.Structure: return Inspection.Show(Content, CommandField.Structure, request.Name, null);
                    case ReportOperation.Pool: return Inspection.Show(Content, CommandField.Pool, request.Name, null);
                    case ReportOperation.ThemeSlot: return Inspection.Show(Content, CommandField.Theme, request.Name, request.Slot);
                    case ReportOperation.StructureSlot: return Inspection.Show(Content, CommandField.Structure, request.Name, request.Slot);
                    default: return ReportResult.Problem("Unknown report.");
                }
            }
            catch (Exception e)
            {
                _reportsGuard.Caught(e, _updates);
                return ReportResult.Problem("Report unavailable. Check the server log.");
            }
        }

        private ReportResult Diagnostics()
        {
            var report = new ReportText();
            report.Line("Scrapyard diagnostics  session tick " + _updates);
            try
            {
                var players = new List<PlayerState>();
                if (_world != null) _world.ReadPlayers(players, false);
                else
                {
                    var all = new List<IMyPlayer>();
                    MyAPIGateway.Players.GetPlayers(all);
                    foreach (var player in all)
                        if (!player.IsBot) players.Add(new PlayerState { Id = player.IdentityId, Name = player.DisplayName });
                }
                if (Director == null)
                {
                    report.Line("Director unavailable");
                    players.Sort((a, b) => a.Id.CompareTo(b.Id));
                    foreach (var player in players) report.Line("Connected  " + player.Name);
                }
                else
                {
                    foreach (var row in DirectorStatus.Lines(Director, Tracking.Table, players, id => _world.ReadPlanet(id, false)))
                        report.Line(row);
                    report.Line("Session jobs started  " + Director.JobsStarted);
                    foreach (var job in Director.Jobs)
                    {
                        report.Line("Job " + job.Id + "  " + job.State + "  candidates " + job.Candidates + "/" +
                            Director.Settings.MaxCandidatesPerJob + "  samples " + job.Samples +
                            (job.Failure == null ? "" : "  " + job.ReportFailure));
                    }
                }
            }
            catch (Exception) { report.Line("Director data unavailable."); }

            var table = Tracking?.Table;
            report.Line(table == null ? "Clusters unavailable" : "Clusters  live " + table.Live.Count + ", remembered ended " + table.Ended.Count);
            report.Line("Pending loot  " + (Loot == null ? "unavailable" : Loot.Pending.ToString()));
            var runner = Spawns;
            if (runner == null) report.Line("Spawn queues unavailable");
            else
            {
                report.Line("Spawn plans " + runner.PlanningCount + ", running spawns " + runner.RunningCount);
                report.Line("Work per tick (last, session peak, budget)");
                report.Line("  Samples charged  " + runner.LastSamples + ", " + runner.PeakSamples + ", " + runner.SamplesPerTick);
                report.Line("  Blocks started  " + runner.LastBlocks + ", " + runner.PeakBlocks + ", " + runner.BlocksPerTick);
            }
            var server = _link?.Server;
            if (server == null) report.Line("Signals unavailable");
            else
            {
                report.Line("Signals " + (server.Enabled ? "on" : "off") + ", registrations " + server.Registrations);
                report.Line("Session totals  confirmations " + server.Confirmations + ", rejected packets " + server.Rejected +
                    ", selections " + server.Selections + ", sets sent " + server.SentSets + ", failed " + server.FailedSets +
                    ", invalid " + server.InvalidBatches + ", overflow " + server.Overflows);
            }
            report.Line("Debug " + (World.Debug ? "on" : "off") + "  " + (_log.Problem ?? _log.Name) + "  " + _log.Bytes + " bytes, omitted " + _log.Omitted);
            report.Line("Warnings logged this session  " + _log.Warnings + " (most recent 32)");
            foreach (var warning in _log.Recent) report.Line(warning);
            return ReportResult.Done(report);
        }
    }
}
