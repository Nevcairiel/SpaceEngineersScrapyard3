using System;
using System.Linq;
using Scrapyard.Engine.Settings;
using Scrapyard.UnitTests.Content;
using Xunit;

namespace Scrapyard.UnitTests.Settings
{
    public class WorldSettingsReaderTests
    {
        private const string Start = "<ScrapyardSettings Version='1'>";
        private const string End = "</ScrapyardSettings>";
        private const string Debug = "<Logging><Debug>true</Debug></Logging>";

        private static SettingsResolution Read(string xml) =>
            WorldSettingsReader.Read(xml, FakeContentFiles.Deserialize<SettingsRoot>);

        [Fact]
        public void OnlyMissingFilesAllowFirstUseGeneration()
        {
            var missing = WorldSettingsReader.Read(null, s => throw new Exception());
            Assert.True(missing.CanWrite);
            Assert.True(missing.Missing);
            Assert.Empty(missing.Log.Messages);
            Assert.True(missing.Values.DirectorEnabled);
            Assert.False(missing.Values.Signals.Enabled);
        }

        [Theory]
        [InlineData("", "Empty")]
        [InlineData("\r\n\t ", "Empty")]
        [InlineData("<Other/>", "root")]
        [InlineData("<!DOCTYPE ScrapyardSettings [<!ENTITY x '1'>]>" + Start + End, "DOCTYPE")]
        [InlineData("<!-- <!DOCTYPE -->" + Start + End, "DOCTYPE")]
        public void GuardsRunBeforeDeserializer(string xml, string error)
        {
            int calls = 0;
            var result = WorldSettingsReader.Read(xml, text => { calls++; return new SettingsRoot(); });
            Assert.Equal(0, calls);
            Assert.False(result.CanWrite);
            Assert.False(result.Missing);
            Assert.Contains(error, Assert.Single(result.Log.Messages).Text);
        }

        [Theory]
        [InlineData("<ScrapyardSettings/>")]
        [InlineData("<ScrapyardSettings Version='01'/>")]
        [InlineData("<ScrapyardSettings Version='2'>" + Debug + End)]
        [InlineData("<ScrapyardSettings Version='&#49;'/>")]
        [InlineData("<ScrapyardSettings Version='1' Debug='true'/>")]
        [InlineData("<ScrapyardSettings Version='1' xmlns='x'/>")]
        [InlineData(Start + Debug)]
        [InlineData(Start + Debug + "<Loot><ContainersPerTick>&missing;</ContainersPerTick></Loot>" + End)]
        [InlineData(Start + Debug + End + "extra")]
        [InlineData(Start + Debug + End + Start + End)]
        public void UnreadableReturnsOnlyDefaults(string xml)
        {
            var result = Read(xml);
            Assert.False(result.Missing);
            Assert.False(result.CanWrite);
            Assert.False(result.Values.Debug);
            Assert.Equal(1, result.Log.ErrorCount);
            Assert.All(SettingsCatalogue.All, f => Assert.Equal(SettingSource.BuiltIn, result.SourceOf(f)));
        }

        [Theory]
        [InlineData("<other/>")]
        [InlineData("junk")]
        [InlineData("</more>")]
        [InlineData("<!-- unfinished")]
        public void ScanChecksBeyondTheFirstRoot(string extra)
        {
            var result = WorldSettingsReader.Read(Start + Debug + End + extra, _ => new SettingsRoot());
            Assert.False(result.CanWrite);
            Assert.False(result.Values.Debug);
        }

        [Fact]
        public void CommentsOutsideScalarsCannotSupplyOrHideValues()
        {
            var result = Read("<?xml version='1.0'?>\n<!-- <Other/> -->" + Start +
                "<!-- " + Debug + " --><?example value?>" +
                "<Signals><!-- <VisibleSeconds>0</VisibleSeconds> --><Enabled> true </Enabled></Signals>" +
                End + "<!-- " + Debug + " --><?trailing ok?>");
            Assert.Empty(result.Log.Messages);
            Assert.True(result.Values.Signals.Enabled);
            Assert.False(result.Values.Debug);
        }

