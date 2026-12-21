using System;
using System.Collections.Generic;
using System.Linq;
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
        [Fact]
        public void OnlyCanonicalRequestsWithFreshAuthorAndPeerReachCollection()
        {
            StartLoot();
            byte[] Ask(Guid key, Guid id, long number = 1) =>
                LootWire.Request(new LootTicket(key, id, number, LootOperation.Preview, _ray, "Basic"));
            var ticket = LootTicket.NewId(1);
            var valid = Ask(Connection, ticket);
            Assert.Null(Ask(Connection, Guid.Empty));
            Assert.Null(Ask(Connection, ticket, -1));
            Assert.Null(LootWire.Request(new LootTicket(Connection, ticket, 1, LootOperation.Clear, _ray)));
            Assert.Null(LootWire.Request(new LootTicket(Connection, ticket, 1, LootOperation.Inspect, _ray, "Basic")));
            var clear = LootWire.Request(new LootTicket(Connection, ticket, 1, LootOperation.Clear));
            Assert.Equal(47, clear.Length);
            Assert.Null(LootWire.Read(clear.Concat(new byte[] { 0 }).ToArray()));
            Assert.Null(LootWire.Read(valid.Concat(new byte[] { 0 }).ToArray()));
            var reuse = valid.ToArray();
            reuse[5] = 5;
            Assert.Null(LootWire.Read(reuse));
            Assert.Null(LootWire.Read(new byte[4097]));
            for (int i = 0; i < valid.Length; i++) Assert.Null(LootWire.Read(valid.Take(i).ToArray()));
            for (int i = 47; i < 95; i += 8)
            {
                var bad = valid.ToArray();
                BitConverter.GetBytes(double.NaN).CopyTo(bad, i);
                Assert.Null(LootWire.Read(bad));
            }
            foreach (int i in new[] { 0, 4, 5, 46, valid.Length - 1 })
            {
                var bad = valid.ToArray();
                bad[i] = 255;
                Assert.Null(LootWire.Read(bad));
            }
            _loot.Receive(0, false, 7, valid);
            _loot.Receive(7, false, 7, valid);
            _loot.Receive(9, true, 7, valid);
            _loot.Receive(9, false, 7, Ask(Guid.NewGuid(), ticket));
            _world.Denied = true;
            _loot.Receive(9, false, 7, valid);
            _world.Denied = false;
            _loot.Receive(9, false, 7, valid);
            Assert.Equal(0, _loot.Waiting);
            valid = Ask(Connection, LootTicket.NewId(2), 2);
            Assert.False(_loot.Local(valid));
            Assert.Equal(0, _loot.Waiting);
            _loot.Receive(9, false, 7, valid);
            _loot.Receive(9, false, 7, valid);
            Assert.Null(Ask(Connection, ticket, 2));
            _loot.Receive(9, false, 7, Ask(Connection, LootTicket.NewId(1)));
            Assert.Equal(1, _loot.Waiting);
            TickLoot();
            _world.Peer = new ReportPeer(Connection);
            TickLoot();
            Assert.Empty(_answers);
            Assert.Equal(1, _read.Stops);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ExactAndTypeOnlySelectorsWriteOnceThroughTheHelper(bool wildcard)
        {
            if (wildcard) _read.Hit = new LootBlock("OxygenGenerator", "", 7, Vector3I.One, 107);
            StartLoot();
            SendLoot(LootOperation.Inspect);
            TickLoot(2);
            var reply = Assert.Single(_answers);
            Assert.Equal(1, _read.Releases);
            for (int i = 0; i < reply.Length; i++) Assert.Null(LootWire.Reply(reply.Take(i).ToArray()));
            var randomSuffix = reply.ToArray();
            randomSuffix[34] ^= 1;
            _viewer.Receive(randomSuffix, true);
            Assert.True(_viewer.Waiting);
            foreach (int i in new[] { 6, 22, 38, 46, 75, reply.Length - 1 })
            {
                var changed = reply.ToArray();
                changed[i] ^= 255;
                _viewer.Receive(changed, true);
            }
            Assert.Equal(0, _writes);
            Assert.True(_viewer.Waiting);
            _viewer.Receive(reply, true);
            _viewer.Receive(reply, true);
            Assert.Equal(wildcard ? "<Block Type=\"OxygenGenerator\" />" :
                "<Block Type=\"CargoContainer\" Subtype=\"Small\" />", Assert.Single(_copies));
            Assert.Equal(wildcard, Assert.Single(_lines).Contains("Wildcard"));
            Assert.Contains("Sent to clipboard. Paste to verify.", _lines[0]);
        }

        [Theory]
        [InlineData("target")]
        [InlineData("identity")]
        [InlineData("denied")]
        [InlineData("expired")]
        [InlineData("clear")]
        [InlineData("focus")]
        [InlineData("closed")]
        [InlineData("key")]
        public void LateInspectCannotWriteAfterLoss(string reason)
        {
            StartLoot();
            bool focus = true;
            _viewer.Inspect(_viewer.SampleInspect(() => focus));
            _loot.Receive(9, false, 7, Assert.Single(_sent));
            TickLoot(2);
            var answer = Assert.Single(_answers);
            switch (reason)
            {
                case "target": _matches = false; break;
                case "identity": _world.Visitor = new object(); break;
                case "denied": _world.Denied = true; break;
                case "expired": TickLoot(300); break;
                case "clear": _viewer.Request(LootOperation.Clear); break;
                case "focus": focus = false; break;
                case "closed": _viewer.Unload(); break;
                case "key": _world.Peer = new ReportPeer(Guid.NewGuid()); break;
            }
            _viewer.Receive(answer, true);
            Assert.False(_viewer.Waiting);
            Assert.Equal(0, _writes);
        }

        [Fact]
        public void FailedWildcardWriteKeepsTheWarningAndRequiresAFreshInspect()
        {
            StartLoot(true);
            _read.Hit = new LootBlock("OxygenGenerator", "", 7, Vector3I.One, 107);
            _clipboardError = true;
            _viewer.Request(LootOperation.Inspect);
            TickLoot(16);
            Assert.Equal(1, _writes);
            Assert.Empty(_copies);
            Assert.Contains("retry", Assert.Single(_lines));
            Assert.Contains("Wildcard", _lines[0]);
            _clipboardError = false;
            _viewer.Request(LootOperation.Inspect);
            TickLoot(2);
            Assert.Equal(2, _writes);
            Assert.Single(_copies);
        }

        [Fact]
        public void MandatoryDetailsAreNeverTruncatedAndRowsAndMarkersFitActualUtf8()
        {
            Rule(1);
            _basic.Rules[0].Container = new string('箱', 1250);
            _read.Many = Candidates(200, 1);
            StartLoot();
            SendLoot(LootOperation.Preview, "Basic");
            TickLoot(2);
            var bytes = Assert.Single(_answers);
            var view = LootWire.Reply(bytes).View;
            Assert.InRange(bytes.Length, 4067, 4096);
            Assert.Equal(_basic.Rules[0].Container, Assert.Single(view.Aimed).Container);
            Assert.Equal(1, view.OmittedRules);
            Assert.InRange(view.Markers.Count, 1, 47);
            Assert.Equal(200, view.OmittedMarkers + view.Markers.Count);
            TickLoot(15);
            _basic.Rules[0].Container += new string('箱', 150);
            SendLoot(LootOperation.Preview, "Basic");
            TickLoot(2);
            Assert.Contains("size limit", LootWire.Reply(_answers.Last()).Error);
            Assert.Equal(0, _loot.Retained);
            Assert.All(_reads, r => Assert.Equal(1, r.Stops));
        }

        [Fact]
        public void RejectCorruptTotalsDuplicateRowsMarkersAndWrongMode()
        {
            Rule(1);
            Rule(2);
            _read.Many = Candidates(12, 1);
            StartLoot();
            SendLoot(LootOperation.Preview, "Basic");
            TickLoot(2);
            var valid = Assert.Single(_answers);
            Assert.NotNull(LootWire.Reply(valid));
            for (int i = 0; i < valid.Length; i++) Assert.Null(LootWire.Reply(valid.Take(i).ToArray()));
            Assert.Null(LootWire.Reply(valid.Concat(new byte[] { 0 }).ToArray()));
            int flags = 47 + 2 + _basic.Key.Length + 28 + 4 + _read.Hit.Type.Length + _read.Hit.Subtype.Length;
            foreach (int i in new[] { flags, flags + 1, flags + 2, flags + 4, flags + 6, flags + 9, flags + 10 })
            {
                var bad = valid.ToArray();
                bad[i] = 255;
                Assert.Null(LootWire.Reply(bad));
            }
            int aimed = flags + 12, rows = aimed + 2 * 12 + 2;
            foreach (int i in new[] { aimed, rows, valid.Length - 60 })
            {
                var bad = valid.ToArray();
                int width = i == valid.Length - 60 ? 30 : 12;
                Array.Copy(valid, i, bad, i + width, width);
                Assert.Null(LootWire.Reply(bad));
            }
            var collision = valid.ToArray();
            BitConverter.GetBytes(107L).CopyTo(collision, collision.Length - 30);
            Assert.Null(LootWire.Reply(collision));
            var other = valid.ToArray();
            other[46] = (byte)LootOperation.Overlaps;
            _viewer.Receive(other, true);
            Assert.Null(_viewer.View);
            _viewer.Receive(valid, true);
            Assert.NotNull(_viewer.View);
            TickLoot(1200);
            Assert.Null(_viewer.View);
            Assert.Equal(0, _loot.Retained);
            Assert.Equal(1, _read.Stops);
            _viewer.Receive(valid, true);
            Assert.Null(_viewer.View);
        }

        [Fact]
        public void LossOvertakingReplyFencesItAndFailedDeliveryReleasesEverything()
        {
            StartLoot();
            SendLoot(LootOperation.Preview, "Basic");
            TickLoot(2);
            _read.Current = false;
            TickLoot(15);
            _viewer.Receive(_answers.Last(), true);
            _viewer.Receive(_answers.First(), true);
            Assert.Null(_viewer.View);
            SendLoot(LootOperation.Overlaps, "Basic");
            _sendFails = true;
            TickLoot(2);
            Assert.Equal(0, _loot.Retained);
            Assert.All(_reads, r => Assert.Equal(1, r.Stops));
            Assert.Equal(0, _writes);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ClearReenteringCollectionOrVerificationWins(bool verify)
        {
            StartLoot(true);
            _viewer.Request(LootOperation.Preview, "Basic");
            if (verify) TickLoot();
            _read.During = _ => _viewer.Request(LootOperation.Clear);
            TickLoot(3);
            Assert.Equal(0, _loot.Waiting + _loot.Retained);
            Assert.Equal(1, _read.Stops);
            Assert.Null(_viewer.View);
            Assert.Empty(_faults);
        }

        [Fact]
        public void AThreeRuleOverlapRequiresEveryRuleToHaveAtLeastOneMatch()
        {
            Rule(1);
            Rule(2);
            Rule(3);
            _basic.Rules[1].Blocks[0].Subtype = "Other1";
            _basic.Rules[2].Blocks[0].Subtype = "Other1";
            _read.Many = Candidates(3, 2);
            StartLoot();
            SendLoot(LootOperation.Preview, "Basic");
            TickLoot(2);
            var bytes = Assert.Single(_answers);
            var view = LootWire.Reply(bytes).View;
            Assert.Equal(new[] { 1, 3, 1 }, view.Markers.Select(m => m.Matches));
            int rows = bytes.Length - 3 * 30 - 3 * 12;
            bytes[rows + 12 + 4] = 2;
            bytes[rows + 24 + 4] = 0;
            Assert.Null(LootWire.Reply(bytes));
        }

        [Theory]
        [InlineData(LootOperation.Preview)]
        [InlineData(LootOperation.Overlaps)]
        public void MissingPreviewReplyReleasesSlotOnTimeout(LootOperation operation)
        {
            StartLoot();
            SendLoot(operation, "Basic");
            TickLoot(300);
            Assert.False(_viewer.Waiting);
            Assert.Equal(1, _loot.Retained);
            Assert.Equal(LootOperation.Clear, LootWire.Read(_sent.Last()).Action);
            _loot.Receive(9, false, 7, _sent.Last());
            Assert.Equal(0, _loot.Retained);
            Assert.Equal(1, _read.Stops);
            _viewer.Receive(Assert.Single(_answers), true);
            Assert.Null(_viewer.View);
        }

        [Fact]
        public void InspectTimeoutKeepsPriorPreview()
        {
            StartLoot();
            SendLoot(LootOperation.Preview, "Basic");
            TickLoot(16);
            _viewer.Receive(Assert.Single(_answers), true);
            SendLoot(LootOperation.Inspect);
            TickLoot(300);
            Assert.Equal(2, _sent.Count(bytes => LootWire.Read(bytes) != null));
            Assert.DoesNotContain(_sent, bytes => LootWire.Read(bytes)?.Action == LootOperation.Clear);
            Assert.Equal(1, _loot.Retained);
            Assert.NotNull(_viewer.View);
            _viewer.Receive(_answers.Last(), true);
            Assert.Equal(0, _writes);
        }

        [Fact]
        public void DeniedClearFencesOlderPreviewAfterPromotion()
        {
            StartLoot();
            _viewer.Request(LootOperation.Preview, "Basic");
            _viewer.Request(LootOperation.Clear);
            _world.Denied = true;
            _loot.Receive(9, false, 7, _sent.Last());
            _world.Denied = false;
            _loot.Receive(9, false, 7, _sent.First());
            TickLoot(2);
            Assert.Empty(_reads);
            Assert.Empty(_answers);
        }

        [Fact]
        public void AggregateGridBoundsRejectBeforeEnumerationWithoutOverflow()
        {
            var bounds = new LootBounds();
            Assert.NotNull(bounds.Include(0, Vector3I.Zero, Vector3I.One));
            Assert.NotNull(bounds.Include(8193, Vector3I.Zero, Vector3I.One));
            Assert.NotNull(bounds.Include(1, new Vector3I(int.MinValue), new Vector3I(int.MaxValue)));
            Assert.NotNull(bounds.Include(1, Vector3I.Zero, new Vector3I(99, 99, 100)));
            Assert.Null(bounds.Include(8191, Vector3I.Zero, new Vector3I(999998, 0, 0)));
            Assert.NotNull(bounds.Include(2, Vector3I.Zero, Vector3I.Zero));
            Assert.NotNull(bounds.Include(1, Vector3I.Zero, Vector3I.One));
            Assert.Null(bounds.Include(1, Vector3I.Zero, Vector3I.Zero));
            Assert.NotNull(bounds.Include(1, Vector3I.Zero, Vector3I.Zero));
        }
    }
}
