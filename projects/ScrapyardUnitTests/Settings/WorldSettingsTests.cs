using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Loot;
using Scrapyard.Engine.Reports;
using Scrapyard.Engine.Settings;
using Scrapyard.Engine.Signals;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.UnitTests.Content;
using Xunit;

namespace Scrapyard.UnitTests.Settings
{
    public class WorldSettingsTests
    {
        private static SettingsResolution Read(string xml) =>
            WorldSettingsReader.Read(xml, FakeContentFiles.Deserialize<SettingsRoot>);

        private static SettingsResolution Load(string contents) =>
            Read("<ScrapyardSettings Version=\"1\">" + contents + "</ScrapyardSettings>");

        private static SettingsResolution One(string key, string value)
        {
            Setting field = SettingsCatalogue.Find(key);
            return Load($"<{field.Group}><{field.Name}>{value}</{field.Name}></{field.Group}>");
        }

        private static string[] Names<T>(string group) =>
            typeof(T).GetFields().Select(f => group + "." + f.Name).ToArray();

        // Another value that every rule allows beside the defaults of the other settings.
        private static string Another(Setting f, object old) =>
            f.Type == SettingType.Boolean ? ((bool)old ? "false" : "true") :
                f.Key == "Director.SpawnChancePerTrigger" ? "0.25" :
                f.Key == "Director.MaxSpawnsInFlight" ? "1" :
                f.Key == "Director.MaxSpawnDistance" ? "8000" : "7";

        [Fact]
        public void EveryPlainFieldIsChangedByOneSetting()
        {
            var before = new WorldSettings();
            var groups = new[] { "Director", "Signals", "Loot" };
            var changed = SettingsCatalogue.All.ToDictionary(f => f.Key,
                f => One(f.Key, Another(f, Member(before, f))).Values);
            foreach (var field in typeof(WorldSettings).GetFields().Where(f => !groups.Contains(f.Name)))
            {
                var by = changed.Where(c => !Equals(field.GetValue(before), field.GetValue(c.Value))).Select(c => c.Key);
                Assert.True(by.Count() == 1, field.Name + " is changed by: " + string.Join(", ", by));
            }
        }

        [Fact]
        public void CatalogueCoversEveryTypedFieldAndConstantOnce()
        {
            var names = Names<DirectorSettings>("Director").Concat(Names<SignalSettings>("Signals"))
                .Concat(Names<LootSettings>("Loot"))
                .Concat(typeof(SpawnSettings).GetFields().Select(f => "Spawn." + f.Name))
                .Concat(typeof(TrackingSettings).GetFields().Select(f => "Tracking." + f.Name));
            var keys = SettingsCatalogue.All.Select(f => f.Key).ToArray();
            Assert.Equal(34, keys.Length);
            Assert.Equal(keys.Length, keys.Distinct().Count());
            // The rest are plain fields under other names: EveryPlainFieldIsChangedByOneSetting.
            Assert.Empty(names.Except(keys));
            Assert.Null(SettingsCatalogue.Find("signals.enabled"));
            Assert.Same(SettingsCatalogue.Find("Signals.Enabled"), SettingsCatalogue.Find("signals.enabled", true));
            Assert.Null(SettingsCatalogue.Find("Theme.Enabled"));
            foreach (var f in SettingsCatalogue.All)
            {
                if (f.RelatedKey != null) Assert.Equal(f.Key, SettingsCatalogue.Find(f.RelatedKey).RelatedKey);
                var timing = f.Type == SettingType.Boolean && f.Key != "Spawn.ClearTrees" ? SettingTiming.Immediate :
                    f.Group == "Signals" ? SettingTiming.NextScan : SettingTiming.WorldLoad;
                Assert.Equal(timing, f.Timing);
            }
        }

