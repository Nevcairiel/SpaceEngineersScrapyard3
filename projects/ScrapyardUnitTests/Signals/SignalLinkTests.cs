using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Reports;
using Scrapyard.Engine.Signals;
using Scrapyard.Engine.Tracking;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Signals
{
    public class SignalLinkTests
    {
        private class Transport : ISignalTransport
        {
            public ulong LocalPlayerId { get; set; }
            public int Subscriptions, Removals, Requests, Sends;
            public Action<ushort, byte[], ulong, bool> Handler;
            public Action<byte[]> ToServer;
            public Action<ulong, byte[]> ToClient;
            public bool FailListen, FailStop;

            public void Listen(Action<ushort, byte[], ulong, bool> handler)
            {
                Subscriptions++;
                if (FailListen)
                    throw new InvalidOperationException();
                Handler = handler;
            }

            public void StopListening(Action<ushort, byte[], ulong, bool> handler)
            {
                Assert.Equal(Handler, handler);
                Removals++;
                if (FailStop)
                    throw new InvalidOperationException();
                Handler = null;
            }

            public bool Request(byte[] bytes)
            {
                Requests++;
                ToServer(bytes);
                return true;
            }

            public bool Reply(ulong id, byte[] bytes)
            {
                Sends++;
                ToClient(id, bytes);
                return true;
            }
        }

        private readonly SignalSettings _settings = new SignalSettings { Enabled = true, DiscoveryRange = 2000, VisibleSeconds = 3 };
        private readonly ContentRegistry _content = new ContentRegistry(new ContentLog());
        private readonly List<Exception> _faults = new List<Exception>();
        private readonly List<string> _log = new List<string>();
        private readonly Transport _local = new Transport();
        private readonly Transport _remote = new Transport();

        private SignalLink Connect(Transport transport, bool server = false, bool dedicated = false)
        {
            return new SignalLink(server ? _settings : null, server ? _content : null,
                dedicated, transport, _log.Add, _faults.Add);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HostWaitsForIdentityAndAppliesLocalReplyInsideRequest(bool enabled)
        {
            _settings.Enabled = enabled;
            var host = Connect(_local, true);
            bool beforeReturn = false;
            _local.ToServer = bytes =>
            {
                _local.Handler(SignalWire.Channel, bytes, 42, true);
                beforeReturn = host.Client.Enabled == enabled;
            };
            for (int i = 0; i < 2000; i++)
                host.Update();
            Assert.Equal(1, _local.Subscriptions);
            Assert.Equal(0, _local.Requests);
            Assert.Null(host.Client.Enabled);
            _local.LocalPlayerId = 42;
            host.Update();
            Assert.True(beforeReturn);
            Assert.Equal(1, host.Server.Registrations);
            Assert.Equal(0, _local.Sends);
            for (int i = 0; i < 2000; i++)
                host.Update();
            Assert.Equal(4, _local.Requests);
            Assert.Empty(_faults);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ServerControlRunsBeforeWaitingForLocalPlayerOrReturningOnDedicated(bool dedicated)
        {
            var link = Connect(_local, true, dedicated);
            _local.ToClient = (id, bytes) => { };
            link.Update();
            _local.Handler(SignalWire.Channel, SignalWire.Register(Guid.NewGuid()), 42, false);
            for (int i = 0; i < 119; i++) link.Update();
            Assert.Equal(1, _local.Sends);
            link.Update();
            Assert.Equal(2, _local.Sends);
            Assert.Equal(0, _local.Requests);
        }

        [Fact]
        public void HostReceivesBothSwitchesAndConfirmsBeforeTheOperationReturns()
        {
            _settings.Enabled = false;
            var host = Connect(_local, true);
            _local.LocalPlayerId = 42;
            _local.ToServer = bytes => _local.Handler(SignalWire.Channel, bytes, 42, true);
            host.Update();
            Assert.False(host.Client.Enabled);
            host.Server.SetEnabled(true);
            Assert.True(host.Client.Enabled);
            Assert.Equal(2, host.Server.Confirmations);
            host.Server.SetEnabled(false);
            Assert.False(host.Client.Enabled);
            Assert.Equal(3, host.Server.Confirmations);
            Assert.Equal(0, _local.Sends);
            Assert.Empty(_faults);
        }

        [Fact]
        public void RoutineRenewalsLeaveRoomToLogTheNextSwitchAndFirstSet()
        {
            _settings.Enabled = false;
            var host = Connect(_local, true);
            _local.LocalPlayerId = 42;
            _local.ToServer = bytes => _local.Handler(SignalWire.Channel, bytes, 42, true);
            host.Update();
            for (int i = 0; i < 30 * 1800; i++) host.Update();
            Assert.Equal(31, host.Server.Confirmations);
            Assert.Single(_log, line => line.Contains("state confirmed"));

            host.Server.SetEnabled(true);
            new SignalScan(new ClusterTable(), _settings,
                rows => rows.Add(new SignalPlayer(42, Vector3D.Zero)), host.Server).Update();
            Assert.Single(_log, line => line.Contains("state confirmed, enabled=True, revision=2"));
            Assert.Contains(_log, line => line.Contains("registered, enabled=True, revision=2"));
            Assert.Contains(_log, line => line.Contains("first complete set, markers=0, revision=2"));
            Assert.Empty(_faults);
        }

        [Fact]
        public void ThirtySwitchesWriteTwentyFourControlLines()
        {
            // On a host each switch is confirmed by the server and registered by the client.
            _settings.Enabled = false;
            var host = Connect(_local, true);
            _local.LocalPlayerId = 42;
            _local.ToServer = bytes => _local.Handler(SignalWire.Channel, bytes, 42, true);
            host.Update();

            for (int i = 0; i < 30; i++)
                host.Server.SetEnabled(i % 2 == 0);

            Assert.Equal(31, host.Client.Revision);
            Assert.Equal(24, _log.Count(line => line.Contains("state confirmed") || line.Contains(" registered, ") || line.Contains("first complete set")));
            Assert.Empty(_faults);
        }

        [Fact]
        public void TwentyFiveConfirmationsOnADedicatedServerWriteTwentyFourLines()
        {
            // A dedicated server writes no client lines: each line is a confirmation, of the
            // revision of the State its sender was given.
            var link = Connect(_local, true, true);
            byte[] state = null;
            _local.ToClient = (id, bytes) => state = bytes;
            link.Update();
            for (ulong id = 1; id <= 25; id++)
            {
                var key = Guid.NewGuid();
                _local.Handler(SignalWire.Channel, SignalWire.Register(key), id, false);
                _local.Handler(SignalWire.Channel, SignalWire.Confirm(key, SignalWire.ReadReply(state, key).Revision), id, false);
            }

            Assert.Equal(25, link.Server.Registrations);
            Assert.Equal(24, _log.Count(line => line.Contains("state confirmed")));
            Assert.Empty(_faults);
        }

        [Fact]
        public void AFirstSetAfterTwentyFourControlLinesWritesNone()
        {
            _settings.Enabled = false;
            var host = Connect(_local, true);
            _local.LocalPlayerId = 42;
            _local.ToServer = bytes => _local.Handler(SignalWire.Channel, bytes, 42, true);
            host.Update();
            for (int i = 0; i < 31; i++)
                host.Server.SetEnabled(i % 2 == 0);

            new SignalScan(new ClusterTable(), _settings,
                rows => rows.Add(new SignalPlayer(42, Vector3D.Zero)), host.Server).Update();

            Assert.NotNull(host.Client.Markers);
            Assert.Equal(24, _log.Count(line => line.Contains("state confirmed") || line.Contains(" registered, ") || line.Contains("first complete set")));
            Assert.DoesNotContain(_log, line => line.Contains("first complete set"));
            Assert.Empty(_faults);
        }

        [Fact]
        public void AConfirmationThatUnloadsTheLinkWritesNoControlLine()
        {
            // The client's Ready came before its Confirm, so the confirmation sends the deferred
            // notice, and that send unloads the link before the confirmation returns to it.
            var link = Connect(_local, true, true);
            _local.ToClient = (id, bytes) => { };
            link.Update();
            var reports = new ReportServer(link.Server.ReportsFor, _ => true, _ => false, () => true, r => null,
                (id, bytes) => { link.Unload(); return true; });
            link.Server.ConnectReports(reports);
            var key = Guid.NewGuid();
            _local.Handler(SignalWire.Channel, SignalWire.Register(key), 42, false);
            reports.Receive(42, false, 0, ReportWire.Control(ReportPacket.Ready, key));

            _local.Handler(SignalWire.Channel, SignalWire.Confirm(key, 1), 42, false);

            Assert.False(link.Listening);
            Assert.DoesNotContain(_log, line => line.Contains("state confirmed"));
            Assert.Empty(_faults);
        }

        [Fact]
        public void RetryAfterRegistrationFailureDoesNotConsumeAnAttemptOrInstallTwice()
        {
            _local.FailListen = true;
            _local.ToServer = bytes => { };
            var client = Connect(_local);
            Assert.Throws<InvalidOperationException>(client.Update);
            Assert.False(client.Listening);
            Assert.Equal(0, _local.Requests);
            _local.FailListen = false;
            client.Update();
            client.Update();
            Assert.True(client.Listening);
            Assert.Equal(2, _local.Subscriptions);
            Assert.Equal(1, _local.Requests);
            client.Unload();
            client.Unload();
            Assert.Equal(1, _local.Removals);
            Assert.Null(_local.Handler);
            client.Update();
            Assert.Equal(2, _local.Subscriptions);
        }

        [Fact]
        public void RequestAndReplyFaultsAreReportedOnceAndTheNextRetryStillRegisters()
        {
            var server = Connect(_local, true, true);
            var remote = Connect(_remote);
            var requestFault = new InvalidOperationException("request");
            var replyFault = new InvalidOperationException("reply");
            _remote.ToServer = bytes => { throw requestFault; };
            server.Update();
            remote.Update();
            Assert.Same(requestFault, Assert.Single(_faults));
            Assert.Null(remote.Client.Enabled);

            _remote.ToServer = bytes => _local.Handler(SignalWire.Channel, bytes, 2, false);
            _local.ToClient = (id, bytes) => { throw replyFault; };
            for (int tick = 1; tick <= 120; tick++)
                remote.Update();
            Assert.Equal(2, _faults.Count);
            Assert.Same(replyFault, _faults[1]);
            Assert.Null(remote.Client.Enabled);

            _local.ToClient = (id, bytes) => _remote.Handler(SignalWire.Channel, bytes, 0, true);
            server.Update();
            for (int tick = 121; tick <= 360; tick++)
                remote.Update();
            Assert.True(remote.Client.Enabled);
            Assert.Equal(4, _remote.Requests);
            Assert.Equal(2, _local.Sends);
            Assert.Equal(1, server.Server.Registrations);
            Assert.Equal(2, _faults.Count);
        }

        [Fact]
        public void DedicatedServerRejectsLocalRequestsAndNeverBecomesAClient()
        {
            var server = Connect(_local, true, true);
            server.Update();
            var register = SignalWire.Register(Guid.NewGuid());
            _local.Handler(SignalWire.Channel, register, 0, true);
            _local.Handler(SignalWire.Channel, register, 42, true);
            _local.Handler(21337, register, 42, false);
            _local.Handler(SignalWire.Channel, SignalWire.State(Guid.NewGuid(), 1, true), 42, false);
            Assert.Equal(4, server.Server.Rejected);
            Assert.Equal(0, server.Server.Registrations);
            Assert.Null(server.Client);
            Assert.Equal(0, server.Replies);
            Assert.Equal(0, _local.Requests);
            Assert.Empty(_faults);
        }

        [Fact]
        public void FailedUnsubscribeLeavesAnInertHandler()
        {
            var host = Connect(_local, true);
            host.Update();
            _local.FailStop = true;
            Assert.Throws<InvalidOperationException>(host.Unload);
            Assert.Null(host.Server);
            Assert.Null(host.Client);
            _local.Handler(SignalWire.Channel, SignalWire.Register(Guid.NewGuid()), 42, false);
            host.Unload();
            host.Update();
            Assert.False(host.Listening);
            Assert.Equal(0, _local.Sends);
            Assert.Equal(1, _local.Removals);
            Assert.Empty(_faults);
        }

        [Fact]
        public void RemoteReceiverChecksBothDirectionAndChannelAndIgnoresOldSession()
        {
            byte[] request = null;
            _remote.ToServer = bytes => request = bytes;
            var remote = Connect(_remote);
            remote.Update();
            Assert.True(SignalWire.ReadRegistration(request, out Guid key));
            var ack = SignalWire.State(key, 1, false);
            _remote.Handler(21337, ack, 0, true);
            _remote.Handler(SignalWire.Channel, ack, 99, false);
            Assert.Null(remote.Client.Enabled);
            remote.Unload();
            remote = Connect(_remote);
            remote.Update();
            _remote.Handler(SignalWire.Channel, ack, 0, true);
            Assert.Null(remote.Client.Enabled);
            Assert.True(SignalWire.ReadRegistration(request, out Guid next));
            _remote.Handler(SignalWire.Channel, SignalWire.State(next, 1, false), 0, true);
            Assert.False(remote.Client.Enabled);
            Assert.DoesNotContain(_log, line => line.Contains(key.ToString()) || line.Contains(next.ToString()));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HostAndRemoteShareDiscoveryEvenDuringTheHiddenInterval(bool dedicated)
        {
            var server = Connect(_local, true, dedicated);
            var remote = Connect(_remote);
            _local.LocalPlayerId = 1;
            _local.ToServer = bytes => _local.Handler(SignalWire.Channel, bytes, 1, true);
            _remote.ToServer = bytes => _local.Handler(SignalWire.Channel, bytes, 2, false);
            var targets = new List<ulong>();
            _local.ToClient = (id, bytes) =>
            {
                targets.Add(id);
                _remote.Handler(SignalWire.Channel, bytes, 0, true);
            };
            server.Update();
            remote.Update();
            Assert.True(remote.Client.Enabled);
            Assert.Equal(dedicated ? 1 : 2, server.Server.Registrations);

            var theme = new ThemeDef { Mod = "A", Id = "Farm" };
            _content.Themes.Add(theme.Key, theme);
            var table = new ClusterTable();
            var cluster = table.Open(table.TakeId(), new ClusterPlan { Theme = theme, Centre = new Vector3D(0, 0, -5000) });
            table.Add(cluster.Id, new TrackedGrid { EntityId = 11 });
            table.Placed(cluster.Id);
            var visitor = Vector3D.Zero;
            var scan = new SignalScan(table, _settings, roster =>
            {
                roster.Add(new SignalPlayer(2, Vector3D.Zero));
                roster.Add(new SignalPlayer(1, visitor));
            }, server.Server);
            scan.Update();
            Assert.Single(remote.Client.Markers);
            if (!dedicated)
                Assert.Equal(server.Client.Markers, remote.Client.Markers);

            var view = new SignalView();
            var frame = new SignalFrame { Forward = Vector3D.Forward, Up = Vector3D.Up,
                Right = Vector3D.Right, Size = new Vector2(1920, 1080) };
            var results = new List<SignalGlyph>();
            void Draw(long tick, SignalFrame? ready)
            {
                view.Draw(tick, 1, ready, remote.Client.Display, remote.Client.Markers, p => Vector3D.Zero, results.Add);
            }
            Draw(0, null);
            Assert.Empty(results);
            Draw(10, frame);
            Assert.Equal(theme.Signal.Label, Assert.Single(results).Label);
            Assert.Equal("5 km", Assert.Single(results).Distance);
            results.Clear();
            Draw(190, frame);
            visitor = cluster.Centre;
            for (int tick = 0; tick < 240; tick++)
                scan.Update();
            Assert.True(cluster.Discovered);
            Assert.Empty(remote.Client.Markers);
            if (!dedicated)
                Assert.Empty(server.Client.Markers);
            Draw(910, frame);
            Assert.Empty(results);
            Assert.Equal(new ulong[] { 2, 2, 2 }, targets);
            Assert.Empty(_faults);
        }
    }
}
