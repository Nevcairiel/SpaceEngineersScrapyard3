using System;
using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Reports;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public partial class LootSnapshotTests
    {
        private CommandChat _commands;
        private static readonly ToolButtons Reload = new() { Reload = true, NewReload = true, ReloadHint = "R" };

        private void Meter(bool local = true, bool unavailable = false, bool tracked = false)
        {
            StartLoot(local, unavailable, tracked);
            _focus = new ToolFocus { Visible = true, Body = new object(), Item = new object() };
            _tool = new ToolControls(_client, () => _focus);
            _commands = new CommandChat(_ => throw new Exception("text channel"), (_, line) => _lines.Add(line),
                ex => throw ex);
            _commands.BindAuthoring(null, _client, _reports, _viewer);
            _client.Update();
        }

        private void ChatLoot(string text)
        {
            bool broadcast = true;
            _commands.Entered("/sy loot" + text, ref broadcast);
            Assert.False(broadcast);
        }

        private void Button(ToolButtons button)
        {
            _tool.Presented(true);
            Press(button);
        }

        [Theory]
        [InlineData("")]
        [InlineData(" inspect Cargo")]
        [InlineData(" preview A B")]
        [InlineData(" preview \"\"")]
        [InlineData(" clear now")]
        [InlineData(" \"inspect\"")]
        [InlineData(" overlaps \"missing")]
        [InlineData(" copy")]
        public void MalformedLootStaysPrivateAndNeverCopies(string text)
        {
            Meter();
            int reports = _reportData.Count;
            ChatLoot(text);
            Assert.Single(_lines);
            Assert.Empty(_reads);
            Assert.Empty(_copies);
            Assert.Equal(reports, _reportData.Count);
        }

        [Fact]
        public void TypedPreviewWorksUnequippedAndClearNeedsNoAim()
        {
            Meter();
            _focus = default;
            ChatLoot(" preview Basic");
            TickLoot(2);
            Assert.Equal(AuthorTool.Loot, _tool.Active);
            Assert.Equal(LootOperation.Preview, _tool.LootMode);
            Assert.NotNull(_viewer.View);
            _missing = true;
            ChatLoot(" clear");
            Assert.Null(_viewer.View);
            Assert.Equal(1, _read.Stops);
            Assert.Empty(_copies);
        }

        [Fact]
        public void FilterIsLocalAndRefreshingAnotherPasteDoesNotInheritTheKey()
        {
            Meter();
            ChatLoot(" preview Basic");
            TickLoot(2);
            var view = _viewer.View;
            Button(Right);
            Assert.Equal(LootOperation.Overlaps, _tool.LootMode);
            Assert.Same(view, _viewer.View);
            Button(Left);
            Assert.Same(view, _viewer.View);
            Assert.Single(_reads);
            TickLoot(20);
            Button(Left);
            TickLoot(2);
            Assert.Equal("Root/Basic", _viewer.View.Key);
            TickLoot(20);
            Button(Left);
            _nextHit = 20;
            TickLoot(2);
            Assert.Null(_viewer.View);
            Assert.Empty(_lines);
            Assert.Empty(_copies);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TypedInspectAndQuotedKeysArePrivate(bool local)
        {
            _basic.Id = "Unusual Set";
            _content.LootRuleSets.Add(_basic.Key, _basic);
            Meter(local);
            _focus = default;
            ChatLoot(" INSPECT");
            void Deliver()
            {
                if (!local) _loot.Receive(9, false, 7, _sent.Last());
                TickLoot(2);
                if (!local) _viewer.Receive(_answers.Last(), true);
            }
            Deliver();
            Assert.Contains("CargoContainer", Assert.Single(_copies));
            TickLoot(20);
            ChatLoot(" overlaps \"Root/Unusual Set\"");
            Deliver();
            Assert.Equal(_basic.Key, _viewer.View.Key);
            Assert.Equal(LootOperation.Overlaps, _tool.LootMode);
            TickLoot(20);
            ChatLoot(" preview \"Root/unusual set\"");
            Deliver();
            Assert.Null(_viewer.View);
            Assert.Single(_copies);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PressInspectWritesOnlyOnceAndNeedsFreshFocus(bool lost)
        {
            Meter();
            Button(Reload);
            Button(Left);
            TickLoot();
            if (lost) _focus.Item = new object();
            TickLoot(25);
            Assert.Equal(lost ? 0 : 1, _writes);
            Button(new ToolButtons { Left = true });
            Button(new ToolButtons { Left = true, NewLeft = true, Right = true, NewRight = true });
            Button(new ToolButtons { Left = true, NewLeft = true, Conflict = true });
            Assert.Equal(0, _loot.Waiting);
            Button(Left);
            TickLoot(2);
            Assert.Equal(lost ? 1 : 2, _writes);
        }

        [Fact]
        public void HeldGuestReplyCannotOverrideNewerGroundOrMeasureChoice()
        {
            Meter(false);
            ChatLoot(" preview Basic");
            _loot.Receive(9, false, 7, _sent.Last());
            TickLoot(20);
            var held = Assert.Single(_answers);
            bool broadcast = true;
            _commands.Entered("/sy measure parent", ref broadcast);
            _client.Receive(Answer(), true);
            _viewer.Receive(held, true);
            Assert.NotNull(_viewer.View);
            Assert.Equal(AuthorTool.Measure, _tool.Active);
            Assert.NotNull(_client.From);
        }

        [Fact]
        public void RepeatedChatPreviewCannotDropTheResultOrReplaceLostServerContact()
        {
            Meter(false);
            ChatLoot(" preview Basic");
            _loot.Receive(9, false, 7, _sent.Single());
            TickLoot(2);
            _viewer.Receive(_answers.Single(), true);
            var view = _viewer.View;
            ChatLoot(" overlaps Basic");
            ChatLoot(" preview Basic");
            Assert.Single(_sent);
            Assert.Same(view, _viewer.View);
            Assert.False(_viewer.Waiting);
            for (int i = 0; i < 10; i++) Button(Right);
            TickLoot(LootLimits.WatchTimeout);
            Assert.Null(_viewer.View);
            Assert.Equal(0, _loot.Retained);
        }

        [Fact]
        public void PasteChoiceCannotSurviveChangesOrBeUsedAsAChatDefault()
        {
            Meter();
            ChatLoot(" preview Basic");
            TickLoot(20);
            Button(Left);
            _read.Current = false;
            TickLoot(2);
            Assert.Null(_viewer.View);
            Assert.Equal(1, _read.Stops);
            TickLoot(20);
            ChatLoot(" preview Basic");
            TickLoot(20);
            ChatLoot(" overlaps");
            TickLoot(2);
            Assert.Null(_viewer.View);
            Assert.Equal(0, _loot.Retained);
            Assert.All(_reads, r => Assert.Equal(1, r.Stops));
        }

        private sealed class MarkerBinding : ILootBinding
        {
            public bool Changed { get; set; }
            public int Stops;
            public bool Positions(Vector3D[] points) => !Changed;
            public void Stop() { Stops++; }
        }

        [Theory]
        [InlineData("edit")]
        [InlineData("disconnect")]
        [InlineData("clear")]
        [InlineData("unload")]
        public void MarkerBindingIsRetiredOnLoss(string cause)
        {
            Meter(false);
            var binding = new MarkerBinding();
            _viewer.Bind = _ => binding;
            SendLoot(LootOperation.Preview, "Basic");
            TickLoot(2);
            _viewer.Receive(_answers.Single(), true);
            Assert.NotNull(_viewer.Positions());
            if (cause == "edit") binding.Changed = true;
            else if (cause == "disconnect") _world.Peer = new ReportPeer(Guid.NewGuid());
            else if (cause == "unload") _viewer.Unload();
            else ChatLoot(" clear");
            Assert.Null(_viewer.Positions());
            TickLoot();
            Assert.Null(_viewer.View);
            Assert.Equal(1, binding.Stops);
        }

        [Theory]
        [InlineData(1920, 1080)]
        [InlineData(3440, 1440)]
        public void ScopeWarningsAndOmissionsStayVisibleAtBothSizes(int width, int height)
        {
            Meter();
            for (int i = 0; i < 10; i++) Rule(i + 1);
            _read.Many = Candidates(8192, 1);
            ChatLoot(" overlaps Basic");
            TickLoot(2);
            var view = _viewer.View;
            view.Rows[0].Container = "(NPC-SY)CargoContainer-LootContainer";
            var size = new Vector2(width, height);
            var layout = new LootLayout((text, scale) => new Vector2(text.Length * 15, 37) * (scale * height / 1080));
            string Text() => string.Join(" ", layout.Details.Rows.Where(r => r.Visible)
                .Select(r => r.Label + " " + r.Fitted + " " + r.Trailing));
            layout.Prepare(size, default, _tool, Reload, true, view, false);
            Assert.True(layout.ShowStrip && layout.ShowDetails);
            Assert.Contains("Hypothetical", Text());
            Assert.Contains("assumed unclaimed", Text());
            Assert.Contains("8144 markers", Text());
            Assert.Contains("Total (0 hidden) 8192", Text());
            Assert.Contains("Unmatched 0", Text());
            Assert.Contains("Single match 0", Text());
            Assert.Contains("(NPC-SY)CargoContainer-LootContainer", Text());
            Assert.Contains("Overlaps 8192", Text());
            Assert.DoesNotContain("…", Text());
            Assert.Contains("2 rules", Text());
            Assert.Contains("#8", Text());
            Assert.Contains("7 more matches", Text());
            Button(Right);
            Button(Right);
            layout.Prepare(size, default, _tool, Reload, true, view, false);
            Assert.Contains("Single match 0", Text());
            Assert.Contains("Overlaps 8192", Text());
            Assert.DoesNotContain("…", Text());
            view.Paste = false;
            view.Pending = true;
            view.Excluded = 2;
            layout.Prepare(size, default, _tool, Reload, false, view, true);
            Assert.False(layout.ShowStrip);
            Assert.True(layout.ShowDetails);
            Assert.Contains("pending at scan", Text());
            Assert.Contains("excluded", Text());
            Assert.Contains("replication", Text());
        }

        [Theory]
        [InlineData(1920, 1080)]
        [InlineData(3440, 1440)]
        public void AllLootModesShareStripBoundsAndActionHeightWithMeasure(int width, int height)
        {
            Meter();
            var size = new Vector2(width, height);
            Vector2 Measure(string text, float scale) => new Vector2(text.Length * 15, 37) * (scale * height / 1080);
            var baseline = new MeasureLayout(Measure);
            baseline.Prepare(size, default, _client, _tool, true, Reload);
            Assert.True(baseline.ShowStrip);
            var loot = new LootLayout(Measure);
            Button(Reload);
            for (int i = 0; i < 3; i++)
            {
                loot.Prepare(size, default, _tool, Reload, true, null, false);
                Assert.True(loot.ShowStrip);
                Assert.Equal(baseline.Strip.Bounds, loot.Strip.Bounds);
                Assert.Equal(baseline.Strip.Rows[1].Height, loot.Strip.Rows[1].Height);
                Button(Right);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void VisibleSnapshotSurvivesAndEachReturnGetsAFullMinute(bool local)
        {
            Meter(local);
            ChatLoot(" overlaps Basic");
            int sent = 0, received = 0;
            void Tick(int count, bool visible)
            {
                for (int i = 0; i < count; i++)
                {
                    if (!local)
                    {
                        while (sent < _sent.Count) _loot.Receive(9, false, 7, _sent[sent++]);
                        while (received < _answers.Count) _viewer.Receive(_answers[received++], true);
                    }
                    TickLoot();
                    if (visible) _viewer.Displayed(_viewer.View);
                }
            }

            Tick(10, true);
            var view = _viewer.View;
            Assert.NotNull(view);
            Assert.Equal(0, view.Overlaps);
            Tick(7200, true);
            Tick(3599, false);
            Assert.Same(view, _viewer.View);
            _viewer.Displayed(view);
            Tick(3599, false);
            Assert.Same(view, _viewer.View);
            Assert.Equal(1, _loot.Retained);
            Assert.Equal(2, _read.Listed.Count);
            Tick(1, false);
            Assert.Null(_viewer.View);
            Tick(1, false);
            Assert.Equal(0, _loot.Retained);
            Assert.Equal(1, _read.Stops);
            Assert.Empty(_copies);
        }

        [Fact]
        public void LostServerWatchCannotBeKeptByDrawingOrReplayingAnOldResponse()
        {
            Meter(false);
            SendLoot(LootOperation.Preview, "Basic");
            TickLoot(2);
            _viewer.Receive(_answers.Single(), true);
            var view = _viewer.View;
            for (int i = 0; i < 300; i++) { TickLoot(); _viewer.Displayed(view); }
            var pulse = _sent.Last();
            Assert.Equal(55, pulse.Length);
            _loot.Receive(9, false, 7, pulse.Concat(new byte[] { 0 }).ToArray());
            _loot.Receive(9, true, 7, pulse);
            _loot.Receive(8, false, 7, pulse);
            TickLoot();
            Assert.Single(_answers);
            _loot.Receive(9, false, 7, pulse);
            TickLoot();
            Assert.Equal(2, _answers.Count);
            var ack = _answers.Last();
            _viewer.Receive(ack, true);
            _read.Current = false;
            TickLoot();
            Assert.Equal(0, _loot.Retained);
            for (int i = 0; i < 1200; i++)
            {
                _viewer.Displayed(view);
                _viewer.Receive(ack, true);
                TickLoot();
            }
            Assert.Null(_viewer.View);
            _viewer.Receive(ack, true);
            Assert.Null(_viewer.View);
            Assert.Equal(1, _read.Stops);
        }

        [Fact]
        public void DuplicateKeepCannotHoldAnAbandonedServerSlot()
        {
            Meter(false);
            SendLoot(LootOperation.Preview, "Basic");
            TickLoot(2);
            _viewer.Receive(_answers.Single(), true);
            TickLoot(300);
            var older = _sent.Last();
            TickLoot(300);
            var pulse = _sent.Last();
            _loot.Receive(9, false, 7, pulse);
            _loot.Update();
            for (int i = 0; i < 1202; i++)
            {
                _loot.Receive(9, false, 7, (i & 1) == 0 ? pulse : older);
                _loot.Update();
            }
            Assert.Equal(0, _loot.Retained);
            Assert.Equal(3, _answers.Count);
            Assert.True(LootWire.Reply(_answers.Last()).Lost);
            Assert.Equal(1, _read.Stops);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void DemotionDuringKeepRevokesBeforeTheNextUpdate(bool duringCooldown)
        {
            Meter(false);
            SendLoot(LootOperation.Preview, "Basic");
            TickLoot(2);
            _viewer.Receive(_answers.Single(), true);
            TickLoot(300);
            if (duringCooldown)
            {
                TickLoot(255);
                _loot.Receive(9, false, 7, _sent.Last());
                TickLoot(45);
                Assert.Equal(2, _answers.Count);
            }
            _world.Denied = true;
            _loot.Receive(9, false, 7, _sent.Last());
            _world.Denied = false;
            _viewer.Receive(_answers.Last(), true);
            Assert.Null(_viewer.View);
            Assert.Equal(0, _loot.Retained);
        }

        [Fact]
        public void NumericColumnsUseTheSameRightEdgeForBothFilters()
        {
            Meter();
            Rule(2);
            Rule(105);
            _basic.Rules[1].Blocks[0].Subtype = "Small";
            _read.Many = Candidates(1000, 1000);
            ChatLoot(" preview Basic");
            TickLoot(2);
            Vector2 Font(string text, float scale) => new Vector2(text.Sum(ch => ch == '1' ? 8 : 15), 37) * scale;
            var layout = new LootLayout(Font);
            float? nameColumn = null;
            foreach (var mode in new[] { LootOperation.Preview, LootOperation.Overlaps })
            {
                Assert.Equal(mode, _tool.LootMode);
                layout.Prepare(new Vector2(1920, 1080), default, _tool, Reload, true, _viewer.View, false);
                Assert.True(layout.ShowDetails);
                var rows = layout.Details.Rows.Where(r => r.Visible && r.Trailing != null).ToArray();
                Assert.Contains(rows, r => r.Label == "#2" && r.Trailing == "1000");
                Assert.Contains(rows, r => r.Label == "#105" && r.Trailing == "1");
                Assert.Contains(rows, r => r.Label == "Dash" && r.Trailing == "0");
                Assert.Contains(rows, r => r.Label == "Plus" && r.Trailing == "999");
                Assert.Contains(rows, r => r.Label == "Diamond" && r.Trailing == "1");
                Assert.Contains(rows, r => r.Label == "Inventory" && r.Trailing == "1000" &&
                    r.Fitted == (mode == LootOperation.Overlaps ? "Total (999 hidden)" : "Total"));
                nameColumn ??= rows[0].X;
                foreach (var row in rows)
                {
                    Assert.Equal(nameColumn.Value, row.X);
                    Assert.True(row.X + Font(row.Fitted, row.Scale).X < row.TrailingX);
                    Assert.Equal(layout.Details.Bounds.Width - 14, row.TrailingX + Font(row.Trailing, row.Scale).X, 2);
                }
                Button(Right);
            }
        }

        [Fact]
        public void DistinctMarkerShapesFollowMotionAndRespectCameraAndPanels()
        {
            var canvas = new SurfaceCanvas { Projection = p => new Vector3D(p.X, p.Y, 0) };
            var view = new LootPreview();
            var points = new Vector3D[5];
            for (int i = 0; i < 5; i++)
            {
                view.Markers.Add(new LootMarker { Matches = i });
                points[i] = new Vector3D(i * .2 - .4, 0, i == 4 ? 1 : -2);
            }
            var overlay = new LootView();
            void Draw(LootOperation mode)
            {
                canvas.Lines.Clear();
                overlay.Draw(canvas, view, mode, points, new Vector2(1920, 1080), new Vector2(100, 25),
                    Vector3D.Zero, Vector3D.Forward, new RectangleF(1140, 520, 40, 40), default, default);
            }
            Draw(LootOperation.Preview);
            Assert.Equal(7, canvas.Lines.Count);
            Assert.Equal(3, canvas.Lines.Select(l => l.Colour).Distinct().Count());
            Draw(LootOperation.Overlaps);
            Assert.Equal(4, canvas.Lines.Count);
            Assert.Equal(1060, canvas.Lines[0].B.X);
            points[2].X += .1;
            Draw(LootOperation.Overlaps);
            Assert.Equal(1156, canvas.Lines[0].B.X);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, false)]
        [InlineData(false, true)]
        public void RepeatedInputBeforeSimulationDistinguishesConflictsFromHolding(bool together, bool held)
        {
            Meter();
            Button(Reload);
            _tool.Presented(true);
            _tool.Sample(default);
            _tool.Sample(Left);
            if (!together && !held) _tool.Sample(default);
            _tool.Sample(new ToolButtons { Left = together || held, Right = !held, NewRight = !held });
            if (!held)
            {
                _tool.Sample(default);
                _tool.Sample(Left);
            }
            _client.Update();
            TickLoot(2);
            Assert.Equal(held ? 1 : 0, _writes);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void LocalLossRetiresServerPreviewAfterInspectSettles(bool cancel)
        {
            Meter(false);
            var binding = new MarkerBinding();
            _viewer.Bind = _ => binding;
            ChatLoot(" preview Basic");
            _loot.Receive(9, false, 7, _sent.Single());
            TickLoot(20);
            _viewer.Receive(_answers.Single(), true);
            Assert.NotNull(_viewer.Positions());
            ChatLoot(" inspect");
            _loot.Receive(9, false, 7, _sent.Last());
            binding.Changed = true;
            TickLoot(2);
            Assert.Null(_viewer.View);
            Assert.Equal(2, _sent.Count);
            if (cancel) { _viewer.CancelCopy(); TickLoot(); }
            _viewer.Receive(_answers.Last(), true);
            Assert.Equal(cancel ? 0 : 1, _writes);
            Assert.Equal(LootOperation.Clear, LootWire.Read(_sent.Last()).Action);
            _loot.Receive(9, false, 7, _sent.Last());
            Assert.Equal(0, _loot.Retained);
            Assert.Equal(1, binding.Stops);
        }

        [Fact]
        public void ClearCancelsPreviewBetweenSamplingAndDispatch()
        {
            Meter();
            Button(Reload);
            Button(Right);
            _tool.Presented(true);
            _tool.Sample(default);
            _tool.Sample(Left);
            ChatLoot(" clear");
            _client.Update();
            TickLoot(2);
            Assert.Empty(_reads);
            Assert.False(_viewer.Waiting);
        }

        [Fact]
        public void PasteEntryFencesAPendingHandheldInspect()
        {
            Meter();
            Button(Reload);
            Assert.Equal(AuthorTool.Loot, _tool.Active);
            Button(Left);
            TickLoot();
            _tool.PasteEntry();
            TickLoot();
            Assert.Empty(_copies);
            Assert.False(_viewer.Waiting);
        }
    }
}