        // Read independently of the catalogue's accessors, so a transposed setter cannot hide.
        private static object Member(WorldSettings v, Setting f)
        {
            string name = f.Name;
            object target = v;
            if (f.Key == "Director.Enabled") name = "DirectorEnabled";
            else if (f.Group == "Director") target = v.Director;
            else if (f.Group == "Signals") target = v.Signals;
            else if (f.Group == "Loot") target = v.Loot;
            return target.GetType().GetField(name).GetValue(target);
        }

        [Fact]
        public void AllDefaultsAndIndependentWritesMatchTheConsumer()
        {
            var before = new WorldSettings();
            Assert.True(before.DirectorEnabled);
            Assert.False(before.Debug);
            Assert.True(before.ClearTrees);
            Assert.Equal(ContentValidator.StaticBurial, before.StaticBurial);
            foreach (var t in new[] { typeof(SpawnSettings), typeof(TrackingSettings) })
                foreach (var constant in t.GetFields())
                    Assert.Equal(constant.GetValue(null), typeof(WorldSettings).GetField(constant.Name).GetValue(before));
            foreach (Setting f in SettingsCatalogue.All)
            {
                var old = Member(before, f);
                string value = Another(f, old);
                var result = One(f.Key, value);
                Assert.Equal(0, result.Log.ErrorCount);
                Assert.Equal(SettingSource.WorldFile, result.SourceOf(f));
                Assert.Equal(value, f.Format(result.Values));
                Assert.Equal(Convert.ChangeType(value, old.GetType(), CultureInfo.InvariantCulture), Member(result.Values, f));
                foreach (var other in SettingsCatalogue.All.Where(x => x != f))
                {
                    Assert.Equal(Member(before, other), Member(result.Values, other));
                    Assert.Equal(SettingSource.BuiltIn, result.SourceOf(other));
                }
            }
        }

        [Fact]
        public void TemplateIsDocumentedInertAndEachExampleIsReversible()
        {
            string xml = SettingsTemplate.Render();
            Assert.DoesNotContain("\r", xml);
            Assert.Contains("/sy settings Director.Enabled false\n", xml);
            var doc = XDocument.Parse(xml);
            var empty = Read(xml);
            Assert.True(empty.CanWrite);
            Assert.False(empty.Missing);
            Assert.Empty(empty.Log.Messages);
            Assert.Empty(doc.Root.Elements().Elements());
            var active = xml;
            foreach (Setting f in SettingsCatalogue.All)
            {
                Assert.False(string.IsNullOrWhiteSpace(f.Description));
                Assert.DoesNotContain("--", f.Description);
                Assert.Equal(SettingSource.BuiltIn, empty.SourceOf(f));
                Assert.Null(empty.Input(f));
                var example = SettingsTemplate.Example(f);
                var group = doc.Root.Element(f.Group);
                var comment = Assert.Single(group.Nodes().OfType<XComment>(), x => x.ToString() == example);
                string help = Assert.IsType<XComment>(comment.PreviousNode).Value;
                Assert.Contains(f.Description, help);
                Assert.Contains("Default " + f.Default, help);
                Assert.Contains(f.Allowed, help);
                if (f.Units.Length > 0) Assert.Contains(f.Units, help);
                // The introduction says it for all that count from the next load.
                if (f.Timing == SettingTiming.WorldLoad) Assert.DoesNotContain("A change in chat", help);
                else Assert.Contains("A change in chat counts " + (f.Timing == SettingTiming.Immediate ? "at once" : "within about 2 seconds") + ".", help);
                if (f.RelatedKey != null) Assert.Contains("Can't be ", f.Description);
                if (f.RelatedKey != null) Assert.Contains(SettingsCatalogue.Find(f.RelatedKey).Name, f.Description);
                var element = SettingsTemplate.Active(f, empty.Values);
                string changed = xml.Replace(example, element);
                var result = Read(changed);
                Assert.Empty(result.Log.Messages);
                Assert.Equal(f, Assert.Single(SettingsCatalogue.All, x => result.SourceOf(x) == SettingSource.WorldFile));
                Assert.Equal(f.Default, result.Input(f));
                Assert.Equal(xml, changed.Replace(element, example));
                active = active.Replace(example, element);
            }
            var all = Read(active);
            Assert.Empty(all.Log.Messages);
            Assert.All(SettingsCatalogue.All, f => Assert.Equal(SettingSource.WorldFile, all.SourceOf(f)));
            all.Values.Director.RunIntervalTicks = 99;
            Assert.Equal(60, Read(xml).Values.Director.RunIntervalTicks);
        }

