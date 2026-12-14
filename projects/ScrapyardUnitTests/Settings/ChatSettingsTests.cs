using System;
using System.IO;
using System.Linq;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Settings;
using Xunit;
using static Scrapyard.UnitTests.Settings.SettingsDisk;

namespace Scrapyard.UnitTests.Settings
{
    public class ChatSettingsTests
    {
        private const string Budget = "Spawn.SamplesPerTick";
        private const string Switch = "Director.Enabled";
        private const string Root = "<ScrapyardSettings Version='1'>";
        private const string End = "</ScrapyardSettings>";

        [Theory]
        [InlineData("get Director.Enabled")]
        [InlineData("set Director.Enabled true")]
        [InlineData("reset")]
        [InlineData("reset spawn")]
        [InlineData("reset Director.Enabled false")]
        [InlineData("\"reset\" Director.Enabled")]
        [InlineData("Theme.Farm.Signal")]
        [InlineData("Signals.VisibleRange \"\"")]
        [InlineData("Signals.Enabled true false")]
        [InlineData("Signals 1 1")]
        [InlineData("spawn +1")]
        [InlineData("-1")]
        [InlineData("0")]
        [InlineData("1\0")]
        [InlineData("１")]
        [InlineData("2147483648")]
        public void BadSyntaxGivesOneRemedy(string text)
        {
            Assert.False(AdminCommands.TryParse("/sy settings " + text, out var command, out var error));
            Assert.Null(command);
            Assert.NotEmpty(error);
            Assert.DoesNotContain("\n", error);
        }

        [Fact]
        public void PagesAndDetailsReadOnlyMemory()
        {
            var disk = new SettingsDisk();
            string[] rows = Enumerable.Range(1, 6).SelectMany(page =>
            {
                string[] lines = disk.Run(page == 1 ? "" : page.ToString()).Split('\n');
                Assert.Equal("Settings all " + page + "/6", lines[0]);
                Assert.Equal(page == 6 ? 3 : 7, lines.Length);
                return lines.Skip(1);
            }).ToArray();
            Assert.Equal(SettingsCatalogue.All.Select(f => f.Key), rows.Select(r => r.Split(' ')[0]));
            Assert.StartsWith("Settings Director 4/4\n", disk.Run("dIrecTor 04"));
            Assert.Contains("applies immediately", disk.Run("Director"));
            Assert.Contains("applies immediately", disk.Run(Switch));
            Assert.Contains("1 to 4", disk.Run("Director 5"));
            Assert.Contains("1 to 6", disk.Run("2147483647"));
            Assert.Contains("1 to 1", disk.Run("Signals 2"));
            foreach (var f in SettingsCatalogue.All)
            {
                string detail = disk.Run(f.Key.ToUpperInvariant());
                Assert.Contains(f.Description, detail);
                Assert.Contains(f.Allowed, detail);
                Assert.Contains("default " + f.Default, detail);
                if (!string.IsNullOrEmpty(f.RelatedKey)) Assert.Contains(f.RelatedKey, detail);
            }
            Assert.Empty(disk.Calls);
        }

        [Fact]
        public void EveryKeyHasOneTimingAndExplicitDefaultsRoundTripExactly()
        {
            var disk = new SettingsDisk();
            int delayed = 0, scan = 0, immediate = 0, manual = 0;
            foreach (var f in SettingsCatalogue.All)
            {
                disk.Calls.Clear();
                string reply = disk.Run(f.Key + " " + f.Default);
                if (f.Key == "Logging.Debug" || f.Key == "Signals.Enabled")
                {
                    Assert.Contains("edit XML while stopped", reply);
                    Assert.Contains("edit XML while stopped", disk.Run(f.Key));
                    Assert.Contains("edit XML while stopped", disk.Run("reset " + f.Key));
                    Assert.Empty(disk.Calls);
                    manual++;
                    continue;
                }
                Assert.Equal(SettingSource.WorldFile, disk.Service.File.Resolution.SourceOf(f));
                Assert.Contains("(world)", reply);
                if (f.Key == Switch) { Assert.Contains("active now", reply); immediate++; }
                else if (f.Timing == SettingTiming.NextScan) { Assert.Contains("next scan", reply); scan++; }
                else { Assert.Contains("saved for next world load", reply); delayed++; }
                Assert.Contains("(default)", disk.Run("reset " + f.Key));
                Assert.Equal(SettingsTemplate.Render(), disk.Text);
                Assert.False(disk.Files.ContainsKey(Pending));
            }
            Assert.Equal(new[] { 25, 4, 1, 2 }, new[] { delayed, scan, immediate, manual });
        }

