using System;
using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Reports;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public sealed partial class GroundDeliveryTests
    {
        [Fact]
        public void HandheldReloadRequiresAssignmentNoCollisionAndFreshEdge()
        {
            Link();
            BindLoot();
            _tool.Presented(true);
            var key = new ToolButtons();
            key.Binding(true, true, 1, 0);
            Press(key);
            Assert.Equal(AuthorTool.Measure, _tool.Active);
            key.Binding(true, true, 1, 9);
            Press(key);
            Assert.Equal(AuthorTool.Loot, _tool.Active);
            _tool.Presented(true);
            Press(Right);
            _tool.Presented(true);
            var mouse = new ToolButtons();
            mouse.Binding(true, true, 0, 0);
            Press(mouse);
            Assert.Equal(AuthorTool.Ground, _tool.Active);
            Assert.False(_tool.Child);
            var collision = Left;
            collision.Binding(true, true, 0, 0);
            Press(collision);
            Assert.Equal(AuthorTool.Ground, _tool.Active);
            for (int i = 0; i < 2; i++) Switch();
            Assert.Equal(AuthorTool.Loot, _tool.Active);
            Assert.Equal(LootOperation.Preview, _tool.LootMode);
            Assert.Equal(0, _pictures);
        }

        [Fact]
        public void FullCyclePreservesParentPlacementModeAndGroundDraft()
        {
            Link();
            BindLoot();
            MeasureCommand("parent");
            _client.Receive(Answer(), true);
            Tick(ToolControls.PickSpacing);
            var parent = _client.From;
            _tool.Presented(true);
            var shift = Right;
            shift.Shift = true;
            Press(shift);
            Assert.Equal(MeasureAction.Fixed, _tool.Placement);
            Enter(" -1.5");
            DeliverGround();
            var view = Draft.View;
            Switch();
            Assert.Equal(AuthorTool.Measure, _tool.Active);
            Switch();
            Assert.Equal(AuthorTool.Loot, _tool.Active);
            _tool.Presented(true);
            Press(Right);
            _tool.Presented(true);
            Press(Right);
            _focus.Visible = false;
            _client.Update();
            _focus.Visible = true;
            Assert.Equal(LootOperation.Overlaps, _tool.LootMode);
            Switch();
            Assert.Equal(AuthorTool.Ground, _tool.Active);
            Assert.Same(view, Draft.View);
            Switch();
            Assert.Same(parent, _client.From);
            Assert.Equal(MeasureAction.Fixed, _tool.Placement);
            Assert.Empty(_copies);
        }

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
            _tool = new ToolControls(_client, () => _focus);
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

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void NewReportWinsDuringMeasureDispatchOrDelivery(bool dispatch)
        {
            Start();
            int remaining = 0;
            byte[] last = null;
            _tool = new ToolControls(_client, () =>
            {
                if (remaining > 0 && --remaining == 0) last = PendingReport();
                return _focus;
            });
            _input.BindAuthoring(_ground, _client, _reports);
            _client.Update();
            _tool.Presented(true);
            Parent();
            _tool.Sample(default);
            _tool.Sample(Left);
            int sent = _sent.Count;
            if (dispatch) remaining = 2; // Controls.Update, then Begin.
            _client.Update();
            if (!dispatch)
            {
                var response = Answer();
                remaining = 2; // Complete checks focus on entry and again just before copying.
                _client.Receive(response, true);
            }
            Assert.NotNull(last);
            Assert.Equal(sent + (dispatch ? 0 : 1), _sent.Count);
            Assert.Empty(_copies);
            _reports.Receive(last, true);
            Assert.Equal("A", Assert.Single(_copies));
        }

        [Fact]
        public void NewReportWinsWhileMeasureReadsCamera()
        {
            Link();
            _tool.Presented(true);
            Parent();
            int sent = _sent.Count;
            byte[] last = null;
            _duringAim = () => last = PendingReport();
            Press(Left);
            Assert.NotNull(last);
            Assert.Equal(sent, _sent.Count);
            _reports.Receive(last, true);
            Assert.Equal("A", Assert.Single(_copies));
        }

        [Theory]
        [InlineData(true, 0)]
        [InlineData(false, 0)]
        [InlineData(true, ToolControls.PickSpacing - 2)]
        [InlineData(false, ToolControls.PickSpacing - 2)]
        [InlineData(true, ToolControls.PickSpacing - 1)]
        [InlineData(false, ToolControls.PickSpacing - 1)]
        public void OnlyDueMeasureChildCanRetireReport(bool direct, int elapsed)
        {
            Link(direct);
            _tool.Presented(true);
            Press(Left);
            if (!direct) _client.Receive(Answer(), true);
            Assert.True(_tool.Child);
            _world.Target = SupportTests.Grid(2);
            Advance(elapsed);
            var last = PendingReport();
            int pictures = _pictures;
            _tool.Sample(default);
            _tool.Sample(Left);
            _reports.Receive(last, true);
            _client.Update();
            if (elapsed + 1 < ToolControls.PickSpacing)
            {
                Assert.Equal(pictures, _pictures);
                Assert.Equal("A", Assert.Single(_copies));
            }
            else
            {
                Assert.Equal(pictures + 1, _pictures);
                if (!direct) _client.Receive(Answer(), true);
                Assert.StartsWith("<Pinned", Assert.Single(_copies));
            }
        }

        [Theory]
        [InlineData(true, false, false)]
        [InlineData(false, true, false)]
        [InlineData(false, false, true)]
        public void MeasureChildRetiresReportBeforeUpdate(bool direct, bool multipart, bool miss)
        {
            Link(direct);
            if (multipart) BindLoot();
            _tool.Presented(true);
            Press(Left);
            if (!direct) _client.Receive(Answer(), true);
            Advance(ToolControls.PickSpacing);
            Assert.True(_tool.Child);
            _world.Target = SupportTests.Grid(2);
            _world.Target.Grids[0].Data.Large = true;
            _missing = miss;
            var last = PendingReport(multipart);
            _tool.Sample(default);
            _tool.Sample(Left);
            _reports.Receive(last, true);
            Assert.Empty(_copies);
            Assert.Empty(_notifications);
            _client.Update();
            if (miss)
            {
                Assert.Empty(_copies);
                Assert.NotNull(_client.From);
                return;
            }
            if (!direct) _client.Receive(Answer(), true);
            Assert.Equal("<Pinned>\n  <Offset x=\"0\" y=\"0\" z=\"0\" />\n  <Forward x=\"0\" y=\"0\" z=\"-1\" />\n"
                + "  <Up x=\"0\" y=\"1\" z=\"0\" />\n</Pinned>", Assert.Single(_copies));
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void ParentRejectedChildAndSupersededChildPreserveReport(bool child, bool newer)
        {
            Link();
            _tool.Presented(true);
            if (child) Parent();
            _tool.Sample(default);
            var last = newer ? null : PendingReport();
            var press = Left;
            press.Conflict = child && !newer;
            _tool.Sample(press);
            if (newer) last = PendingReport();
            int sent = _sent.Count;
            _client.Update();
            Assert.Equal(sent + (child ? 0 : 1), _sent.Count);
            _reports.Receive(last, true);
            Assert.Equal("A", Assert.Single(_copies));
        }
    }
}