        [Fact]
        public void LiteralExamplesAndActiveElementsUseCanonicalFormatting()
        {
            var field = SettingsCatalogue.Find("Director.SpawnChancePerTrigger");
            var values = new WorldSettings();
            values.Director.SpawnChancePerTrigger = 0.4;
            Assert.Equal("<!-- <SpawnChancePerTrigger>0.6</SpawnChancePerTrigger> -->", SettingsTemplate.Example(field));
            Assert.Equal("<SpawnChancePerTrigger>0.4</SpawnChancePerTrigger>", SettingsTemplate.Active(field, values));
            Assert.Contains("Default 1 cluster. Accepts 1 only.", SettingsTemplate.Render());
        }

        [Theory]
        [InlineData("Director.RetryDelayTicks", "a whole number, 0 or more", "a whole number from 0 to 2147483647")]
        [InlineData("Tracking.EndedClusterMemoryTicks", "a whole number, 0 or more", "a whole number from 0 to 9223372036854775807")]
        [InlineData("Spawn.PieceTimeoutTicks", "a whole number, 1 or more", "a whole number from 1 to 2147483646")]
        [InlineData("Director.MaxSpawnDistance", "a number above 0", "a number above 0 and at most 1000000000")]
        [InlineData("Tracking.OwnSplitFrames", "a whole number from 1 to 60", "a whole number from 1 to 60")]
        [InlineData("Director.SpawnChancePerTrigger", "a number from 0 to 1", "a number from 0 to 1")]
        [InlineData("Logging.Debug", "true or false", "true or false")]
        public void OnlyARefusalNamesATechnicalUpperEnd(string key, string allowed, string limits)
        {
            var field = SettingsCatalogue.Find(key);
            Assert.Equal(allowed, field.Allowed);
            Assert.Equal(limits, field.Limits);
        }

        [Theory]
        [InlineData("Default 3600 ticks (1 minute). ")]
        [InlineData("Default 36000 ticks (10 minutes). ")]
        [InlineData("Default 60 ticks (1 second). ")]
        [InlineData("Default 600 ticks (10 seconds). ")]
        [InlineData("Default 2 frames. ")]
        public void ADefaultInTicksIsAlsoGivenAsATime(string text)
        {
            Assert.Contains(text, SettingsTemplate.Render());
        }

        [Fact]
        public void TimeoutAllowsTheLastValueWithRoomForOneMoreIncrement()
        {
            var result = One("Spawn.PieceTimeoutTicks", "2147483646");
            Assert.Empty(result.Log.Messages);
            Assert.Equal(int.MaxValue - 1, result.Values.PieceTimeoutTicks);
        }

        [Fact]
        public void PhaseExampleAndResetChooseOnlyExplicitValues()
        {
            const string director = "<SpawnChancePerTrigger>0.4</SpawnChancePerTrigger>";
            string xml = "<Director><!-- Chance -->" + director + "</Director>" +
                "<Signals><Enabled>true</Enabled><!-- <VisibleRange>8000</VisibleRange> --></Signals>";
            var result = Load(xml);
            Assert.Empty(result.Log.Messages);
            Assert.Equal(2, SettingsCatalogue.All.Count(f => result.SourceOf(f) == SettingSource.WorldFile));
            Assert.True(result.Values.Signals.Enabled);
            Assert.Equal(0.4, result.Values.Director.SpawnChancePerTrigger);
            var reset = Load(xml.Replace(director, ""));
            Assert.Equal(0.6, reset.Values.Director.SpawnChancePerTrigger);
            Assert.Equal(SettingSource.BuiltIn, reset.SourceOf(SettingsCatalogue.Find("Director.SpawnChancePerTrigger")));
        }

