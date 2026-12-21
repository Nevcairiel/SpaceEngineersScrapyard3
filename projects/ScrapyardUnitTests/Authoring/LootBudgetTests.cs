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
        private static List<LootBlock> Candidates(int copies, int definitions)
        {
            var list = new List<LootBlock> { Block(7, 107) };
            for (int i = 1; i < copies; i++)
                list.Add(new LootBlock("CargoContainer", i % definitions == 0 ? "Small" : "Other" + i % definitions,
                    7, new Vector3I(i + 1, 1, 1), i + 107));
            return list;
        }

        [Theory]
        [InlineData(LootOperation.Preview, 257, 1, "256 rules")]
        [InlineData(LootOperation.Overlaps, 257, 1, "256 rules")]
        [InlineData(LootOperation.Preview, 1, 4097, "4096 selectors")]
        [InlineData(LootOperation.Overlaps, 1, 4097, "4096 selectors")]
        public void OversizeSetRefusedByKeyWhileInspectStillWorks(LootOperation mode, int rules, int blocks, string limit)
        {
            for (int i = 0; i < rules; i++) Rule(i + 1, blocks);
            StartLoot(true);
            _viewer.Request(mode, "Basic");
            TickLoot();
            Assert.Contains(_basic.Key, Assert.Single(_lines));
            Assert.Contains(limit, _lines[0]);
            Assert.Equal(0, _loot.Comparisons);
            Assert.Empty(_read.Listed);
            Assert.Equal(1, _read.Stops);
            TickLoot(15);
            _viewer.Request(LootOperation.Inspect);
            TickLoot(2);
            Assert.Single(_copies);
            Assert.Equal(rules, _basic.Rules.Count);
            Assert.Equal(blocks, _basic.Rules[0].Blocks.Count);
        }

        [Theory]
        [InlineData(8192, 1)]
        [InlineData(8191, 16)]
        [InlineData(17, 17)]
        public void ExactDefinitionsShareFailedComparisonsAcrossCopies(int copies, int definitions)
        {
            _read.Many = Candidates(copies, definitions);
            for (int n = 1; n <= 256; n++) Rule(n, 16, "WrongCase");
            StartLoot(true);
            _viewer.Request(LootOperation.Preview, "Basic");
            int cost = 0;
            do
            {
                TickLoot();
                Assert.InRange(_loot.Comparisons, 0, 4096);
                cost += _loot.Comparisons;
            } while (_loot.Waiting > 0);
            if (definitions > 16)
            {
                Assert.Contains("65536 comparisons", Assert.Single(_lines));
                Assert.Equal(0, cost);
                Assert.Null(_viewer.View);
                return;
            }
            var v = _viewer.View;
            Assert.Equal(4096 * definitions, cost);
            Assert.Equal(copies, v.Unmatched);
            Assert.Equal(copies - 48, v.OmittedMarkers);
            Assert.Equal(248, v.OmittedRules);
            Assert.Equal(107, v.Markers.First().Block);
            Assert.Equal(154, v.Markers.Last().Block);
            TickLoot(1024);
            Assert.InRange(_read.IdentityChecks, copies, 8192);
            Assert.Equal(2, _read.Listed.Count);
        }

        [Fact]
        public void SharedPassAndRetainedBudgetRotateAcrossEightAuthors()
        {
            var peers = Enumerable.Range(1, 10).ToDictionary(i => (ulong)i, _ => new ReportPeer(Guid.NewGuid()));
            var access = new SelectionAccess(() => 0, () => true, _ => _world.Visitor, _ => true, id => peers[id]);
            var service = new SelectionService(new World(access), _content, new Scrapyard.Engine.Tracking.ClusterTable());
            var sent = new List<ulong>();
            Rule(1, 4096, "Other");
            var clock = new MeasureServer(service, id => peers[id], _ => true, _ => true, access.Guest,
                (_, _) => false, ex => throw ex);
            var server = new LootServer(service, clock, access, () =>
            {
                var read = new Read();
                read.Groups[7] = Enumerable.Range(7, 40).Select(i => (long)i).ToArray();
                _reads.Add(read);
                return read;
            }, _ => false, (id, bytes) =>
            {
                var reply = LootWire.Reply(bytes);
                Assert.Equal(peers[id].Key, reply.Ticket.Connection);
                if (id == 9) Assert.Contains("busy", reply.Error);
                else if (id == 10) Assert.Contains("slots", reply.Error);
                else Assert.NotNull(reply.View);
                sent.Add(id);
                return true;
            }, ex => throw ex);
            void Submit(ulong id) => server.Receive(id, false, 0, LootWire.Request(
                new LootTicket(peers[id].Key, LootTicket.NewId(1), 1, LootOperation.Preview, _ray, "Basic")));
            for (ulong id = 1; id <= 9; id++) Submit(id);
            Assert.Equal(8, server.Waiting);
            Assert.Empty(_reads);
            for (int i = 0; i < 16; i++)
            {
                server.Update();
                Assert.Equal(40 * (i + 1), _reads.Sum(r => r.Listed.Count));
                Assert.Equal(i < 8 ? 4096 : 0, server.Comparisons);
                Assert.InRange(server.Checks, 0, 64);
            }
            Assert.Equal(8, server.Retained);
            Submit(10);
            Assert.Equal(new ulong[] { 9, 1, 2, 3, 4, 5, 6, 7, 8, 10 }, sent);
            var previous = _reads.Select(r => r.Verifications).ToArray();
            for (int i = 0; i < 8; i++) { server.Update(); Assert.Equal(40, server.Checks); }
            for (int i = 0; i < 8; i++) Assert.Equal(previous[i] + 1, _reads[i].Verifications);
            server.Unload();
            Assert.All(_reads, r => Assert.Equal(1, r.Stops));
        }

        [Fact]
        public void ClaimOrReleaseOnAnotherTrackedGridInvalidatesWithoutRelisting()
        {
            _read.Owned.Add(8);
            StartLoot(true, tracked: true);
            _viewer.Request(LootOperation.Preview);
            TickLoot(2);
            Assert.True(_viewer.View.Pending);
            Assert.Equal(1, _viewer.View.Excluded);
            TickLoot(10);
            Assert.NotNull(_viewer.View);
            _read.Owned.Clear();
            TickLoot();
            Assert.Null(_viewer.View);
            Assert.DoesNotContain(8L, _read.Listed);
            Assert.Equal(1, _read.Stops);
        }

        [Fact]
        public void RetainedDefinitionOrInventoryLossDropsTheViewWithoutRelisting()
        {
            StartLoot(true);
            _viewer.Request(LootOperation.Preview, "Basic");
            TickLoot(2);
            Assert.NotNull(_viewer.View);
            _read.Replaced[7] = Block(7, 333);
            TickLoot();
            Assert.Null(_viewer.View);
            Assert.Equal(2, _read.Listed.Count);
            Assert.Equal(1, _read.Stops);
        }

        [Fact]
        public void BadNameAvoidsGroupsAndErrorsStayPrivate()
        {
            StartLoot(true);
            _viewer.Request(LootOperation.Preview, "unknown");
            TickLoot();
            Assert.Equal(0, _read.Discoveries);
            Assert.Equal(1, _read.Stops);
            var read = new Read { During = _ => throw new Exception("sensitive") };
            string error = LootSnapshot.Capture(_service, _local, read, _ray, false, "Basic", out _, _faults.Add);
            Assert.DoesNotContain("sensitive", error);
            Assert.Equal("sensitive", Assert.Single(_faults).Message);
            Assert.Equal(1, read.Stops);
        }
    }
}