        [Theory]
        [InlineData("&#49;")]
        [InlineData("&amp;")]
        [InlineData("1<!-- ignored -->2")]
        [InlineData("<![CDATA[1]]>")]
        [InlineData("<?x instruction?>1")]
        [InlineData("<Nested>1</Nested>")]
        [InlineData("<Nested name='a>b/c'><More/></Nested>")]
        [InlineData("")]
        public void InvalidScalarKeepsSiblingsAndExplainsRemedy(string body)
        {
            var result = Read(Start + "<Loot><ContainersPerTick>" + body + "</ContainersPerTick></Loot>" + Debug + End);
            Assert.True(result.Values.Debug);
            Assert.Equal(25, result.Values.Loot.ContainersPerTick);
            Assert.Equal("Loot.ContainersPerTick", Assert.Single(result.Log.Messages).Kind);
        }

        [Theory]
        [InlineData("<Signals Enabled='true'/>")]
        [InlineData("<Signals xmlns='x'><Enabled>true</Enabled></Signals>")]
        [InlineData("<Signals>bad<Enabled>true</Enabled></Signals>")]
        [InlineData("<Signals><Enabled value='true'/></Signals>")]
        [InlineData("<Signals><Enabled xmlns='x'>true</Enabled></Signals>")]
        [InlineData("<signals><Enabled>true</Enabled></signals>")]
        [InlineData("<Signals><enabled>true</enabled></Signals>")]
        [InlineData("unexpected")]
        [InlineData("<Theme/>")]
        [InlineData("<Structure/>")]
        public void UnknownOrInvalidElementsLeaveOtherGroupsAlone(string body)
        {
            var result = Read(Start + body + Debug + End);
            Assert.True(result.Values.Debug);
            Assert.False(result.Values.Signals.Enabled);
            var issue = Assert.Single(result.Log.Messages);
            if (body == "<Theme/>" || body == "<Structure/>") Assert.Contains("content XML", issue.Text);
        }

        [Fact]
        public void NoDuplicateWinsAndNoAmbiguousEditIsAllowed()
        {
            var result = Read(Start + Debug + Debug + Debug + "<Signals><Enabled>true</Enabled>" +
                "<VisibleSeconds>4</VisibleSeconds><VisibleSeconds>5</VisibleSeconds>" +
                "<IntervalSeconds>8</IntervalSeconds></Signals>" + End);
            Assert.False(result.CanWrite);
            Assert.False(result.Values.Debug);
            Assert.True(result.Values.Signals.Enabled);
            Assert.Equal(15, result.Values.Signals.IntervalSeconds);
            Assert.Equal(3, result.Values.Signals.VisibleSeconds);
            Assert.Equal(2, result.Log.ErrorCount);
            Assert.Equal(1, result.Log.WarningCount);
            Assert.Contains("Duplicate", result.Log.Messages[0].Text);
        }

        [Theory]
        [InlineData("<MinSpawnDistance>12000</MinSpawnDistance>", 0)]
        [InlineData("<MaxSpawnDistance>100</MaxSpawnDistance>", 0)]
        [InlineData("<MinSpawnDistance>bad</MinSpawnDistance><MaxSpawnDistance>3000</MaxSpawnDistance>", 1)]
        [InlineData("<MaxSpawnDistance>3000</MaxSpawnDistance><MinSpawnDistance>4000</MinSpawnDistance>", 0)]
        public void BadSpawnPairRestoresBothDefaultsAndSources(string bounds, int errors)
        {
            var result = Read(Start + "<Director>" + bounds + "<PlayersPerRun>9</PlayersPerRun></Director>" + End);
            Assert.Equal(errors, result.Log.ErrorCount);
            Assert.Equal(1, result.Log.WarningCount);
            Assert.Equal(2500, result.Values.Director.MinSpawnDistance);
            Assert.Equal(10000, result.Values.Director.MaxSpawnDistance);
            Assert.Equal(9, result.Values.Director.PlayersPerRun);
            Assert.Equal("Director.PlayersPerRun", Assert.Single(SettingsCatalogue.All,
                f => result.SourceOf(f) == SettingSource.WorldFile).Key);
            string warning = result.Log.Messages.Last().Text;
            Assert.Contains("2500 and 10000", warning);
            Assert.Contains("Director.MaxSpawnDistance", warning);
            Assert.Contains("Set MinSpawnDistance at or below MaxSpawnDistance or remove both overrides", warning);
        }

