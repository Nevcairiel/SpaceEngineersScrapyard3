using System;
using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Reports;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public class PreviewDeliveryTests : SelectionTestBase
    {
        private static MeasureDrawing Expand(MeasureRole role, int count, int start)
        {
            var d = role.Drawing;
            role.Count = count;
            long[] ids = Enumerable.Range(start, count - 1).Select(i => (long)i).Prepend(role.Reference).ToArray();
            return new MeasureDrawing(d.ToPiece, d.Box, d.MeasuredBox, ids);
        }

        [Theory]
        [InlineData(2831)]
        [InlineData(2832)]
        [InlineData(2833)]
        [InlineData(4096)]
        [InlineData(4097)]
        public void PreviewBudgetKeepsTheWholeBaseOrNeitherDrawing(int size)
        {
            var q = Ticket(MeasureAction.Fixed, Select().Generation);
            var result = MeasureResult.Capture(_service.Measure(_local, _ray, PinMode.Fixed));
            var a = Expand(result.From, 64, 10);
            var b = Expand(result.Measured, 64, 100);
            result.From.Drawing = result.Measured.Drawing = null;
            foreach (var role in new[] { result.From, result.Measured })
                role.Warning = role.HitName = role.ReferenceName = role.Block = "a";
            int extra = size - MeasureWire.Reply(q, result).Length;
            foreach (var role in new[] { result.From, result.Measured })
            {
                role.Warning = new string('w', 1 + Math.Min(extra, 1023));
                extra -= role.Warning.Length - 1;
                role.HitName = role.ReferenceName = new string('n', 1 + Math.Min(extra, 511));
                extra -= role.HitName.Length - 1;
                role.Block = new string('b', 1 + Math.Min(extra, 511));
                extra -= role.Block.Length - 1;
            }
            Assert.Equal(0, extra);
            var baseline = MeasureWire.Reply(q, result);
            result.From.Drawing = a;
            result.Measured.Drawing = b;
            var bytes = MeasureWire.Reply(q, result);
            if (size > 4096) { Assert.Null(bytes); return; }
            Assert.Equal(size, baseline.Length);
            Assert.Equal(size + (size <= 2832 ? 1264 : 0), bytes.Length);
            if (size > 2832) Assert.Equal(baseline, bytes);
            var read = MeasureWire.ReadReply(bytes, q);
            Assert.Equal(size <= 2832, read.From.Drawing != null);
            Assert.Equal(size <= 2832, read.Measured.Drawing != null);
            Assert.Equal(result.Measured.Warning, read.Measured.Warning);
            Assert.Equal(result.Values.OffsetMetres, read.Values.OffsetMetres);
            Assert.Equal(result.Values.Forward, read.Values.Forward);
            Assert.Equal(result.Values.Up, read.Values.Up);
        }

        [Fact]
        public void RejectBrokenFramesAndHiddenMemberOverlap()
        {
            var q = Ticket(MeasureAction.Fixed, Select().Generation);
            var result = MeasureResult.Capture(_service.Measure(_local, _ray, PinMode.Fixed));
            result.From.Drawing = Expand(result.From, 3, 10);
            result.Measured.Drawing = Expand(result.Measured, 3, 100);
            var bytes = MeasureWire.Reply(q, result);
            int start = bytes.Length - 288;
            Assert.NotNull(MeasureWire.ReadReply(bytes, q));
            void Corrupt(int offset, byte[] replacement)
            {
                var copy = bytes.ToArray();
                replacement.CopyTo(copy, offset);
                Assert.Null(MeasureWire.ReadReply(copy, q));
            }
            Corrupt(4, new byte[] { 2 });
            Corrupt(start, BitConverter.GetBytes(double.NaN));
            Corrupt(start + 24, BitConverter.GetBytes(0.5));
            Corrupt(start + 72, BitConverter.GetBytes(900f));
            Corrupt(start + 96, BitConverter.GetBytes(float.PositiveInfinity));
            Corrupt(start + 120, BitConverter.GetBytes(0L));
            Corrupt(start + 120, BitConverter.GetBytes(-1L));
            Corrupt(start + 136, BitConverter.GetBytes(10L));
            Corrupt(start + 136, BitConverter.GetBytes(9L));
            Corrupt(start + 144 + 128, BitConverter.GetBytes(11L));
            Assert.Null(MeasureWire.ReadReply(bytes.Take(start + 144).ToArray(), q));
            result.Measured.Drawing = null;
            Assert.Null(MeasureWire.Reply(q, result));
        }

        [Fact]
        public void GeometryFreeChildCannotReuseKnownParentMember()
        {
            StartDelivery();
            _world.Target = _world.Parent;
            _world.Parent.Grids.Add(SupportTests.Grid(10, 1).Grids[0]);
            Deliver("measure parent");
            Assert.True(_client.From.Drawing.Contains(10));
            _world.Target = SupportTests.Grid(2);
            var answer = ReplyTo("measure fixed");
            var ticket = MeasureWire.Read(_sent.Last(), Connection);
            var result = MeasureWire.ReadReply(answer, ticket);
            result.From.Drawing = result.Measured.Drawing = null;
            result.Measured.Hit = result.Measured.Reference = 10;
            var bytes = MeasureWire.Reply(ticket, result);
            Assert.NotNull(bytes);
            _client.Receive(bytes, true);
            Assert.Empty(_copies);
            Assert.Null(_client.From);
        }

        [Theory]
        [InlineData(0, 2)]
        [InlineData(1, 2)]
        [InlineData(3, 3)]
        public void TrackedCountsMustLeaveRoomForEveryGroup(int groups, int grids)
        {
            StartDelivery(false, Warehouse(true));
            _world.Parent = _world.Target = Member(10);
            Deliver("measure parent");
            _world.Target = Member(20);
            var answer = ReplyTo("measure fixed");
            var ticket = MeasureWire.Read(_sent.Last(), Connection);
            var result = MeasureWire.ReadReply(answer, ticket);
            var role = result.Measured;
            role.Groups = groups;
            role.Grids = grids;
            role.Component = groups == 0 ? -1 : 0;
            if (groups > 1)
            {
                role.Notice = FrameNotice.OtherGroupsRespawn;
                role.Warning = "Other groups";
                role.Count = 2;
            }
            Assert.False(role.Valid());
            Assert.Null(MeasureWire.Reply(ticket, result));
        }

        [Fact]
        public void TrackedBaseWithGroupMetadataCannotBeAFixedChild()
        {
            StartDelivery(false, Warehouse(true));
            _world.Parent = _world.Target = Member(10);
            Deliver("measure parent");
            _world.Target = Member(20);
            var bytes = ReplyTo("measure fixed");
            var ticket = MeasureWire.Read(_sent.Last(), Connection);
            var result = MeasureWire.ReadReply(bytes, ticket);
            var role = result.Measured;
            Assert.Equal(FrameSource.Tracked, role.Source);
            Assert.False(role.RequiresGround);
            Assert.True(role.Valid());
            role.Groups = 1;
            role.Component = 0;
            Assert.False(role.Valid());
            Assert.Null(MeasureWire.Reply(ticket, result));

            // Forge the same claim on the receive path, bypassing the writer.
            role.RequiresGround = true;
            Assert.True(role.Valid());
            Assert.False(result.Valid(ticket));
            // The unique child ID appears first in its hit field, just after the role flags.
            var id = BitConverter.GetBytes(role.Hit);
            int hit = Enumerable.Range(56, bytes.Length - 8 - 56).Single(i =>
                bytes.Skip(i).Take(8).SequenceEqual(id) && bytes.Skip(i + 8).Take(8).SequenceEqual(id));
            int component = hit + 24 + (role.Cell.HasValue ? 12 : 0) + 4;
            Assert.Equal(-1, BitConverter.ToInt32(bytes, component));
            Assert.Equal(0, BitConverter.ToInt32(bytes, component + 9));
            BitConverter.GetBytes(0).CopyTo(bytes, component);
            BitConverter.GetBytes(1).CopyTo(bytes, component + 9);
            _client.Receive(bytes, true);
            Assert.Empty(_copies);
            Assert.Null(_client.Last);
        }

        [Fact]
        public void TwoPartsNeedRoomForTheBase()
        {
            var service = Warehouse(true);
            _world.Target = _world.Parent = Member(11);
            var selected = service.From(_local, _ray);
            _world.Target = Member(12);
            var result = MeasureResult.Capture(service.Measure(_local, _ray, PinMode.Fixed));
            Assert.True(result.From.SeparateFrom(result.Measured));
            result.From.Grids = result.Measured.Grids = result.From.Groups = result.Measured.Groups = 2;
            Assert.False(result.From.SeparateFrom(result.Measured));
        }

        [Fact]
        public void NoDrawingRefreshKeepsMemberIdentityAndCopiesOnce()
        {
            StartDelivery(true);
            _changing = r => r.From.Drawing = Expand(r.From, 3, 10);
            Type("measure parent");
            _world.Target = SupportTests.Grid(2);
            _changing = r =>
            {
                r.From.Count = 3;
                r.From.Drawing = r.Measured.Drawing = null;
            };
            Type("measure fixed");
            Assert.Single(_copies);
            Assert.Null(_client.From.Drawing);
            Assert.Single(_lines, line => line.Contains("Preview unavailable"));
            _changing = r => r.From.Drawing = Expand(r.From, 3, 30);
            Type("measure fixed");
            Assert.Null(_client.From);
            Assert.Single(_copies);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ConfirmedPreviewUsesSimulationTime(bool local)
        {
            StartDelivery(local);
            if (local) Type("measure parent"); else Deliver("measure parent");
            _world.Target = SupportTests.Grid(2);
            if (local) Type("measure fixed"); else Deliver("measure fixed");
            Assert.Equal(1f, _client.PreviewFraction);
            for (int i = 0; i < 600; i++) _client.Update();
            Assert.Equal(.5f, _client.PreviewFraction);
            for (int i = 600; i < 1199; i++) _client.Update();
            Assert.True(_client.PreviewFraction > 0);
            Assert.NotNull(_client.Last?.Measured.Drawing);
            _client.Update();
            Assert.Null(_client.Last);
            Assert.Equal(0f, _client.PreviewFraction);
            for (int i = 0; i < 3000; i++) _client.Update();
            Assert.NotNull(_client.From.Drawing);
            Assert.Single(_copies);
        }

        [Theory]
        [InlineData(599, true)]
        [InlineData(600, false)]
        public void AccessRefusalStillExpiresAtSixHundred(int ticks, bool accepted)
        {
            StartDelivery();
            _world.Denied = true;
            var denial = ReplyTo("measure parent");
            for (int i = 0; i < ticks; i++) _client.Update();
            _client.Receive(denial, true);
            Assert.Equal(accepted ? 1 : 0, _lines.Count);
        }

        [Fact]
        public void RevokeBetweenUpdatesRetiresOnlyTheOriginalPeer()
        {
            StartDelivery();
            Deliver("measure parent");
            _world.Target = SupportTests.Grid(2);
            Deliver("measure fixed");
            _world.Denied = true;
            _server.Revoke(9);
            _world.Denied = false;
            var loss = _answers.Last();
            Assert.Equal(47, loss.Length);
            Assert.False(MeasureWire.ReadLoss(loss, Guid.NewGuid(), out _, out _, out _));
            Assert.True(MeasureWire.ReadLoss(loss, Connection, out _, out _, out var cause));
            Assert.Equal(SelectionLoss.Access, cause);
            _client.Receive(loss, true);
            Assert.Null(_client.From);
            Assert.Null(_client.Last);
            Assert.Single(_copies);
            Deliver("measure parent");
            _client.Receive(loss, true);
            Assert.NotNull(_client.From);
            int count = _answers.Count;
            _world.Peer = new ReportPeer(Guid.NewGuid());
            _server.Revoke(9);
            Assert.Equal(count, _answers.Count);
        }

        [Theory]
        [InlineData("reply")]
        [InlineData("loss")]
        [InlineData("cancel")]
        [InlineData("timeout")]
        [InlineData("new")]
        public void ParentLossOutlivesChildDelivery(string order)
        {
            StartDelivery();
            Deliver("measure parent");
            _world.Watches.Last().Current = false;
            _world.Watches.Last().Cause = SelectionLoss.Split;
            _lines.Clear();
            Type("measure fixed");
            _server.Receive(9, false, 7, _sent.Last());
            for (int i = 0; i < 15; i++) _server.Update();
            Assert.Equal(3, _answers.Count);
            var reply = _answers[1];
            var loss = _answers[2];
            Assert.True(MeasureWire.ReadLoss(loss, Connection, out _, out _, out var cause));
            Assert.Equal(SelectionLoss.Split, cause);
            if (order == "reply") _client.Receive(reply, true);
            if (order == "cancel") Type("content");
            if (order == "timeout") for (int i = 0; i < 600; i++) _client.Update();
            if (order == "new") Deliver("measure parent");
            _client.Receive(loss, true);
            _client.Receive(reply, true);
            Assert.Equal(order == "new", _client.From != null);
            Assert.Empty(_copies);
            Assert.Equal(order == "timeout" ? 2 : 1, _lines.Count);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void HostFlushesEvenIfChildWasCancelled(bool replace)
        {
            StartDelivery(true);
            Type("measure parent");
            _world.Watches.Last().Current = false;
            _changing = r =>
            {
                _changing = null;
                if (replace) Type("measure parent");
                else _client.CancelCopy();
            };
            Type("measure fixed");
            Assert.Equal(replace, _client.From != null);
            Assert.Empty(_copies);
            Assert.Empty(_sent);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SweepChecksOnlySelectedRowsWithoutReadingTheWorld(bool changed)
        {
            var service = Warehouse(true);
            StartDelivery(true, service);
            _world.Target = _world.Parent = Member(10);
            Type("measure parent");
            _table.Untrack(11);
            service.Sweep();
            Assert.NotNull(_client.From);
            if (changed) _record.Grids[0].Grid++;
            else _table.Untrack(10);
            service.Sweep();
            Assert.Null(_client.From);
            Assert.Contains(changed ? "Changed" : "Tracking ended", _lines.Last());
            Assert.Equal(1, _world.Reads);
        }
    }
}
