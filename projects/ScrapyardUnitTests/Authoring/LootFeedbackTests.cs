using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Loot;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public partial class LootSnapshotTests
    {
        [Fact]
        public void CancelledChoiceIsNotRestoredByALaterBrowseFailure()
        {
            EnterPicker(false);
            StepWheel();
            ExchangeBrowse();
            Assert.Contains(_basic.Key, Paint());
            Button(Right);
            Button(Right);
            Assert.False(_viewer.Browsing);
            Button(Right);
            Assert.Equal(LootOperation.Preview, _tool.LootMode);
            TickLoot(10);
            StepWheel();
            Assert.DoesNotContain(_basic.Key, Paint());
            TickLoot(180);
            Assert.Null(_viewer.Choice);
            Assert.False(_viewer.Browsing);
            Assert.Contains("timed out", Paint());
        }

        [Fact]
        public void RetiredHandheldScanKeepsNewerFeedback()
        {
            EnterPicker();
            StepWheel();
            Paint();
            Button(Left);
            TickLoot(22);
            Assert.NotNull(_viewer.View);
            Paint();
            _missing = true;
            Button(Left);
            Assert.Equal("Cannot aim here.", _viewer.Feedback.Message);
            _read.Current = false;
            TickLoot(2);
            Assert.Null(_viewer.View);
            Assert.Equal("Cannot aim here.", _viewer.Feedback.Message);
            Assert.Empty(_lines);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HiddenExpiryIsSilent(bool typed)
        {
            EnterPicker();
            if (typed) ChatLoot(" preview Basic");
            else { StepWheel(); Paint(); Button(Left); }
            TickLoot(22);
            Assert.NotNull(_viewer.View);
            TickLoot(LootLimits.HiddenTicks + 2);
            Assert.Null(_viewer.View);
            Assert.Empty(_lines);
            Assert.Null(_viewer.Feedback);
        }

        [Fact]
        public void ScrollingDoesNotExtendTheBrowseDeadline()
        {
            EnterPicker(false);
            StepWheel();
            Assert.Single(_sent);
            TickLoot(100);
            StepWheel();
            TickLoot(78);
            Assert.True(_viewer.Browsing);
            TickLoot();
            Assert.False(_viewer.Browsing);
            Assert.Contains("timed out", Paint());
        }

        [Fact]
        public void TrackedResultStartsThePickerAtTheFirstKey()
        {
            Meter(tracked: true);
            Button(Reload);
            Button(Right);
            StepWheel();
            Paint();
            Button(Left);
            TickLoot(22);
            Assert.Equal("Root/Theme", _viewer.View.Key);
            Assert.False(_viewer.View.Paste);
            Paint();
            StepWheel();
            Assert.Contains("Root/Basic 1/2", Paint());
        }

        [Fact]
        public void LeavingLootClearsTheWildcardWarning()
        {
            Meter();
            _read.Hit = new LootBlock("OxygenGenerator", "", 7, Vector3I.One, 107);
            Button(Reload);
            Button(Left);
            TickLoot(2);
            Assert.Contains("Matches every subtype", Paint());
            TickLoot(20);
            Button(Reload);
            Assert.NotEqual(AuthorTool.Loot, _tool.Active);
            Assert.Null(_viewer.Feedback);
        }

        [Theory]
        [InlineData(LootOperation.Inspect, false, "Inspecting...")]
        [InlineData(LootOperation.Preview, false, "Scanning...")]
        [InlineData(LootOperation.Overlaps, false, "Scanning...")]
        [InlineData(LootOperation.Inspect, true, "Waiting for command...")]
        [InlineData(LootOperation.Preview, true, "Waiting for command...")]
        public void PendingStatusFollowsRequestSourceAndAction(LootOperation mode, bool typed, string expected)
        {
            Meter(false);
            Button(Reload);
            if (mode != LootOperation.Inspect) Button(Right);
            if (mode == LootOperation.Overlaps) Button(Right);
            Paint();
            var height = _hud.Strip.Bounds.Height;
            if (typed) ChatLoot(mode == LootOperation.Inspect ? " inspect" : " preview Basic");
            else Button(Left);
            Assert.True(_viewer.Waiting);
            Paint();
            Assert.Equal(expected, _hud.Strip.Rows[1].Fitted);
            Assert.Equal(height, _hud.Strip.Bounds.Height);
            _loot.Receive(9, false, 7, _sent.Single());
            TickLoot(2);
            _viewer.Receive(_answers.Single(), true);
            Paint();
            Assert.False(_viewer.Waiting);
            Assert.Equal(mode.ToString(), _hud.Strip.Rows[1].Label);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void SpectatorResultChecksActualReplicationWhilePickerIsSuspended(bool replicated)
        {
            Meter();
            _viewer.Bind = _ => replicated ? new MarkerBinding() : null;
            ChatLoot(" preview Theme");
            TickLoot(22);
            var view = _viewer.View;
            StepWheel(240);
            Assert.Contains("Root/Basic", Paint());
            var choice = _viewer.Choice;
            Assert.NotNull(choice);
            Assert.Null(_viewer.Positions(true));

            // The player still holds the tool but the camera no longer controls the character.
            _focus.Visible = false;
            _client.Update();
            var points = _viewer.Positions(false);
            Assert.Equal(replicated, points != null);
            _hud.Prepare(new Vector2(1920, 1080), default, _tool, Reload, false, view, points == null);
            Assert.True(_hud.ShowingResult);
            Assert.False(_hud.ShowStrip);
            Assert.Null(_hud.DrawnChoice);
            Assert.Contains(_hud.Details.Rows, r => r.Visible && r.Fitted == "Root/Theme");
            Assert.Equal(!replicated, _hud.Details.Rows.Any(r => r.Visible && r.Fitted.Contains("check replication")));

            for (int i = 0; i <= LootLimits.HiddenTicks; i++)
            {
                _viewer.Displayed(view, false);
                TickLoot();
            }
            Assert.Same(view, _viewer.View);
            _focus.Visible = true;
            _client.Update();
            Assert.Contains("Root/Basic", Paint());
            Assert.Same(choice, _hud.DrawnChoice);
            Assert.False(_hud.ShowingResult);
        }
    }
}
