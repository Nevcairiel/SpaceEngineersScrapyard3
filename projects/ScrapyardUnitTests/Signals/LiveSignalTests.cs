using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Signals;
using Scrapyard.UnitTests.Settings;
using Xunit;
using static Scrapyard.UnitTests.Settings.SettingsDisk;
using static Scrapyard.UnitTests.Signals.SignalWireTests;

namespace Scrapyard.UnitTests.Signals
{
    public class LiveSignalTests
    {
        private const ushort Channel = SignalWire.Channel;
        private const string On = "Signals.Enabled true";
        private const string Reset = "reset Signals.Enabled";
        private readonly SettingsDisk _disk = new SettingsDisk();
        private readonly List<byte[]> _in = new List<byte[]>(), _out = new List<byte[]>();
        private readonly List<string> _log = new List<string>();
        private readonly SignalServer _server;
        private readonly SignalClient _client;
        private bool _dropReply, _dropRequest;
        private readonly SignalDisplay _display = new SignalDisplay(new SignalSettings { VisibleSeconds = 3 });

        public LiveSignalTests()
        {
            _server = new SignalServer(_disk.Service.Active.Signals, new ContentRegistry(new ContentLog()), (id, bytes) =>
            {
                _out.Add(bytes);
                if (!_dropReply && id == 1) _client.Receive(Channel, bytes, true);
                return true;
            }, _log.Add);
            _disk.ReadSignals = () => _server.Enabled;
            _disk.SetSignals = _server.SetEnabled;
            _client = new SignalClient(bytes =>
            {
                _in.Add(bytes);
                if (!_dropRequest) _server.Receive(Channel, bytes, 1, false);
                return true;
            }, _log.Add);
        }

        private Guid Key
        {
            get
            {
                Assert.True(SignalWire.ReadRegistration(_in[0], out Guid key));
                return key;
            }
        }

        private void ServerTicks(int count)
        {
            for (int i = 0; i < count; i++) _server.Update();
        }

        private void Reply(byte[] bytes) => _client.Receive(Channel, bytes, true);

        [Fact]
        public void VerifiedSwitchAndResetAreImmediateAndSourceOnlyChangesAreSilent()
        {
            _client.Update();
            Assert.False(_client.Enabled);
            Assert.Equal(1, _server.Registrations);
            _disk.Service.NoteTemporarySwitch();
            Assert.Contains("active now", _disk.Run("Signals.Enabled false"));
            Assert.Contains("world", _disk.Run("Signals.Enabled"));
            Assert.Contains("default", _disk.Run(Reset));
            Assert.Single(_out);
            Assert.Contains("active now", _disk.Run(On));
            Assert.True(_client.Enabled);
            byte[] data = SignalWire.Pack(Key, _client.Revision, 1, _display, Markers(1))[0];
            Reply(data);
            Assert.Contains("already", _disk.Run(On));
            Assert.Equal(2, _out.Count);
            Assert.Single(_client.Markers);
            Assert.Contains("active now", _disk.Run(Reset));
            Assert.Null(_client.Markers);
            Assert.False(_client.Enabled);
            Assert.False(_server.Enabled);
            Assert.Contains("temporary", _disk.Run("Director.Enabled"));
            Assert.Equal(3, _server.Confirmations);
            Assert.Equal(3, _out.Count);
            Assert.All(_out, b => Assert.Equal(31, b.Length));
            Assert.Equal(Scrapyard.Engine.Settings.SettingsTemplate.Render(), _disk.Text);
        }

        [Theory]
        [InlineData(Backup)]
        [InlineData(Pending)]
        [InlineData(Main)]
        [InlineData("changed")]
        [InlineData("readback")]
        public void FailedSaveNeverAnnouncesOrApplies(string failure)
        {
            _client.Update();
            if (failure == "changed") _disk.Files[Main] = Bytes(_disk.Text + " ");
            _disk.Before = (op, file) =>
            {
                if (op == "open" && file == failure ||
                    failure == "readback" && file == Main && op == "read" && _disk.Calls.Contains("open " + Main))
                    throw new IOException("private");
            };
            string result = _disk.Run(On);
            Assert.DoesNotContain("private", result);
            Assert.DoesNotContain("active now", result);
            Assert.False(_disk.Service.File.Resolution.Values.Signals.Enabled);
            Assert.False(_server.Enabled);
            Assert.False(_client.Enabled);
            Assert.Single(_out);
        }

