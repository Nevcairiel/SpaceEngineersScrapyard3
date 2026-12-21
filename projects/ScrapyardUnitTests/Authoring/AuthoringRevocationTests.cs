using System;
using System.Collections.Generic;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Reports;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public class AuthoringRevocationTests
    {
        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void RevokeContinuesAfterFailuresAndIsSafeToRepeat(bool failLoot, bool failGround)
        {
            var active = new HashSet<ulong> { 7, 9 };
            var calls = new List<string>();
            var errors = new List<Exception>();
            var cleanup = new AuthoringRevocation(_ => false,
                id => { calls.Add("loot " + id); if (failLoot) throw new Exception("loot"); },
                id => { calls.Add("ground " + id); if (failGround) throw new Exception("ground"); },
                id => { calls.Add("measure " + id); active.Remove(id); }, errors.Add);
            for (int i = 0; i < 2; i++)
            {
                cleanup.Revoke(9);
                Assert.Equal(new[] { "loot 9", "ground 9", "measure 9" }, calls);
                Assert.Equal(7UL, Assert.Single(active));
                Assert.Equal(failLoot && failGround ? 2 : 1, errors.Count);
                calls.Clear();
                errors.Clear();
            }
        }

        [Fact]
        public void FaultSinkCannotInterruptCleanup()
        {
            var revoked = new List<string>();
            var cleanup = new AuthoringRevocation(_ => false,
                _ => throw new Exception("loot"), _ => revoked.Add("ground"), _ => revoked.Add("measure"),
                _ => throw new InvalidOperationException("log"));
            Assert.Throws<InvalidOperationException>(() => cleanup.Revoke(9));
            Assert.Equal(new[] { "ground", "measure" }, revoked);
        }

        [Fact]
        public void QueuedReportRevokesAllToolsIfAccessIsLostBeforeDelivery()
        {
            var peer = new ReportPeer(Guid.NewGuid());
            bool admin = true;
            var revoked = new List<ulong>();
            var cleanup = new AuthoringRevocation(_ => admin, revoked.Add, revoked.Add, revoked.Add, ex => throw ex);
            int sent = 0;
            var server = new ReportServer(_ => peer, cleanup.ReportAdmin, _ => throw new Exception("chat refusal"),
                () => true, _ => throw new Exception("render"), (_, data) => { sent++; return true; });
            Assert.True(AdminCommands.TryParse("/sy content", out var command, out var error), error);
            server.Receive(9, false, 0, ReportWire.Request(ReportRequest.Create(command, peer.Key, 1)));
            Assert.Empty(revoked);
            admin = false;
            server.Update();
            Assert.Equal(new ulong[] { 9, 9, 9 }, revoked);
            Assert.Equal(0, sent);
        }

        [Fact]
        public void ReadyCanObserveDemotionBeforeAnyCommandOrFullStartup()
        {
            var peer = new ReportPeer(Guid.NewGuid());
            var revoked = new List<ulong>();
            var cleanup = new AuthoringRevocation(id => id == 7, null, null, revoked.Add, ex => throw ex);
            Assert.True(cleanup.ReportAdmin(7));
            Assert.Empty(revoked);
            byte[] reply = null;
            var server = new ReportServer(_ => peer, cleanup.ReportAdmin, _ => throw new Exception("chat refusal"),
                () => true, _ => throw new Exception("render"), (_, data) => { reply = data; return true; });
            server.Receive(9, false, 0, ReportWire.Control(ReportPacket.Ready, peer.Key));
            Assert.Equal(9UL, Assert.Single(revoked));
            Assert.True(ReportWire.ControlMatches(reply, ReportPacket.Silent, peer.Key));
        }
    }
}
