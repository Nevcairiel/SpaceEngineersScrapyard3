using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Signals;
using Xunit;
using static Scrapyard.UnitTests.Signals.SignalWireTests;

namespace Scrapyard.UnitTests.Signals
{
    public class SignalClientTests
    {
        private readonly List<byte[]> _requests = new List<byte[]>();
        private readonly List<string> _log = new List<string>();
        private readonly SignalClient _client;
        private readonly Guid _key;
        private static readonly SignalDisplay Display = new SignalDisplay(new SignalSettings { VisibleSeconds = 3 });

        public SignalClientTests()
        {
            _client = new SignalClient(bytes => { _requests.Add(bytes); return true; }, _log.Add);
            Assert.Empty(_requests);
            _client.Update();
            Assert.True(SignalWire.ReadRegistration(Assert.Single(_requests), out _key));
        }

        private void Tick(int count)
        {
            for (int i = 0; i < count; i++)
                _client.Update();
        }

        private void Reply(byte[] bytes)
        {
            _client.Receive(SignalWire.Channel, bytes, true);
        }

        private byte[][] Set(long sequence, int count = 94)
        {
            return SignalWire.Pack(_key, 1, sequence, Display, Markers(count));
        }

        [Fact]
        public void FailedAndLostAttemptsUseTheSameKeyAndSlowToThirtySeconds()
        {
            int tick = 0;
            var attempts = new List<int>();
            var client = new SignalClient(bytes =>
            {
                attempts.Add(tick);
                _requests.Add(bytes);
                if (tick == 0)
                    throw new Exception();
                return tick != 120;
            }, _log.Add);
            for (; tick < 10000; tick++)
                client.Update();
            Assert.Equal(new[] { 0, 120, 360, 840, 1800, 3600, 5400, 7200, 9000 }, attempts);
            Assert.All(_requests.Skip(1), r => Assert.Equal(_requests[1], r));
            Assert.True(SignalWire.ReadRegistration(_requests[1], out Guid other));
            Assert.NotEqual(_key, other);
            Assert.Null(client.Enabled);
            client.Receive(SignalWire.Channel, SignalWire.State(_key, 1, true), true);
            Assert.Null(client.Enabled);
            client.Receive(SignalWire.Channel, SignalWire.State(other, 1, true), true);
            Assert.True(client.Enabled);
        }

        [Fact]
        public void WrongChannelDirectionKeyAndKindCannotDisableOrReplace()
        {
            var disabled = SignalWire.State(_key, 1, false);
            _client.Receive(21337, disabled, true);
            _client.Receive(SignalWire.Channel, disabled, false);
            Reply(SignalWire.State(Guid.NewGuid(), 1, false));
            Reply(_requests[0]);
            Reply(null);
            Assert.Equal(5, _client.Rejected);
            Assert.Null(_client.Enabled);
            Reply(Set(1, 1)[0]);
            Assert.Null(_client.Enabled);
            Reply(SignalWire.State(_key, 1, true));
            Reply(Set(1, 1)[0]);
            Reply(disabled);
            Reply(SignalWire.State(_key, 1, true));
            Tick(2000);
            Assert.Equal(4, _requests.Count);
            Assert.True(_client.Enabled);
            Assert.Equal(1, _client.Applied);
            Assert.Single(_client.Markers);
            _client.Unload();
            Reply(Set(2, 1)[0]);
            Tick(2000);
            Assert.Null(_client.Markers);
            Assert.Null(_client.Enabled);
            Assert.Equal(4, _requests.Count);
        }

        [Fact]
        public void DisabledRenewsButRejectsMarkerData()
        {
            var set = Set(1);
            Reply(set[1]);
            Reply(SignalWire.State(_key, 1, false));
            Reply(set[0]);
            Reply(Set(2, 1)[0]);
            Tick(4000);
            Assert.Equal(4, _requests.Count);
            Assert.False(_client.Enabled);
            Assert.Null(_client.Markers);
        }

