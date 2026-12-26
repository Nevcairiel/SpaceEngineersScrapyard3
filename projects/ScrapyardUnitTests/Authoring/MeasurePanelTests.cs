using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Hud;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public class MeasurePanelTests : SelectionTestBase
    {
        private static readonly Color Text = new Color(236, 240, 241);
        private static readonly Color Control = new Color(195, 205, 209);
        private static readonly Color Warning = new Color(255, 203, 106);

        [Fact]
        public void MeterBackgroundRulerAndTimerUseMutedSteel()
        {
            Assert.Equal(new Color(34, 41, 45, 232), MeterColours.Background);
            Assert.Equal(new Color(152, 166, 173), MeterColours.Ruler);
            Assert.Equal(new Color(224, 195, 150), MeterColours.Measured);
        }

        [Fact]
        public void WorldLabelsAndChatAlertsKeepTheirBrightPalette()
        {
            Assert.Equal(new Color(100, 243, 255), OverlayColours.Cyan);
            Assert.Equal(new Color(255, 207, 100), OverlayColours.Amber);
            Assert.Equal(new Color(227, 65, 65), OverlayColours.Red);
        }

        [Theory]
        [InlineData(MeasureAction.Auto)]
        [InlineData(MeasureAction.Fixed)]
        [InlineData(MeasureAction.Ground)]
        public void PlacementAndControlsKeepNeutralColours(MeasureAction placement)
        {
            var strip = new PanelLayout(2, 36, null);
            MeasurePanel.Strip(strip, true, true, placement, ToolPending.None);
            Assert.Equal(Text, strip.Rows[0].Accent);
            Assert.Null(strip.Rows[0].Bar);
            Assert.Equal(Text, strip.Rows[0].Colour);
            Assert.Equal(Control, strip.Rows[1].Accent);
            Assert.Null(strip.Rows[1].Bar);
            Assert.Equal(Text, strip.Rows[1].Colour);
        }

        [Fact]
        public void ParentSelectionAndPendingActionsUseTheControlColour()
        {
            var strip = new PanelLayout(2, 36, null);
            MeasurePanel.Strip(strip, false, false, MeasureAction.Auto, ToolPending.None);
            Assert.Equal(Text, strip.Rows[0].Colour);
            Assert.Equal(Control, strip.Rows[1].Accent);
            Assert.Equal(Text, strip.Rows[1].Colour);
            foreach (var pending in new[] { ToolPending.From, ToolPending.Chat, ToolPending.Child })
            {
                MeasurePanel.Strip(strip, true, true, MeasureAction.Auto, pending);
                var row = strip.Rows[1];
                Assert.Null(row.Bar);
                Assert.Equal(Control, row.Accent);
                Assert.Equal(pending == ToolPending.Child ? Text : Control, row.Colour);
            }
            MeasurePanel.Strip(strip, true, false, MeasureAction.Auto, ToolPending.None);
            Assert.Equal(Warning, strip.Rows[1].Accent);
            Assert.Null(strip.Rows[1].Bar);
            MeasurePanel.Populate(strip, null, null, child: true);
            Assert.Equal(Text, strip.Rows[0].Colour);
            MeasurePanel.Populate(strip, null, null, uncertain: true);
            Assert.Equal(Warning, strip.Rows[0].Colour);
            Assert.Equal(Warning, strip.Rows[0].Bar);
        }

        [Fact]
        public void ReferenceAndOverrideFollowTheirRole()
        {
            Pair();
            foreach (var role in new[] { _client.From, _client.Last.Measured })
            {
                role.Reference = role.Hit + 100;
                role.ReferenceName = "Reference grid";
                role.Source = FrameSource.LiveOverride;
                role.Key = "ScrapyardExample/Outpost";
            }
            var rows = FitMeasurement(1920, 1080).Rows.Where(r => r.Visible).ToArray();
            Assert.Equal(new[] { "Parent", "Reference", "As", "Measured", "Reference", "As", "Fixed" },
                rows.Select(r => r.Label));
            for (int i = 0; i < 6; i++)
            {
                Assert.Equal(i < 3 ? new Color(187, 233, 246) : new Color(224, 195, 150), rows[i].Accent);
                if (i == 0 || i == 3) Assert.Equal(rows[i].Accent, rows[i].Bar);
                else Assert.Null(rows[i].Bar);
                Assert.Equal(Text, rows[i].Colour);
            }
            Assert.Null(rows[6].Bar);
            Assert.Equal(Text, rows[6].Accent);
            Assert.Equal(Text, rows[6].Colour);
        }

        [Theory]
        [InlineData(1920, 1080)]
        [InlineData(3440, 1440)]
        public void CombinedGroupAndFrameWarningStaysAmber(int width, int height)
        {
            Pair();
            var role = _client.From;
            role.Source = FrameSource.LiveOverride;
            role.Key = "Example/Frame";
            role.Check = new FrameCheck { Groups = 2, Metres = 0.25 };
            role.Problem = Scrapyard.Engine.Prefabs.FrameProblem.Controls;
            var rows = FitMeasurement(width, height).Rows.Where(r => r.Visible).ToArray();
            var warning = rows.Single(r => r.Fitted.StartsWith("Groups respawn."));
            Assert.Equal(.52f, warning.Scale);
            Assert.Equal(Warning, warning.Colour);
            Assert.Equal(Warning, warning.Bar);
            Assert.Equal(new Color(224, 195, 150), rows.Single(r => r.Label == "Measured").Accent);
        }

        [Theory]
        [InlineData(1920, 1080, true)]
        [InlineData(3440, 1440, false)]
        public void RestrictedPanelKeepsOwnerAndRemedy(int width, int height, bool parent)
        {
            Pair();
            var role = parent ? _client.From : _client.Last.Measured;
            role.Source = FrameSource.PrefabGroup;
            role.Notice = FrameNotice.ProcessedGroup;
            role.Owner = "ScrapyardExample/(NPC-SY) Rail Bridge 1A";
            _client.Last.Outcome = SelectionOutcome.MeasuredOnly;
            var rows = FitMeasurement(width, height).Rows.Where(r => r.Visible).ToArray();
            int owner = System.Array.FindIndex(rows, r => r.Label == "Owner");
            Assert.True(owner > 0);
            Assert.Equal(Warning, rows[owner].Accent);
            Assert.Equal(Warning, rows[owner].Bar);
            Assert.Equal(Text, rows[owner].Colour);
            Assert.Equal(parent ? "Parent" : "Measured", rows[owner - 1].Label);
            Assert.StartsWith("Scrapyard", rows[owner].Fitted);
            Assert.Contains("\u2026", rows[owner].Fitted);
            Assert.EndsWith(" 1A", rows[owner].Fitted);
            Assert.Contains(rows, r => r.Fitted == "Measure only. Split the prefab and remeasure.");
            Assert.Contains(rows, r => r.Label == "Fixed");
            role.Owner = "ScrapyardExample/Outpost";
            Assert.Contains(FitMeasurement(width, height).Rows, r => r.Visible && r.Fitted == role.Owner);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void CrowdedGroundPanelKeepsBothRolesAndWarnings(bool restricted)
        {
            Pair("ground");
            foreach (var role in new[] { _client.From, _client.Last.Measured })
            {
                role.Reference = role.Hit + 100;
                role.ReferenceName = "Reference grid";
                role.Problem = Scrapyard.Engine.Prefabs.FrameProblem.Controls;
                role.Source = restricted ? FrameSource.PrefabGroup : FrameSource.LiveOverride;
                if (restricted)
                {
                    role.Notice = FrameNotice.ProcessedGroup;
                    role.Owner = "ScrapyardExample/(NPC-SY) Rail Bridge " + role.Hit;
                }
                else role.Key = "ScrapyardExample/Outpost";
            }
            if (restricted) _client.Last.Outcome = SelectionOutcome.MeasuredOnly;
            var rows = FitMeasurement(1920, 1080, outlines: BothHidden).Rows.Where(r => r.Visible).ToList();
            foreach (var size in new[] { new Point(1280, 720), new Point(1920, 1080), new Point(3440, 1440) })
                Assert.Equal(restricted ? 13 : 12, FitMeasurement(size.X, size.Y, outlines: BothHidden).Rows.Count(r => r.Visible));
            Assert.Equal(2, rows.Count(r => r.Fitted == Hidden));
            Assert.Contains(rows, r => r.Label == "Parent");
            Assert.Contains(rows, r => r.Label == "Measured");
            Assert.Equal(2, rows.Count(r => r.Label == (restricted ? "Owner" : "As")));
            Assert.Equal(2, rows.Count(r => r.Fitted == "Controls disagree. Set Up and Forward."));
            Assert.Equal(restricted, rows.Any(r => r.Fitted.Contains("Measure only")));
            Assert.Contains(rows, r => r.Fitted == "Pitch and roll reset. Fixed keeps over 1\u00b0.");
            Assert.All(rows.Where(r => r.Label == null), r => Assert.Equal(Warning, r.Colour));
            Assert.All(rows.Where(r => r.Label == null), r => Assert.Equal(Warning, r.Bar));
            Assert.Single(rows, r => r.Label == "Ground");
            Assert.Equal(2, rows.Count(r => r.Label == "Reference"));

            // With less height, each role keeps the state of its outline longer than its reference.
            var panel = FitMeasurement(1920, 1080, outlines: BothHidden);
            int stateOnly = 0, neither = 0, height = 1080;
            for (; panel.Prepare(new Vector2(1920, height), 104, 500, default); height -= 4)
                foreach (var label in new[] { "Parent", "Measured" })
                {
                    int i = System.Array.FindIndex(panel.Rows, r => r.Label == label);
                    Assert.Equal(Hidden, panel.Rows[i + 1].Text);
                    Assert.Equal("Reference", panel.Rows[i + 2].Label);
                    if (panel.Rows[i + 2].Visible) Assert.True(panel.Rows[i + 1].Visible);
                    else if (panel.Rows[i + 1].Visible) stateOnly++;
                    else neither++;
                }
            Assert.True(stateOnly > 0);
            // The panel still shows when there is room for neither.
            Assert.True(neither > 0);
        }

        [Theory]
        [InlineData("fixed", false, false)]
        [InlineData("ground", true, false)]
        [InlineData("ground", false, true)]
        public void PitchAndRollWarningDependsOnActualPlacement(string mode, bool station, bool warn)
        {
            Pair(mode);
            _client.Last.Measured.RequiresGround = station;
            var rows = FitMeasurement(1920, 1080).Rows;
            Assert.Null(rows.Single(r => r.Label == "Ground" || r.Label == "Fixed").Bar);
            Assert.Equal(warn, rows.Any(r => r.Visible && r.Fitted.Contains("Pitch and roll reset")));
        }

        [Theory]
        [InlineData(0, "fixed", null)]
        [InlineData(0.04, "fixed", null)]
        [InlineData(0.44, "fixed", "Levelled. 0.4\u00b0 of tilt left out.")]
        [InlineData(0.99, "fixed", "Levelled. 1.0\u00b0 of tilt left out.")]
        [InlineData(1.01, "fixed", null)]
        [InlineData(0.44, "ground", null)]
        public void TheToolSaysOnThePanelAloneThatItLevelledAPin(double tilt, string placement, string message)
        {
            Equip();
            _world.Target = _world.Parent = SupportTests.Grid(1);
            Parent();
            _world.Target.Grids[0].World = MatrixD.CreateRotationX(tilt * System.Math.PI / 180)
                * MatrixD.CreateTranslation(1, 2, 3);
            var cycle = new ToolButtons { Right = true, NewRight = true, Shift = true };
            Press(cycle);
            if (placement == "ground") Press(cycle);
            Click();
            Assert.Single(_copies);
            Assert.Empty(_lines);
            var rows = FitMeasurement(1920, 1080).Rows.Where(r => r.Visible).ToList();
            Assert.Single(rows, r => r.Label == (placement == "ground" ? "Ground" : "Fixed"));
            var levelled = rows.Where(r => r.Fitted.Contains("Levelled")).ToList();
            Assert.Equal(message, levelled.Select(r => r.Fitted).SingleOrDefault());
            if (message != null) Assert.Equal(Text, levelled[0].Colour);

            // Nothing was copied, so nothing was levelled.
            _client.Last.Outcome = SelectionOutcome.MeasuredOnly;
            Assert.DoesNotContain(FitMeasurement(1920, 1080).Rows, r => r.Visible && r.Fitted.Contains("Levelled"));
        }

        private const string Hidden = "Outline hidden \u00b7 out of range or gone";
        private static readonly Outlines BothHidden = new() { From = OutlineState.Hidden, Child = OutlineState.Hidden };

        [Theory]
        [InlineData(false, false, null)]
        [InlineData(true, false, "Footprint override")]
        [InlineData(false, true, "Moving snapshot")]
        [InlineData(true, true, "Footprint override \u00b7 Moving snapshot")]
        public void SnapshotNotesStandBelowTheirRoleUntilTheOutlineIsHidden(bool footprint, bool moving, string note)
        {
            Pair();
            foreach (var role in new[] { _client.From, _client.Last.Measured })
            {
                var d = role.Drawing;
                var box = d.Box;
                if (footprint) box.Max += Vector3.One;
                role.Drawing = new MeasureDrawing(d.ToPiece, box, d.MeasuredBox, new[] { d.Member(0) });
                role.Moving = moving;
            }
            foreach (var hidden in new[] { false, true, false })
            {
                var rows = FitMeasurement(1920, 1080, outlines: hidden ? BothHidden : default).Rows
                    .Where(r => r.Visible).ToArray();
                foreach (var label in new[] { "Parent", "Measured" })
                {
                    var row = rows[System.Array.FindIndex(rows, r => r.Label == label) + 1];
                    string expected = hidden ? Hidden : note;
                    if (expected == null) Assert.NotNull(row.Label);
                    else
                    {
                        Assert.Equal(expected, row.Fitted);
                        Assert.Equal(Warning, row.Colour);
                        Assert.Equal(Warning, row.Bar);
                    }
                }
            }
        }
    }
}
