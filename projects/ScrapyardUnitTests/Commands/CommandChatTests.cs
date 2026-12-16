using System;
using System.Collections.Generic;
using Scrapyard.Engine.Commands;
using Xunit;

namespace Scrapyard.UnitTests.Commands
{
    public class CommandChatTests
    {
        private readonly List<string> _shown = new List<string>();
        private readonly List<string> _sent = new List<string>();
        private readonly List<Exception> _faults = new List<Exception>();
        private readonly CommandChat _chat;
        private string _ticket;
        private Func<bool> _result = () => true;
        private bool _forward;

        public CommandChatTests()
        {
            _chat = new CommandChat(Send, (author, text) => _shown.Add(author + "|" + text), _faults.Add);
        }

        private bool Send(byte[] packet)
        {
            Assert.False(_forward);
            string ticket, text;
            Assert.True(CommandWire.TryUnpack(packet, out ticket, out text));
            Assert.Equal(16, ticket.Length);
            if (_ticket != null)
                Assert.Equal(_ticket, ticket);
            _ticket = ticket;
            _sent.Add(text);
            return _result();
        }

        private void Enter(string text)
        {
            _forward = true;
            _chat.Entered(text, ref _forward);
            Assert.False(_forward);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HostAndGuestValidateBeforeLabeling(bool local)
        {
            void Receive(string ticket, string body)
            {
                if (local) _chat.Accept(ticket, body);
                else _chat.Received(CommandWire.Pack(ticket, body));
            }
            Receive("-", CommandChat.AdminsOnly);
            Enter("/sy director");
            Receive("-", "ERROR  " + CommandChat.AdminsOnly);
            Receive("wrong", "WARNING  wrong");
            Assert.Empty(_shown);
            Receive("-", CommandChat.AdminsOnly);
            Receive("-", CommandChat.AdminsOnly);
            Assert.Equal("SY|ERROR  " + CommandChat.AdminsOnly, Assert.Single(_shown));
            Receive(_ticket, "WARNING  late");
            Assert.Equal("SY|WARNING  late", _shown[1]);
        }

        private void Refuse()
        {
            _chat.Received(CommandWire.Pack("-", CommandChat.AdminsOnly));
        }

        [Theory]
        [InlineData("hello", true)]
        [InlineData("already handled", false)]
        [InlineData("/system", true)]
        [InlineData("/other", true)]
        [InlineData("try /sy", true)]
        public void OrdinaryChatPassesThrough(string text, bool forward)
        {
            _forward = forward;
            _chat.Entered(text, ref _forward);
            Assert.Equal(forward, _forward);
            Assert.Empty(_sent);
            Assert.Empty(_shown);
        }

        [Fact]
        public void OriginalInputIsPrivateWithoutAnEchoAndLateAnswersStillDisplay()
        {
            Enter("  /Sy  ");
            Enter("/sy director maybe");
            Assert.Equal(new[] { "  /Sy  ", "/sy director maybe" }, _sent);
            Assert.Empty(_shown);
            _chat.Received(CommandWire.Pack(_ticket, "Commands\none\ntwo"));
            Refuse();
            _chat.Received(CommandWire.Pack(_ticket, "later"));
            Assert.Equal(new[] { "SY|Commands\none\ntwo", "SY|later" }, _shown);
            Assert.Empty(_faults);
        }

        [Fact]
        public void OnlyAnExactRefusalCanSpendAPendingRequestWithoutItsTicket()
        {
            Refuse();
            Enter("/sy help");
            _chat.Received(null);
            _chat.Received(new byte[] { 1, 2 });
            _chat.Received(CommandWire.Pack("wrong", CommandChat.AdminsOnly));
            _chat.Received(CommandWire.Pack(_ticket, new string('x', 1984)));
            _chat.Received(CommandWire.Pack("-", CommandChat.AdminsOnly + "\n"));
            Assert.Empty(_shown);
            Refuse();
            Refuse();
            Enter("/sy");
            Assert.Equal(2, _sent.Count);
            Assert.Equal(new[] { "SY|ERROR  " + CommandChat.AdminsOnly }, _shown);
            _chat.Received(CommandWire.Pack(_ticket, "promoted"));
            Assert.Equal("SY|promoted", _shown[1]);
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void SendFailureRestoresPriorRefusalEligibility(bool throws, bool prior)
        {
            if (prior)
                Enter("/sy");
            var fault = new InvalidOperationException();
            _result = () =>
            {
                if (throws)
                    throw fault;
                return false;
            };
            Enter("/sy clusters");
            Assert.Equal(prior ? 2 : 1, _sent.Count);
            Assert.Same(throws ? fault : null, Assert.Single(_faults));
            Assert.Equal(new[] { "SY|ERROR  Could not send command." }, _shown);
            Refuse();
            Assert.Equal(prior ? 2 : 1, _shown.Count);
            if (prior)
                Assert.Equal("SY|ERROR  " + CommandChat.AdminsOnly, _shown[1]);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public void SynchronousHostOrRemoteAnswerWinsOverFailure(bool host, bool throws)
        {
            _result = () =>
            {
                if (host)
                    _chat.Accept(_ticket, "first\nsecond");
                else
                    _chat.Received(CommandWire.Pack(_ticket, "first\nsecond"));
                if (throws)
                    throw new InvalidOperationException();
                return false;
            };
            Enter("/sy");
            Refuse();
            Assert.Single(_faults);
            Assert.Equal(new[] { "SY|first\nsecond" }, _shown);
        }

        [Fact]
        public void TheFirstSendCanBeRefusedBeforeItReturns()
        {
            _result = () => { Refuse(); return true; };
            Enter("/sy");
            Refuse();
            Assert.Equal(new[] { "SY|ERROR  " + CommandChat.AdminsOnly }, _shown);
        }
    }
}
