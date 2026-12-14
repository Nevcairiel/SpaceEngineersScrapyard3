using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.AuthoringProbe
{
    // Test traffic only. No live signal settings, player ids in logs or automatic clipboard writes.
    public sealed partial class Probe
    {
        private const ushort Channel = 21340;
        private const int Header = 20;
        private enum Request : byte { Hello, Tool, Scan, Report, Toggle }
        private bool _listening, _noticed, _switch, _closed;
        private readonly HelloSchedule _hello = new HelloSchedule();
        private readonly Dictionary<Request, Pending> _pending = new Dictionary<Request, Pending>();

        private sealed class Pending
        {
            public Guid Key;
            public int Started;
            public string Selection;
            public readonly byte[][] Parts = new byte[2][];
        }

        private void Pump()
        {
            if (!_ready || _closed)
                return;
            try
            {
                if (!_listening)
                {
                    if ((_ticks - 1) % 120 != 0) return;
                    MyAPIGateway.Multiplayer.RegisterSecureMessageHandler(Channel, Receive);
                    _listening = true;
                    Log("listening " + Channel);
                }
                if (!_chat) return;
                var player = MyAPIGateway.Session.Player;
                if (player == null || player.SteamUserId == 0) return;
                if (_shown == true && _hello.Begin(_ticks))
                    Ask(Request.Hello);
                Pending copy;
                if (_pending.TryGetValue(Request.Report, out copy) && _ticks - copy.Started > 600)
                {
                    _pending.Remove(Request.Report);
                    Show("Report timed out. Clipboard unchanged.");
                }
            }
            catch (Exception e) { Log("exchange failed " + e); }
        }

        private void StopExchange()
        {
            _closed = true;
            _pending.Clear();
            if (!_listening) return;
            try { MyAPIGateway.Multiplayer.UnregisterSecureMessageHandler(Channel, Receive); }
            catch (Exception e) { Log("unsubscribe failed " + e); }
        }

        private static byte[] Packet(Request kind, Guid key, byte part, int length)
        {
            var bytes = new byte[Header + length];
            bytes[0] = 83;
            bytes[1] = 11;
            bytes[2] = (byte)kind;
            bytes[3] = part; // zero for requests, 1 or 2 for replies
            key.ToByteArray().CopyTo(bytes, 4);
            return bytes;
        }

        private static void Put(byte[] bytes, int at, Vector3D v)
        {
            BitConverter.GetBytes(v.X).CopyTo(bytes, at);
            BitConverter.GetBytes(v.Y).CopyTo(bytes, at + 8);
            BitConverter.GetBytes(v.Z).CopyTo(bytes, at + 16);
        }

        private static Vector3D Get(byte[] bytes, int at)
        {
            return new Vector3D(BitConverter.ToDouble(bytes, at), BitConverter.ToDouble(bytes, at + 8),
                BitConverter.ToDouble(bytes, at + 16));
        }

        private void Ask(Request kind, bool distant = false)
        {
            var session = MyAPIGateway.Session;
            if (!_listening || session.Player == null || session.Player.SteamUserId == 0 ||
                !session.IsUserAdmin(session.Player.SteamUserId) || _simulateVisitor) return;
            var request = new Pending { Key = Guid.NewGuid(), Started = _ticks, Selection = Choice() };
            byte[] bytes = Packet(kind, request.Key, 0, kind == Request.Scan ? 48 : 0);
            if (kind == Request.Scan)
            {
                if (session.Camera == null) return;
                var view = session.Camera.WorldMatrix;
                if (distant)
                {
                    // Fixed diagnostic ray at the Earth Planet template's distant Stereolith.
                    Put(bytes, Header, new Vector3D(15673.7958984375, 127220.421875, -111785.890625)
                        + Vector3D.Up * 30);
                    Put(bytes, Header + 24, Vector3D.Down);
                    Log("fixed distant ray");
                }
                else
                {
                    var controller = session.CameraController;
                    Log("camera " + (controller is IMyCameraBlock ? "block" :
                        controller is IMyCockpit ? "cockpit" : "other"));
                    Put(bytes, Header, view.Translation);
                    Put(bytes, Header + 24, view.Forward);
                }
            }
            // A host can receive the complete answer inside SendMessageToServer.
            _pending[kind] = request;
            MyAPIGateway.Multiplayer.SendMessageToServer(Channel, bytes, true);
        }

        private void Receive(ushort channel, byte[] bytes, ulong sender, bool fromServer)
        {
            if (_closed || channel != Channel || bytes == null || bytes.Length < Header || bytes.Length > 4096 ||
                bytes[0] != 83 || bytes[1] != 11 || bytes[2] > (byte)Request.Toggle) return;
            try
            {
                var kind = (Request)bytes[2];
                byte[] token = new byte[16];
                Array.Copy(bytes, 4, token, 0, 16);
                var key = new Guid(token);
                if (key == Guid.Empty) return;
                var session = MyAPIGateway.Session;
                if (session.IsServer)
                {
                    if (bytes[3] != 0 || sender == 0 || !session.IsUserAdmin(sender) ||
                        bytes.Length != Header + (kind == Request.Scan ? 48 : 0)) return;
                    bool host = _chat && session.Player != null && session.Player.SteamUserId == sender;
                    if (host != fromServer) return;
                    Answer(sender, host, kind, key, bytes);
                }
                else if (fromServer)
                    Accept(kind, key, bytes);
            }
            catch (Exception e) { Log("receive failed " + e); }
        }

        private void Reply(ulong sender, bool host, Request kind, Guid key, byte[] packet)
        {
            if (host) Accept(kind, key, packet);
            else MyAPIGateway.Multiplayer.SendMessageTo(Channel, packet, sender, true);
        }

        private static byte[] Report()
        {
            // Split the UTF-8 bytes of the accented character across the packets.
            return Encoding.UTF8.GetBytes("SY11 begin\n" + new string('A', 2036)
                + "É\nBergung ÄÖÜ – Épave\n" + new string('B', 2048) + "\nSY11 end");
        }

        private void Answer(ulong sender, bool host, Request kind, Guid key, byte[] request)
        {
            if (kind == Request.Report)
            {
                var body = Report();
                for (int i = 0; i < 2; i++)
                {
                    int count = i == 0 ? 2048 : body.Length - 2048;
                    var part = Packet(kind, key, (byte)(i + 1), count);
                    Array.Copy(body, i * 2048, part, Header, count);
                    Reply(sender, host, kind, key, part);
                }
                return;
            }
            if (kind == Request.Toggle || kind == Request.Hello)
            {
                if (kind == Request.Toggle) _switch = !_switch;
                var response = Packet(kind, key, 1, 1);
                response[Header] = (byte)(_switch ? 1 : 0);
                Reply(sender, host, kind, key, response);
                return;
            }
            var players = new List<IMyPlayer>();
            MyAPIGateway.Players.GetPlayers(players, p => p.SteamUserId == sender && !p.IsBot);
            if (players.Count == 0) return;
            var character = players[0].Character;
            if (kind == Request.Tool)
            {
                byte[] text = Encoding.UTF8.GetBytes(Grant(character));
                var grant = Packet(kind, key, 1, text.Length);
                text.CopyTo(grant, Header);
                Reply(sender, host, kind, key, grant);
                return;
            }
            var from = Get(request, Header);
            var direction = Get(request, Header + 24);
            if (!(from.LengthSquared() < 1e16 && Math.Abs(direction.LengthSquared() - 1) < 0.0001)) return;
            var nearest = FirstHit(from, from + direction * 150, character);
            var grid = nearest == null ? null : nearest.HitEntity.GetTopMostParent() as IMyCubeGrid;
            if (grid == null)
            {
                Reply(sender, host, kind, key, Packet(kind, key, 1, 0));
                return;
            }
            Vector3I cell;
            var block = HitBlock(grid, nearest, out cell);
            var survey = new Survey();
            survey.Read(grid);
            LogSurvey("server scan", survey);
            var held = character == null ? null : character.EquippedTool;
            var item = held == null ? null : held.GetObjectBuilder() as MyObjectBuilder_HandToolBase;
            Log("target=" + (block == null ? "unknown" : block.BlockDefinition.Id.ToString())
                + " equipped=" + (item != null && item.SubtypeName == Item)
                + " camera=" + from + " distance=" + Vector3D.Distance(from, nearest.Position));
            var summary = Encoding.UTF8.GetBytes(survey.Summary());
            byte[] result = Packet(kind, key, 1, 21 + summary.Length);
            BitConverter.GetBytes(grid.EntityId).CopyTo(result, Header);
            BitConverter.GetBytes(cell.X).CopyTo(result, Header + 8);
            BitConverter.GetBytes(cell.Y).CopyTo(result, Header + 12);
            BitConverter.GetBytes(cell.Z).CopyTo(result, Header + 16);
            result[Header + 20] = (byte)(block != null ? 1 : 0);
            summary.CopyTo(result, Header + 21);
            Reply(sender, host, kind, key, result);
        }

        private void Accept(Request kind, Guid key, byte[] bytes)
        {
            Pending pending;
            var player = MyAPIGateway.Session.Player;
            if (!_chat || _simulateVisitor || player == null || !MyAPIGateway.Session.IsUserAdmin(player.SteamUserId)
                || !_pending.TryGetValue(kind, out pending) || pending.Key != key || _ticks - pending.Started > 600) return;
            if (kind == Request.Report)
            {
                int index = bytes[3] - 1;
                byte[] expected = Report();
                if (index < 0 || index > 1 || pending.Parts[index] != null ||
                    bytes.Length - Header != (index == 0 ? 2048 : expected.Length - 2048))
                {
                    _pending.Remove(kind);
                    return;
                }
                pending.Parts[index] = bytes;
                if (pending.Parts[0] == null || pending.Parts[1] == null) return;
                _pending.Remove(kind);
                byte[] body = new byte[expected.Length];
                for (int i = 0; i < 2; i++)
                    Array.Copy(pending.Parts[i], Header, body, i * 2048, pending.Parts[i].Length - Header);
                for (int i = 0; i < body.Length; i++)
                    if (body[i] != expected[i]) return;
                MyClipboardHelper.SetClipboard(Encoding.UTF8.GetString(body));
                Show("Two parts verified, " + body.Length + " bytes. Paste to check.");
                return;
            }
            if (bytes[3] != 1) return;
            _pending.Remove(kind);
            if (kind == Request.Hello || kind == Request.Toggle)
            {
                if (bytes.Length != Header + 1 || bytes[Header] > 1) return;
                if (kind == Request.Hello) _hello.Received(_ticks);
                if (!_noticed || kind == Request.Toggle)
                    Show("Probe switch " + (bytes[Header] == 1 ? "on" : "off") + ". Admin test only.");
                _noticed = true;
            }
            else if (kind == Request.Tool)
                Show(Encoding.UTF8.GetString(bytes, Header, bytes.Length - Header));
            else if (pending.Selection == Choice())
            {
                if (bytes.Length == Header) { Show("No clear grid target within 150 m."); return; }
                if (bytes.Length < Header + 21) return;
                var cell = new Vector3I(BitConverter.ToInt32(bytes, Header + 8),
                    BitConverter.ToInt32(bytes, Header + 12), BitConverter.ToInt32(bytes, Header + 16));
                string text = Encoding.UTF8.GetString(bytes, Header + 21, bytes.Length - Header - 21);
                IMyEntity entity;
                if (!MyAPIGateway.Entities.TryGetEntityById(BitConverter.ToInt64(bytes, Header), out entity)
                    || !(entity is IMyCubeGrid) || entity.Closed || entity.MarkedForClose)
                    Show("Server hit outside local grid list.\n" + text);
                else
                    DisplayHit((IMyCubeGrid)entity, cell, bytes[Header + 20] == 1, text);
            }
        }
    }
}