        [Fact]
        public void TwoAdminsShareSavedValuesButNoMutableRuntimeObjects()
        {
            var disk = new SettingsDisk();
            var initial = disk.Service.File.Resolution;
            Assert.NotSame(initial.Values.Director, disk.Service.Active.Director);
            Assert.NotSame(initial.Values.Signals, disk.Service.Active.Signals);
            Assert.NotSame(initial.Values.Loot, disk.Service.Active.Loot);
            Assert.Contains("500 -> 497", disk.Run("spawn.samplespertick \" 497 \""));
            Assert.Contains("497 -> 498", disk.Run(Budget + " 498"));
            Assert.Contains("active 500 (default), pending 498 (world)", disk.Run(Budget));
            Assert.Equal(500, disk.Service.Active.SamplesPerTick);
            Assert.Equal(500, initial.Values.SamplesPerTick);
            Assert.Contains("<SamplesPerTick>497</SamplesPerTick>", System.Text.Encoding.UTF8.GetString(disk.Files[Backup]));
            disk.Load();
            Assert.Equal(498, disk.Service.Active.SamplesPerTick);
            Assert.DoesNotContain("pending", disk.Run(Budget));
        }

        [Fact]
        public void NeitherNestedWritesNorFailuresLeakIntoAnotherCommand()
        {
            var disk = new SettingsDisk();
            string nested = null;
            disk.Before = (op, path) => { if (op == "open" && path == Main) nested = disk.Run(Switch + " false"); };
            disk.Run(Budget + " 497");
            Assert.Contains("busy", nested);
            Assert.True(disk.Director);
            Assert.Equal(1, disk.Service.File.Overrides);
            disk.Before = null;
            Assert.Contains("active now", disk.Run(Switch + " false"));
        }

        [Fact]
        public void TemporaryEvenWhenEqualAndNoOpResetAppliesWithoutWriting()
        {
            var disk = new SettingsDisk();
            disk.Service.NoteTemporarySwitch();
            Assert.Contains("temporary true", disk.Run(Switch));
            disk.Director = false;
            disk.Run(Budget + " 497");
            Assert.Contains("temporary false", disk.Run(Switch));
            disk.Calls.Clear();
            Assert.Contains("already true (default), active now", disk.Run("ReSet " + Switch));
            Assert.True(disk.Director);
            Assert.DoesNotContain("temporary", disk.Run(Switch));
            Assert.Contains("read " + Main, disk.Calls);
            Assert.DoesNotContain(disk.Calls, op => op.StartsWith("open "));
        }

        [Fact]
        public void FailedActivationReportsActualStateAndRetriesOnNoOp()
        {
            var disk = new SettingsDisk { Switch = value => throw new IOException("private") };
            string result = disk.Run(Switch + " false");
            Assert.Contains("switch failed. Active true", result);
            Assert.DoesNotContain("private", result);
            Assert.False(disk.Service.File.Resolution.Values.DirectorEnabled);
            Assert.True(disk.Service.Active.DirectorEnabled);
            disk.Switch = value => disk.Director = value;
            disk.Calls.Clear();
            Assert.Contains("already false (world), active now", disk.Run(Switch + " false"));
            Assert.False(disk.Director);
            Assert.DoesNotContain("open " + Main, disk.Calls);
        }