        [Theory]
        [InlineData("<Other/>")]
        [InlineData("<Signals><VisibleSeconds>20</VisibleSeconds></Signals>")]
        public void FileErrorsPreventEvenSwitchResets(string error)
        {
            var disk = new SettingsDisk("<ScrapyardSettings Version='1'>" + error + "</ScrapyardSettings>");
            disk.SetSignals = _server.SetEnabled;
            Assert.Contains("Fix settings XML", disk.Run(On));
            Assert.Contains("Fix settings XML", disk.Run(Reset));
            Assert.Empty(disk.Calls);
            Assert.False(_server.Enabled);
        }

        [Fact]
        public void UnavailableLinkSavesAndAnIdenticalRetryReconcilesAThrowingSwitch()
        {
            _client.Update();
            _disk.ReadSignals = () => null;
            Assert.Contains("unavailable", _disk.Run(On));
            Assert.Contains("unavailable", _disk.Run("Signals.Enabled"));
            Assert.False(_server.Enabled);
            Assert.True(_disk.Service.File.Resolution.Values.Signals.Enabled);
            _disk.ReadSignals = () => _server.Enabled;
            _disk.SetSignals = enabled => throw new IOException();
            Assert.Contains("switch failed", _disk.Run(On));
            Assert.Contains("Signals.Enabled = false (saved true from world)", _disk.Run("Signals.Enabled"));
            _disk.SetSignals = _server.SetEnabled;
            _disk.Calls.Clear();
            Assert.Contains("active now", _disk.Run(On));
            Assert.DoesNotContain("open " + Main, _disk.Calls);
            Assert.True(_client.Enabled);
        }

        [Fact]
        public void VerifiedSaveStillAppliesOnCleanupFailure()
        {
            _client.Update();
            _disk.Before = (op, file) => { if (op == "delete") throw new IOException(); };
            string answer = _disk.Run(On);
            Assert.Contains("active now", answer);
            Assert.Contains("cleanup failed", answer);
            Assert.True(_client.Enabled);
            Assert.Contains("blocked", _disk.Run(Reset));
            Assert.True(_client.Enabled);
        }

        [Theory]
        [InlineData(1, 1)]
        [InlineData(4, 1)]
        [InlineData(1, 4)]
        public void IndependentClocksDoNotRestartThePulse(int serverSpeed, int clientSpeed)
        {
            _disk.Run(On);
            _client.Update();
            long revision = _client.Revision;
            Reply(SignalWire.Pack(Key, revision, 11, _display, Markers(1))[0]);
            var original = _client.Markers;
            for (int t = 0; t < 18000; t++)
            {
                ServerTicks(serverSpeed);
                for (int i = 0; i < clientSpeed; i++) _client.Update();
                Assert.Equal(revision, _client.Revision);
                Assert.Equal(1, _server.Registrations);
                Assert.Same(original, _client.Markers);
            }
            if (serverSpeed == clientSpeed)
            {
                Assert.Equal(11, _out.Count);
                Assert.Equal(11 * 83, _out.Concat(_in).Sum(p => p.Length));
            }
        }

        [Fact]
        public void SlowClientRecoversOnRenewalAfterMissingOnlyTheSilenceCheck()
        {
            _disk.Run(On);
            _client.Update();
            long first = _client.Revision;
            for (int tick = 1; tick <= 1800; tick++)
            {
                _dropReply = tick == 900; // Server tick 3600.
                ServerTicks(4);
                _dropReply = false;
                _client.Update();
                if (tick == 900) Assert.Equal(2, _out.Count);
                if (tick == 1349) Assert.Equal(1, _server.Registrations);
                if (tick == 1350) Assert.Equal(0, _server.Registrations);
            }
            Assert.Equal(3, _out.Count);
            Assert.Equal(1, _server.Registrations);
            long recovered = _client.Revision;
            Assert.True(recovered > first);
            Reply(SignalWire.Pack(Key, recovered, 1, _display, Markers(1))[0]);
            for (int tick = 0; tick < 1800; tick++)
            {
                ServerTicks(4);
                _client.Update();
            }
            Assert.Equal(recovered, _client.Revision);
            Assert.Single(_client.Markers);
        }

