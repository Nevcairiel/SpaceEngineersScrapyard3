using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.SignalProbe
{
    /// <summary>Disposable test world's only mod. No saved state or changes to entities.</summary>
    [MySessionComponentDescriptor(MyUpdateOrder.BeforeSimulation)]
    public sealed partial class SignalProbe : MySessionComponentBase
    {
        private const ushort Channel = 21339;
        private const string Build = "probe-02";
        private const int RetryTicks = 120;

        private long _tick;
        private bool _server, _display, _listening, _chat, _unloaded;
        private readonly HashSet<string> _errors = new HashSet<string>();

        public override void UpdateBeforeSimulation()
        {
            if (_unloaded)
                return;
            try
            {
                _tick++;
                if (!_listening)
                {
                    _server = MyAPIGateway.Session.IsServer;
                    _display = !MyAPIGateway.Utilities.IsDedicated;
                    MyAPIGateway.Multiplayer.RegisterSecureMessageHandler(Channel, Received);
                    _listening = true;
                    Log(Build + " registered, server=" + _server + " display=" + _display +
                        " mod=" + ModContext.ModId + " path=" + ModContext.ModPath);
                }
                if (_server)
                    SendDue();
                if (_display)
                    UpdateClient();
            }
            catch (Exception e)
            {
                Error("update", e);
            }
        }

        private void Received(ushort channel, byte[] bytes, ulong sender, bool fromServer)
        {
            if (_unloaded || channel != Channel)
                return;
            try
            {
                int part;
                ProbePacket packet = ProbePacket.Read(bytes, out part);
                if (packet == null)
                {
                    Log("rejected invalid length, header or payload");
                    return;
                }
                Log("received " + packet.Description(part) + " fromServer=" + fromServer + " pattern OK");
                if (_server && packet.Join == 0)
                    Answer(sender, packet);
                else if (!_server && fromServer && packet.Join > 0)
                    Accept(packet, part);
            }
            catch (Exception e)
            {
                Error("receive", e);
            }
        }

        // One outstanding split per sender. The second half is abandoned on a new
        // request, a different connection nonce or session unload.
        private sealed class Peer
        {
            public long Nonce;
            public int Join;
            public int Sequence;
            public Vector3D Point;
            public ProbePacket Pending;
            public long Due;
        }

        private readonly Dictionary<ulong, Peer> _peers = new Dictionary<ulong, Peer>();
        private readonly List<IMyPlayer> _players = new List<IMyPlayer>();
        private int _joins;

        private IMyCharacter Character(ulong sender)
        {
            _players.Clear();
            MyAPIGateway.Players.GetPlayers(_players);
            foreach (IMyPlayer player in _players)
            {
                if (player.IsBot || player.SteamUserId != sender)
                    continue;
                IMyCharacter character = player.Character;
                if (Alive(character))
                    return character;
            }
            return null;
        }

        private static bool Alive(IMyCharacter character)
        {
            return character != null && !character.Closed && !character.MarkedForClose && !character.IsDead;
        }

        private void Answer(ulong sender, ProbePacket request)
        {
            Peer peer;
            _peers.TryGetValue(sender, out peer);
            bool fresh = peer == null || request.Nonce != peer.Nonce;
            if (!fresh && request.Sequence <= peer.Sequence)
            {
                Log("ignored stale request #" + request.Sequence + " last=" + peer.Sequence);
                return;
            }

            if (fresh || request.Test == Test.Show)
            {
                IMyCharacter character = Character(sender);
                if (character == null)
                {
                    Log("waiting for sender's live character #" + request.Sequence);
                    return;
                }

                MatrixD frame = character.WorldMatrix;
                Vector3D forward = request.Test == Test.Show ? request.Vector : frame.Forward;
                // The probe client sends a unit vector. Check its length before normalising.
                double squared = forward.LengthSquared();
                if (!(squared > 0.99 && squared < 1.01) || !frame.Translation.IsValid())
                {
                    Log("ignored invalid direction or character position #" + request.Sequence);
                    return;
                }
                if (fresh)
                {
                    peer = new Peer { Nonce = request.Nonce, Join = ++_joins };
                    _peers[sender] = peer;
                    Log("matched live character, join=" + peer.Join);
                }
                peer.Point = frame.Translation + Vector3D.Normalize(forward) * 5000;
            }

            peer.Sequence = request.Sequence;
            var reply = new ProbePacket
            {
                Test = request.Test, Nonce = peer.Nonce, Join = peer.Join, Sequence = peer.Sequence,
                Vector = request.Test == Test.Clear ? Vector3D.Zero : peer.Point
            };
            peer.Pending = request.Test == Test.Split ? reply : null;
            peer.Due = _tick + 60;
            Deliver(sender, reply, 0);
        }

        private void SendDue()
        {
            foreach (var pair in _peers)
            {
                Peer peer = pair.Value;
                if (peer.Pending == null || _tick < peer.Due)
                    continue;
                ProbePacket reply = peer.Pending;
                peer.Pending = null;
                Deliver(pair.Key, reply, 1);
            }
        }

        private void Deliver(ulong sender, ProbePacket reply, int part)
        {
            byte[] bytes = reply.Pack(part);
            string description = reply.Description(part);
            Log("sending " + description);
            if (_display && sender == MyAPIGateway.Multiplayer.MyId)
            {
                // A host has only one handler. Feed the same bytes through the
                // client decoder locally rather than raising a second network event.
                int localPart;
                ProbePacket local = ProbePacket.Read(bytes, out localPart);
                if (local == null)
                    throw new InvalidOperationException("local packet failed validation");
                Log("local " + description + " pattern OK");
                Accept(local, localPart);
            }
            else
                MyAPIGateway.Multiplayer.SendMessageTo(Channel, bytes, sender, true);
            Log("send returned " + description);
        }

        private void Log(string text)
        {
            MyLog.Default.WriteLineAndConsole("SYProbe tick=" + _tick + " " + text);
        }

        private void Error(string where, Exception error)
        {
            if (_errors.Add(where))
                Log("error in " + where + " " + error);
        }

        protected override void UnloadData()
        {
            _unloaded = true;
            _peers.Clear();
            _players.Clear();
            try
            {
                if (_chat)
                    MyAPIGateway.Utilities.MessageEntered -= Entered;
            }
            catch (Exception e)
            {
                Error("remove chat", e);
            }
            try
            {
                if (_listening)
                    MyAPIGateway.Multiplayer.UnregisterSecureMessageHandler(Channel, Received);
                Log("unloaded");
            }
            catch (Exception e)
            {
                Error("unregister", e);
            }
        }
    }
}
