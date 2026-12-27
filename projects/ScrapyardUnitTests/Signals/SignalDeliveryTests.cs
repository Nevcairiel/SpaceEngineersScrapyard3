using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Signals;
using Scrapyard.Engine.Settings;
using Scrapyard.UnitTests.Content;
using Scrapyard.UnitTests.Settings;
using Scrapyard.Engine.Tracking;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Signals
{
    public class SignalDeliveryTests
    {
        [Fact]
        public void WorldSettingsControlDiscoveryAndTheDisplayReceivedByTheClient()
        {
            var signals = WorldSettingsReader.Read(
                "<ScrapyardSettings Version='1'><Signals><Enabled>true</Enabled><DiscoveryRange>25</DiscoveryRange>" +
                "<VisibleRange>400</VisibleRange><IntervalSeconds>11</IntervalSeconds><VisibleSeconds>4</VisibleSeconds>" +
                "</Signals></ScrapyardSettings>", FakeContentFiles.Deserialize<SettingsRoot>).Values.Signals;
            var server = new SignalServer(signals, _content, Send, _serverLog.Add);
            var scan = new SignalScan(_table, signals, Read, server);
            Body();
            var visited = Place(25);
            var unseen = Place(26);
            Place(801);
            var client = new SignalClient(bytes => { server.Receive(Channel, bytes, 1, false); return true; }, _clientLog.Add);
            _clients[1] = client;
            client.Update();
            scan.Update();
            Assert.True(client.Enabled);
            Assert.True(visited.Discovered);
            Assert.False(unseen.Discovered);
            Assert.Single(client.Markers);
            Assert.Equal(400, client.Display.Range);
            Assert.Equal(11, client.Display.IntervalSeconds);
            Assert.Equal(4, client.Display.VisibleSeconds);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void VerifiedChangesReachBothClientsOnTheNextScanWithoutRestartingThePulse(bool enabled)
        {
            var disk = new SettingsDisk("<ScrapyardSettings Version='1'><Director><Enabled>false</Enabled></Director>" +
                "<Signals><Enabled>" + (enabled ? "true" : "false") + "</Enabled></Signals></ScrapyardSettings>");
            var signals = disk.Service.Active.Signals;
            var server = new SignalServer(signals, _content, Send, _serverLog.Add);
            var scan = new SignalScan(_table, signals, Read, server);
            var visit = Place(2500);
            Place(4500);
            Place(12000);
            foreach (ulong id in new ulong[] { 1, 2 })
            {
                Body(id);
                var client = new SignalClient(bytes => { server.Receive(Channel, bytes, id, false); return true; }, _clientLog.Add);
                _clients[id] = client;
                client.Update();
            }
            Assert.True(scan.Update());
            Assert.False(visit.Discovered);
            var frame = new SignalFrame { Forward = Vector3D.Right, Right = Vector3D.Backward, Up = Vector3D.Up,
                Size = new Vector2(1920, 1080) };
            var view = new SignalView();
            var first = _clients[1];
            int draws = 0;
            Action<long> draw = tick => view.Draw(tick, 1, frame, first.Display, first.Markers,
                point => Vector3D.Zero, glyph => draws++);
            if (enabled)
            {
                draw(1);
                Assert.Equal(2, draws);
            }
            disk.Run("Signals.VisibleRange 7000");
            disk.Run("Signals.VisibleRange 5000");
            disk.Run("Signals.DiscoveryRange 2500");
            disk.Run("Signals.VisibleSeconds 1");
            disk.Run("Signals.IntervalSeconds 5");
            for (int i = 0; i < 119; i++) Assert.False(scan.Update());
            Assert.False(visit.Discovered);
            Assert.All(_clients.Values, client => Assert.Equal(enabled ? 1 : 0, client.Applied));
            Assert.True(scan.Update());
            Assert.True(visit.Discovered);
            foreach (var client in _clients.Values)
            {
                Assert.Equal(enabled ? 2 : 0, client.Applied);
                if (!enabled) continue;
                Assert.Single(client.Markers);
                Assert.Equal(5000, client.Display.Range);
                Assert.Equal(5, client.Display.IntervalSeconds);
                Assert.Equal(1, client.Display.VisibleSeconds);
            }
            if (enabled)
            {
                draws = 0;
                draw(121);
                Assert.Equal(0, draws);
                draw(301);
                Assert.Equal(1, draws);
            }
            disk.Run("Signals.DiscoveryRange 0");
            for (int i = 0; i < 120; i++) scan.Update();
            Assert.True(visit.Discovered);
            Assert.All(_clients.Values, client => Assert.Equal(enabled ? 2 : 0, client.Applied));
        }

        [Fact]
        public void RegistrationBetweenEditsWaitsForTheNextScanAndUsesItsLatestSettings()
        {
            var disk = new SettingsDisk("<ScrapyardSettings Version='1'><Signals><Enabled>true</Enabled></Signals></ScrapyardSettings>");
            var signals = disk.Service.Active.Signals;
            var server = new SignalServer(signals, _content, Send, _serverLog.Add);
            var scan = new SignalScan(_table, signals, Read, server);
            Place(4500);
            Body();
            Assert.True(scan.Update());
            disk.Run("Signals.VisibleRange 7000");
            var client = new SignalClient(bytes => { server.Receive(Channel, bytes, 1, false); return true; }, _clientLog.Add);
            _clients[1] = client;
            client.Update();
            Assert.True(client.Enabled);
            disk.Run("Signals.VisibleRange 5000");
            for (int i = 0; i < 119; i++) Assert.False(scan.Update());
            Assert.Equal(0, client.Applied);
            Assert.True(scan.Update());
            Assert.Equal(1, client.Applied);
            Assert.Equal(5000, client.Display.Range);
            Assert.Single(client.Markers);
        }

        private const ushort Channel = SignalWire.Channel;
        private readonly ThemeDef _theme = new ThemeDef { Mod = "A", Id = "Farm" };
        private readonly ContentRegistry _content = new ContentRegistry(new ContentLog());
        private readonly ClusterTable _table = new ClusterTable();
        private readonly SignalSettings _settings = new SignalSettings { Enabled = true, DiscoveryRange = 2000, VisibleSeconds = 3 };
        private readonly List<SignalPlayer> _roster = new List<SignalPlayer>();
        private readonly Dictionary<ulong, SignalClient> _clients = new Dictionary<ulong, SignalClient>();
        private readonly List<string> _serverLog = new List<string>(), _clientLog = new List<string>();
        private readonly List<byte[]> _sent = new List<byte[]>();
        private readonly SignalServer _server;
        private readonly SignalScan _scan;
        private int _queries, _requests, _ticks;
        private bool _failRead;
        private Func<ulong, byte[], bool> _pass = (id, bytes) => true;

        public SignalDeliveryTests()
        {
            _content.Themes.Add(_theme.Key, _theme);
            _server = new SignalServer(_settings, _content, Send, _serverLog.Add);
            _scan = new SignalScan(_table, _settings, Read, _server);
        }

        private void Read(List<SignalPlayer> into)
        {
            _queries++;
            Assert.Empty(into);
            into.AddRange(_roster);
            if (_failRead)
                throw new InvalidOperationException();
        }

        private bool Send(ulong id, byte[] bytes)
        {
            _sent.Add(bytes);
            if (!_pass(id, bytes))
                return false;
            if (_clients.TryGetValue(id, out SignalClient client))
                client.Receive(Channel, bytes, true);
            return true;
        }

        private SignalClient Join(ulong id = 1, bool host = false)
        {
            var client = new SignalClient(bytes =>
            {
                _requests++;
                _server.Receive(Channel, bytes, id, host, host ? id : (ulong?)null);
                return true;
            }, _clientLog.Add);
            _clients[id] = client;
            client.Update();
            return client;
        }

        private ClusterRecord Place(double x = 5000)
        {
            long id = _table.TakeId();
            var record = _table.Open(id, new ClusterPlan { Theme = _theme, Centre = new Vector3D(x, 0, 0) });
            _table.Add(id, new TrackedGrid { EntityId = id });
            _table.Placed(id);
            return record;
        }

        private void Body(ulong id = 1, double x = 0)
        {
            _roster.Add(new SignalPlayer(id, new Vector3D(x, 0, 0)));
        }

        private void Sample(int count = 1)
        {
            int target = _ticks + (count * 120) - (_ticks == 0 ? 119 : 0);
            while (_ticks < target)
            {
                _ticks++;
                _scan.Update();
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void DisabledWorldOnlyAcknowledgesEvenAfterReconnectAndStillDiscovers(bool host)
        {
            _settings.Enabled = false;
            Body();
            var visited = Place(10);
            Place();
            for (int i = 0; i < 2; i++)
            {
                var client = Join(1, host);
                Assert.False(client.Enabled);
                for (int t = 0; t < 2000; t++) { _server.Update(); client.Update(); }
                Sample(20);
                Assert.Null(client.Markers);
                client.Unload();
            }
            Assert.True(visited.Discovered);
            Assert.Equal(1, _server.Registrations);
            Assert.Equal(0, _server.Selections);
            Assert.Equal(8, _requests);
            Assert.Equal(4, _sent.Count);
            Assert.All(_sent, packet => Assert.Equal(31, packet.Length));
        }

        [Fact]
        public void DisabledBookkeepingNeverForcesAnEmptyTableQuery()
        {
            _settings.Enabled = false;
            Body();
            var a = Join();
            var b = Join(2);
            Sample(20);
            Assert.Equal(0, _queries);
            Assert.Equal(0, _server.Selections);
            _server.SetEnabled(true);
            Assert.True(a.Enabled);
            Assert.True(b.Enabled);
            Sample();
            Assert.Empty(a.Markers);
            Assert.Null(b.Markers);
            Body(2);
            var visit = Place(10);
            Place();
            Sample();
            Assert.True(visit.Discovered);
            Assert.Single(a.Markers);
            Assert.Single(b.Markers);
            _server.SetEnabled(false);
            Assert.Null(a.Markers);
            Assert.Null(b.Markers);
            int sent = _sent.Count;
            long selections = _server.Selections;
            var hidden = Place(20);
            Sample(20);
            Assert.True(hidden.Discovered);
            Assert.Equal(sent, _sent.Count);
            Assert.Equal(selections, _server.Selections);
            _roster.Clear();
            _roster.Add(new SignalPlayer(1, null));
            _server.SetEnabled(true);
            Sample(2);
            Assert.Null(a.Markers);
            Assert.Null(b.Markers);
            Body();
            Body(2);
            Sample();
            Assert.Single(a.Markers);
            Assert.Equal(a.Markers, b.Markers);
            Assert.Equal(1, a.Applied);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void EarlySetIsRetriedOnceEvenWhenStateArrivesInTheMiddleOfIt(bool during)
        {
            _settings.Enabled = false;
            var client = Join();
            Body();
            for (int i = 0; i < 94; i++) Place();
            _pass = (id, bytes) => false;
            _server.SetEnabled(true);
            var state = _sent.Last();
            _pass = (id, bytes) =>
            {
                if (during && bytes[38] == 1) client.Receive(Channel, state, true);
                return true;
            };
            Sample();
            Assert.Null(client.Markers);
            Assert.Equal(4, _sent.Count);
            client.Receive(Channel, state, true);
            _pass = (id, bytes) => true;
            Sample();
            Assert.Equal(2, client.Applied);
            Assert.Equal(94, client.Markers.Length);
            client.Receive(Channel, state, true);
            Sample();
            Assert.Equal(6, _sent.Count);
        }

        [Theory]
        [InlineData("off")]
        [InlineData("rapid")]
        [InlineData("unload")]
        [InlineData("replace other")]
        public void CallbackInvalidatesOutstandingBatchesBeforeTheNextSend(string action)
        {
            Body();
            Body(2);
            Join();
            Join(2);
            _server.Update();
            for (int i = 0; i < 94; i++) Place();
            _sent.Clear();
            SignalClient replacement = null;
            _pass = (id, bytes) =>
            {
                _pass = (other, packet) => true;
                switch (action)
                {
                    case "off": _server.SetEnabled(false); break;
                    case "rapid": _server.SetEnabled(false); _server.SetEnabled(true); break;
                    case "unload": _server.Unload(); break;
                    default: replacement = Join(3 - id); break;
                }
                return true;
            };
            Sample();
            Assert.Equal(replacement == null ? 1 : 2, _sent.Count(p => p[5] == (byte)SignalKind.Part));
            if (action == "rapid")
            {
                Assert.All(_clients.Values, c => Assert.Null(c.Markers));
                Sample();
                Assert.All(_clients.Values, c => Assert.Equal(94, c.Markers.Length));
            }
            if (replacement != null)
            {
                Assert.Null(replacement.Markers);
                Sample();
                Assert.Equal(94, replacement.Markers.Length);
            }
        }

        [Fact]
        public void AStateRetryIsNotSentToAPeerThatAnEarlierRetryReplaced()
        {
            // Two registrations whose first States are lost come due at the same tick. Sending
            // the first retry, to either, lets the other sender register with a new key.
            Guid[] keys = { Guid.Empty, Guid.NewGuid(), Guid.NewGuid() };
            Guid replaced = Guid.Empty;
            _pass = (id, bytes) => false;
            for (ulong id = 1; id <= 2; id++)
                _server.Receive(Channel, SignalWire.Register(keys[id]), id, false);
            _pass = (id, bytes) =>
            {
                _pass = (other, packet) => true;
                ulong next = 3 - id;
                replaced = keys[next];
                _server.Receive(Channel, SignalWire.Register(Guid.NewGuid()), next, false);
                return true;
            };

            for (int i = 0; i < 120; i++)
                _server.Update();

            Assert.Equal(4, _sent.Count);
            Assert.Single(_sent, packet => SignalWire.ReadReply(packet, replaced) != null);
        }

        [Fact]
        public void AStateRetryIsNotSentToAPeerThatWasConfirmedDuringAnEarlierRetry()
        {
            // As above, but the first retry's send confirms the other registration: it is
            // still known, and no longer due.
            Guid[] keys = { Guid.Empty, Guid.NewGuid(), Guid.NewGuid() };
            for (ulong id = 1; id <= 2; id++)
                _server.Receive(Channel, SignalWire.Register(keys[id]), id, false);
            _pass = (id, bytes) =>
            {
                _pass = (other, packet) => true;
                ulong next = 3 - id;
                long revision = SignalWire.ReadReply(_sent[(int)next - 1], keys[next]).Revision;
                _server.Receive(Channel, SignalWire.Confirm(keys[next], revision), next, false);
                return true;
            };

            for (int i = 0; i < 120; i++)
                _server.Update();

            Assert.Equal(1, _server.Registrations);
            Assert.Equal(3, _sent.Count);
        }

        [Theory]
        [InlineData("replace")]
        [InlineData("off")]
        [InlineData("off and on")]
        public void ASetWhoseRecipientChangedDuringItsLastPartIsNotCountedAsSent(string action)
        {
            // A sender registers once a tick: the replacement comes a tick after the first.
            Body();
            Join();
            Place();
            _server.Update();
            _pass = (id, bytes) =>
            {
                if (bytes[5] != (byte)SignalKind.Part)
                    return true;
                _pass = (other, packet) => true;
                if (action == "replace")
                    Join(id);
                else
                    _server.SetEnabled(false);
                // Current again, but its set was dropped.
                if (action == "off and on")
                    _server.SetEnabled(true);
                return true;
            };

            Sample();

            Assert.Single(_sent, packet => packet[5] == (byte)SignalKind.Part);
            Assert.Equal(0, _server.SentSets);
        }

        [Fact]
        public void ADuplicateRegisterAloneKeepsAConfirmedRecord()
        {
            // Its Confirms are lost, its Registers arrive: no record expires after 5400 ticks of that.
            Guid key = Guid.NewGuid();
            _server.Receive(Channel, SignalWire.Register(key), 1, false);
            _server.Receive(Channel, SignalWire.Confirm(key, SignalWire.ReadReply(_sent[0], key).Revision), 1, false);
            Assert.Equal(1, _server.Registrations);

            for (int tick = 1; tick <= 3 * 5400; tick++)
            {
                _server.Update();
                if (tick % 1800 == 0)
                    _server.Receive(Channel, SignalWire.Register(key), 1, false);
            }

            Assert.Equal(1, _server.Registrations);
            Assert.Equal(1, _server.Senders);
        }

        [Fact]
        public void ARegistrationNotYetConfirmedForcesNoSelection()
        {
            // Player 2 is registered and has no body; player 1 has one, and no confirmation.
            Join(2);
            Body();
            _server.Receive(Channel, SignalWire.Register(Guid.NewGuid()), 1, false);

            Sample();

            Assert.Equal(2, _server.Senders);
            Assert.Equal(1, _server.Registrations);
            Assert.Equal(0, _server.Selections);
        }

        [Fact]
        public void TheDiagnosticsCountSentFailedAndOverflowingSets()
        {
            Body();
            var client = Join();
            Place();
            Sample();
            Assert.Single(client.Markers);

            _pass = (id, bytes) => false;
            Place();
            Sample();
            Assert.Single(client.Markers);

            // With 64-byte labels 2560 markers fill the 64 parts: one more overflows.
            _pass = (id, bytes) => true;
            _theme.Signal.Label = new string('A', 64);
            for (int i = 0; i < 2559; i++)
                Place();
            Sample();
            Assert.True(client.Unavailable);

            Assert.Equal(1, _server.SentSets);
            Assert.Equal(1, _server.FailedSets);
            Assert.Equal(1, _server.Overflows);
        }

        [Fact]
        public void NestedSwitchSupersedesAllRemainingControlSends()
        {
            var a = Join();
            var b = Join(2);
            _sent.Clear();
            _pass = (id, packet) =>
            {
                _pass = (other, next) => true;
                _server.SetEnabled(true);
                return true;
            };
            _server.SetEnabled(false);
            Assert.True(a.Enabled);
            Assert.True(b.Enabled);
            Assert.Equal(a.Revision, b.Revision);
            Assert.Equal(3, _sent.Count);
            Assert.Equal(1, a.Rejected + b.Rejected);
        }

        [Fact]
        public void ProbeHelloStillRetriesALostRenewalAfter120Ticks()
        {
            var hello = new Scrapyard.AuthoringProbe.HelloSchedule();
            Assert.True(hello.Begin(1));
            hello.Received(1);
            for (int tick = 2; tick < 1801; tick++) Assert.False(hello.Begin(tick));
            Assert.True(hello.Begin(1801));
            for (int tick = 1802; tick < 1921; tick++) Assert.False(hello.Begin(tick));
            Assert.True(hello.Begin(1921));
            hello.Received(1922);
            Assert.False(hello.Begin(3721));
            Assert.True(hello.Begin(3722));
        }

        [Fact]
        public void RosterGapForcesFreshSequenceWithoutLosingRegistration()
        {
            Body();
            var client = Join();
            for (int i = 0; i < 4; i++) { Place(); Sample(); }
            Assert.Equal(4, client.Applied);
            long revision = client.Revision;
            _roster.Clear();
            Sample(2);
            Assert.Equal(1, _server.Registrations);
            Body();
            Sample();
            Assert.Equal(5, client.Applied);
            Assert.Equal(4, client.Markers.Length);
            Assert.Equal(revision, client.Revision);
            Place(6000);
            Sample();
            Assert.Equal(5, client.Markers.Length);
        }

        [Fact]
        public void ServerAcceptsOnlyRegistrationFromRemoteOrMatchingLocalHuman()
        {
            var key = Guid.NewGuid();
            var request = SignalWire.Register(key);
            _server.Receive(21337, request, 1, false);
            _server.Receive(Channel, request, 0, false);
            _server.Receive(Channel, request, 0, true);
            _server.Receive(Channel, request, 0, true, 0);
            _server.Receive(Channel, request, 1, true, 2);
            _server.Receive(Channel, SignalWire.State(key, 1, false), 1, false);
            _server.Receive(Channel, SignalWire.Register(Guid.Empty), 1, false);
            Assert.Equal(7, _server.Rejected);
            Assert.Equal(0, _server.Registrations);
            Assert.Empty(_sent);
            _server.Receive(Channel, request, 1, true, 1);
            _server.Receive(Channel, request, 2, false, 1);
            Assert.Equal(2, _server.Senders);
            Assert.Equal(0, _server.Registrations);
            _server.Receive(Channel, SignalWire.Confirm(key, SignalWire.ReadReply(_sent[0], key).Revision), 1, true, 1);
            _server.Receive(Channel, SignalWire.Confirm(key, SignalWire.ReadReply(_sent[1], key).Revision), 2, false, 1);
            Assert.Equal(2, _server.Registrations);
            _server.Unload();
            _server.Receive(Channel, request, 2, false);
            Sample();
            Assert.Equal(0, _server.Registrations);
            Assert.Equal(2, _sent.Count);
            Assert.Equal(0, _queries);
        }

        [Fact]
        public void LostAckRetriesOnceAndRepeatedRegistrationDoesNotResetDelivery()
        {
            _pass = (id, packet) => _sent.Count != 1;
            var client = Join();
            Assert.Null(client.Enabled);
            _server.Update();
            for (int i = 0; i < 120; i++)
                client.Update();
            Assert.True(client.Enabled);
            Assert.Equal(3, _requests);
            Assert.Single(_sent.Skip(1));
            Body();
            Sample();
            Assert.Empty(client.Markers);
            Assert.Equal(1, client.Applied);
            var original = _sent[0].Take(22).ToArray();
            original[5] = 1;
            _server.Update();
            _server.Receive(Channel, original, 1, false);
            Sample();
            Assert.Equal(4, _sent.Count);
            Place();
            Sample();
            Assert.Equal(2, client.Applied);
            Assert.Single(client.Markers);
        }

        [Fact]
        public void PendingSurvivesEmptyTableAndDelayedSpawnThenDeathClearsEvenEmpty()
        {
            var client = Join(1, true);
            Assert.True(client.Enabled);
            Sample();
            Assert.Equal(1, _queries);
            _roster.Add(new SignalPlayer(1, null));
            Sample(35);
            Assert.Equal(0, _server.Selections);
            Assert.Single(_sent);
            Body();
            Sample();
            Assert.Empty(client.Markers);
            Assert.Equal(1, client.Applied);
            _roster.RemoveAt(1);
            Sample(18);
            Assert.Equal(2, client.Applied);
            Assert.Empty(client.Markers);
            Assert.Equal(1, _server.Registrations);
            Body();
            Sample();
            Assert.Equal(3, client.Applied);
            Assert.Equal(4, _sent.Count);
            _roster.Clear();
            Sample(2);
            Assert.Equal(1, _server.Registrations);
            Assert.Equal(58, _queries);
        }

        [Fact]
        public void AReconnectBetweenSamplesStartsUnseenAndOldRepliesCannotClear()
        {
            Body();
            Place();
            var old = Join();
            Sample();
            byte[] stale = _sent.Last();
            old.Unload();
            _roster.Clear();
            _server.Update();
            var fresh = Join();
            Sample();
            Assert.Null(fresh.Markers);
            Assert.Equal(1, _server.Registrations);
            Body(1, 50000);
            Sample();
            Assert.Empty(fresh.Markers);
            fresh.Receive(Channel, stale, true);
            Assert.Equal(1, fresh.Rejected);
            Assert.Empty(fresh.Markers);
            Assert.Equal(4, _requests);
        }

        [Fact]
        public void ReplacingAGuidConsumesOnlyOneSenderSlot()
        {
            Join(1).Unload();
            var oldest = Join(2);
            _server.Update();
            var replacement = Join(1);
            for (ulong id = 3; id <= 257; id++)
                _server.Receive(Channel, SignalWire.Register(Guid.NewGuid()), id, false);

            Assert.Equal(256, _server.Senders);
            Assert.Equal(2, _server.Registrations);
            Assert.Single(_serverLog);
            Body(1);
            Body(2);
            Sample();
            Assert.Empty(replacement.Markers);
            Assert.Empty(oldest.Markers);
        }

        [Fact]
        public void ReconnectingDuringSendStopsTheOldBatchBeforeTheNextPart()
        {
            Body();
            Join();
            for (int i = 0; i < 94; i++)
                Place();
            _sent.Clear();
            _server.Update();
            SignalClient replacement = null;
            _pass = (id, bytes) =>
            {
                _pass = (recipient, packet) => true;
                replacement = Join(id);
                return true;
            };
            Sample();
            // The first part was in flight at reconnect. Only the new acknowledgement may follow.
            Assert.Equal(new byte[] { 3, 2 }, _sent.Select(packet => packet[5]));
            Assert.True(replacement.Enabled);
            Assert.Null(replacement.Markers);
            Assert.Equal(1, replacement.Rejected);
            Sample();
            Assert.Equal(94, replacement.Markers.Length);
            Assert.Equal(1, replacement.Applied);
        }

        [Fact]
        public void CapacityRefusesNewSendersAndThrottlesWarnings()
        {
            Body();
            var listed = Join();
            Sample();
            _sent.Clear();
            for (ulong id = 2; id <= 259; id++)
                _server.Receive(Channel, SignalWire.Register(Guid.NewGuid()), id, false);
            Assert.Equal(256, _server.Senders);
            Assert.Equal(1, _server.Registrations);
            Assert.Single(_serverLog);
            _sent.Clear();
            Body(2);
            Body(3);
            Body(4);
            Place();
            Sample();
            Assert.Single(listed.Markers);
            Assert.Single(_sent);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AllBodiesDiscoverBeforeEitherRecipientGetsTheSet(bool reverse)
        {
            Body(1);
            Body(2, 1000);
            Body(3, 6000);
            if (reverse)
                _roster.Reverse();
            var a = Join();
            var b = Join(2);
            var visited = Place(6000);
            var far = Place(-16000);
            Sample();
            Assert.True(visited.Discovered);
            Assert.Equal(far.Id, Assert.Single(a.Markers).Id);
            Assert.Empty(b.Markers);
            Assert.Equal(1, _queries);
            Assert.Equal(1, _server.Selections);
            _table.Remove(far.Id);
            _table.Remove(visited.Id);
            Assert.Empty(_table.Live);
            Sample();
            Assert.Empty(a.Markers);
            Assert.Equal(2, a.Applied);
            Assert.Equal(1, b.Applied);
        }

        [Fact]
        public void DroneSeesDeliveredMarkersWithoutChangingDiscoveryOrDelivery()
        {
            Body();
            var client = Join();
            var close = Place(3500);
            var far = Place(8500);
            var beyondDelivery = Place(16001);
            Sample();
            Assert.Equal(new[] { close.Id, far.Id }, client.Markers.Select(marker => marker.Id));

            var view = new SignalView();
            var frame = new SignalFrame { Forward = Vector3D.Right, Right = Vector3D.Backward,
                Up = Vector3D.Up, Size = new Vector2(1920, 1080) };
            var distances = new List<string>();
            void At(double cameraX, long tick)
            {
                frame.Camera.X = cameraX;
                distances.Clear();
                view.Draw(tick, 1, frame, client.Display, client.Markers,
                    point => Vector3D.Zero, glyph => distances.Add(glyph.Distance));
            }

            At(0, 0);
            Assert.Equal("3.5 km", Assert.Single(distances));
            At(3000, 1);
            Assert.Equal(new[] { "500 m", "5.5 km" }, distances);
            Sample();
            At(9000, 121);
            Assert.Equal(new[] { "5.5 km", "500 m" }, distances);
            Assert.False(close.Discovered);
            Assert.False(far.Discovered);
            Assert.False(beyondDelivery.Discovered);
            Assert.Equal(1, client.Applied);
            At(0, 122);
            Assert.Equal("3.5 km", Assert.Single(distances));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void LastCountingGridEndsTheSignalForBothClientsWithoutDiscovery(bool removeLast)
        {
            Body(1);
            Body(2, 500);
            var a = Join();
            var b = Join(2);
            var target = _table.Open(_table.TakeId(), new ClusterPlan
            {
                Theme = _theme, Centre = new Vector3D(5000, 0, 0), Radius = 70
            });
            _table.Add(target.Id, new TrackedGrid { EntityId = 101, Ownable = true });
            _table.Add(target.Id, new TrackedGrid { EntityId = 102, Ownable = true });
            _table.Placed(target.Id);
            var control = Place(-4000);
            Sample();
            Assert.Equal(new[] { target.Id, control.Id }, a.Markers.Select(marker => marker.Id));
            Assert.Equal(a.Markers, b.Markers);

            _table.SetClaimed(101, true);
            Sample();
            Assert.Empty(_table.Ended);
            Assert.Equal(new[] { target.Id, control.Id }, a.Markers.Select(marker => marker.Id));
            Assert.Equal(a.Markers, b.Markers);
            Assert.False(target.Discovered);

            if (removeLast)
                _table.Remove(102);
            else
                _table.SetClaimed(102, true);
            Assert.False(target.Discovered);
            Assert.Same(control, Assert.Single(_table.Live));
            var ended = Assert.Single(_table.Ended);
            Assert.Equal(target.Centre, ended.Centre);
            Assert.Equal(target.Radius, ended.Radius);
            Sample();
            Assert.Equal(control.Id, Assert.Single(a.Markers).Id);
            Assert.Equal(control.Id, Assert.Single(b.Markers).Id);

            long before = a.Applied;
            Sample(15);
            Assert.True(a.Applied > before);
            Assert.Equal(control.Id, Assert.Single(a.Markers).Id);
            Assert.Equal(control.Id, Assert.Single(b.Markers).Id);
            _server.Update();
            var rejoined = Join(2);
            Sample();
            Assert.Equal(control.Id, Assert.Single(rejoined.Markers).Id);
            Assert.False(control.Discovered);
        }

        [Fact]
        public void RepeatedSteamIdUsesFirstLivePositionForDeliveryAndAllForDiscovery()
        {
            _roster.Add(new SignalPlayer(1, new Vector3D(double.NaN)));
            Body();
            Body(1, 50000);
            var client = Join();
            var here = Place();
            var other = Place(50000);
            Sample();
            Assert.True(other.Discovered);
            Assert.Equal(here.Id, Assert.Single(client.Markers).Id);
            Assert.Equal(2, _sent.Count);
        }

        [Fact]
        public void RadiusIsInclusiveAndChangesInPositionSettingsAndContentAreSent()
        {
            _settings.VisibleRange = 4000;
            Body();
            var client = Join();
            var record = Place();
            record.Centre = new Vector3D(0, 8000, 0);
            Sample();
            Assert.Single(client.Markers);
            record.Centre = new Vector3D(0, 8000.001, 0);
            Sample();
            Assert.Empty(client.Markers);
            _settings.VisibleRange = 8000;
            Sample();
            Assert.Equal(8000, client.Display.Range);
            Assert.Single(client.Markers);
            record.Centre = new Vector3D(0, 8000.002, 0);
            Sample();
            Assert.Equal(record.Centre, client.Markers[0].Centre);
            _theme.Signal.Colour = 1;
            Sample();
            Assert.Equal(1, client.Markers[0].Colour);
            _theme.Signal.Label = "House";
            Sample();
            Assert.Equal("House", client.Markers[0].Label);
            _settings.IntervalSeconds++;
            Sample();
            Assert.Equal(16, client.Display.IntervalSeconds);
            _theme.Signal.Enabled = false;
            Sample();
            Assert.Empty(client.Markers);
            Assert.Equal(8, client.Applied);
        }

        [Fact]
        public void FailedReadLeavesNoPartialChangesOrLostRegistration()
        {
            var client = Join();
            var record = Place();
            Body();
            Sample();
            _roster.Clear();
            Body(2, 5000);
            _failRead = true;
            // Advance to the next scheduled read even though it throws.
            Assert.Throws<InvalidOperationException>(() => Sample());
            Assert.False(record.Discovered);
            Assert.Equal(1, _server.Registrations);
            _failRead = false;
            _roster.Clear();
            Body(1, 50000);
            Sample();
            Assert.Empty(client.Markers);
            Assert.False(record.Discovered);
            Assert.Equal(3, _queries);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void FailedSecondPartRetriesTheCurrentWorldAndDoesNotBlockAnotherPlayer(bool throws)
        {
            Body();
            Body(2);
            var a = Join();
            var b = Join(2);
            for (int i = 0; i < 94; i++)
                Place();
            _pass = (id, bytes) =>
            {
                if (id == 2 || bytes[38] == 0)
                    return true;
                if (throws)
                    throw new Exception();
                return false;
            };
            Sample();
            Assert.Null(a.Markers);
            Assert.Equal(94, b.Markers.Length);
            _table.Remove(1);
            Sample();
            Assert.Equal(2, a.Applied);
            Assert.Equal(93, a.Markers.Length);
            Assert.Equal(a.Markers, b.Markers);
        }

        [Fact]
        public void FailedClearIsRetriedOnceAndRespawnUsesTheNewBody()
        {
            Body();
            Place();
            var client = Join();
            Sample();
            Assert.Single(client.Markers);
            _roster[0] = new SignalPlayer(1, null);
            _pass = (id, bytes) => false;
            Sample();
            Assert.Single(client.Markers);
            _pass = (id, bytes) => true;
            Sample(2);
            Assert.Empty(client.Markers);
            Assert.Equal(3, client.Applied);
            _roster[0] = new SignalPlayer(1, new Vector3D(50000, 0, 0));
            Sample();
            Assert.Empty(client.Markers);
            Assert.Equal(4, client.Applied);
        }

        [Fact]
        public void LostDeliveryRefreshesOnlyOnFifteenthSample()
        {
            Body();
            var client = Join();
            Place();
            _clients.Clear(); // Successful transport return, no receipt.
            Sample();
            _clients[1] = client;
            Sample(14);
            Assert.Null(client.Markers);
            Assert.Equal(2, _sent.Count);
            Sample();
            Assert.Equal(3, _sent.Count);
            Assert.Single(client.Markers);
            Assert.Equal(2, client.Applied);
        }

        [Fact]
        public void InvalidLocalValuesWaitForCorrectionWithoutSendingOrFloodingTheLog()
        {
            Body();
            var client = Join();
            Place();
            Sample();
            _theme.Signal.Label = "\uD800";
            Sample(2);
            Assert.Single(_serverLog);
            _theme.Signal.Label = "Salvage";
            _settings.VisibleSeconds = 16;
            Sample();
            Assert.Equal(3, _server.InvalidBatches);
            Assert.Equal(2, _sent.Count);
            _settings.VisibleSeconds = 3;
            Sample();
            Assert.Equal(2, client.Applied);
            Assert.Equal("Salvage", client.Markers[0].Label);
        }

        [Fact]
        public void SixtyFourPartsThenOverflowAndAutomaticRecoveryToSameSet()
        {
            Body();
            var client = Join();
            _theme.Signal.Label = new string('A', 64);
            for (int i = 0; i < 2560; i++)
                Place();
            _sent.Clear();
            Sample();
            Assert.Equal(64, _sent.Count);
            Assert.Equal(2560 * 100 + 64 * 48 + 16, _sent.Sum(b => b.Length));
            Assert.Equal(2560, client.Markers.Length);
            Assert.Equal(1, _ticks);
            _sent.Clear();
            var extra = Place();
            Sample();
            Assert.Equal(38, Assert.Single(_sent).Length);
            Assert.True(client.Unavailable);
            Assert.Null(client.Markers);
            Sample(14);
            Assert.Single(_sent);
            Sample();
            Assert.Equal(2, _sent.Count);
            Assert.Single(_serverLog);
            Assert.Single(_clientLog);
            _table.Remove(extra.Id);
            Sample();
            Assert.Equal(2560, client.Markers.Length);
            Assert.False(client.Unavailable);
            Assert.Equal(4, client.Applied);
        }
    }
}
