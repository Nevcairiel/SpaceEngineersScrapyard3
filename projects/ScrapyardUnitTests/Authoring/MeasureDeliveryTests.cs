using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Reports;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public partial class SelectionTests
    {
        private MeasureServer _server;
        private MeasureClient _client;
        private ReportClient _reports;
        private CommandChat _chat;
        private readonly List<byte[]> _sent = new List<byte[]>(), _answers = new List<byte[]>(), _reportData = new List<byte[]>();
        private readonly List<string> _lines = new List<string>(), _copies = new List<string>(), _notifications = new List<string>();
        private bool _missing, _clipboardError, _refused, _sendFails;
        private int _pictures;
        private Action<MeasureResult> _changing;
        private Action _beforeCopy;
        private Guid Connection => _world.Peer.Key;

        private void StartDelivery(bool local = false, SelectionService service = null, Action<Exception> fault = null)
        {
            _world.Online = true;
            _world.Peer = new ReportPeer(Guid.NewGuid());
            _server = new MeasureServer(service ?? _service, id => _world.Peer, id => !_world.Denied,
                id => !_refused && (_refused = true), _world.Access.Guest,
                (id, bytes) => { Assert.Equal(9UL, id); _answers.Add(bytes); return true; }, fault ?? (ex => throw ex));
            _reports = new ReportClient(data => { _reportData.Add(data); return true; }, () => !_world.Denied,
                _lines.Add, _copies.Add, _notifications.Add);
            _reports.Update(Connection);
            _client = new MeasureClient(local ? q =>
                {
                    var r = _server.Local(_world.Access.Local(), q);
                    _changing?.Invoke(r);
                    return r;
                } : null,
                () => local ? throw new Exception("host consulted registration") : Connection,
                () => local ? _world.Player : _world.Visitor, () => !_world.Denied,
                () => { _pictures++; return _missing ? (SelectionRay?)null : _ray; },
                bytes => { _sent.Add(bytes); return !_sendFails; }, _lines.Add,
                xml => { _beforeCopy?.Invoke(); if (_clipboardError) throw new Exception(); _copies.Add(xml); },
                _notifications.Add, _reports.Cancel);
            if (local)
            {
                _server.LocalLoss = _client.Lost;
                _client.AfterLocal = _server.FlushLoss;
            }
            _chat = new CommandChat(_ => throw new Exception("text channel"), (_, line) => _lines.Add(line), ex => throw ex)
            {
                Measure = _client.Request, Copy = q => { _client.CancelCopy(); _reports.Request(q); }
            };
        }

        private void Type(string text)
        {
            bool publicChat = true;
            _chat.Entered("/sy " + text, ref publicChat);
            Assert.False(publicChat);
        }

        private byte[] ReplyTo(string text)
        {
            int before = _sent.Count;
            Type(text);
            Assert.Equal(before + 1, _sent.Count);
            int replies = _answers.Count;
            _server.Receive(9, false, 7, _sent.Last());
            for (int i = 0; i < 15; i++) _server.Update();
            Assert.Equal(replies + 1, _answers.Count);
            return _answers.Last();
        }

        private void Deliver(string text) => _client.Receive(ReplyTo(text), true);

        [Theory]
        [InlineData("from ground")]
        [InlineData("clear as A")]
        [InlineData("ground fixed")]
        [InlineData("fixed fixed")]
        [InlineData("fixed as B as C")]
        [InlineData("as fixed")]
        [InlineData("as \"  \"")]
        [InlineData("from as")]
        [InlineData("as \"Bad")]
        [InlineData("fixed as B tail")]
        [InlineData("add")]
        [InlineData("export")]
        [InlineData("undo")]
        public void InvalidMeasurementIsPrivateAndRevokesOlderCopy(string bad)
        {
            StartDelivery();
            Deliver("measure from");
            _world.Target = SupportTests.Grid(2);
            var older = ReplyTo("measure fixed");
            Type("measure " + bad);
            Assert.Contains("/sy help", _lines.Last());
            Assert.Equal(2, _pictures);
            _client.Receive(older, true);
            Assert.Empty(_copies);
            Assert.Null(_client.Last);
            Assert.NotNull(_client.From);
        }

        [Fact]
        public void InvalidMeasurementKeepsAFromInFlight()
        {
            StartDelivery();
            Type("measure from");
            Assert.Single(_sent);
            Type("measure from ground");
            Assert.Single(_sent);
            Assert.Contains("/sy help", _lines.Last());
            _server.Receive(9, false, 7, _sent.Last());
            for (int i = 0; i < 15; i++) _server.Update();
            _client.Receive(Assert.Single(_answers), true);
            Assert.Equal(1, _service.Count);
            Assert.NotNull(_client.From);
            Assert.False(_client.Uncertain);
            Assert.Equal(ToolPending.None, _client.Pending);
        }

        [Fact]
        public void InvalidMeasurementKeepsTheLastPreview()
        {
            StartDelivery();
            Deliver("measure from");
            _world.Target = SupportTests.Grid(2);
            Deliver("measure fixed");
            var last = _client.Last;
            Assert.NotNull(last);
            Type("measure from ground");
            Assert.Contains("/sy help", _lines.Last());
            Assert.Same(last, _client.Last);
            Assert.NotNull(_client.From);
        }

        [Theory]
        [InlineData("measure", false)]
        [InlineData("measure ground", true)]
        [InlineData("measure fixed", false)]
        public void DirectAndRemoteGiveIdenticalPins(string text, bool ground)
        {
            StartDelivery(true);
            _world.Online = false;
            _world.Peer = null;
            Type("measure from");
            Assert.NotNull(_client.From);
            _world.Target = SupportTests.Grid(2);
            _world.Target.Grids[0].World = MatrixD.CreateRotationY(0.35) * MatrixD.CreateTranslation(1.25, 2, -3);
            Type(text);
            string pin = Assert.Single(_copies);
            Assert.Equal(ground, pin.Contains("OnGround"));
            Assert.Contains(ground ? "Yaw" : "Forward", _lines.Last());
            Assert.Equal(ground, _lines.Last().Contains("current pivots"));
            Assert.Equal(ReportClient.Sent, Assert.Single(_notifications));
            Assert.Empty(_sent);
            Assert.Equal(0, _world.Peers);
            Assert.Equal(2, _pictures);
            _missing = true;
            Type("measure from");
            Assert.NotNull(_client.From);
            Type("measure clear");
            Assert.Null(_client.From);
            Assert.Equal(3, _pictures);
            _missing = false;
            _world.Target = _world.Parent;
            StartDelivery();
            Deliver("measure from");
            _world.Target = SupportTests.Grid(2);
            _world.Target.Grids[0].World = MatrixD.CreateRotationY(0.35) * MatrixD.CreateTranslation(1.25, 2, -3);
            var bytes = ReplyTo(text);
            Assert.DoesNotContain("<Pinned", Encoding.UTF8.GetString(bytes));
            _client.Receive(bytes, false);
            Assert.Single(_copies);
            _client.Receive(bytes, true);
            _client.Receive(bytes, true);
            Assert.Equal(new[] { pin, pin }, _copies);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void FixedChatKeepsEachAxisOnOneRowWithoutEntityIds(bool local)
        {
            StartDelivery(local);
            _world.Target = _world.Parent = SupportTests.Grid(110000000000000001);
            _world.Target.Grids[0].Name = "EarthEasyStation";
            if (local) Type("measure from"); else Deliver("measure from");
            _world.Target = SupportTests.Grid(110000000000000002);
            _world.Target.Grids[0].Name = "Deterrent mk.1";
            _world.Target.Grids[0].World = MatrixD.CreateRotationY(0.35) * MatrixD.CreateTranslation(17, 18, -22);
            if (local) Type("measure fixed"); else Deliver("measure fixed");

            var rows = _lines.Last().Split('\n');
            Assert.Equal("Fixed \u00b7 manual", rows[0]);
            Assert.Equal("From  EarthEasyStation \u00b7 live, 1 grid", rows[1]);
            Assert.Equal("Measured  Deterrent mk.1 \u00b7 live, 1 grid", rows[2]);
            Assert.StartsWith("XYZ  ", rows[3]);
            Assert.StartsWith("Forward  ", rows[4]);
            Assert.StartsWith("Up  ", rows[5]);
            Assert.Equal("Helper blocks can shift the live bounds.", rows[6]);
            Assert.Equal(7, rows.Length);
            Assert.All(rows, row => Assert.InRange(row.Length, 1, 42));
            Assert.DoesNotContain("11000000000000000", string.Join("\n", _lines));
            Assert.Contains("<Forward ", Assert.Single(_copies));
            Assert.Contains("<Up ", _copies[0]);
        }

        [Fact]
        public void DuplicateNamesUseLocalNumbersAndSeparateReferenceRows()
        {
            StartDelivery(true, Warehouse(true));
            _world.Parent = _world.Target = Member(11);
            _changing = result => result.From.Grids = 4;
            Type("measure from");
            _world.Target = Member(12);
            _changing = result =>
            {
                result.From.Grids = result.Measured.Grids = 4;
                result.Measured.Count = 2;
                result.Measured.Hit = 99999;
                result.Measured.HitName = "Rear wheel";
                var d = result.Measured.Drawing;
                result.Measured.Drawing = new MeasureDrawing(d.ToPiece, d.Box, d.MeasuredBox, new long[] { 12, 99999 });
            };
            Type("measure fixed");
            string text = _lines.Last();
            Assert.Contains("From  Truck (1)", text);
            Assert.Contains("Measured  Rear wheel", text);
            Assert.Contains("\nReference  Truck (2)\n", text);
            Assert.DoesNotContain("99999", text);
            Assert.Empty(_copies);
        }

        [Theory]
        [InlineData(10, 11, false)]
        [InlineData(11, 10, false)]
        [InlineData(11, 12, false)]
        [InlineData(10, 20, true)]
        public void DistinguishIncludedAndSeparateVehicles(int from, int to, bool export)
        {
            StartDelivery(false, Warehouse(true));
            _world.Parent = _world.Target = Member(from);
            Deliver("measure from");
            _world.Target = Member(to);
            Deliver("measure");
            Assert.NotNull(_client.Last);
            Assert.Equal(export, _client.Last.Outcome == SelectionOutcome.Exportable);
            Assert.Equal(export ? 1 : 0, _copies.Count);
            Assert.Equal(export, _notifications.Any());
            Assert.Contains("From", _lines.Last());
            Assert.Contains("Measured", _lines.Last());
            Assert.Equal(export ? ReplySeverity.Normal : ReplySeverity.Warning, CommandWire.Severity(_lines.Last()));
            Assert.Contains(export ? "original prefab positions" : "Measure only", _lines.Last());
            if (!export) Assert.Contains("spawns with T/Shed", _lines.Last());
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void UnresolvedOverhangAndMissingMapPreserveFromAndClipboard(bool local)
        {
            StartDelivery(local);
            Action<string> run = local ? Type : Deliver;
            run("measure from");
            _world.Target = SupportTests.Grid(2);
            _copies.Add("marker");
            _world.Overhang = true;
            run("measure");
            Assert.Contains("Terrain may also support", _lines.Last());
            Assert.Contains("/sy measure fixed", _lines.Last());
            _world.Overhang = false;
            _world.SupportType = SurfaceKind.Terrain;
            _world.NoMap = true;
            run("measure");
            Assert.Contains("Terrain support found", _lines.Last());
            Assert.Contains("/sy measure fixed", _lines.Last());
            Assert.Equal("marker", Assert.Single(_copies));
            Assert.NotNull(_client.From);
            _world.NoMap = false;
            _world.Target.Grids[0].World = MatrixD.CreateRotationX(Math.PI / 2);
            run("measure");
            Assert.Contains("Terrain support found", _lines.Last());
            Assert.Contains("nearly vertical", _lines.Last());
            Assert.Equal("marker", Assert.Single(_copies));
            _world.Target.Grids[0].World = MatrixD.CreateRotationZ(Math.PI);
            run("measure");
            Assert.Contains("Ground resets pitch and roll.", _lines.Last());
            Assert.Contains("/sy measure fixed", _lines.Last());
            Assert.Contains("OnGround", _copies.Last());
            run("measure ground");
            Assert.Equal(3, _copies.Count);
            Assert.Equal(_copies[1], _copies[2]);
        }

        [Fact]
        public void UncertainSupportGivesContactsAndAUsefulRemedy()
        {
            StartDelivery();
            Deliver("measure from");
            _world.Target = SupportTests.Grid(2);
            _world.OverlappingDeck = true;
            Deliver("measure");
            Assert.Contains("overlap", _lines.Last());
            Assert.Contains("Contacts on grids 0, on terrain 0 (24 samples)", _lines.Last());
            Assert.Contains("On a deck use /sy measure fixed", _lines.Last());
            Assert.Empty(_copies);
            Deliver("measure fixed");
            Assert.Single(_copies);
        }

        [Fact]
        public void LateExportCannotOverwriteInspectionOrAnotherReport()
        {
            StartDelivery(false, Warehouse());
            _world.Parent = _world.Target = Member(10);
            Deliver("measure from");
            _world.Target = Member(20);
            var old = ReplyTo("measure");
            _world.Target = Member(11);
            Deliver("measure");
            _client.Receive(old, true);
            Assert.Empty(_copies);
            Assert.Equal(SelectionOutcome.MeasuredOnly, _client.Last.Outcome);
            Type("content");
            var report = ReportWire.Read(_reportData.Last(), Connection);
            _world.Target = Member(20);
            var pin = ReplyTo("measure");
            var part = ReportWire.Part(report, Encoding.UTF8.GetBytes("old"), 0);
            _reports.Receive(part, true);
            _client.Receive(part, true);
            _reports.Receive(pin, true);
            Assert.Empty(_copies);
            Type("errors");
            _client.Receive(pin, true);
            Assert.Empty(_copies);
            report = ReportWire.Read(_reportData.Last(), Connection);
            Deliver("measure clear");
            _reports.Receive(ReportWire.Part(report, Encoding.UTF8.GetBytes("current"), 0), true);
            Assert.Equal("current", Assert.Single(_copies));
        }

        [Theory]
        [InlineData("measure from")]
        [InlineData("measure clear")]
        [InlineData("measure fixed")]
        public void OneTimeoutThenLateReplyIsSilent(string text)
        {
            StartDelivery();
            Deliver("measure from");
            _world.Target = SupportTests.Grid(2);
            var answer = ReplyTo(text);
            _lines.Clear();
            for (int i = 0; i < 599; i++) _client.Update();
            Assert.Empty(_lines);
            _client.Update();
            Assert.Contains("timed out", Assert.Single(_lines));
            _client.Receive(answer, true);
            _client.Update();
            Assert.Single(_lines);
            Assert.Empty(_copies);
            Assert.Equal(text == "measure fixed", _client.From != null);
            if (_client.From == null) Assert.Contains("/sy measure from", _lines[0]);
        }

        [Theory]
        [InlineData("owner")]
        [InlineData("source")]
        [InlineData("reference")]
        [InlineData("generation")]
        public void RightTicketWithDifferentParentCannotAuthorizeXml(string change)
        {
            StartDelivery(true, Warehouse(true));
            _world.Parent = _world.Target = Member(11);
            Type("measure from");
            _world.Target = Member(20);
            _changing = result =>
            {
                if (change == "owner") result.From.Owner = "Other/Shed";
                if (change == "reference") result.From.Hit = result.From.Reference = 12;
                if (change == "generation") result.Generation++;
                if (change != "source") return;
                result.From.Source = FrameSource.Live;
                result.From.Cluster = result.From.Piece = result.From.Grids = result.From.Groups = 0;
                result.From.Component = -1;
                result.From.Owner = null;
                result.From.Notice = FrameNotice.LiveHelpers;
                result.Outcome = SelectionOutcome.Exportable;
                Assert.True(result.From.Valid());
            };
            Type("measure fixed");
            Assert.Empty(_copies);
            Assert.Null(_client.Last);
            Assert.Null(_client.From);
            Assert.Contains("Invalid measurement", _lines.Last());
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, false)]
        [InlineData(true, true)]
        [InlineData(false, true)]
        public void TypedMeasurementRequiresFromBeforeReadingTheCamera(bool local, bool cleared)
        {
            StartDelivery(local);
            if (cleared)
            {
                if (local) { Type("measure from"); Type("measure clear"); }
                else { Deliver("measure from"); Deliver("measure clear"); }
                _lines.Clear();
            }
            int pictures = _pictures, requests = _sent.Count, reads = _world.Reads;
            foreach (string command in new[] { "measure", "measure fixed", "measure ground" })
            {
                Type(command);
                Assert.Equal("ERROR  Select the parent with /sy measure from.", Assert.Single(_lines));
                _lines.Clear();
                Assert.Null(_client.From);
                Assert.Null(_client.Last);
                Assert.Equal(ToolPending.None, _client.Pending);
                Assert.Equal(pictures, _pictures);
                Assert.Equal(requests, _sent.Count);
                Assert.Equal(reads, _world.Reads);
                Assert.Empty(_copies);
                Assert.Empty(_notifications);
            }
        }

        [Fact]
        public void LongReasonKeepsBothErrorTagAndRetentionHint()
        {
            StartDelivery(true);
            Type("measure from");
            var from = _client.From;
            _changing = result =>
            {
                result.From = null;
                result.Outcome = SelectionOutcome.Failed;
                result.Generation = _client.Generation;
                result.Failure = MeasureFailure.Other;
                result.Error = new string('\u20ac', 661);
            };
            Type("measure from");
            Assert.Same(from, _client.From);
            string body = _lines.Last();
            Assert.StartsWith("ERROR  \u20ac", body);
            Assert.EndsWith("\u2026 Previous parent kept.", body);
            Assert.InRange(Encoding.UTF8.GetByteCount(body), 1981, 1983);
            Assert.Empty(_copies);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, false)]
        [InlineData(true, true)]
        [InlineData(false, true)]
        public void ChatExplainsParentLossDuringSurveyOnce(bool local, bool fault)
        {
            var faults = new List<Exception>();
            StartDelivery(local, fault: faults.Add);
            if (local) Type("measure from"); else Deliver("measure from");
            _world.Target = SupportTests.Grid(2);
            _lines.Clear();
            _world.OnDown = () =>
            {
                _world.Watches.Last().Current = false;
                if (fault) throw new InvalidOperationException("survey");
            };
            Type("measure");
            if (!local)
            {
                _server.Receive(9, false, 7, _sent.Last());
                Advance(15);
                foreach (var reply in _answers.Skip(1)) _client.Receive(reply, true);
            }
            if (fault) Assert.Equal("survey", Assert.Single(faults).Message);
            else Assert.Empty(faults);
            string reason = fault ? "Measurement failed. Check the world log." : "The selection changed.";
            Assert.Equal("ERROR  " + reason + " Select the parent with /sy measure from.", Assert.Single(_lines));
            Assert.Null(_client.From);
            Assert.Empty(_copies);
        }

        [Theory]
        [InlineData(MeasureFailure.Access, false, "Access denied.")]
        [InlineData(MeasureFailure.Unavailable, false, "Session closed.")]
        [InlineData(MeasureFailure.Support, true, "Try Fixed.")]
        [InlineData(MeasureFailure.ParentLost, false, "The parent changed. Use /sy measure from again.")]
        public void ChatKeepsApplicableAdvice(MeasureFailure code, bool retained, string detail)
        {
            StartDelivery();
            Deliver("measure from");
            _lines.Clear();
            Type("measure");
            var q = MeasureWire.Read(_sent.Last(), Connection);
            var failure = new MeasureResult { Error = detail, Failure = code, Generation = retained ? q.Generation : 0 };
            _client.Receive(MeasureWire.Reply(q, failure), true);
            Assert.Equal(retained, _client.From != null);
            Assert.Equal("ERROR  " + detail, Assert.Single(_lines));
        }

        [Fact]
        public void ChatReservesSpaceForParentRecovery()
        {
            StartDelivery();
            Deliver("measure from");
            _lines.Clear();
            Type("measure");
            var q = MeasureWire.Read(_sent.Last(), Connection);
            var failure = new MeasureResult { Error = new string('€', 655) + " /sy measure from", Failure = MeasureFailure.Other };
            _client.Receive(MeasureWire.Reply(q, failure), true);
            string line = Assert.Single(_lines);
            Assert.StartsWith("ERROR  €", line);
            Assert.EndsWith("… Select the parent with /sy measure from.", line);
            Assert.InRange(Encoding.UTF8.GetByteCount(line), 1981, 1983);
        }

        [Theory]
        [InlineData(false, 600)]
        [InlineData(true, 1200)]
        public void BrokenFocusCannotStallChatDeadlines(bool preview, int ticks)
        {
            StartDelivery();
            Deliver("measure from");
            _world.Target = SupportTests.Grid(2);
            if (preview) Deliver("measure fixed"); else Type("measure fixed");
            _lines.Clear();
            new ToolControls(_client, () => throw new InvalidOperationException("focus"), (_, __) => { });
            for (int i = 0; i < ticks; i++)
            {
                Assert.Equal(preview, _client.Last != null);
                Assert.Equal(preview ? ToolPending.None : ToolPending.Chat, _client.Pending);
                Assert.Equal("focus", Assert.Throws<InvalidOperationException>(_client.Update).Message);
            }
            Assert.Null(_client.Last);
            Assert.Equal(ToolPending.None, _client.Pending);
            if (preview) Assert.Empty(_lines);
            else Assert.Equal("ERROR  Measurement timed out. Repeat the command.", Assert.Single(_lines));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ChatLossDoesNotConsultToolFocus(bool pending)
        {
            StartDelivery();
            Deliver("measure from");
            var from = MeasureWire.Read(_sent.Single(), Connection);
            if (pending) Type("measure");
            _lines.Clear();
            new ToolControls(_client, () => throw new InvalidOperationException("focus"), (_, __) => { });
            _client.Receive(MeasureWire.Loss(Connection, from.Id, _client.Generation, SelectionLoss.Split), true);
            Assert.Null(_client.From);
            Assert.True(_client.Uncertain);
            Assert.Equal(ToolPending.None, _client.Pending);
            Assert.Contains("Parent lost (Split). Select the parent with /sy measure from.", Assert.Single(_lines));
        }

        [Fact]
        public void AccessAndLossAreBoundToOneSession()
        {
            StartDelivery();
            _world.Denied = true;
            Deliver("measure from");
            Assert.Equal("ERROR  " + CommandChat.AdminsOnly, Assert.Single(_lines));
            Type("measure");
            _server.Receive(9, false, 7, _sent.Last());
            Assert.Single(_answers);
            Assert.Equal(0, _world.Reads);
            _world.Denied = false;
            Deliver("measure from");
            _world.Target = SupportTests.Grid(2);
            var old = ReplyTo("measure fixed");
            _world.Watches.Last().Current = false;
            _service.Sweep();
            _client.Receive(_answers.Last(), true);
            Assert.Null(_client.From);
            _client.Receive(old, true);
            Assert.Empty(_copies);
            var replaced = ReplyTo("measure from");
            _world.Watches.Last().Current = false;
            _service.Sweep();
            var loss = _answers.Last();
            _client.Receive(loss, true);
            _client.Receive(replaced, true);
            Assert.Null(_client.From);
            Deliver("measure from");
            _client.Receive(loss, true);
            Assert.NotNull(_client.From);
            _world.Peer = new ReportPeer(Guid.NewGuid());
            _client.Update();
            Assert.Null(_client.From);
            _client.Receive(old, true);
            Assert.Empty(_copies);
        }

        [Fact]
        public void ThrowingInvalidationCannotStrandAnotherWatch()
        {
            StartDelivery();
            Type("measure from");
            _server.Receive(9, false, 7, _sent.Last());
            _server.Update();
            Assert.Null(_service.From(_local, _ray).Failure);
            Assert.Equal(2, _service.Count);
            _service.Invalidated += (id, generation, loss) => throw new InvalidOperationException();
            Assert.Throws<InvalidOperationException>(_service.Unload);
            Assert.Equal(0, _service.Count);
            Assert.Null(_service.Invalidated);
            Assert.All(_world.Watches, w => Assert.Equal(1, w.Stops));
        }

        [Fact]
        public void RecheckPeerAndPlayerBeforeWorldWork()
        {
            StartDelivery();
            Type("measure from");
            var data = _sent.Last();
            _server.Receive(9, true, 7, data);
            _server.Receive(0, false, 7, data);
            _server.Receive(9, false, 9, data);
            Assert.Equal(0, _server.Waiting);
            _server.Receive(9, false, 7, data);
            Assert.Equal(1, _server.Waiting);
            _world.Visitor = new object();
            _server.Update();
            Assert.Equal(0, _world.Reads);
            _server.Receive(9, false, 7, data);
            Assert.Equal(0, _server.Waiting);
            for (int n = 0; n < 15; n++) _server.Update();
            Type("measure from");
            _server.Receive(9, false, 7, _sent.Last());
            _world.Denied = true;
            _server.Update();
            Assert.Equal(0, _world.Reads);
            Assert.Empty(_answers);
        }

        [Fact]
        public void BusySupersedesAndClearCancelsWithoutPicking()
        {
            StartDelivery();
            for (int j = 0; j < 5; j++)
            {
                Type("measure from");
                _server.Receive(9, false, 7, _sent.Last());
            }
            Assert.Single(_answers);
            Assert.Equal(0, _server.Waiting);
            Type("measure clear");
            _server.Receive(9, false, 7, _sent.Last());
            _server.Update();
            _client.Receive(_answers.Last(), true);
            Assert.Contains("cleared", _lines.Last());
            Assert.Equal(0, _world.Reads);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ObservedDemotionRetiresQueuedPickAndParentBeforeNextSweep(bool onReceive)
        {
            StartDelivery();
            Deliver("measure from");
            Assert.Equal(1, _service.Count);
            _world.Target = SupportTests.Grid(2);
            Type("measure fixed");
            var queued = _sent.Last();
            _server.Receive(9, false, 7, queued);
            Assert.Equal(1, _server.Waiting);
            int reads = _world.Reads;
            _world.Denied = true;
            if (onReceive) _server.Receive(9, false, 7, MeasureWire.AccessCheck(Connection));
            else _server.Update();
            _world.Denied = false;
            Assert.Equal(0, _service.Count);
            Assert.Equal(0, _server.Waiting);
            Assert.Equal(1, _world.Watches.Single().Stops);
            _server.Update();
            _server.Receive(9, false, 7, queued);
            Assert.Equal(0, _server.Waiting);
            for (int j = 0; j < 15; j++) _server.Update();
            Deliver("measure fixed");
            Assert.Empty(_copies);
            Assert.Equal(reads, _world.Reads);
            Assert.Null(_client.From);
            Deliver("measure from");
            Assert.NotNull(_client.From);
        }

        [Fact]
        public void SweepCannotLeaveAReplacementWaitingForPromotion()
        {
            var peers = new Dictionary<ulong, ReportPeer>
            {
                [8] = new ReportPeer(Guid.NewGuid()), [9] = new ReportPeer(Guid.NewGuid())
            };
            bool denied = false;
            var access = new SelectionAccess(() => 0, () => true, id => peers[id], id => id != 9 || !denied, id => peers[id]);
            var world = new World(access);
            var service = new SelectionService(world, _content, new Scrapyard.Engine.Tracking.ClusterTable());
            var server = new MeasureServer(service, id => peers[id], id => id != 9 || !denied, id => false,
                access.Guest, (id, bytes) => true, ex => throw ex);
            void Queue(ulong id, int number)
            {
                var request = Ticket(MeasureAction.From);
                request.Connection = peers[id].Key;
                request.Number = number;
                server.Receive(id, false, 0, MeasureWire.Request(request));
            }
            Queue(9, 1);
            for (int j = 0; j < 15; j++) server.Update();
            Queue(8, 1);
            Queue(9, 2);
            Assert.Equal(2, server.Waiting);
            server.Update();
            Assert.Equal(2, service.Count);
            denied = true;
            service.Sweep();
            denied = false;
            Assert.Equal(0, server.Waiting);
            server.Update();
            Assert.Equal(1, service.Count);
            Assert.Equal(2, world.Reads);
            Queue(9, 2);
            Assert.Equal(0, server.Waiting);
        }

        [Fact]
        public void FailedOlderCopyCannotEraseAReentrantResult()
        {
            StartDelivery(true);
            Type("measure from");
            _world.Target = SupportTests.Grid(2);
            _beforeCopy = () =>
            {
                _beforeCopy = null;
                Type("measure ground");
                throw new Exception();
            };
            Type("measure fixed");
            Assert.Equal(PinMode.Ground, _client.Last.Values.Mode);
            Assert.Single(_copies);
            Assert.DoesNotContain(_lines, line => line.Contains("Clipboard failed"));
        }

        [Fact]
        public void ClipboardExceptionRequiresFreshCommandAndNewId()
        {
            StartDelivery();
            Deliver("measure from");
            _world.Target = SupportTests.Grid(2);
            _clipboardError = true;
            Deliver("measure fixed");
            Assert.Contains("Clipboard failed", _lines.Last());
            Assert.Null(_client.Last);
            Assert.NotNull(_client.From);
            Assert.Empty(_notifications);
            _clipboardError = false;
            _client.Receive(_answers.Last(), true);
            Assert.Empty(_copies);
            var id = MeasureWire.Read(_sent.Last(), Connection).Id;
            Deliver("measure fixed");
            Assert.NotEqual(id, MeasureWire.Read(_sent.Last(), Connection).Id);
            Assert.Single(_copies);
            Assert.Single(_notifications);
        }
    }
}
