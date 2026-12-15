using System;
using Sandbox.ModAPI;
using Scrapyard.Engine.Commands;
using VRage.Utils;

namespace Scrapyard.Game.Commands
{
    /// <summary>
    /// Where a player types: takes the engine's commands out of the chat and sends them to
    /// the server, and shows the server's replies. Not on a dedicated server, which has no
    /// chat to type in. Game thread only.
    /// </summary>
    public sealed class CommandClient
    {
        public const string NoTicket = CommandChat.NoTicket;

        private readonly CommandChat _chat = new CommandChat(
            data => MyAPIGateway.Multiplayer.SendMessageToServer(CommandServer.Channel, data),
            (author, body) => MyAPIGateway.Utilities.ShowMessage(author, body),
            e => MyLog.Default.WriteLineAndConsole("Scrapyard: error: sending command failed" + (e == null ? "" : ": " + e)));

        public Action<AdminCommand> Copy
        {
            set { _chat.Copy = value; }
        }

        public Action<AdminCommand, string> Measure
        {
            set { _chat.Measure = value; }
        }

        public CommandClient()
        {
            MyAPIGateway.Utilities.MessageEntered += Entered;
        }

        public void Unload()
        {
            MyAPIGateway.Utilities.MessageEntered -= Entered;
        }

        // Every line anyone types here. Whether the one who typed may give commands is the
        // server's to say. The game calls it for every line of the chat, so it throws
        // nothing: what fails is logged, and a line not yet taken out is left to the chat.
        private void Entered(string text, ref bool sendToOthers)
        {
            try
            {
                _chat.Entered(text, ref sendToOthers);
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole("Scrapyard: error: taking a line of the chat failed: " + e);
            }
        }

        // Direct reply to the local player on a host.
        public void Show(string body)
        {
            _chat.Show(body);
        }

        public void Received(byte[] data)
        {
            _chat.Received(data);
        }
    }
}
