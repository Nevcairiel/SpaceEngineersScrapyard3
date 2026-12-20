using System;
using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Reports;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public sealed partial class GroundDeliveryTests
    {
        private LootClient BindLoot()
        {
            var loot = new LootClient(null, () => Connection, () => _world.Visitor, () => true,
                () => _ray, bytes => { _sent.Add(bytes); return true; }, _lines.Add, _copies.Add,
                _ => true, () => { _reports.Cancel(); _client.CancelCopy(); _ground.CancelCopy(); });
            _input.BindAuthoring(_ground, _client, _reports, loot);
            return loot;
        }

        [Theory]
        [InlineData("errors")]
        [InlineData("ground copy")]
        [InlineData("measure fixed")]
        [InlineData("ground nonsense")]
        public void NewCommandFencesSampledLootBeforeDispatch(string command)
        {
            Inspect();
            var loot = BindLoot();
            long sample = loot.SampleInspect(() => true);
            Assert.NotEqual(0, sample);
            bool broadcast = true;
            _input.Entered("/sy " + command, ref broadcast);
            int sent = _sent.Count;
            loot.Inspect(sample);
            Assert.Equal(sent, _sent.Count);
            Assert.False(loot.Waiting);
            Assert.Empty(_copies);
        }

        [Fact]
        public void SampledLootCancelsInFlightGroundAndReport()
        {
            Inspect();
            var loot = BindLoot();
            Enter(" copy");
            var held = AnswerGround();
            loot.SampleInspect(() => true);
            _ground.Receive(held, true);
            Type("content");
            var report = ReportWire.Read(_reportData.Last(), Connection);
            loot.SampleInspect(() => true);
            _reports.Receive(ReportWire.Part(report, new byte[] { 65 }, 0), true);
            Assert.Empty(_copies);
        }

        [Fact]
        public void GroundAndLootSampledClicksCancelEachOtherBeforeEitherDispatch()
        {
            Inspect();
            var loot = BindLoot();
            loot.Request(LootOperation.Inspect);
            Assert.True(loot.Waiting);
            Show();
            Input.Sample(Left);
            Assert.False(loot.Waiting);
            loot.SampleInspect(() => true);
            int sent = _sent.Count;
            _ground.Update();
            Assert.Equal(sent, _sent.Count);
            Assert.False(Draft.Pending);
            Assert.Empty(_copies);
        }

        [Fact]
        public void MeasureChildAndLootSampledClicksCancelEachOtherBeforeEitherDispatch()
        {
            Start();
            _tool = new ToolControls(_client, () => _focus, 2);
            var loot = BindLoot();
            _client.Update();
            _tool.Presented(true);
            Parent();
            loot.Request(LootOperation.Inspect);
            Assert.True(loot.Waiting);
            _tool.Sample(default);
            _tool.Sample(Left);
            Assert.False(loot.Waiting);
            loot.SampleInspect(() => true);
            int sent = _sent.Count;
            _client.Update();
            Assert.Equal(sent, _sent.Count);
            Assert.Empty(_copies);
            Assert.NotNull(_client.From);
        }
    }
}
