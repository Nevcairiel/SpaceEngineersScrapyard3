using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Reports;
using Scrapyard.Engine.Signals;
using Xunit;

namespace Scrapyard.UnitTests.Reports
{
    public class ReportTransferTests
    {
        private readonly Guid _key = Guid.NewGuid();
        private readonly List<byte[]> _out = new List<byte[]>();
        private readonly List<string> _chat = new List<string>(), _copies = new List<string>(), _hud = new List<string>();
        private bool _admin = true, _throw;
        private Action _duringAccess;
        private readonly ReportClient _client;

        public ReportTransferTests()
        {
            _client = new ReportClient(data => { _out.Add(data); return true; }, () =>
                {
                    var action = _duringAccess;
                    _duringAccess = null;
                    action?.Invoke();
                    return _admin;
                },
                _chat.Add, text => { if (_throw) throw new Exception(); _copies.Add(text); }, _hud.Add);
            _client.Update(_key);
        }

        private static AdminCommand Parse(string text)
        {
            Assert.True(AdminCommands.TryParse("/sy " + text, out var c, out var error), error);
            return c;
        }

        private ReportRequest Ask(string command = "content")
        {
            _client.Request(Parse(command));
            return Assert.IsType<ReportRequest>(ReportWire.Read(_out.Last(), _key));
        }

        private void Ticks(int n)
        {
            for (int i = 0; i < n; i++) _client.Update(_key);
        }

        [Theory]
        [InlineData(false, true)]
        [InlineData(true, true)]
        [InlineData(true, false)]
        public void ReportRetiredDuringAccessCannotWriteOrEraseItsSuccessor(bool replace, bool allowed)
        {
            var old = Ask();
            ReportRequest next = null;
            _duringAccess = () =>
            {
                if (replace) next = Ask("errors");
                else _client.Cancel();
                _admin = allowed;
            };
            _client.Receive(ReportWire.Part(old, new byte[] { 65 }, 0), true);
            Assert.Empty(_copies);
            Assert.Empty(_hud);
            if (!replace) return;
            _admin = true;
            _client.Receive(ReportWire.Part(next, new byte[] { 66 }, 0), true);
            Assert.Equal("B", Assert.Single(_copies));
        }

        [Theory]
        [InlineData("content", ReportOperation.Content, null, 0)]
        [InlineData("errors", ReportOperation.Errors, null, 0)]
        [InlineData("DiAg", ReportOperation.Diagnostics, null, 0)]
        [InlineData("diagnostics", ReportOperation.Diagnostics, null, 0)]
        [InlineData("settings", ReportOperation.Settings, null, 0)]
        [InlineData("settings DiReCtOr", ReportOperation.Settings, "Director", 0)]
        [InlineData("show slot theme Farm anchor", ReportOperation.ThemeSlot, "Farm", 0)]
        [InlineData("show slot theme Farm 1", ReportOperation.ThemeSlot, "Farm", 1)]
        [InlineData("show slot structure \"A B\" 2", ReportOperation.StructureSlot, "A B", 2)]
        [InlineData("show structure S", ReportOperation.Structure, "S", 0)]
        [InlineData("show theme T", ReportOperation.Theme, "T", 0)]
        [InlineData("show pool P", ReportOperation.Pool, "P", 0)]
        public void TypedSelectorRoundTrip(string command, ReportOperation operation, string name, int slot)
        {
            var r = Ask(command);
            Assert.Equal(operation, r.Operation);
            Assert.Equal(name, r.Name);
            Assert.Equal(slot, r.Slot);
            Assert.Null(ReportWire.Read(_out.Last(), Guid.NewGuid()));
        }

        [Theory]
        [InlineData("settings Logging.Debug true")]
        [InlineData("settings Logging.Debug")]
        [InlineData("settings reset Logging.Debug")]
        [InlineData("debug off")]
        [InlineData("director")]
        public void OrdinaryCommandsDoNotCancelAnInspection(string line)
        {
            var r = Ask("show theme A");
            Assert.Null(ReportRequest.Create(Parse(line), _key, 1));
            int sent = 0;
            var chat = new CommandChat(_ => { sent++; return true; }, (_, __) => { }, _ => { }) { Copy = _client.Request };
            bool echo = true;
            chat.Entered("/sy " + line, ref echo);
            Assert.False(echo);
            Assert.Equal(1, sent);
            _client.Receive(ReportWire.Part(r, new byte[] { 65 }, 0), true);
            Assert.Equal("A", Assert.Single(_copies));
            echo = true;
            chat.Entered("/sy settings", ref echo);
            Assert.False(echo);
            Assert.Equal(1, sent);
            Assert.Equal(ReportOperation.Settings, ReportWire.Read(_out.Last(), _key).Operation);
        }

