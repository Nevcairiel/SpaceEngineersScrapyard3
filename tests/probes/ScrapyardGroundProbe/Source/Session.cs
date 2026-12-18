using System;
using System.Collections.Generic;
using System.Diagnostics;
using Sandbox.ModAPI;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using VRage.Utils;

namespace GroundProbe
{
    // Dedicated server and stock guest only. A host shortcut would not
    // measure a real round trip. All local requests are intercepted in chat.
    [MySessionComponentDescriptor(MyUpdateOrder.BeforeSimulation)]
    public sealed class ProbeSession : MySessionComponentBase
    {
        private const ushort Channel = 21342;
        private Host _host;
        private Guest _guest;
        private Binding _binding;
        private bool _ready, _chat;
        private int _tick;
        private readonly Stopwatch _interval = new Stopwatch();
        private readonly List<IMyPlayer> _players = new List<IMyPlayer>();

        private static void Log(string message) => MyLog.Default.WriteLineAndConsole("SYGround " + message);
        private static void Show(string message) => MyAPIGateway.Utilities.ShowMessage("SY Ground",message);
        private static bool Access()
        {
            var player = MyAPIGateway.Session.Player;
            return player != null && MyAPIGateway.Session.IsUserAdmin(player.SteamUserId);
        }

        private object Player(ulong id)
        {
            if (id == 0 || !MyAPIGateway.Session.IsUserAdmin(id)) return null;
            _players.Clear();
            MyAPIGateway.Players.GetPlayers(_players,p => p.SteamUserId == id && !p.IsBot);
            return _players.Count == 1 ? _players[0] : null;
        }
        private void Release() { _binding?.Stop(); _binding = null; }

        private void Init()
        {
            if (MyAPIGateway.Session.IsServer)
            {
                var world = new HostWorld { Log = Log };
                _host = new Host { Authorized = Player, Log = Log, Terrain = Fixtures.Terrain,
                    Setup = world.Setup, Loss = world.Loss, Pin = world.Pin, Clear = world.Clear, Cleanup = world.Close,
                    Pick = world.Select, StillBound = world.Current,
                    Send = (id,data) => MyAPIGateway.Multiplayer.SendMessageTo(Channel,data,id,true) };
            }
            else
                _guest = new Guest { Map = Fixtures.Terrain, Access = Access, Log = Log, Notice = Show,
                    Send = data => MyAPIGateway.Multiplayer.SendMessageToServer(Channel,data,true),
                    Bind = s => { if (s.Reference != 0) _binding = new Binding(s); },
                    Loss = () => _binding?.Loss, Current = () => _binding == null || _binding.Current(), Unbind = Release };
            MyAPIGateway.Multiplayer.RegisterSecureMessageHandler(Channel,Receive);
            _ready = true;
            if (_guest != null)
            {
                MyAPIGateway.Utilities.MessageEntered += Entered;
                _chat = true;
            }
            Log("ready v1 server=" + (_host != null));
        }

        private void Entered(string text, ref bool send)
        {
            if (text != "/sg" && !text.StartsWith("/sg ",StringComparison.Ordinal)) return;
            send = false;
            if (!_chat) return;
            if (!Access()) { Show("Ground probe commands require admin access."); return; }
            if (text == "/sg cancel") { _guest.Close("Cancelled"); return; }
            if (_guest.Running) { Show("Running. Use /sg cancel to stop."); return; }
            var choice = Array.IndexOf(new[] { "/sg map", "/sg timing", "/sg quick", "/sg run" },text);
            if (choice < 0) { Show("/sg map, quick, timing, run or cancel"); return; }
            _guest.Start(choice);
        }

        private void Receive(ushort channel, byte[] bytes, ulong sender, bool fromServer)
        {
            if (!_ready || channel != Channel || fromServer != (_guest != null) || sender == 0) return;
            try
            {
                if (_host != null && !MyAPIGateway.Session.IsUserAdmin(sender)) return;
                // Only the fixed-size envelope may be sent to a server.
                if (_host != null && (bytes == null || bytes.Length != Wire.Envelope || bytes[5] == (byte)Op.Result)) return;
                var packet = Wire.Decode(bytes);
                if (packet == null) return;
                if (_host != null) _host.Receive(sender,packet);
                else _guest.Receive(packet,bytes.Length);
            }
            catch (Exception ex) { Stop(ex); }
        }

        private void Stop(Exception ex)
        {
            Log("stopped " + ex.Message);
            try { _host?.Fail(ex.Message); }
            catch { _host?.Close(); }
            try { _guest?.Close("Probe stopped. Check client log.",ex.Message); }
            catch { Release(); }
        }

        public override void UpdateBeforeSimulation()
        {
            try
            {
                if (!_ready && _tick++ % 120 == 0 && MyAPIGateway.Multiplayer != null) Init();
                if (!_ready) return;
                _host?.Tick();
                double elapsed = _interval.Elapsed.TotalMilliseconds;
                _interval.Restart();
                _guest?.Tick(elapsed);
            }
            catch (Exception ex) { Stop(ex); }
        }

        protected override void UnloadData()
        {
            if (_chat) MyAPIGateway.Utilities.MessageEntered -= Entered;
            _chat = false;
            try
            {
                if (_ready) MyAPIGateway.Multiplayer.UnregisterSecureMessageHandler(Channel,Receive);
            }
            finally
            {
                _ready = false;
                _host?.Close();
                Release();
                _guest = null;
                _host = null;
                _players.Clear();
            }
        }
    }
}