        [Fact]
        public void ReorderedPartsAndIdenticalDuplicatesApplyOnceInServerOrder()
        {
            Reply(SignalWire.State(_key, 1, true));
            var parts = Set(3, 190);
            Reply(parts[2]);
            Tick(120);
            Assert.Equal(2, _requests.Count);
            Reply(parts[0]);
            Reply((byte[])parts[0].Clone());
            Assert.Null(_client.Markers);
            Assert.True(_client.Enabled);
            Reply(parts[1]);
            Assert.Equal(Markers(190), _client.Markers);
            Assert.True(Display.Same(_client.Display));
            Assert.Equal(3, _client.Applied);
            var original = _client.Markers;
            foreach (var part in parts)
                Reply(part);
            Tick(2000);
            Assert.Same(original, _client.Markers);
            Assert.Equal(3, _requests.Count);
        }

        [Fact]
        public void ALatePartOfAnOlderSetCannotJoinANewerOne()
        {
            // Two sets of 94 markers in two parts each, whose ids differ; a retry can reorder them.
            Reply(SignalWire.State(_key, 1, true));
            var older = Markers(94).Select(m => new SignalMarker { Id = m.Id + 1000, Centre = m.Centre, Colour = m.Colour, Label = m.Label }).ToList();
            byte[][] old = SignalWire.Pack(_key, 1, 1, Display, older);
            byte[][] parts = Set(2);

            Reply(parts[0]);
            Reply(old[1]);
            Reply(parts[1]);

            Assert.Equal(Markers(94), _client.Markers);
            Assert.Equal(2, _client.Applied);
        }

        [Theory]
        [InlineData(0, new[] { 5401, 5521, 5761, 6241, 7201 })]
        [InlineData(1000, new[] { 6400, 6520, 6760, 7240, 8200 })]
        public void AClientThatExpiredRegistersAgainOnTheFastSchedule(int stateAgain, int[] expected)
        {
            // The server goes silent after the client was registered: 5400 ticks after the
            // last State the client starts over with a new key, at once and then at the
            // delays of a first registration. The same State again, at a tick off the
            // renewals, moves the expiry off them too.
            Reply(SignalWire.State(_key, 1, true));
            var again = new List<int>();
            for (int tick = 2; tick <= 9000; tick++)
            {
                int before = _requests.Count;
                _client.Update();
                Guid key;
                if (_requests.Count > before && SignalWire.ReadRegistration(_requests.Last(), out key) && key != _key)
                    again.Add(tick);
                if (tick == stateAgain)
                    Reply(SignalWire.State(_key, 1, true));
            }

            Assert.Equal(expected, again);
        }

        [Fact]
        public void LaterPartsThatClaimMoreRecordsThanFitBesideTheFirstDiscardTheSet()
        {
            // Parts 1 and 2 of a set of three hold 94 and 3 records. A set of 206 would need
            // 109 in part 0, which holds 108 at most beside its settings.
            Reply(SignalWire.State(_key, 1, true));
            byte[][] parts = Set(2, 190);
            Assert.Equal(3, parts.Length);
            parts[1][42] = 206;
            parts[2][42] = 206;

            Reply(parts[1]);
            Assert.Equal(0, _client.Rejected);
            Reply(parts[2]);
            Assert.Equal(1, _client.Rejected);
            Reply(parts[1]);
            Assert.Equal(2, _client.Rejected);
        }

        [Fact]
        public void AfterUnloadAReplyChangesNothingAndLogsNothing()
        {
            Reply(SignalWire.State(_key, 1, true));
            _client.Unload();
            long rejected = _client.Rejected;
            byte[] otherVersion = SignalWire.State(_key, 2, true);
            otherVersion[4] = 3;

            Reply(SignalWire.State(_key, 2, true));
            Reply(otherVersion);

            Assert.Null(_client.Enabled);
            Assert.Equal(rejected, _client.Rejected);
            Assert.Empty(_log);
        }