        [Fact]
        public void FullTableKeepsConfirmedPeersUntilOneExpiresAndLimitsWarnings()
        {
            _dropReply = true;
            var confirms = new List<byte[]>();
            for (ulong id = 1; id <= 256; id++)
            {
                Guid key = Guid.NewGuid();
                _server.Receive(Channel, SignalWire.Register(key), id, false);
                long revision = SignalWire.ReadReply(_out.Last(), key).Revision;
                confirms.Add(SignalWire.Confirm(key, revision));
                _server.Receive(Channel, confirms.Last(), id, false);
            }
            Guid next = Guid.NewGuid();
            byte[] request = SignalWire.Register(next);
            _server.Receive(Channel, request, 257, false);
            ServerTicks(3599);
            _server.Receive(Channel, request, 257, false);
            Assert.Single(_log);
            Assert.Equal(256, _out.Count);
            ServerTicks(1);
            _server.Receive(Channel, request, 257, false);
            Assert.Equal(2, _log.Count);
            Assert.All(_log, line => Assert.Contains("registration capacity", line));
            Assert.Equal(3, _server.Rejected);
            Assert.Equal(256, _server.Registrations);
            Assert.Equal(512, _out.Count);

            // All but the last peer answer the server's silence check.
            for (int i = 0; i < 255; i++)
                _server.Receive(Channel, confirms[i], (ulong)(i + 1), false);
            ServerTicks(1799);
            Assert.Equal(256, _server.Registrations);
            ServerTicks(1);
            Assert.Equal(255, _server.Senders);
            _server.Receive(Channel, request, 257, false);
            long admitted = SignalWire.ReadReply(_out.Last(), next).Revision;
            _server.Receive(Channel, SignalWire.Confirm(next, admitted), 257, false);
            Assert.Equal(256, _server.Registrations);
            Assert.Equal(3, _server.Rejected);
        }

        [Fact]
        public void ExpiryRetiresTheKeyAndLateStateCannotResurrectIt()
        {
            _disk.Run(On);
            _client.Update();
            byte[] old = _out[0];
            Reply(SignalWire.Pack(Key, _client.Revision, 9, _display, Markers(1))[0]);
            _dropRequest = _dropReply = true;
            for (int i = 0; i < 5399; i++) { _server.Update(); _client.Update(); }
            Assert.Equal(2, _out.Count);
            Assert.Single(_client.Markers);
            Assert.Equal(1, _server.Registrations);
            _server.Update();
            Assert.Equal(0, _server.Senders);
            _dropRequest = _dropReply = false;
            _client.Update();
            Assert.Equal(1, _server.Registrations);
            Assert.Null(_client.Markers);
            Assert.Equal(0, _client.Applied);
            Assert.True(SignalWire.ReadRegistration(_in[_in.Count - 2], out Guid fresh));
            Assert.NotEqual(Key, fresh);
            Reply(old);
            Assert.Equal(1, _client.Rejected);
            Assert.True(_client.Enabled);
        }

        [Fact]
        public void LostFirstConfirmationGetsAnotherChanceAt120Ticks()
        {
            _dropReply = true;
            _client.Update();
            _dropRequest = true;
            Reply(_out[0]);
            Assert.False(_client.Enabled);
            Assert.Equal(0, _server.Registrations);
            _dropRequest = _dropReply = false;
            ServerTicks(119);
            Assert.Single(_out);
            ServerTicks(1);
            Assert.Equal(1, _server.Registrations);
            Assert.Equal(_out[0], _out[1]);
            ServerTicks(1800);
            Assert.Equal(2, _out.Count);
        }

        [Fact]
        public void LostSwitchAndConfirmationRetryOnlyTheLatestRevision()
        {
            _client.Update();
            _dropReply = true;
            _server.SetEnabled(true);
            byte[] obsolete = _out.Last();
            _server.SetEnabled(false);
            byte[] current = _out.Last();
            foreach (int delay in new[] { 120, 240, 480, 960, 1800 })
            {
                int count = _out.Count;
                ServerTicks(delay - 1);
                Assert.Equal(count, _out.Count);
                _server.Update();
                Assert.Equal(count + 1, _out.Count);
                Assert.Equal(current, _out.Last());
            }
            _dropRequest = true;
            Reply(current);
            Reply(obsolete);
            Assert.False(_client.Enabled);
            Assert.Equal(1, _client.Rejected);
            _dropReply = _dropRequest = false;
            // Keep the connection alive with a renewal despite a lost Confirm.
            _server.Receive(Channel, _in[0], 1, false);
            Assert.Equal(2, _server.Confirmations);
            int afterRenewal = _out.Count;
            ServerTicks(1800);
            Assert.Equal(afterRenewal, _out.Count);
        }

