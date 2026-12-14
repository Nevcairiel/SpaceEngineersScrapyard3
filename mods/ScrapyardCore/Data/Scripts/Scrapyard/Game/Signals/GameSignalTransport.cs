using System;
using Sandbox.ModAPI;
using Scrapyard.Engine.Signals;

namespace Scrapyard.Game.Signals
{
    public sealed class GameSignalTransport : ISignalTransport
    {
        public ulong LocalPlayerId
        {
            get
            {
                var player = MyAPIGateway.Session.LocalHumanPlayer;
                return player == null ? 0 : player.SteamUserId;
            }
        }

        public void Listen(Action<ushort, byte[], ulong, bool> handler)
        {
            MyAPIGateway.Multiplayer.RegisterSecureMessageHandler(SignalWire.Channel, handler);
        }

        public void StopListening(Action<ushort, byte[], ulong, bool> handler)
        {
            MyAPIGateway.Multiplayer.UnregisterSecureMessageHandler(SignalWire.Channel, handler);
        }

        public bool Request(byte[] bytes)
        {
            return MyAPIGateway.Multiplayer.SendMessageToServer(SignalWire.Channel, bytes, true);
        }

        public bool Reply(ulong recipient, byte[] bytes)
        {
            return MyAPIGateway.Multiplayer.SendMessageTo(SignalWire.Channel, bytes, recipient, true);
        }
    }
}