        [Fact]
        public void ExpiryHoldsTheSequenceEvenOverACompleteIntermediateSet()
        {
            Reply(SignalWire.State(_key, 1, true));
            Reply(Set(4, 1)[0]);
            var parts = Set(6);
            Reply(parts[0]);
            Tick(599);
            Reply(parts[0]);
            Tick(1);
            Reply(Set(5, 0)[0]);
            Reply(parts[1]);
            Reply(parts[0]);
            Assert.Equal(4, _client.Applied);
            Assert.Single(_client.Markers);
            foreach (var part in Set(7))
                Reply(part);
            Assert.Equal(7, _client.Applied);
            Assert.Equal(94, _client.Markers.Length);
        }

        [Fact]
        public void ANewerRemovalCancelsTheWholeTransferButCorruptionDoesNot()
        {
            Reply(SignalWire.State(_key, 1, true));
            Reply(Set(1, 1)[0]);
            var parts = Set(2);
            Reply(parts[1]);
            var broken = Set(999, 1)[0];
            broken[100] = 0xff;
            Reply(broken);
            Reply(parts[0]);
            Assert.Equal(2, _client.Applied);
            var pending = Set(3);
            Reply(pending[0]);
            Reply(Set(4, 0)[0]);
            Reply(pending[1]);
            Assert.Equal(4, _client.Applied);
            Assert.Empty(_client.Markers);
        }

        [Theory]
        [InlineData("copy")]
        [InlineData("id")]
        [InlineData("total")]
        [InlineData("sum")]
        public void ConflictsDiscardTheSequence(string conflict)
        {
            Reply(SignalWire.State(_key, 1, true));
            Reply(Set(1, 1)[0]);
            var parts = Set(2);
            if (conflict == "sum")
                parts[0][42] = 95;
            Reply(parts[0]);
            if (conflict == "copy")
            {
                parts[0][100] = (byte)'X'; // Caller reuses a byte array.
                Reply(parts[0]);
            }
            if (conflict == "id")
                parts[1][48] = 1;
            if (conflict == "total" || conflict == "sum")
                parts[1][42] = 95;
            Reply(parts[1]);
            foreach (var part in Set(2))
                Reply(part);
            Assert.Single(_client.Markers);
            Assert.Equal(1, _client.Applied);
            Assert.True(_client.Rejected > 0);
        }

        [Fact]
        public void EveryPartAndUnavailableReplyRequiresTheCurrentGuid()
        {
            Reply(SignalWire.State(_key, 1, true));
            var parts = Set(1);
            Reply(parts[1]);
            var wrong = (byte[])parts[0].Clone();
            wrong[6] ^= 1;
            Reply(wrong);
            Assert.True(_client.Enabled);
            Reply(parts[0]);
            var unavailable = Set(2, 6016)[0];
            unavailable[6] ^= 1;
            Reply(unavailable);
            Assert.False(_client.Unavailable);
            Assert.Equal(94, _client.Markers.Length);
            Assert.Equal(2, _client.Rejected);
        }

        [Fact]
        public void OverflowHidesAndRecoversOnlyOnCompleteNewerSet()
        {
            Reply(SignalWire.State(_key, 1, true));
            var old = Set(1);
            Reply(old[0]);
            var report = Set(2, 6016)[0];
            Reply(report);
            Reply(old[1]);
            Reply(SignalWire.State(_key, 1, false));
            Tick(2000);
            Assert.Equal(3, _requests.Count);
            Assert.True(_client.Enabled);
            Assert.True(_client.Unavailable);
            Assert.Null(_client.Markers);
            Reply(Set(3, 6016)[0]);
            Assert.Single(_log);
            var parts = Set(4);
            Reply(parts[0]);
            Assert.True(_client.Unavailable);
            Reply(parts[1]);
            Reply(report);
            Assert.False(_client.Unavailable);
            Assert.Equal(94, _client.Markers.Length);
            Reply(Set(5, 6016)[0]);
            Assert.Equal(2, _log.Count);
            Assert.Null(_client.Markers);
            Reply(Set(6, 0)[0]);
            Assert.Empty(_client.Markers);
            Assert.False(_client.Unavailable);
        }
    }
}