        [Fact]
        public void ForgedSelectorsDoNotBecomeCommands()
        {
            var r = Ask("settings");
            foreach (var suffix in new[] { "Director.Enabled false", "Unknown", "Director\0", "reset Director.Enabled" })
                Assert.Null(ReportWire.Read(_out.Last().Concat(Encoding.UTF8.GetBytes(suffix)).ToArray(), _key));
            Assert.Null(ReportWire.Read(_out.Last().Concat(new byte[] { 255 }).ToArray(), _key));
            var packet = ReportWire.Request(r);
            packet[ReportWire.Ticket] = 1;
            Assert.Null(ReportWire.Read(packet, _key));
            packet[ReportWire.Ticket - 1] = 255;
            Assert.Null(ReportWire.Read(packet, _key));
            Assert.Null(ReportWire.Read(new byte[4097], _key));
        }

        [Fact]
        public void AllSixtyFourPartsReassembleInReverseAtExactLimit()
        {
            var request = Ask();
            string value = new string('a', 3839) + "🚀" + new string('b', ReportText.Limit - 3843);
            byte[] data = Encoding.UTF8.GetBytes(value);
            Assert.Equal(ReportText.Limit, data.Length);
            for (int i = 63; i >= 0; i--)
            {
                Assert.Empty(_copies);
                var part = ReportWire.Part(request, data, i);
                Assert.InRange(part.Length, 1, 4096);
                _client.Receive(part, true);
            }
            _client.Receive(ReportWire.Part(request, data, 0), true);
            Assert.Equal(value, Assert.Single(_copies));
            Assert.Equal(ReportClient.Sent, Assert.Single(_hud));
            var text = new ReportText();
            text.Line(new string('x', ReportText.Limit));
            Assert.Null(ReportResult.Done(text).Text);
        }

        [Theory]
        [InlineData("duplicate")]
        [InlineData("oversized")]
        [InlineData("wrong total")]
        [InlineData("count")]
        [InlineData("index")]
        [InlineData("short")]
        [InlineData("nul")]
        [InlineData("utf8")]
        [InlineData("expired")]
        [InlineData("reconnect")]
        [InlineData("unload")]
        [InlineData("role")]
        public void RejectWholeTransfer(string fault)
        {
            var r = Ask();
            var data = Enumerable.Repeat((byte)65, 3850).ToArray();
            var first = ReportWire.Part(r, data, 0);
            var last = ReportWire.Part(r, data, 1);
            _client.Receive(first, true);
            switch (fault)
            {
                case "duplicate": _client.Receive(first, true); break;
                case "oversized": Array.Resize(ref first, 4097); _client.Receive(first, true); break;
                case "wrong total": last = ReportWire.Part(r, data.Take(3849).ToArray(), 1); break;
                case "count": last[ReportWire.Ticket + 4] = 65; break;
                case "index": last[ReportWire.Ticket + 5] = 2; break;
                case "short": last = last.Take(last.Length - 1).ToArray(); break;
                case "nul": last[ReportWire.Header] = 0; break;
                case "utf8": last[ReportWire.Header] = 255; break;
                case "expired": Ticks(600); break;
                case "reconnect": _client.Update(Guid.NewGuid()); break;
                case "unload": _client.Unload(); break;
                case "role": _admin = false; break;
            }
            _client.Receive(last, true);
            _admin = true;
            _client.Receive(ReportWire.Part(r, data, 1), true);
            Assert.Empty(_copies);
            Assert.Empty(_hud);
        }

