using System;
using Sandbox.ModAPI;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Signals;
using Scrapyard.Game;
using Scrapyard.Game.Commands;

namespace Scrapyard.Tests.Cases
{
    /// <summary>Exercise the actual secure handlers. The dedicated server's local sender is zero.</summary>
    public sealed class SignalSessionTest : IGameTest
    {
        public string Name { get { return "signal-session"; } }
        public int TimeoutTicks { get { return 1; } }

        public GameTestStatus Update(GameTestContext context)
        {
            ScrapyardSession session;
            if (!MyAPIGateway.Session.TryGetComponentByInterfaceType(out session) ||
                !session.CommandsListening || !session.SignalsListening || session.HasSignalClient || session.HasMeasureView)
                return Fail(context, "expected both handlers and no signal or measurement display");

            var multiplayer = MyAPIGateway.Multiplayer;
            long rejected = session.SignalRejections;
            if (!multiplayer.SendMessageToServer(SignalWire.Channel, SignalWire.Register(Guid.NewGuid()), true) ||
                session.SignalRejections != rejected + 1 || session.SignalRegistrations != 0 || session.SignalReplies != 0)
                return Fail(context, "expected one synchronous rejection and no registrations or replies");

            byte[] request = CommandWire.Pack("0123456789ABCDEF", "/sy help");
            if (!multiplayer.SendMessageToServer(CommandServer.Channel, request, true) || session.LocalRefusals != 1)
                return Fail(context, "expected one unticketed command refusal for sender zero");
            if (!multiplayer.SendMessageToServer(CommandServer.Channel, request, true) || session.LocalRefusals != 1 ||
                session.SignalRejections != rejected + 1)
                return Fail(context, "repeat refusal or command reached signal handler");
            return GameTestStatus.Passed;
        }

        private static GameTestStatus Fail(GameTestContext context, string message)
        {
            context.Message = message;
            return GameTestStatus.Failed;
        }
    }
}
