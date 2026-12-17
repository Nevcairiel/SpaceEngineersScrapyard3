using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Hud;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public partial class SelectionTests
    {
        private PanelLayout FitMeasurement(int width, int height)
        {
            // Conservative 15 px average advance. The old full Rail Bridge sentence
            // exceeds the 472 px text budget even with the smaller game advances.
            float scale = height / 1080f;
            var panel = new PanelLayout(8, 0,
                (text, font) => new Vector2(text.Length * 15, 37) * (font * scale));
            MeasurePanel.Populate(panel, _client.From, _client.Last);
            Assert.True(panel.Prepare(new Vector2(width, height), 104, (float)System.Math.Ceiling(500 * scale), default));
            return panel;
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
            Assert.Equal(parent ? "From" : "Measured", rows[owner - 1].Label);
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
            var rows = FitMeasurement(1920, 1080).Rows.Where(r => r.Visible).ToList();
            Assert.Contains(rows, r => r.Label == "From");
            Assert.Contains(rows, r => r.Label == "Measured");
            Assert.Equal(2, rows.Count(r => r.Label == (restricted ? "Owner" : "As")));
            Assert.Equal(2, rows.Count(r => r.Fitted == "Controls disagree. Set Up and Forward."));
            Assert.Equal(restricted, rows.Any(r => r.Fitted.Contains("Measure only")));
            Assert.Contains(rows, r => r.Fitted == "Pitch and roll reset. Use Fixed to keep them.");
            Assert.DoesNotContain(rows, r => r.Label == "Ground");
            Assert.Equal(restricted ? 0 : 1, rows.Count(r => r.Label == "Reference"));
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
            Assert.Equal(warn, rows.Any(r => r.Visible && r.Fitted.Contains("Pitch and roll reset")));
        }
    }
}
