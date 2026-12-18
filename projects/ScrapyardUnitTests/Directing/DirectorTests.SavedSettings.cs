using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Settings;
using Scrapyard.UnitTests.Content;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public partial class DirectorTests
    {
        // --- switching the director leaves the saved startup choice alone ------------------------

        [Fact]
        public void TemporaryDirectorSwitchLeavesTheSavedStartupChoiceAndWarningAlone()
        {
            const string xml = "<ScrapyardSettings Version='1'><Director><Enabled>false</Enabled>" +
                "<AreaRadius>111</AreaRadius></Director></ScrapyardSettings>";
            for (int load = 0; load < 2; load++)
            {
                var result = WorldSettingsReader.Read(xml, FakeContentFiles.Deserialize<SettingsRoot>);
                var director = new Director(_content.Registry, _table, _world, _factions, _gameChecks, Spawn,
                    result.Values.Director, _master, _log.Add) { Enabled = result.Values.DirectorEnabled };
                Assert.False(director.Enabled);
                director.Enabled = true;
                Assert.True(director.Enabled);
                Assert.False(result.Values.DirectorEnabled);
                Assert.Contains("AreaRadius", Assert.Single(result.Log.Messages).Text);
                director.Unload();
            }
        }
    }
}
