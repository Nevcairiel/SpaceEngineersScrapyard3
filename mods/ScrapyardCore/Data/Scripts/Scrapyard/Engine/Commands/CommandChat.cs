using System;

namespace Scrapyard.Engine.Commands
{
    /// <summary>One ticket per client session. Only an unticketed refusal needs a pending request.</summary>
    public sealed class CommandChat
    {
        public const string NoTicket = "-";
        public const string AdminsOnly = "Scrapyard commands are for the admins of this server";
        private const string Author = "SY";

        private readonly string _ticket = CommandWire.NewTicket(new Random());
        private readonly Func<byte[], bool> _send;
        private readonly Action<string, string> _display;
        private readonly Action<Exception> _failed;
        private bool _asked;
        public Action<AdminCommand> Copy;
        public Action<AdminCommand, string> Measure;

        public CommandChat(Func<byte[], bool> send, Action<string, string> display, Action<Exception> failed)
        {
            _send = send;
            _display = display;
            _failed = failed;
        }

        public void Entered(string text, ref bool sendToOthers)
        {
            AdminCommand command;
            string error;
            bool measure;
            if (!AdminCommands.TryParse(CommandCatalogue.Default, text, out command, out error, out measure) && error == null)
                return;

            sendToOthers = false;
            if (measure && Measure != null)
            {
                Measure(command, error);
                return;
            }
            if (!measure && command != null && command.Copy && Copy != null)
            {
                Copy(command);
                return;
            }
            bool pending = _asked;
            _asked = true;
            Exception failure = null;
            try
            {
                if (_send(CommandWire.Pack(_ticket, text)))
                    return;
            }
            catch (Exception e)
            {
                failure = e;
            }

            // A host can receive its answer inside the send, even if the send then fails.
            bool unanswered = _asked;
            if (unanswered)
                _asked = pending;
            _failed(failure);
            if (unanswered)
                _display(Author, CommandWire.Error("Could not send command."));
        }

        public void Received(byte[] data)
        {
            string ticket, text;
            if (!CommandWire.TryUnpack(data, out ticket, out text))
                return;
            Accept(ticket, text);
        }

        public void Accept(string ticket, string body)
        {
            if (ticket != _ticket)
            {
                if (!_asked || ticket != NoTicket || body != AdminsOnly) return;
                body = CommandWire.Error(body);
            }
            _asked = false;
            _display(Author, body);
        }
    }
}
