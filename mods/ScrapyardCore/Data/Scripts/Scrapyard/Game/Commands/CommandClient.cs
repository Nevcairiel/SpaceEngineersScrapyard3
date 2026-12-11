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
        /// <summary>Who the replies are from, in the chat.</summary>
        private const string Author = "Scrapyard";

        // Sent with every command of this session; the server's answers carry it.
        private readonly string _ticket = CommandWire.NewTicket(new Random());

        // A command was sent and nothing has come back for it yet.
        private bool _asked;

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
                AdminCommand command;
                string error;
                if (!AdminCommands.TryParse(text, out command, out error) && error == null)
                    return;

                // Not into the chat. The game then does not show the line to the one who typed it either.
                sendToOthers = false;
                MyAPIGateway.Utilities.ShowMessage(Author, "> " + text.Trim());
                _asked = true;
                MyAPIGateway.Multiplayer.SendMessageToServer(CommandServer.Channel, CommandWire.Pack(_ticket, text));
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole("Scrapyard: error: taking a line of the chat failed: " + e);
            }
        }

        /// <summary>A line of the server's answer, on the machine that is the server itself.</summary>
        public void Show(string line)
        {
            MyAPIGateway.Utilities.ShowMessage(Author, line);
        }

        /// <summary>
        /// A message the game says is from the server. Shown when it carries this client's
        /// ticket: the server passes on what other clients broadcast, too. The one line
        /// that comes without a ticket is the refusal, word for word, and only as the
        /// first answer to a command sent from here.
        /// </summary>
        public void Received(byte[] data)
        {
            string ticket, text;
            if (!CommandWire.TryUnpack(data, out ticket, out text))
                return;
            if (ticket == _ticket || _asked && ticket == NoTicket && text == CommandServer.AdminsOnly)
            {
                _asked = false;
                Show(text);
            }
        }

        /// <summary>What a line without a ticket is sent under.</summary>
        public const string NoTicket = "-";
    }
}