        [Fact]
        public void MultilineInputStaysAvailableButDiagnosticsFitOneLine()
        {
            const string text = "  \n 1\r\n2\t3 \n";
            var result = Read(Start + "<Signals><VisibleSeconds>" + text + "</VisibleSeconds></Signals>" + End);
            Assert.Equal(text, result.Input(SettingsCatalogue.Find("Signals.VisibleSeconds")));
            Assert.Equal(1, result.Log.ErrorCount);
            Assert.Equal(1, result.Log.WarningCount);
            Assert.All(result.Log.Messages, m =>
            {
                Assert.Contains(@"'1\r\n2\t3'", m.Text);
                Assert.DoesNotContain("\r", m.Text);
                Assert.DoesNotContain("\n", m.Text);
            });
            Assert.Contains("Set VisibleSeconds at or below IntervalSeconds", result.Log.Messages.Last().Text);
        }

        [Fact]
        public void MalformedDurationResetsItsPartnerButNotTheOtherSettings()
        {
            var result = Read(Start + "<Signals><VisibleSeconds>20</VisibleSeconds>" +
                "<IntervalSeconds value='60'/><VisibleRange>5000</VisibleRange></Signals>" + End);
            Assert.False(result.CanWrite);
            Assert.Equal(1, result.Log.ErrorCount);
            Assert.Equal(1, result.Log.WarningCount);
            Assert.Equal(3, result.Values.Signals.VisibleSeconds);
            Assert.Equal(15, result.Values.Signals.IntervalSeconds);
            Assert.Equal(5000, result.Values.Signals.VisibleRange);
            var duration = SettingsCatalogue.Find("Signals.VisibleSeconds");
            Assert.Equal("20", result.Input(duration));
            Assert.Equal(SettingSource.BuiltIn, result.SourceOf(duration));
        }

        [Fact]
        public void PairsAreValidatedAfterBothValuesAreRead()
        {
            var result = Read(Start + "<Director><MinSpawnDistance>12000</MinSpawnDistance>" +
                "<MaxSpawnDistance>13000</MaxSpawnDistance></Director><Signals>" +
                "<VisibleSeconds>30</VisibleSeconds><IntervalSeconds>30</IntervalSeconds></Signals>" + End);
            Assert.Empty(result.Log.Messages);
            Assert.Equal(12000, result.Values.Director.MinSpawnDistance);
            Assert.Equal(30, result.Values.Signals.VisibleSeconds);
            var invalid = Read(Start + "<Signals><VisibleSeconds>30</VisibleSeconds>" +
                "<IntervalSeconds>20</IntervalSeconds><Enabled>true</Enabled></Signals>" + End);
            Assert.True(invalid.Values.Signals.Enabled);
            Assert.Equal(3, invalid.Values.Signals.VisibleSeconds);
            Assert.Equal(15, invalid.Values.Signals.IntervalSeconds);
            Assert.Equal(1, invalid.Log.WarningCount);
        }

        [Fact]
        public void TuningWarningsUseActualValuesInStableOrder()
        {
            string body = "<Director><AreaRadius>111</AreaRadius><HeadingLifeTicks>950</HeadingLifeTicks>" +
                "<EvaluationIntervalTicks>901</EvaluationIntervalTicks></Director>" +
                "<Signals><DiscoveryRange>9000</DiscoveryRange></Signals><Spawn><StaticBurial>2.6</StaticBurial></Spawn>";
            var result = Read(Start + body + End);
            Assert.Equal(0, result.Log.ErrorCount);
            string[] messages = result.Log.Messages.Select(m => m.Text).ToArray();
            Assert.Equal(4, messages.Length);
            Assert.Contains("111", messages[0]);
            Assert.Contains("10000", messages[0]);
            Assert.Contains("950", messages[1]);
            Assert.Contains("960", messages[1]);
            Assert.Contains("901", messages[1]);
            Assert.Contains("9000", messages[2]);
            Assert.Contains("2.6", messages[3]);
            Assert.Equal(messages, Read(Start + body + End).Log.Messages.Select(m => m.Text));
        }
    }
}
