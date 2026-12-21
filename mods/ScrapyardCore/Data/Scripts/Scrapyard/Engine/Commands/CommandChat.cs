using System;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Reports;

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
        public Action Invalid;
        public Action<AdminCommand> Copy;
        public Action<AdminCommand, string> Measure, Ground, Loot;

        public CommandChat(Func<byte[], bool> send, Action<string, string> display, Action<Exception> failed)
        {
            _send = send;
            _display = display;
            _failed = failed;
        }

        // All clipboard producers must agree on which command is current,
        // even when a syntax error is routed to the text command channel.
        public void BindAuthoring(GroundClient ground, MeasureClient measure, ReportClient reports, LootClient loot = null)
        {
            // A report can finish between a handheld click and the next simulation update.
            Action retireCopies = () => { reports.Cancel(); loot?.CancelCopy(); };
            measure.Controls?.Bind(ground, loot, retireCopies);
            if (ground != null) ground.Input.RetireCopies = retireCopies;
            Loot = (command, error) =>
            {
                if (error != null) _display(Author, CommandWire.Error(error));
                else if (loot == null) _display(Author, "Loot authoring unavailable.");
                else loot.Command(command.Loot, command.Id);
            };
            Invalid = () =>
            {
                loot?.CancelCopy();
                ground?.CancelCopy();
                measure.CancelCopy();
                reports.Cancel();
            };
            Ground = (command, error) =>
            {
                loot?.CancelCopy();
                if (error == null && command != null && command.Ground == GroundAction.Inspect)
                    measure.LeaveTool(false);
                ground?.Request(command, error);
            };
            Measure = (command, error) =>
            {
                loot?.CancelCopy();
                if (command != null && error == null) ground?.LeaveTool();
                ground?.CancelCopy();
                measure.Request(command, error);
            };
            Copy = command =>
            {
                loot?.CancelCopy();
                ground?.CancelCopy();
                measure.CancelCopy();
                reports.Request(command);
            };
        }

        public void Entered(string text, ref bool sendToOthers)
        {
            AdminCommand command;
            string error;
            CommandKind? route;
            if (!AdminCommands.TryParse(CommandCatalogue.Default, text, out command, out error, out route) && error == null)
                return;

            sendToOthers = false;
            if (error != null) Invalid?.Invoke();
            if (route == CommandKind.Loot)
            {
                if (Loot != null) Loot(command, error);
                else _display(Author, "Loot authoring unavailable.");
                return;
            }
            if (route == CommandKind.Ground && Ground != null)
            {
                Ground(command, error);
                return;
            }
            if (route == CommandKind.Measure && Measure != null)
            {
                Measure(command, error);
                return;
            }
            if (route != CommandKind.Measure && route != CommandKind.Ground && command != null && command.Copy && Copy != null)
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