        [Theory]
        [InlineData("Director.RunIntervalTicks", "0")]
        [InlineData("Director.PlayersPerRun", "-1")]
        [InlineData("Director.RetryDelayTicks", "+1")]
        [InlineData("Director.TravelDistanceTrigger", "0")]
        [InlineData("Director.AreaRadius", "1000000001")]
        [InlineData("Director.MinGridClearance", "-0")]
        [InlineData("Director.MinSpawnDistance", "1e309")]
        [InlineData("Director.MaxSpawnDistance", "0")]
        [InlineData("Director.MaxSpawnsInFlight", "2")]
        [InlineData("Director.MaxCandidatesPerJob", "0")]
        [InlineData("Director.CandidatesPerTick", "0")]
        [InlineData("Director.PlansPerJob", "0")]
        [InlineData("Director.SpawnChancePerTrigger", "1.01")]
        [InlineData("Director.SpawnChancePerTrigger", "1e-500")]
        [InlineData("Spawn.BlocksPerTick", "0")]
        [InlineData("Spawn.SamplesPerTick", "0")]
        [InlineData("Spawn.PieceTimeoutTicks", "2147483647")]
        [InlineData("Spawn.StaticBurial", "0")]
        [InlineData("Spawn.StaticBurial", "1e-50")]
        [InlineData("Spawn.StaticBurial", "1e30")]
        [InlineData("Spawn.ClearTrees", "yes")]
        [InlineData("Tracking.EndedClusterMemoryTicks", "9223372036854775808")]
        [InlineData("Tracking.OwnSplitFrames", "0")]
        [InlineData("Tracking.OwnSplitFrames", "61")]
        [InlineData("Loot.ContainersPerTick", "2.0")]
        [InlineData("Signals.Enabled", "True")]
        [InlineData("Signals.DiscoveryRange", "NaN")]
        [InlineData("Signals.DiscoveryRange", "+1")]
        [InlineData("Signals.DiscoveryRange", ".5")]
        [InlineData("Signals.DiscoveryRange", "1.")]
        [InlineData("Signals.DiscoveryRange", "1,000")]
        [InlineData("Signals.DiscoveryRange", "Infinity")]
        [InlineData("Signals.VisibleRange", "0")]
        [InlineData("Signals.VisibleRange", "1e10")]
        [InlineData("Signals.VisibleSeconds", "0")]
        [InlineData("Signals.IntervalSeconds", "2147483648")]
        [InlineData("Logging.Debug", "1")]
        public void InvalidScalarCannotOverride(string key, string input)
        {
            var result = One(key, input);
            var field = SettingsCatalogue.Find(key);
            Assert.Equal(SettingSource.BuiltIn, result.SourceOf(field));
            Assert.Equal(field.Default, field.Format(result.Values));
            var error = Assert.Single(result.Log.Messages, m => m.Severity == ContentSeverity.Error);
            Assert.Equal("ScrapyardSettings.xml", error.File);
            Assert.Equal(key, error.Kind);
            Assert.Contains(input, error.Text);
            Assert.Contains(field.Limits, error.Text);
        }

        [Theory]
        [InlineData("10\n000")]
        [InlineData("10\t000")]
        public void AValueWithALineBreakOrTabKeepsItsReasonInTheErrorsReport(string input)
        {
            var result = One("Director.MaxSpawnDistance", input);
            string report = ContentReports.Errors(null, result.Log, null).Text;
            Assert.DoesNotContain("[path withheld]", report);
            Assert.Contains("Invalid value '10 000'. Use ", report);
            Assert.Contains("Director.MaxSpawnDistance = '10 000'", report);
            Assert.Contains("[path withheld]", ContentReports.Errors(null, One("Director.MaxSpawnDistance", "C:\\x").Log, null).Text);
        }