        [Fact]
        public void OldAndPartialSetsCannotCrossRapidRevisionsEvenIfOffWasLost()
        {
            _disk.Run(On);
            _client.Update();
            long first = _client.Revision;
            Reply(SignalWire.Pack(Key, first, 9, _display, Markers(1))[0]);
            var partial = SignalWire.Pack(Key, first, 10, _display, Markers(94));
            Reply(partial[0]);
            _dropReply = true;
            _server.SetEnabled(false);
            var off = _out.Last();
            _server.SetEnabled(true);
            Reply(_out.Last());
            Assert.True(_client.Enabled);
            Assert.Null(_client.Markers);
            Assert.Equal(0, _client.Applied);
            Assert.Equal(0, _client.Display.Range);
            Reply(partial[1]);
            Reply(off);
            Reply(SignalWire.State(Key, _client.Revision, false));
            Reply(SignalWire.Pack(Key, first, 11, _display, Markers(6016))[0]);
            Assert.Equal(4, _client.Rejected);
            Assert.False(_client.Unavailable);
            Reply(SignalWire.Pack(Key, _client.Revision, 1, _display, Markers(2))[0]);
            Reply(_out.Last());
            Assert.Equal(2, _client.Markers.Length);
            Assert.Equal(1, _client.Applied);
        }

        [Fact]
        public void CandidateCannotReplaceCurrentWithoutItsOwnConfirmation()
        {
            _client.Update();
            var old = _in[0];
            var oldConfirm = _in[1];
            Guid next = Guid.NewGuid();
            _dropReply = true;
            _server.Update();
            _server.Receive(Channel, SignalWire.Register(next), 1, false);
            var candidate = SignalWire.ReadReply(_out.Last(), next);
            _server.Receive(Channel, SignalWire.Confirm(next, candidate.Revision), 2, false);
            _server.Receive(Channel, SignalWire.Confirm(next, candidate.Revision + 1), 1, false);
            _server.Receive(Channel, SignalWire.Confirm(next, candidate.Revision), 1, true, 2);
            Assert.Equal(3, _server.Rejected);
            Assert.Equal(1, _server.Confirmations);
            _server.Receive(Channel, SignalWire.Confirm(next, candidate.Revision), 1, false);
            _server.Update();
            _server.Receive(Channel, old, 1, false);
            _server.Receive(Channel, oldConfirm, 1, false);
            Assert.Equal(4, _server.Rejected);
            ServerTicks(100);
            _server.Receive(Channel, SignalWire.Register(next), 1, false);
            Assert.Equal(candidate.Revision, SignalWire.ReadReply(_out.Last(), next).Revision);
        }

        [Fact]
        public void CandidateExpiresSeparatelyFromTheRenewingCurrentPeer()
        {
            _client.Update();
            _server.Update();
            Guid stale = Guid.NewGuid();
            _server.Receive(Channel, SignalWire.Register(stale), 1, false);
            var challenge = SignalWire.ReadReply(_out.Last(), stale);
            for (int i = 0; i < 5400; i++) { _server.Update(); _client.Update(); }
            Assert.Equal(1, _server.Registrations);
            _server.Receive(Channel, SignalWire.Confirm(stale, challenge.Revision), 1, false);
            Assert.Equal(1, _server.Rejected);
            _server.SetEnabled(true);
            Assert.True(_client.Enabled);
        }

        [Fact]
        public void PerSenderLimitPrecedesRevisionAllocationAndExpiresUnusedCandidates()
        {
            _dropReply = true;
            for (int i = 0; i < 100; i++)
                _server.Receive(Channel, SignalWire.Register(Guid.NewGuid()), 1, false);
            Guid second = Guid.NewGuid();
            _server.Receive(Channel, SignalWire.Register(second), 2, false);
            Assert.Equal(2, _out.Count);
            Assert.Equal(2, SignalWire.ReadReply(_out.Last(), second).Revision);
            Assert.Equal(99, _server.Rejected);
            for (ulong id = 3; id <= 257; id++)
                _server.Receive(Channel, SignalWire.Register(Guid.NewGuid()), id, false);
            Assert.Equal(256, _server.Senders);
            ServerTicks(5399);
            Assert.Equal(256, _server.Senders);
            _server.Update();
            Assert.Equal(0, _server.Senders);
            _server.Receive(Channel, SignalWire.Register(Guid.NewGuid()), 257, false);
            Assert.Equal(1, _server.Senders);
        }

        [Fact]
        public void MixedVersionsNeverEstablishStateOrFloodWarnings()
        {
            _dropReply = true;
            _client.Update();
            var v1 = (byte[])_in[0].Clone();
            v1[4] = 1;
            var state = v1.Concat(new byte[] { 1 }).ToArray();
            state[5] = 2;
            for (int i = 0; i < 10; i++)
            {
                _server.Receive(Channel, v1, 2, false);
                Reply(state);
            }
            Assert.Equal(2, _log.Count);
            Assert.Single(_out);
            Assert.Null(_client.Enabled);
            Assert.Equal(0, _server.Registrations);
        }
    }
}