        [Fact]
        public void MissingDirectorNeverStartsButNextLoadUsesTheVerifiedChoice()
        {
            var disk = new SettingsDisk { Director = null };
            int attempts = 0;
            disk.Switch = value => attempts++;
            Assert.Contains("unavailable this session", disk.Run(Switch));
            foreach (var edit in new[] { Switch + " false", Switch + " false", "reset " + Switch })
            {
                string result = disk.Run(edit);
                Assert.Contains("saved for next world load. Director unavailable this session.", result);
                disk.Load();
                bool reset = edit.StartsWith("reset");
                Assert.Equal(reset, disk.Service.Active.DirectorEnabled);
                Assert.Equal(reset ? 0 : 1, disk.Service.File.Overrides);
            }
            disk.Before = (op, path) => { if (op == "open") throw new IOException(); };
            Assert.DoesNotContain("saved", disk.Run(Switch + " false"));
            Assert.Equal(0, attempts);
        }

        [Theory]
        [InlineData("Director.Enabled True")]
        [InlineData("Spawn.SamplesPerTick -1")]
        [InlineData("Spawn.StaticBurial 1e-50")]
        [InlineData("Signals.VisibleSeconds 16")]
        [InlineData("Signals.IntervalSeconds 2")]
        [InlineData("Director.MinSpawnDistance 99999")]
        public void InvalidProposalsDoNotPoisonALaterEdit(string bad)
        {
            var disk = new SettingsDisk();
            Assert.DoesNotContain("->", disk.Run(bad));
            Assert.Empty(disk.Calls);
            Assert.Contains("500 -> 499", disk.Run(Budget + " 499"));
        }

        [Fact]
        public void PairChecksUseSavedPartnersForBothResetAndWrite()
        {
            var disk = new SettingsDisk();
            disk.Run("Director.MaxSpawnDistance 20000");
            disk.Run("Director.MinSpawnDistance 15000");
            Assert.Contains("conflicts", disk.Run("reset Director.MaxSpawnDistance"));
            Assert.Contains("conflicts", disk.Run("Director.MaxSpawnDistance 14000"));
            disk.Run("Signals.IntervalSeconds 30");
            disk.Run("Signals.VisibleSeconds 20");
            Assert.Contains("conflicts", disk.Run("reset Signals.IntervalSeconds"));
            Assert.Equal(30, disk.Service.Active.Signals.IntervalSeconds);
            Assert.Equal(20, disk.Service.Active.Signals.VisibleSeconds);
        }

        [Theory]
        [InlineData("<Unknown/>")]
        [InlineData("<Spawn><Unknown/></Spawn>")]
        [InlineData("<Spawn/><Spawn/>")]
        [InlineData("stray")]
        [InlineData("<Signals><VisibleRange>1<!--note--></VisibleRange></Signals>")]
        [InlineData("<Signals><VisibleSeconds>18</VisibleSeconds></Signals>")]
        [InlineData("<Spawn><SamplesPerTick>private</SamplesPerTick></Spawn>")]
        [InlineData("<Director><Enabled>true</Enabled><Enabled>true</Enabled></Director>")]
        public void AnyErrorBlocksAllWritesIncludingNoOpsButAllowsQueries(string error)
        {
            var disk = new SettingsDisk(Root + error + End) { Director = null };
            foreach (string edit in new[] { "reset " + Budget, Budget + " 497", "reset " + Switch, Switch + " true" })
                Assert.Contains("while stopped and reload", disk.Run(edit));
            Assert.DoesNotContain("private", disk.Run(Budget));
            if (error.Contains("private")) Assert.Contains("invalid override", disk.Run(Budget));
            Assert.Empty(disk.Calls);
        }

        [Fact]
        public void WarningsAllowEditsAndSurfaceOnRelevantChanges()
        {
            var disk = new SettingsDisk();
            Assert.Contains("stops all director attempts", disk.Run("Director.MaxClustersPerArea 0"));
            Assert.Contains("exceeds one large block", disk.Run("Spawn.StaticBurial 3"));
            Assert.Contains("Discovery is permanent", disk.Run("Signals.DiscoveryRange"));
            disk.Run("Signals.DiscoveryRange 1");
            Assert.Contains("stay discovered", disk.Run("reset Signals.DiscoveryRange"));
            Assert.Contains("exceeds visible range", disk.Run("Signals.VisibleRange 10"));
            Assert.Contains("exceeds visible range", disk.Run("Signals.DiscoveryRange 3000"));
        }
    }
}