        [Fact]
        public void EmptyResultOnlyCompletesTheMatchingCleanErrorsRequest()
        {
            var stale = ReportWire.Empty(Ask("errors"));
            var now = ReportWire.Empty(Ask("errors"));
            _client.Receive(stale, true);
            _client.Receive(now, false);
            Assert.Empty(_chat);
            _client.Receive(now, true);
            _client.Receive(now, true);
            Ticks(600);
            Assert.Equal("No errors or warnings.", Assert.Single(_chat));
            Assert.Empty(_copies);
            Assert.Empty(_hud);
        }

        [Theory]
        [InlineData("content")]
        [InlineData("payload")]
        [InlineData("partial")]
        [InlineData("revoked")]
        public void RejectMisplacedEmptyEnvelope(string fault)
        {
            var request = Ask(fault == "content" ? "content" : "errors");
            byte[] empty = ReportWire.Empty(request);
            if (fault == "partial") _client.Receive(ReportWire.Part(request, new byte[4000], 0), true);
            if (fault == "payload") Array.Resize(ref empty, empty.Length + 1);
            if (fault == "revoked") _admin = false;
            _client.Receive(empty, true);
            _admin = true;
            _client.Receive(ReportWire.Part(request, new byte[] { 65 }, 0), true);
            if (fault == "revoked") Assert.Empty(_chat);
            else Assert.StartsWith("ERROR  Invalid report.", Assert.Single(_chat));
            Assert.Empty(_copies);
            Assert.Empty(_hud);
        }

        [Theory]
        [InlineData(true, true)]
        [InlineData(true, false)]
        [InlineData(false, false)]
        public void DenialConsumesOnlyTheRefusedRequestBeforeCallbacks(bool reenter, bool promote)
        {
            _admin = false;
            ReportClient client = null;
            client = new ReportClient(data => { _out.Add(data); return true; }, () => _admin, line =>
            {
                _chat.Add(line);
                if (reenter)
                {
                    _admin = promote;
                    client.Request(Parse("diag"));
                }
            }, _copies.Add, _hud.Add);
            client.Update(_key);
            client.Request(Parse("content"));
            var denial = ReportWire.Control(ReportPacket.Denied, _key);
            client.Receive(denial, true);
            client.Receive(denial, true);
            _admin = true;
            if (reenter)
            {
                var current = ReportWire.Read(_out.Last(), _key);
                client.Receive(ReportWire.Part(current, new byte[] { 65 }, 0), true);
                Assert.Equal("A", Assert.Single(_copies));
            }
            for (int i = 0; i < 601; i++) client.Update(_key);
            Assert.Equal("ERROR  " + CommandChat.AdminsOnly, Assert.Single(_chat));
        }

        [Fact]
        public void DenialAppliesOncePerConnection()
        {
            _admin = false;
            foreach (var key in new[] { _key, Guid.NewGuid() })
            {
                _client.Update(key);
                _client.Request(Parse("diag"));
                var denial = ReportWire.Control(ReportPacket.Denied, key);
                _client.Receive(denial, true);
                _client.Request(Parse("content"));
                _client.Receive(denial, true);
            }
            Assert.Equal(2, _chat.Count);
            Assert.All(_chat, line => Assert.Equal("ERROR  " + CommandChat.AdminsOnly, line));
        }

        [Fact]
        public void TimeoutDoesNotAnnounceARefusalAndPromotionIsImmediate()
        {
            _admin = false;
            Ask();
            Ticks(600);
            Assert.Empty(_chat);
            _admin = true;
            Ask();
            _client.Receive(ReportWire.Control(ReportPacket.Denied, _key), true);
            Ticks(600);
            Assert.Contains("timed out", Assert.Single(_chat));
        }

        [Theory]
        [InlineData("show theme Farm", "show theme Yard")]
        [InlineData("settings Director", "settings Signals")]
        public void FailureOfNewerRequestDoesNotReviveOldOne(string old, string next)
        {
            var r = Ask(old);
            var now = Ask(next);
            var bytes = Encoding.UTF8.GetBytes("private");
            _client.Receive(ReportWire.Part(r, bytes, 0), true);
            _client.Receive(ReportWire.Part(now, bytes, 0), false);
            _client.Receive(ReportWire.Problem(r, "stale"), true);
            _client.Receive(ReportWire.Problem(now, "missing"), true);
            _client.Receive(ReportWire.Part(now, bytes, 0), true);
            Assert.Empty(_copies);
            Assert.Equal("ERROR  missing", Assert.Single(_chat));
        }