        [Fact]
        public void PreservesValidZeroMeaningsAndLongDurations()
        {
            var r = Load("<Director><AreaRadius>0</AreaRadius><MaxClustersPerArea>0</MaxClustersPerArea>" +
                "<TravelSeen>0</TravelSeen><MinSpawnDistance>0</MinSpawnDistance><RetryDelayTicks>0</RetryDelayTicks>" +
                "<HeadingLifeTicks>0</HeadingLifeTicks><EvaluationIntervalTicks>0</EvaluationIntervalTicks>" +
                "<SpawnCooldownTicks>0</SpawnCooldownTicks><SpawnChancePerTrigger>0</SpawnChancePerTrigger></Director>" +
                "<Tracking><EndedClusterMemoryTicks>9223372036854775807</EndedClusterMemoryTicks>" +
                "<OwnSplitFrames>60</OwnSplitFrames></Tracking><Loot><ContainersPerTick>000</ContainersPerTick></Loot>" +
                "<Signals><DiscoveryRange>0</DiscoveryRange><VisibleRange>1e+9</VisibleRange>" +
                "<IntervalSeconds>2147483647</IntervalSeconds><VisibleSeconds>2147483647</VisibleSeconds></Signals>");
            Assert.Equal(0, r.Log.ErrorCount);
            Assert.Equal(0, r.Values.Loot.ContainersPerTick);
            Assert.Equal(0, r.Values.Director.SpawnCooldownTicks);
            Assert.Equal(0, r.Values.Director.SpawnChancePerTrigger);
            Assert.Equal(long.MaxValue, r.Values.EndedClusterMemoryTicks);
            Assert.Equal(60, r.Values.OwnSplitFrames);
            Assert.Equal(2, r.Log.WarningCount);
            var display = new SignalDisplay(r.Values.Signals);
            Assert.True(display.Valid);
            Assert.Equal(128849018820L, 60L * display.IntervalSeconds);
        }

        [Fact]
        public void FormattingRoundTripsWithoutUsingThePlayersCulture()
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                var f = SettingsCatalogue.Find("Director.TravelSeen");
                var values = new WorldSettings();
                foreach (var value in new[] { 0.6, 0.000000000000000001, 0.8455124082255701, 999999999.9999999, double.Epsilon })
                {
                    values.Director.TravelSeen = value;
                    var parsed = One(f.Key, f.Format(values));
                    Assert.Empty(parsed.Log.Messages);
                    Assert.Equal(value, parsed.Values.Director.TravelSeen);
                }
                values.StaticBurial = 0.12345678f;
                var burial = SettingsCatalogue.Find("Spawn.StaticBurial");
                Assert.Equal(values.StaticBurial, One(burial.Key, burial.Format(values)).Values.StaticBurial);
                Assert.Equal(0.5, One("Director.SpawnChancePerTrigger", " 005E-1 ").Values.Director.SpawnChancePerTrigger);
                Assert.Contains("0.6", SettingsTemplate.Render());
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        // Most of these parameters are optional, and defaults or null would compile too.
        // The owner's value would then do nothing. This reads the names in each call, not
        // their order, as the session cannot run here.
        [Theory]
        [InlineData("ContentLoader.Load(", "World.StaticBurial")]
        [InlineData("new ClusterTracker(", "World.EndedClusterMemoryTicks", "World.OwnSplitFrames")]
        [InlineData("new LootQueue(", "World.Loot", "World.OwnSplitFrames")]
        [InlineData("new SpawnRunner(", "World")]
        [InlineData("new CommandServer(", "SettingsService")]
        public void TheSessionPassesTheSettingsOn(string call, params string[] settings)
        {
            var file = Path.Combine(RepositoryPaths.EngineSource, "..", "Game", "ScrapyardSession.cs");
            var made = Assert.Single(Regex.Matches(File.ReadAllText(file), Regex.Escape(call) + "[^;]*;").Cast<Match>());
            Assert.All(settings, setting => Assert.Matches(@"[ (]" + Regex.Escape(setting) + @"[,)]", made.Value));
        }
    }
}
