using Scrapyard.Engine.Content;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    public class ContentLogTests
    {
        [Fact]
        public void MessageTextHasModFileKindAndId()
        {
            var log = new ContentLog();
            log.Error("Scrapyard", "Scrapyard/Themes.xml", "Theme", "Farm", "no anchor", 12);

            Assert.Equal("ERROR Scrapyard: Scrapyard/Themes.xml(12): Theme 'Farm': no anchor", log.Messages[0].ToString());
        }

        [Fact]
        public void PartsThatAreNotKnownAreLeftOut()
        {
            var log = new ContentLog();
            log.Warning("Scrapyard", "Scrapyard/Themes.xml", null, null, "listed twice");
            log.Warning("Scrapyard", null, "Pool", null, "empty");

            Assert.Equal("WARNING Scrapyard: Scrapyard/Themes.xml: listed twice", log.Messages[0].ToString());
            Assert.Equal("WARNING Scrapyard: Pool: empty", log.Messages[1].ToString());
        }

        [Fact]
        public void ErrorsAndWarningsAreCountedAndKeptInOrder()
        {
            var log = new ContentLog();
            log.Warning("A", null, null, null, "first");
            log.Error("A", null, null, null, "second");
            log.Error("A", null, null, null, "third");

            Assert.Equal(2, log.ErrorCount);
            Assert.Equal(1, log.WarningCount);
            Assert.Equal(new[] { "first", "second", "third" }, new[] { log.Messages[0].Text, log.Messages[1].Text, log.Messages[2].Text });
            Assert.Equal(ContentSeverity.Warning, log.Messages[0].Severity);
        }
    }
}
