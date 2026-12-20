using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Hud;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public class PanelLayoutTests
    {
        private float _size = 10;
        private int _calls;
        private Vector2 Measure(string text, float scale)
        {
            _calls++;
            return new Vector2(text.Length * _size, 20) * scale;
        }

        [Theory]
        [InlineData(1920)]
        [InlineData(3440)]
        public void StackKeepsItsInsetAndCachesLayout(int width)
        {
            var viewport = new Vector2(width, 1080);
            var strip = new PanelLayout(2, 36, Measure);
            var details = new PanelLayout(8, 0, Measure);
            strip.Add(null, Color.White, "Measure", Color.White, 1);
            details.Add("Parent", Color.White, "Long\n<tag>" + new string('a', 60) + " (1)", Color.White, 1, suffix: 4);
            details.Add("Measured", Color.White, "Child", Color.White, 1);
            Assert.True(strip.Prepare(viewport, 16, 500, default));
            float top = strip.Bounds.Bottom + 8;
            Assert.True(details.Prepare(viewport, top, 500, default));
            Assert.Equal(16, strip.Bounds.Y);
            Assert.Equal(width - 16, details.Bounds.Right);
            Assert.Equal(strip.Bounds.X, details.Bounds.X);
            Assert.Equal(top, details.Bounds.Y);
            Assert.Equal(details.Rows[0].X, details.Rows[1].X);
            Assert.StartsWith("Long <tag>", details.Rows[0].Fitted);
            Assert.EndsWith("\u2026 (1)", details.Rows[0].Fitted);
            int before = _calls;
            for (int i = 0; i < 100; i++) Assert.True(details.Prepare(viewport, top, 500, default));
            Assert.Equal(100, _calls - before);
            Assert.Equal(1, details.Revision);
            _size = 12;
            Assert.True(details.Prepare(viewport, top, 500, default));
            Assert.Equal(2, details.Revision);
            details.Invalidate();
            Assert.True(details.Prepare(viewport, top, 500, default));
            Assert.Equal(3, details.Revision);
            Assert.Equal(1, strip.Revision);
        }

        [Theory]
        [InlineData(1, false, false, null, true)]
        [InlineData(2, true, false, null, true)]
        [InlineData(1, true, true, "MyGuiScreenChat", true)]
        [InlineData(2, true, true, null, true)]
        [InlineData(2, false, true, null, false)]
        [InlineData(2, false, false, "MyGuiScreenTerminal", false)]
        [InlineData(1, true, true, "MyGuiScreenTerminal", false)]
        [InlineData(0, true, false, null, false)]
        public void ChatKeepsThePanelsButMenusAndHiddenHudDoNot(int hud, bool chat, bool cursor, string screen, bool visible)
        {
            Assert.Equal(visible, MeasurePanel.Visible(hud, chat, cursor, screen));
        }

        [Fact]
        public void ProtectedEndingPreservesBothHalvesOfAnEmoji()
        {
            var panel = new PanelLayout(1, 0, Measure);
            panel.Add(null, Color.White, "Long name \U0001F600abcd", Color.White, 1, suffix: 5);
            Assert.True(panel.Prepare(new Vector2(1920, 1080), 16, 128, default));
            Assert.Equal("Lon\u2026\U0001F600abcd", panel.Rows[0].Fitted);
        }

        [Fact]
        public void AdjacentWarningsStaySeparateWhenOptionalRowsDisappear()
        {
            var panel = new PanelLayout(4, 0, Measure);
            var viewport = new Vector2(1920, 1080);
            panel.Add("Detail", Color.White, "Optional", Color.White, 1, optional: true);
            panel.Message("First warning", MeterColours.Warning);
            panel.Message("Second line", MeterColours.Warning, continued: true);
            panel.Message("Other warning", MeterColours.Warning);
            foreach (int top in new[] { 16, 750, 16 })
            {
                Assert.True(panel.Prepare(viewport, top, 500, default));
                var rows = panel.Rows;
                Assert.Equal(top == 16, rows[0].Visible);
                Assert.Equal(10 + (rows[0].Visible ? rows[0].Height : 0), rows[1].BarY);
                Assert.Equal(rows[1].BarY + rows[1].BarHeight + 4, rows[3].BarY);
                Assert.Null(rows[2].Bar);
                Assert.Equal(MeterColours.Warning, rows[3].Bar);
                Assert.Equal(rows[3].Height - 4, rows[3].BarHeight);
            }
        }

        [Fact]
        public void RequiredRowsWinAndFailureClearsBounds()
        {
            var panel = new PanelLayout(2, 0, Measure);
            var size = new Vector2(1920, 1080);
            Assert.False(panel.Prepare(size, 16, 500, default));
            panel.Add(null, Color.White, "Optional", Color.White, 1, optional: true);
            panel.Add(null, Color.White, "Required", Color.White, 1, right: true);
            Assert.True(panel.Prepare(size, 16, 500, new RectangleF(1450, 60, 100, 30)));
            Assert.False(panel.Rows[0].Visible);
            Assert.Equal(406, panel.Rows[1].X);
            Assert.False(panel.Prepare(size, 16, 500, new RectangleF(1450, 50, 100, 30)));
            Assert.Equal(default, panel.Bounds);
            Assert.False(panel.Prepare(new Vector2(400, 300), 16, 500, default));
            Assert.True(panel.Prepare(size, 16, 500, default));
            panel.Add(null, Color.White, "Warning", Color.White, 1);
            Assert.True(panel.Prepare(size, 16, 500, default));
            Assert.Equal("Required", panel.Rows[0].Fitted);
            Assert.Equal("Warning", panel.Rows[1].Fitted);
            panel.Add(null, Color.White, "Overflow", Color.White, 1);
            Assert.False(panel.Prepare(size, 16, 500, default));
            Assert.Equal(default, panel.Bounds);
        }

        [Fact]
        public void NewTextInvalidMetricsAndProtectedSuffix()
        {
            var panel = new PanelLayout(2, 0, Measure);
            var size = new Vector2(1920, 1080);
            foreach (var text in new[] { "Cargo", "Tools" })
            {
                panel.Clear();
                panel.Add("Bin", Color.White, text, Color.White, 1);
                Assert.True(panel.Prepare(size, 16, 500, default));
                Assert.Equal(text, panel.Rows[0].Fitted);
            }
            Assert.Equal(2, panel.Revision);
            panel.Clear();
            Assert.Equal(default, panel.Bounds);
            Assert.Null(panel.Rows[0].Fitted);
            Assert.False(panel.Prepare(size, 16, 500, default));
            panel.Add("Bin", Color.White, "Tools", Color.White, 1);
            _size = float.NaN;
            Assert.False(panel.Prepare(size, 16, 500, default));
            Assert.Equal(default, panel.Bounds);
            _size = 10;
            panel.Clear();
            panel.Add(null, Color.White, "A long protected ending", Color.White, 1, suffix: 15);
            Assert.False(panel.Prepare(size, 16, 128, default));
            Assert.Equal(default, panel.Bounds);
        }
    }
}