        [Fact]
        public void OnlyAnExplicitRetryCanRecoverClipboardFailure()
        {
            _throw = true;
            var packet = ReportWire.Part(Ask(), new byte[] { 65 }, 0);
            _client.Receive(packet, true);
            _throw = false;
            _client.Receive(packet, true);
            Assert.Empty(_copies);
            Assert.Empty(_hud);
            _client.Receive(ReportWire.Part(Ask(), new byte[] { 66 }, 0), true);
            Assert.Equal("B", Assert.Single(_copies));
            Assert.Single(_hud);
        }

        [Fact]
        public void SynchronousHostWinsEvenIfSendThenThrows()
        {
            ReportClient host = null;
            host = new ReportClient(data =>
            {
                var request = ReportWire.Read(data, _key);
                if (request != null) host.Receive(ReportWire.Part(request, new byte[] { 65 }, 0), true);
                throw new Exception();
            }, () => true, _chat.Add, _copies.Add, _hud.Add);
            host.Update(_key);
            host.Request(Parse("errors"));
            Assert.Single(_copies);
            Assert.Empty(_chat);
        }

        [Fact]
        public void ReadyRetriesAcrossMissingListenerAndDelayedValidation()
        {
            var peer = new ReportPeer(_key);
            bool? errors = null;
            int sent = 0;
            var server = new ReportServer(id => peer, _ => true, _ => false, () => errors, _ => null,
                (_, b) => { if (++sent == 1) return false; _client.Receive(b, true); return true; });
            byte[] ready = _out.Single();
            server.Receive(1, false, 0, ready);
            errors = true;
            _client.Receive(ReportWire.Control(ReportPacket.Notice, Guid.NewGuid()), true);
            _client.Receive(ReportWire.Control(ReportPacket.Notice, _key), false);
            for (int i = 0; i < 360; i++)
            {
                server.Update();
                int before = _out.Count;
                Ticks(1);
                if (_out.Count != before) server.Receive(1, false, 0, _out.Last());
            }
            Assert.Equal(2, sent);
            _client.Receive(ReportWire.Control(ReportPacket.Notice, _key), true);
            _client.Update(Guid.NewGuid());
            Assert.Equal("ERROR  " + ReportClient.Notice, Assert.Single(_chat));
            Assert.Empty(_copies);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public void NoNoticeOnCleanLoadOrToVisitor(bool admin, bool errors)
        {
            _admin = admin;
            var peer = new ReportPeer(_key);
            var server = new ReportServer(_ => peer, _ => _admin, _ => false, () => errors, _ => null,
                (_, b) => { _client.Receive(b, true); return true; });
            server.Receive(1, false, 0, _out.First());
            _admin = true;
            Ticks(1800);
            Assert.Empty(_chat);
            Assert.Single(_out);
        }

        [Fact]
        public void TwoAdminsReceiveOnlyTheirOwnDataAndAVisitorIsRefusedOnce()
        {
            var peers = new Dictionary<ulong, ReportPeer>();
            var refused = new HashSet<ulong>();
            var replies = new List<Tuple<ulong, byte[]>>();
            var server = new ReportServer(id => peers[id], id => id != 3, refused.Add, () => false,
                r => { var text = new ReportText(); text.Line(r.Name); return ReportResult.Done(text); },
                (id, data) => { replies.Add(Tuple.Create(id, data)); return true; });
            for (ulong id = 1; id <= 3; id++)
            {
                var peer = peers[id] = new ReportPeer(Guid.NewGuid());
                var r = ReportRequest.Create(Parse("show theme T" + id), peer.Key, 1);
                server.Receive(id, true, 0, ReportWire.Request(r));
                server.Receive(id, false, 0, ReportWire.Request(r));
                server.Receive(id, false, 0, ReportWire.Request(r));
            }
            server.Update();
            server.Update();
            Assert.Equal(3, replies.Count);
            foreach (var reply in replies)
            {
                if (reply.Item1 == 3) Assert.True(ReportWire.ControlMatches(reply.Item2, ReportPacket.Denied, peers[3].Key));
                else Assert.Equal("T" + reply.Item1 + "\n", Encoding.UTF8.GetString(reply.Item2.Skip(ReportWire.Header).ToArray()));
            }
        }

        [Fact]
        public void QueueRejectsExcessAndRendersAtMostOncePerUpdate()
        {
            var peers = new Dictionary<ulong, ReportPeer>();
            var sent = new List<ulong>();
            int renders = 0;
            var text = new ReportText();
            text.Line("ok");
            var server = new ReportServer(id => peers[id], _ => true, _ => false, () => false,
                r => { renders++; return ReportResult.Done(text); },
                (id, data) =>
                {
                    Assert.True(ReportWire.Is(data, id == 9 ? ReportPacket.Problem : ReportPacket.Part));
                    sent.Add(id);
                    return true;
                });
            for (ulong id = 1; id <= 9; id++)
            {
                var peer = peers[id] = new ReportPeer(Guid.NewGuid());
                server.Receive(id, false, 0, ReportWire.Request(ReportRequest.Create(Parse("content"), peer.Key, 1)));
            }
            Assert.Equal(9UL, Assert.Single(sent));
            for (int i = 1; i <= 8; i++) { server.Update(); Assert.Equal(i, renders); }
            Assert.Equal(9, sent.Distinct().Count());
        }

        [Fact]
        public void OnlyTheConfirmedCandidateCanConsumeEarlyReady()
        {
            var signals = new SignalServer(new SignalSettings(), null, (_, __) => true, _ => { });
            int sent = 0;
            var server = new ReportServer(signals.ReportsFor, _ => true, _ => false, () => true,
                r => null, (_, data) => { sent++; _client.Receive(data, true); return true; });
            signals.ConnectReports(server);
            signals.Receive(SignalWire.Channel, SignalWire.Register(_key), 1, false);
            server.Receive(1, false, 0, _out.First());
            signals.Receive(SignalWire.Channel, SignalWire.Confirm(_key, 2), 1, false);
            Assert.Equal(0, sent);
            signals.Receive(SignalWire.Channel, SignalWire.Confirm(_key, 1), 1, false);
            signals.Receive(SignalWire.Channel, SignalWire.Confirm(_key, 1), 1, false);
            Assert.Equal(1, sent);
            Assert.Equal("ERROR  " + ReportClient.Notice, Assert.Single(_chat));
        }

        [Theory]
        [InlineData("expired")]
        [InlineData("permission")]
        [InlineData("reentry")]
        [InlineData("send failed")]
        [InlineData("exception")]
        public void RecheckPeerAndPermissionBetweenParts(string fault)
        {
            var peer = new ReportPeer(_key);
            var body = new ReportText();
            body.Line(new string('x', 5000));
            int parts = 0;
            ReportServer server = null;
            server = new ReportServer(_ => peer, _ => _admin, _ => false, () => false, r => ReportResult.Done(body),
                (_, packet) =>
                {
                    if (ReportWire.Is(packet, ReportPacket.Part))
                    {
                        parts++;
                        if (fault == "expired") peer = null;
                        if (fault == "permission") _admin = false;
                        if (fault == "reentry") { Ask("errors"); server.Receive(1, false, 0, _out.Last()); }
                        if (fault == "send failed") return false;
                        if (fault == "exception") throw new Exception();
                    }
                    _client.Receive(packet, true);
                    return true;
                });
            Ask();
            server.Receive(1, false, 0, _out.Last());
            server.Update();
            Assert.Equal(1, parts);
            Assert.Empty(_copies);
            Assert.Empty(_hud);
            if (fault == "send failed" || fault == "exception") Assert.Contains("failed", Assert.Single(_chat));
        }

        [Fact]
        public void DelayedSignalReconfirmationDoesNotCancelAnActiveReport()
        {
            var signals = new SignalServer(new SignalSettings(), null, (_, __) => true, _ => { });
            signals.Receive(SignalWire.Channel, SignalWire.Register(_key), 1, false);
            signals.Receive(SignalWire.Channel, SignalWire.Confirm(_key, 1), 1, false);
            var body = new ReportText();
            body.Line(new string('a', 40000));
            var server = new ReportServer(signals.ReportsFor, _ => true, _ => false, () => false,
                r => ReportResult.Done(body), (_, data) => { _client.Receive(data, true); return true; });
            Ask();
            server.Receive(1, false, 0, _out.Last());
            server.Update();
            Assert.Empty(_copies);
            signals.SetEnabled(true);
            server.Update();
            Assert.Equal(body.ToString(), Assert.Single(_copies));
        }

        [Fact]
        public void ASecondRequestInOneTickIsBusyAndTheNextTickTakesOneAgain()
        {
            var peer = new ReportPeer(_key);
            var replies = new List<byte[]>();
            int renders = 0;
            var text = new ReportText();
            text.Line("ok");
            var server = new ReportServer(_ => peer, _ => true, _ => false, () => false,
                r => { renders++; return ReportResult.Done(text); }, (_, data) => { replies.Add(data); return true; });
            server.Receive(1, false, 0, ReportWire.Request(ReportRequest.Create(Parse("content"), _key, 1)));
            var second = ReportRequest.Create(Parse("errors"), _key, 2);
            server.Receive(1, false, 0, ReportWire.Request(second));

            // The second took the first's place in the queue, and was refused.
            var busy = Assert.Single(replies);
            Assert.True(ReportWire.Is(busy, ReportPacket.Problem));
            Assert.Equal("Reports busy. Repeat the command.", Encoding.UTF8.GetString(busy.Skip(ReportWire.Ticket).ToArray()));
            server.Update();
            Assert.Equal(0, renders);

            server.Receive(1, false, 0, ReportWire.Request(ReportRequest.Create(Parse("content"), _key, 3)));
            server.Update();
            Assert.Equal(1, renders);
            Assert.True(ReportWire.Is(replies.Last(), ReportPacket.Part));
        }

        [Fact]
        public void APeerAnsweredSilentStaysSilentAfterItsPromotion()
        {
            var peer = new ReportPeer(_key);
            var replies = new List<byte[]>();
            var server = new ReportServer(_ => peer, _ => _admin, _ => false, () => true, _ => null,
                (_, data) => { replies.Add(data); return true; });
            _admin = false;
            server.Receive(1, false, 0, ReportWire.Control(ReportPacket.Ready, _key));
            _admin = true;

            // A Ready is answered once in 60 ticks.
            for (int i = 0; i < 59; i++) server.Update();
            server.Receive(1, false, 0, ReportWire.Control(ReportPacket.Ready, _key));
            Assert.Single(replies);
            server.Update();
            server.Receive(1, false, 0, ReportWire.Control(ReportPacket.Ready, _key));

            Assert.Equal(2, replies.Count);
            Assert.All(replies, data => Assert.True(ReportWire.ControlMatches(data, ReportPacket.Silent, _key)));
        }

        // One render per update: senders 1 and 3, each asking again as soon as it is served,
        // take every render, and sender 2's request waits until its 600 ticks are over.
        [Theory]
        [InlineData(597, true)]
        [InlineData(598, false)]
        public void ARequestThatWaitsSixHundredTicksIsDropped(int turns, bool delivered)
        {
            var peers = new Dictionary<ulong, ReportPeer>();
            var sent = new List<ulong>();
            var text = new ReportText();
            text.Line("ok");
            var server = new ReportServer(id => peers[id], _ => true, _ => false, () => false, r => ReportResult.Done(text),
                (id, data) => { sent.Add(id); return true; });
            Action<ulong, long> ask = (id, n) => server.Receive(id, false, 0, ReportWire.Request(ReportRequest.Create(Parse("content"), peers[id].Key, n)));
            for (ulong id = 1; id <= 3; id++)
            {
                peers[id] = new ReportPeer(Guid.NewGuid());
                ask(id, 1);
            }
            for (int i = 1; i <= turns; i++)
            {
                server.Update();
                Assert.Equal(i, sent.Count);
                Assert.Equal(i % 2 == 1 ? 1UL : 3UL, sent.Last());
                if (i < turns) ask(sent.Last(), i + 1);
            }

            // Two more updates: the first serves sender 3 or 1, whichever still waits; in the
            // second, sender 2 is served at tick 599 or found expired at tick 600.
            server.Update();
            server.Update();
            Assert.Equal(delivered, sent.Contains(2UL));
        }
    }
}
