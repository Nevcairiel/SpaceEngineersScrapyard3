using System;
using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Loot;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public partial class LootSnapshotTests
    {
        private static ToolButtons Scroll(int units = 120) => new() { WheelDelta = units, UnitsPerNotch = 120 };

        private void EnterPicker(bool local = true)
        {
            Meter(local);
            Button(Reload);
            Button(Right);
        }

        [Fact]
        public void BrowsingSendsAPrivateRequestWithoutScanning()
        {
            EnterPicker(false);
            Button(Scroll());
            TickLoot();
            Assert.Single(_sent);
            Assert.False(_tool.Busy);
            Assert.False(_tool.Waiting);
            _loot.Receive(9, false, 7, _sent.Single());
            Assert.Single(_answers);
            Assert.Empty(_reads);
            Assert.Equal(0, _loot.Retained);
        }

        [Fact]
        public void HandheldInspectReportsOnlyOnHud()
        {
            Meter();
            Button(Reload);
            Button(Left);
            TickLoot(2);
            Assert.Single(_copies);
            Assert.Empty(_lines);
        }

        [Theory]
        [InlineData(1920, 1080)]
        [InlineData(3440, 1440)]
        public void LootExplanationsAndBindingsUseSeparateRows(int width, int height)
        {
            Meter();
            Button(Reload);
            var layout = new LootLayout((text, scale) => new Vector2(text.Length * 15, 37) * (scale * height / 1080));
            foreach (var explanation in new[] { "Copy block selector XML", "Show inventory matches", "Show multiple matches" })
            {
                layout.Prepare(new Vector2(width, height), default, _tool, Reload, true, null, false);
                Assert.True(layout.ShowStrip);
                Assert.Equal(explanation, layout.Strip.Rows[1].Fitted);
                Assert.Contains("[LMB]", layout.Strip.Rows[2].Label);
                Assert.Contains("[RMB]", layout.Strip.Rows[2].Fitted);
                Assert.Equal(_tool.LootMode != LootOperation.Inspect, layout.Strip.Rows[2].Fitted.Contains("[Wheel]"));
                Button(Right);
            }
        }

        private readonly LootLayout _hud = new((text, scale) => new Vector2(text.Length * 15, 37) * scale);

        private string Paint(bool blocked = false, bool clipped = false)
        {
            var buttons = Reload;
            buttons.WheelBlocked = blocked;
            _hud.Prepare(new Vector2(1920, 1080), clipped ? new RectangleF(1500, 146, 200, 200) : default,
                _tool, buttons, true, _viewer.View, false);
            Assert.True(_hud.ShowStrip);
            _viewer.PresentedChoice(_hud.DrawnChoice);
            if (_hud.ShowingResult) _viewer.Displayed(_viewer.View);
            return !_hud.ShowDetails ? "" : string.Join(" ", _hud.Details.Rows.Where(r => r.Visible)
                .Select(r => r.Label + " " + r.Fitted + " " + r.Trailing));
        }

        private void StepWheel(int units = 120)
        {
            Button(Scroll(units));
            TickLoot();
        }

        private void ExchangeBrowse()
        {
            _loot.Receive(9, false, 7, _sent.Last());
            _viewer.Receive(_answers.Last(), true);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void FinalChoiceMustBeDrawnAndClickedAgain(bool local)
        {
            EnterPicker(local);
            StepWheel();
            if (!local)
            {
                Assert.Empty(Paint());
                Button(Left);
                Assert.False(_viewer.Waiting);
                ExchangeBrowse();
            }
            Assert.Equal(_basic.Key, _viewer.Choice.Key);
            Button(Left);
            Assert.False(_viewer.Waiting);
            Assert.Empty(Paint(clipped: true));
            Button(Left);
            Assert.False(_viewer.Waiting);
            Assert.Contains("Root/Basic 1/2", Paint());
            Button(Left);
            if (!local) _loot.Receive(9, false, 7, _sent.Last());
            TickLoot(2);
            if (!local) _viewer.Receive(_answers.Last(), true);
            Assert.Equal(_basic.Key, _viewer.View.Key);
            Assert.False(_viewer.Browsing);
            Assert.Single(_reads);
            Assert.Empty(_lines);
        }

        [Theory]
        [InlineData(120, 20, "Root/Theme")]
        [InlineData(-120, 20, "Root/Theme")]
        [InlineData(240, 7, "Root/Basic")]
        [InlineData(-240, 7, "Root/Basic")]
        public void FirstNotchReopensActualKeyAndExplicitChoiceWins(int units, long grid, string key)
        {
            Meter();
            ChatLoot(" preview Theme");
            TickLoot(22);
            _nextHit = grid;
            StepWheel(units);
            Assert.Contains(key, Paint());
            Button(Left);
            TickLoot(2);
            Assert.Equal(grid, _viewer.View.Hit.Grid);
            Assert.Equal(key, _viewer.View.Key);
            Assert.False(_viewer.Browsing);
            Assert.Empty(_lines);
        }

        [Fact]
        public void TrackedScanConsumesPreferenceButKeepsEffectiveKey()
        {
            Meter(tracked: true);
            Button(Reload);
            Button(Right);
            StepWheel();
            Assert.Contains("Root/Basic", Paint());
            Button(Left);
            TickLoot(2);
            Assert.False(_viewer.Browsing);
            Assert.Equal("Root/Theme", _viewer.View.Key);
            Assert.False(_viewer.View.Paste);
            Assert.Empty(_lines);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PasteGuidanceIsLocalAndTracksWheelAvailability(bool local)
        {
            EnterPicker(local);
            Button(Left);
            Button(Scroll());
            if (!local) _loot.Receive(9, false, 7, _sent.Single());
            TickLoot(2);
            if (!local) _viewer.Receive(_answers.Single(), true);
            Assert.False(_viewer.Browsing);
            Assert.Contains("Scroll to choose rules", Paint());
            Assert.DoesNotContain("Scroll", Paint(true));
            Assert.Contains("/sy loot preview <rules>", Paint(true));
            Assert.DoesNotContain("[Wheel]", _hud.Strip.Rows[2].Fitted);
            Assert.Empty(_lines);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HandheldWildcardKeepsDefinitionThroughFocusLoss(bool failed)
        {
            Meter();
            _clipboardError = failed;
            _read.Hit = new LootBlock("OxygenGenerator", "", 7, Vector3I.One, 107);
            Button(Reload);
            Button(Left);
            TickLoot(2);
            Assert.Contains(failed ? "retry" : "Sent to clipboard", Paint());
            Assert.Equal(failed ? 0 : 1, _copies.Count);
            _focus.Visible = false;
            _client.Update();
            TickLoot(350);
            _focus.Visible = true;
            Assert.Contains("OxygenGenerator", Paint());
            Assert.Contains("Matches every subtype", Paint());
            Assert.DoesNotContain("clipboard", Paint());
            Assert.Empty(_lines);
            Button(Right);
            Assert.Empty(Paint());
        }

        [Fact]
        public void HandheldLongResultNeverDirectsToChat()
        {
            for (int i = 1; i <= 5; i++) Rule(i);
            _basic.Rules[0].Container = new string('M', 52);
            EnterPicker();
            StepWheel();
            Paint();
            Button(Left);
            TickLoot(2);
            Assert.Contains("2 more matches", Paint());
            Assert.DoesNotContain("see chat", Paint());
            Assert.Empty(_lines);
            TickLoot(20);
            ChatLoot(" preview Basic");
            TickLoot(2);
            Assert.Contains("see chat", Paint());
            Assert.Contains(_basic.Rules[0].Container, Assert.Single(_lines));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void BrowseUnavailableRevealsNoKeys(bool local)
        {
            Meter(local, unavailable: true);
            Button(Reload);
            Button(Right);
            StepWheel();
            if (!local) ExchangeBrowse();
            Assert.False(_viewer.Browsing);
            Assert.Contains("Selection unavailable", Paint());
            Assert.Empty(_reads);
            Assert.Empty(_lines);
        }

        [Theory]
        [InlineData(0, 120, "No loot rule sets")]
        [InlineData(1, -120, "Ü/Basic 1/1")]
        [InlineData(2, 120, "Root/Basic 1/2")]
        [InlineData(2, -120, "Ü/Basic 2/2")]
        [InlineData(2, 360, "Root/Basic 1/2")]
        public void CatalogueUsesFullOrdinalKeysAndWraps(int count, int units, string expected)
        {
            _content.LootRuleSets.Clear();
            if (count > 0) _content.LootRuleSets.Add("Ü/Basic", new LootRuleSet { Mod = "Ü", Id = "Basic" });
            if (count > 1)
            {
                _content.LootRuleSets.Add(_basic.Key, _basic);
                _content.LootRuleSets.Add("Huge/" + new string('Ü', 2000), _basic);
            }
            EnterPicker();
            StepWheel(units);
            Assert.Contains(expected, Paint());
            if (count > 1) Assert.Contains("1 oversized", Paint());
            Assert.Empty(_lines);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void CoalescedStepsWaitForTheFinalPaint(bool local)
        {
            EnterPicker(local);
            StepWheel();
            StepWheel();
            if (!local)
            {
                Assert.Single(_sent);
                ExchangeBrowse();
            }
            Assert.Null(_viewer.Choice);
            TickLoot(4);
            Assert.Null(_viewer.Choice);
            TickLoot();
            if (!local)
            {
                Assert.Equal(2, _sent.Count);
                _viewer.Receive(_answers.First(), true);
                Assert.Null(_viewer.Choice);
                ExchangeBrowse();
            }
            Assert.Equal("Root/Theme", _viewer.Choice.Key);
            Assert.Empty(_reads);
            Assert.Empty(_lines);
        }

        [Theory]
        [InlineData("timeout")]
        [InlineData("failure")]
        [InlineData("throttle")]
        public void BrowseFailureRestoresOnlyAPaintedChoice(string why)
        {
            EnterPicker(false);
            StepWheel();
            if (why == "throttle") TickLoot(6);
            ExchangeBrowse();
            Assert.Contains(_basic.Key, Paint());
            _sendFails = why == "failure";
            Button(Scroll());
            for (int i = 0; i < 6 && _sent.Count < 2; i++) TickLoot();
            if (why == "throttle") ExchangeBrowse();
            if (why == "timeout")
            {
                _loot.Receive(9, false, 7, _sent.Last());
                StepWheel();
                TickLoot(178);
                Assert.Null(_viewer.Choice);
                TickLoot();
                _viewer.Receive(_answers.Last(), true);
            }
            Assert.NotNull(_viewer.Feedback);
            Assert.Equal(_basic.Key, _viewer.Choice.Key);
            Button(Left);
            Assert.False(_viewer.Waiting);
            Paint();
            _sendFails = false;
            Button(Left);
            Assert.True(_viewer.Waiting);
            Assert.Empty(_lines);
        }

        [Theory]
        [InlineData("timeout")]
        [InlineData("access")]
        [InlineData("explicit")]
        [InlineData("typed")]
        [InlineData("inspect")]
        [InlineData("unequip")]
        [InlineData("switch")]
        public void FirstBrowseRetiresLateRepliesWithoutAWatch(string cause)
        {
            EnterPicker(false);
            StepWheel();
            _loot.Receive(9, false, 7, _sent.Single());
            var answer = _answers.Single();
            switch (cause)
            {
                case "timeout": TickLoot(180); Assert.Contains("timed out", Paint()); break;
                case "access": _world.Denied = true; TickLoot(); _world.Denied = false; break;
                case "explicit": ChatLoot(" clear"); break;
                case "typed": ChatLoot(" preview Theme"); break;
                case "inspect": Button(Right); Button(Right); break;
                case "unequip": _focus.Item = null; _client.Update(); break;
                case "switch": Button(Reload); break;
            }
            _viewer.Receive(answer, true);
            Assert.False(_viewer.Browsing);
            Assert.Null(_viewer.Choice);
            Assert.Equal(0, _loot.Retained);
        }

        [Theory]
        [InlineData(false, "hidden")]
        [InlineData(true, "hidden")]
        [InlineData(false, "edit")]
        [InlineData(true, "edit")]
        [InlineData(false, "contact")]
        [InlineData(true, "contact")]
        public void RetiringOldScanLeavesWheelChoiceIntact(bool inFlight, string reason)
        {
            EnterPicker(false);
            ChatLoot(" preview Theme");
            _loot.Receive(9, false, 7, _sent.Single());
            TickLoot(2);
            _viewer.Receive(_answers.Single(), true);
            Paint();
            int sent = 1, received = 1;
            void Exchange()
            {
                while (sent < _sent.Count) _loot.Receive(9, false, 7, _sent[sent++]);
                TickLoot();
                while (received < _answers.Count) _viewer.Receive(_answers[received++], true);
            }
            if (reason != "edit")
            {
                int ticks = reason == "hidden" ? 3590 : 1190;
                for (int i = 0; i < ticks; i++)
                    if (reason == "hidden") Exchange(); else TickLoot();
            }
            Assert.NotNull(_viewer.View);
            StepWheel();
            _loot.Receive(9, false, 7, _sent.Last());
            var answer = _answers.Last();
            if (!inFlight) { _viewer.Receive(answer, true); Paint(); }
            if (reason == "edit")
            {
                _read.Current = false;
                TickLoot();
                _viewer.Receive(_answers.Last(), true);
            }
            else TickLoot(10);
            Assert.Null(_viewer.View);
            if (inFlight) _viewer.Receive(answer, true);
            Assert.Contains("Root/Theme", Paint());
            Assert.Equal("Root/Theme", _viewer.Choice.Key);
        }

        [Fact]
        public void WheelConflictsAreDiscardedInEitherOrderAndDuringPause()
        {
            Meter(false);
            Button(Reload);
            StepWheel();
            Button(Right);
            _tool.Presented(true);
            foreach (var other in new[] { Left, Right, Reload })
            {
                foreach (bool first in new[] { true, false })
                {
                    _tool.Sample(default);
                    _tool.Sample(first ? Scroll() : other);
                    _tool.Sample(first ? other : Scroll());
                    _client.Update();
                    TickLoot();
                }
            }
            _tool.Stop();
            StepWheel();
            var blocked = Scroll();
            blocked.WheelBlocked = true;
            Button(blocked);
            _tool.PasteEntry();
            StepWheel();
            Assert.Empty(_sent);
            Assert.False(_viewer.Browsing);
            Assert.Equal(LootOperation.Preview, _tool.LootMode);
        }

        [Fact]
        public void PartialNotchesAndConfirmedChoicesHaveDifferentLifetimes()
        {
            EnterPicker();
            StepWheel(60);
            _tool.Stop();
            _client.Update();
            StepWheel(60);
            Assert.False(_viewer.Browsing);
            StepWheel(60);
            Assert.Contains(_basic.Key, Paint());
            _tool.Stop();
            _client.Update();
            _focus.Typing = true;
            StepWheel();
            _focus.Typing = false;
            _tool.Presented(false);
            _tool.Presented(true, null, 2);
            Assert.Contains(_basic.Key, Paint());
            _tool.Presented(true, null, 0);
            Button(Right);
            Assert.Contains(_basic.Key, Paint());
            Button(Right);
            Assert.False(_viewer.Browsing);
        }

        [Theory]
        [InlineData("miss")]
        [InlineData("refused")]
        [InlineData("send")]
        [InlineData("timeout")]
        public void FailedHandheldScanKeepsConfirmedChoice(string cause)
        {
            EnterPicker(false);
            StepWheel();
            ExchangeBrowse();
            Paint();
            _missing = cause == "miss";
            _sendFails = cause == "send";
            Button(Left);
            if (cause == "refused")
            {
                _read.Hit = null;
                _loot.Receive(9, false, 7, _sent.Last());
                TickLoot(2);
                _viewer.Receive(_answers.Last(), true);
            }
            if (cause == "timeout") TickLoot(LootLimits.Deadline);
            Assert.NotNull(_viewer.Feedback);
            Assert.Contains(_basic.Key, Paint());
            Assert.False(_viewer.Waiting);
            Assert.Empty(_lines);
        }

        [Fact]
        public void BrowsePacketsRejectTamperingReplayAndWrongDirection()
        {
            EnterPicker(false);
            StepWheel();
            var request = _sent.Single();
            _loot.Receive(9, true, 7, request);
            var otherConnection = request.ToArray();
            otherConnection[6] ^= 1;
            _loot.Receive(8, false, 7, otherConnection);
            _loot.Receive(9, false, 9, request);
            _loot.Receive(9, false, 7, request.Concat(new byte[] { 1 }).ToArray());
            for (int i = 0; i < request.Length; i++)
                _loot.Receive(9, false, 7, request.Take(i).ToArray());
            Assert.Empty(_answers);
            _loot.Receive(9, false, 7, request);
            TickLoot(6);
            _loot.Receive(9, false, 7, request);
            var reply = _answers.Single();
            _viewer.Receive(reply, false);
            _viewer.Receive(reply.Concat(new byte[] { 1 }).ToArray(), true);
            for (int i = 0; i < reply.Length; i++) _viewer.Receive(reply.Take(i).ToArray(), true);
            Assert.Null(_viewer.Choice);
            _viewer.Receive(reply, true);
            Assert.Contains(_basic.Key, Paint());
            Assert.Empty(_reads);
        }

        [Fact]
        public void PassingThroughInspectRestoresOnlyTheRetainedResult()
        {
            Meter();
            ChatLoot(" preview Theme");
            TickLoot(22);
            var view = _viewer.View;
            StepWheel(240);
            Assert.Contains(_basic.Key, Paint());
            Button(Right);
            Assert.Contains(_basic.Key, Paint());
            Button(Right);
            Assert.Empty(Paint());
            Button(Right);
            Assert.Contains("Root/Theme", Paint());
            Assert.Same(view, _viewer.View);
            Assert.Single(_reads);
            Assert.Empty(_lines);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ScanLossAndInspectKeepTheirOwnFeedbackDestinations(bool typedScan)
        {
            EnterPicker();
            if (typedScan) ChatLoot(" preview Basic");
            else { StepWheel(); Paint(); Button(Left); }
            TickLoot(22);
            Assert.NotNull(_viewer.View);
            if (typedScan)
            {
                Button(Right);
                Button(Right);
                Button(Left);
            }
            else ChatLoot(" inspect");
            TickLoot(2);
            Assert.Single(_copies);
            _read.Current = false;
            TickLoot();
            Assert.Null(_viewer.View);
            Assert.Contains(typedScan ? "changed" : "clipboard", Assert.Single(_lines));
            if (typedScan) Assert.Contains("Sent to clipboard", Paint());
        }

        [Fact]
        public void GuestCannotReplayAChoiceAcrossAChangedConnection()
        {
            EnterPicker(false);
            StepWheel();
            _loot.Receive(9, false, 7, _sent.Single());
            _world.Peer = new Scrapyard.Engine.Reports.ReportPeer(Guid.NewGuid());
            _viewer.Receive(_answers.Single(), true);
            Assert.Null(_viewer.Choice);
            Assert.False(_viewer.Browsing);
        }

        [Fact]
        public void ClickNeverCarriesRulesToAnotherPasteButTheWheelStartsAtThem()
        {
            Meter();
            ChatLoot(" preview Theme");
            TickLoot(20);
            _nextHit = 20;
            Button(Left);
            TickLoot(20);
            Assert.Null(_viewer.View);
            Assert.Contains("Scroll", Paint());
            StepWheel();
            Assert.Contains("Root/Theme 2/2", Paint());
            Assert.Empty(_lines);
        }

        [Theory]
        [InlineData(120, "Root/Theme")]
        [InlineData(-120, "Root/Theme")]
        [InlineData(240, "Root/Basic")]
        public void EditedPasteReopensTheWheelAtItsLastRules(int units, string key)
        {
            Meter();
            ChatLoot(" preview Theme");
            TickLoot(20);
            _read.Current = false;
            TickLoot(20);
            Assert.Null(_viewer.View);
            StepWheel(units);
            Assert.Contains(key, Paint());
            _read.Current = true;
            Button(Left);
            TickLoot(2);
            Assert.Equal(key, _viewer.View.Key);
        }

        [Theory]
        [InlineData("clear")]
        [InlineData("connection")]
        [InlineData("access")]
        public void LastPasteRulesAreForgotten(string cause)
        {
            Meter(false);
            Button(Reload);
            Button(Right);
            SendLoot(LootOperation.Preview, "Theme");
            TickLoot(2);
            _viewer.Receive(_answers.Last(), true);
            Assert.Equal("Root/Theme", _viewer.View.Key);
            if (cause == "clear") ChatLoot(" clear");
            else if (cause == "connection") _world.Peer = new Scrapyard.Engine.Reports.ReportPeer(Guid.NewGuid());
            else _world.Denied = true;
            TickLoot(20);
            Assert.Null(_viewer.View);
            _world.Denied = false;
            _tool.Presented(true);
            if (_tool.Active != AuthorTool.Loot)
            {
                Button(Reload);
                Button(Right);
            }
            StepWheel();
            ExchangeBrowse();
            Assert.Equal("Root/Basic", _viewer.Choice.Key);
        }

        [Theory]
        [InlineData("unequip")]
        [InlineData("switch")]
        [InlineData("inspect")]
        public void LastPasteRulesOutliveLeavingTheScanMode(string how)
        {
            Meter();
            ChatLoot(" preview Theme");
            TickLoot(20);
            _read.Current = false;
            TickLoot(20);
            Assert.Null(_viewer.View);
            if (how == "unequip")
            {
                var item = _focus.Item;
                _focus.Item = null;
                _client.Update();
                _focus.Item = item;
                _client.Update();
            }
            else if (how == "switch")
            {
                Button(Reload);
                Assert.NotEqual(AuthorTool.Loot, _tool.Active);
                while (_tool.Active != AuthorTool.Loot) Button(Reload);
            }
            else for (int i = 0; i < 3; i++) Button(Right);
            StepWheel();
            Assert.Contains("Root/Theme 2/2", Paint());
        }

        [Fact]
        public void TrackedScanKeepsTheLastPasteRules()
        {
            Meter(tracked: true);
            _read.Hit = Block(20, 120);
            ChatLoot(" preview Basic");
            TickLoot(22);
            Assert.True(_viewer.View.Paste);
            StepWheel(240);
            Paint();
            Button(Left);
            TickLoot(22);
            Assert.False(_viewer.View.Paste);
            Assert.Equal("Root/Theme", _viewer.View.Key);
            // Without the paste's rules this direction would open at the last set.
            StepWheel(-120);
            Assert.Contains("Root/Basic 1/2", Paint());
        }

        [Fact]
        public void TrackedRulesNeverBecomeTheWheelsStartingPoint()
        {
            Meter(tracked: true);
            Button(Reload);
            Button(Right);
            Button(Left);
            TickLoot(20);
            Assert.Equal("Root/Theme", _viewer.View.Key);
            _read.Current = false;
            TickLoot(20);
            Assert.Null(_viewer.View);
            StepWheel();
            Assert.Contains("Root/Basic 1/2", Paint());
        }

        [Fact]
        public void PreferenceRequiresAFreshNamedPreviewOrOverlaps()
        {
            var id = LootTicket.NewId(1);
            byte[] Request(LootOperation op, string rules, bool reuse = false) =>
                LootWire.Request(new LootTicket(Guid.Empty, id, 1, op, _ray, rules, reuse, true));
            Assert.Null(Request(LootOperation.Preview, null));
            Assert.Null(Request(LootOperation.Overlaps, _basic.Key, true));
            Assert.Null(Request(LootOperation.Inspect, _basic.Key));
            var request = LootWire.Read(Request(LootOperation.Preview, _basic.Key));
            Assert.True(request.PasteOnly);
            Assert.False(request.ReusePaste);
            Assert.Equal(_basic.Key, request.Rules);
        }

        [Theory]
        [InlineData(70)]
        [InlineData(3900)]
        public void LongPickerKeysKeepTheirIdentityAndLimitReason(int length)
        {
            _content.LootRuleSets.Clear();
            _basic.Id = new string('A', length);
            _content.LootRuleSets.Add(_basic.Key, _basic);
            for (int i = 0; i < 257; i++) Rule(i + 1);
            EnterPicker();
            StepWheel();
            int measured = 0;
            var layout = new LootLayout((text, scale) =>
            {
                measured += text.Length;
                return new Vector2(text.Length * 15, 37) * (scale * 2);
            });
            layout.Prepare(new Vector2(3840, 2160), default, _tool, Reload, true, null, false);
            Assert.True(layout.ShowDetails);
            Assert.True(measured < 20000, "Measured characters " + measured);
            Assert.Equal(_basic.Key, layout.DrawnChoice.Key);
            Assert.Contains("1/1", Paint());
            Button(Left);
            TickLoot(2);
            Assert.Contains("256 rules", Paint());
            Assert.Equal(_basic.Key, _viewer.Choice.Key);
            Assert.Empty(_lines);
        }

        [Fact]
        public void InitialLoadWaitsForQuarterSecondAndUsesPlainRow()
        {
            EnterPicker(false);
            StepWheel();
            TickLoot(13);
            Assert.Empty(Paint());
            TickLoot();
            Assert.Contains("Loot rules Loading", Paint());
            Assert.Null(_hud.Details.Rows[0].Bar);
            Assert.Null(_hud.DrawnChoice);
            Button(Left);
            Assert.Single(_sent);
            ExchangeBrowse();
            Assert.Contains("Loot rules Root/Basic 1/2", Paint());
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void QuickWheelStepsKeepThePaintedRowWithoutArmingIt(bool local)
        {
            EnterPicker(local);
            StepWheel();
            if (!local) ExchangeBrowse();
            var first = Paint();
            var bounds = _hud.Details.Bounds;
            StepWheel();
            for (int i = 0; i < 5; i++)
            {
                Assert.Equal(first, Paint());
                Assert.Equal(bounds, _hud.Details.Bounds);
                Assert.Null(_hud.Details.Rows[0].Bar);
                Assert.Null(_hud.DrawnChoice);
                Button(Left);
                Assert.False(_viewer.Waiting);
                TickLoot();
            }
            if (!local) ExchangeBrowse();
            Button(Left);
            Assert.False(_viewer.Waiting);
            Assert.Empty(_reads);
            Assert.Contains("Loot rules Root/Theme 2/2", Paint());
            Button(Left);
            Assert.True(_viewer.Waiting);
        }

        [Fact]
        public void DelayedCoalescedStepsKeepLastPaintedKeyUntilFinalReply()
        {
            EnterPicker(false);
            StepWheel();
            ExchangeBrowse();
            var first = Paint();
            StepWheel();
            TickLoot(5);
            StepWheel();
            ExchangeBrowse();
            TickLoot(7);
            Assert.Equal(first, Paint());
            TickLoot();
            Assert.Contains("Root/Basic Loading", Paint());
            Assert.Null(_hud.DrawnChoice);
            Assert.Null(_hud.Details.Rows[0].Bar);
            ExchangeBrowse();
            Assert.Equal(first, Paint());
            TickLoot(20);
            StepWheel();
            Assert.Equal(first, Paint());
        }

        [Fact]
        public void OpeningPickerFromPasteShowsTheExistingKeyWithoutRefreshingTheScan()
        {
            Meter();
            ChatLoot(" preview Theme");
            TickLoot(22);
            Paint();
            _tool.Presented(true);
            Press(Scroll());
            Assert.Contains("Loot rules Root/Theme", Paint());
            Assert.False(_hud.ShowingResult);
            Assert.Null(_hud.DrawnChoice);
            Assert.Null(_hud.Details.Rows[0].Bar);
            TickLoot();
            Assert.Contains("Root/Theme 2/2", Paint());
        }

        [Theory]
        [InlineData(1920, 1080)]
        [InlineData(3440, 1440)]
        public void LootDetailsKeepTheSharedAnchorWithTheToolPutAway(int width, int height)
        {
            Meter();
            ChatLoot(" preview Basic");
            TickLoot(22);
            var view = _viewer.View;
            var size = new Vector2(width, height);
            var alert = new RectangleF(width - 600, height * .69f, 580, 80);
            Vector2 Font(string text, float scale) => new Vector2(text.Length * 15, 37) * (scale * height / 1080);
            var measure = new MeasureLayout(Font);
            measure.Prepare(size, alert, _client, _tool, true, Reload);
            Assert.True(measure.ShowStrip);
            foreach (var mode in new[] { LootOperation.Preview, LootOperation.Overlaps })
            {
                Assert.Equal(mode, _tool.LootMode);
                var layout = new LootLayout(Font);
                RectangleF? bounds = null;
                // Include typed previews that have never had an equipped frame.
                foreach (bool equipped in new[] { false, true, false, true })
                {
                    layout.Prepare(size, alert, _tool, Reload, equipped, view, false);
                    Assert.Equal(equipped, layout.ShowStrip);
                    Assert.True(layout.ShowingResult && layout.ShowDetails);
                    Assert.Equal(measure.Strip.Bounds.Bottom + 8, layout.Details.Bounds.Y);
                    Assert.Equal(measure.Strip.Bounds.X, layout.Details.Bounds.X);
                    bounds ??= layout.Details.Bounds;
                    Assert.Equal(bounds.Value, layout.Details.Bounds);
                    Assert.True(layout.Details.Bounds.Bottom < alert.Y);
                }
                Button(Right);
            }
        }
    }
}
