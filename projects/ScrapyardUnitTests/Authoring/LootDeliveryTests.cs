using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Loot;
using Scrapyard.Engine.Reports;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public partial class LootSnapshotTests
    {
        private LootServer _loot;
        private LootClient _viewer;
        private bool _matches = true;
        private int _writes;
        private long _nextHit = 7;
        private Action _duringRead;
        private readonly List<Exception> _faults = new();
        private readonly List<Read> _reads = new();

        private void StartLoot(bool local = false, bool unavailable = false, bool tracked = false)
        {
            StartDelivery(local);
            _loot = new LootServer(unavailable ? null : tracked ? Tracked() : _service, _server, _world.Access,
                () => { var read = _reads.Count == 0 ? _read : new Read { Hit = Block(_nextHit, 100 + _nextHit) }; _reads.Add(read); return read; },
                _ => true, (id, bytes) => { Assert.Equal(9UL, id); _answers.Add(bytes); return !_sendFails; }, _faults.Add);
            _viewer = new LootClient(local ? _loot.Local : null, () => local ? throw new Exception() : Connection,
                () => local ? _world.Player : _world.Visitor, () => !_world.Denied,
                () => _missing ? null : _ray, bytes => { _sent.Add(bytes); return !_sendFails; },
                _lines.Add, xml => { _writes++; if (_clipboardError) throw new Exception(); _copies.Add(xml); },
                hit => { _duringRead?.Invoke(); return _matches && hit.Block == 107; },
                () => { _client.CancelCopy(); _reports.Cancel(); });
            _loot.Direct = _viewer.Direct;
        }

        private void TickLoot(int updates = 1)
        {
            for (int i = 0; i < updates; i++)
            {
                _server.Update();
                _loot.Update();
                _viewer.Update();
            }
        }

        private void SendLoot(LootOperation action, string key = null)
        {
            _viewer.Request(action, key);
            _loot.Receive(9, false, 7, _sent.Last());
        }

        private void Rule(int number, int selectors = 1, string type = "CargoContainer")
        {
            var rule = new LootRule { Number = number, Container = "Box" + number };
            for (int i = 0; i < selectors; i++) rule.Blocks.Add(new BlockMatch { Type = type });
            _basic.Rules.Add(rule);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PrivatePreviewIsDeferredVerifiedRetainedAndLost(bool local)
        {
            Rule(2, 2);
            Rule(5);
            StartLoot(local);
            if (local) _viewer.Request(LootOperation.Overlaps, "Basic");
            else SendLoot(LootOperation.Overlaps, "Basic");
            Assert.Empty(_reads);
            TickLoot();
            Assert.Single(_read.Listed);
            Assert.Null(_viewer.View);
            TickLoot();
            Assert.Equal(2, _read.Listed.Count);
            if (!local) _viewer.Receive(Assert.Single(_answers), true);
            var view = _viewer.View;
            Assert.True(view.Paste);
            Assert.Equal(_basic.Key, view.Key);
            Assert.False(view.Pending);
            Assert.Equal(1, view.Total);
            Assert.Equal(1, view.Overlaps);
            Assert.Equal(new[] { 2, 5 }, view.Aimed.Select(r => r.Number));
            Assert.Equal("Box5", view.Aimed[1].Container);
            Assert.Equal(2, Assert.Single(view.Markers).Matches);
            TickLoot(25);
            Assert.Equal(2, _read.Listed.Count);
            _read.Current = false;
            TickLoot();
            if (!local) _viewer.Receive(_answers[1], true);
            Assert.Null(_viewer.View);
            Assert.Equal(1, _read.Stops);
            Assert.Equal(0, _writes);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ClearWithoutSelectionOrAimAndPrivateFailure(bool local)
        {
            StartLoot(local, true);
            if (local) _viewer.Request(LootOperation.Inspect);
            else SendLoot(LootOperation.Inspect);
            TickLoot(2);
            if (!local) _viewer.Receive(Assert.Single(_answers), true);
            Assert.Contains(_lines, line => line.Contains("Selection unavailable"));
            _missing = true;
            _viewer.Request(LootOperation.Clear);
            Assert.False(_viewer.Waiting);
            Assert.Empty(_reads);
            Assert.Equal(0, _writes);
        }

        [Theory]
        [InlineData(299, false)]
        [InlineData(300, true)]
        public void AJobEndsAfterItsDeadline(int ticks, bool ends)
        {
            Rule(1);
            StartLoot();
            SendLoot(LootOperation.Preview, "Basic");
            // The limits let every job finish sooner, so the server's clock is moved instead.
            var clock = typeof(LootServer).GetField("_tick", BindingFlags.Instance | BindingFlags.NonPublic);
            clock.SetValue(_loot, (long)clock.GetValue(_loot) + ticks - 1);
            _loot.Update();
            Assert.Equal(ends ? 0 : 1, _loot.Waiting);
            Assert.Equal(ends ? 0 : 1, _reads.Count);
            if (ends) Assert.Contains("Loot authoring timed out", LootWire.Reply(Assert.Single(_answers)).Error);
            else Assert.Empty(_answers);
        }

        [Fact]
        public void StaleInspectCannotOverwriteANewerCopyEvenDuringTheLocalRead()
        {
            StartLoot();
            _copies.Add("sentinel");
            SendLoot(LootOperation.Inspect);
            TickLoot(2);
            var reply = Assert.Single(_answers);
            _viewer.Receive(reply, false);
            _viewer.Direct(reply);
            Assert.Equal(0, _writes);
            _duringRead = _viewer.CancelCopy;
            _viewer.Receive(reply, true);
            _viewer.Receive(reply, true);
            Assert.Equal(0, _writes);
            Assert.Equal("sentinel", Assert.Single(_copies));
            Assert.Equal(1, _read.Stops);
        }

        [Fact]
        public void DemotionInvalidatesEvenIfThePreviewReplyIsStillInFlight()
        {
            StartLoot();
            SendLoot(LootOperation.Preview, "Basic");
            TickLoot(2);
            var held = Assert.Single(_answers);
            _world.Denied = true;
            _loot.Update();
            _world.Denied = false;
            Assert.Equal(0, _loot.Retained);
            Assert.True(LootWire.Reply(_answers[1]).Lost);
            _viewer.Receive(_answers[1], true);
            _viewer.Receive(held, true);
            Assert.Null(_viewer.View);
            Assert.Equal(1, _read.Stops);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void DemotionSeenOnlyByARequestStillRevokesPendingInspect(bool local)
        {
            StartLoot(local);
            if (local) _viewer.Request(LootOperation.Inspect);
            else SendLoot(LootOperation.Inspect);
            TickLoot();
            _world.Denied = true;
            byte[] Clear(Guid key) => LootWire.Request(new LootTicket(key, LootTicket.NewId(2), 2, LootOperation.Clear));
            _loot.Receive(9, false, 7, Clear(Guid.NewGuid()));
            Assert.Equal(1, _loot.Waiting);
            if (local) Assert.False(_loot.Local(Clear(Guid.Empty)));
            else _loot.Receive(9, false, 7, Clear(Connection));
            _world.Denied = false;
            TickLoot(2);
            Assert.Empty(_answers);
            Assert.Empty(_copies);
            Assert.Equal(1, _read.Stops);
        }

        [Fact]
        public void ExplicitRevokeCannotNotifyAReplacementPeer()
        {
            StartLoot();
            SendLoot(LootOperation.Preview, "Basic");
            TickLoot(2);
            _world.Peer = new ReportPeer(Connection);
            _loot.Revoke(9);
            Assert.Single(_answers);
            Assert.Equal(0, _loot.Retained);
            Assert.Equal(1, _read.Stops);
        }

        [Fact]
        public void FailedReplacementKeepsTheVisiblePreviewAndItsOriginalExpiry()
        {
            StartLoot(true);
            _viewer.Request(LootOperation.Preview, "Basic");
            TickLoot(16);
            var view = _viewer.View;
            Assert.NotNull(view);
            _missing = true;
            _viewer.Request(LootOperation.Overlaps, "Basic");
            Assert.Same(view, _viewer.View);
            _missing = false;
            _viewer.Request(LootOperation.Preview, new string('x', 5000));
            Assert.Same(view, _viewer.View);
            Assert.Equal(1, _loot.Retained);
            TickLoot(1186);
            Assert.Same(view, _viewer.View);
            TickLoot(2400);
            Assert.Null(_viewer.View);
            Assert.Equal(0, _loot.Retained);
        }

        [Fact]
        public void ThrowingFocusCancelsPermissionEvenIfFocusRecovers()
        {
            StartLoot();
            bool broken = false;
            _viewer.Inspect(_viewer.SampleInspect(() => broken ? throw new InvalidOperationException() : true));
            _loot.Receive(9, false, 7, Assert.Single(_sent));
            TickLoot(2);
            broken = true;
            Assert.Throws<InvalidOperationException>(_viewer.Update);
            broken = false;
            _viewer.Receive(Assert.Single(_answers), true);
            Assert.Equal(0, _writes);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void MeasurePickThrottlesLootForDirectAndRemoteAuthors(bool local)
        {
            StartLoot(local);
            Type("measure parent");
            if (!local) _server.Receive(9, false, 7, _sent.Last());
            if (local) _viewer.Request(LootOperation.Inspect);
            else
            {
                SendLoot(LootOperation.Inspect);
                _viewer.Receive(_answers.Last(), true);
            }
            Assert.Contains(_lines, line => line.Contains("Loot authoring busy"));
            Assert.Empty(_reads);
            TickLoot(15);
            if (local) _viewer.Request(LootOperation.Inspect);
            else SendLoot(LootOperation.Inspect);
            TickLoot(2);
            Assert.Equal(1, _read.Picks);
        }

        [Fact]
        public void SecondPublishCannotResamplePending()
        {
            var scan = Capture(Tracked());
            Assert.Null(scan.Publish(_ => true));
            bool resampled = false;
            Assert.NotNull(scan.Publish(_ => { resampled = true; return false; }));
            Assert.False(resampled);
            Assert.True(scan.Pending);
            scan.Stop();
            Assert.Equal(1, _read.Stops);
        }
    }
}
