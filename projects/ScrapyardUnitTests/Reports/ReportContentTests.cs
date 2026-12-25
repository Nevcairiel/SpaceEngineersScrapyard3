using System;
using System.IO;
using System.Linq;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Reports;
using Scrapyard.Engine.Settings;
using Scrapyard.UnitTests.Content;
using Scrapyard.UnitTests.Prefabs;
using Scrapyard.UnitTests.Settings;
using Xunit;

namespace Scrapyard.UnitTests.Reports
{
    public class ReportContentTests
    {
        private static ContentRegistry Example(string before, string after, string other = null, string replacement = null)
        {
            var files = new FakeContentFiles();
            var folder = Path.Combine(RepositoryPaths.Root, "projects/ScrapyardUnitTests/Content/SchemaExamples");
            var mod = files.AddMod("Example");
            string Read(string path)
            {
                string xmlText = File.ReadAllText(Path.Combine(folder, path)).Replace(before, after);
                return other == null ? xmlText : xmlText.Replace(other, replacement);
            }
            var xml = Read(ContentFileReader.ManifestPath);
            var more = Read("Scrapyard/More.xml");
            files.AddFile(mod, ContentFileReader.ManifestPath, xml).AddFile(mod, "Scrapyard/More.xml", more);
            return ContentLoader.Load(files, FakeGameData.For(xml, more));
        }

        [Theory]
        [InlineData("0")]
        [InlineData("-90")]
        public void ExplicitFixedYawIsReportedAsAuthored(string yaw)
        {
            var registry = Example("OnGround=\"true\" Yaw=\"0\"><Offset x=\"2\"", $"Yaw=\"{yaw}\"><Offset x=\"2\" y=\"3\"");
            string report = Inspection.Show(registry, CommandField.Theme, "Yard", 1).Text;
            Assert.Contains("OnGround false [default], Yaw " + yaw + " deg [direct]", report);
            Assert.DoesNotContain("Forward ", report);
        }

        [Theory]
        [InlineData("0 180", "Yaw 0 or 180 deg [direct]")]
        [InlineData("-22.5 0  90", "Yaw -22.5, 0 or 90 deg [direct]")]
        [InlineData("90", "Yaw 90 deg [direct]")]
        public void SeveralYawsAreAllReported(string yaws, string expected)
        {
            string Text(string before, string after) => Inspection.Show(Example(before, after), CommandField.Theme, "Yard", null).Text;

            Assert.Contains("OnGround true [direct], " + expected, Text("OnGround=\"true\" Yaw=\"0\"", "OnGround=\"true\" Yaw=\"" + yaws + "\""));
            Assert.Contains(expected, Text("OnGround=\"true\" Yaw=\"0\"><Offset x=\"2\"", "Yaw=\"" + yaws + "\"><Offset x=\"2\" y=\"3\""));
            Assert.Contains("Scatter 6 m, " + expected.Replace(" [direct]", ""),
                Inspection.Show(Example("Distance=\"6\" Yaw=\"45\"", "Distance=\"6\" Yaw=\"" + yaws + "\""), CommandField.Structure, "Station", null).Text);
        }

        [Theory]
        [InlineData(CommandField.Structure, "Station")]
        [InlineData(CommandField.Structure, "Hut")]
        [InlineData(CommandField.Structure, "Bay")]
        [InlineData(CommandField.Structure, "Lorry")]
        [InlineData(CommandField.Structure, "Tower")]
        [InlineData(CommandField.Structure, "Van")]
        [InlineData(CommandField.Pool, "Sheds")]
        [InlineData(CommandField.Theme, "Yard")]
        [InlineData(CommandField.Theme, "Farm")]
        public void InspectionMatchesReviewedReport(CommandField kind, string id)
        {
            var registry = id == "Farm" ? CompleteContent.Load() : CompleteContent.LoadSchemaExamples();
            var actual = Inspection.Show(registry, kind, id, null);
            Assert.Null(actual.Error);
            Assert.DoesNotContain("[path withheld]", actual.Text);
            var path = Path.Combine(RepositoryPaths.Root, "projects/ScrapyardUnitTests/Reports/Expected", id + ".txt");
            string expected = File.Exists(path) ? File.ReadAllText(path).Replace("\r\n", "\n") : null;
            ActualText.Keep(Path.Combine(AppContext.BaseDirectory, id + ".Actual.txt"), actual.Text, expected != actual.Text);
            Assert.Equal(expected, actual.Text);
            int count = kind == CommandField.Theme ? registry.Themes.Values.Single(t => t.Id == id).Slots.Count :
                kind == CommandField.Structure ? registry.Structures.Values.Single(s => s.Id == id).Slots.Count : 0;
            for (int i = kind == CommandField.Theme ? 0 : 1; i <= count; i++)
            {
                string single = Inspection.Show(registry, kind, id, i).Text;
                Assert.Contains(single.Substring(single.IndexOf('\n')).Split(new[] { "\nSources\n" }, StringSplitOptions.None)[0], actual.Text);
            }
            Assert.Null(Inspection.Show(registry, kind, id, count + 1).Text);
        }

        [Theory]
        [InlineData("FaceParent=\"false\"", 0, "FaceParent false")]
        [InlineData("Yaw=\"0\"", 1, "Yaw 0 deg")]
        [InlineData("Direction=\"0\"", 2, "Direction 0 deg")]
        public void EqualPlacementDefaultsStillShowTheirSource(string attribute, int slot, string display)
        {
            var original = CompleteContent.LoadSchemaExamples();
            var omitted = Example(attribute, "");
            foreach (var index in new int?[] { null, slot })
            {
                string Read(ContentRegistry r) => Inspection.Show(r, CommandField.Theme, "Yard", index).Text;
                Assert.Contains(display + " [direct]", Read(original));
                Assert.DoesNotContain(display + " [direct]", Read(omitted));
                Assert.Contains(display + " [default]", Read(omitted));
            }
        }

        [Fact]
        public void ReplacedProfileAndEqualWeightsPreservePresence()
        {
            var registry = Example("Distance=\"5\" FaceParent=\"true\"", "Distance=\"5\" FaceParent=\"false\"");
            foreach (var index in new int?[] { null, 1 })
                Assert.Contains("replaces Scatter 5 m, FaceParent false [direct]", Inspection.Show(registry, CommandField.Structure, "Station", index).Text);
            Assert.Contains("Weight  1 [direct]", Inspection.Show(Example("Weight=\"2\"", "Weight=\"1\""), CommandField.Theme, "Depot", null).Text);
            Assert.Contains("NothingWeight  0 [direct]", Inspection.Show(Example("NothingWeight=\"1\"", "NothingWeight=\"0\""), CommandField.Pool, "Sheds", null).Text);
            Assert.Contains("Weight 1 [direct]", Inspection.Show(Example("Ref=\"Bay\" />", "Ref=\"Bay\" Weight=\"1\" />"), CommandField.Pool, "Sheds", null).Text);
            Assert.Contains("Pool profile  Complete/Building", Inspection.Show(CompleteContent.Load(), CommandField.Structure, "Tower", null).Text);
            Assert.Contains("cleared", Inspection.Show(CompleteContent.Load(), CommandField.Structure, "Fence", null).Text);
        }

        [Theory]
        [InlineData("10000", false)]
        [InlineData("9999-10001", true)]
        [InlineData("100000000000000", true)]
        [InlineData("bad", false)]
        public void ScatterWarningIsAdvisoryAndOnlyForTheDeclaration(string distance, bool warning)
        {
            var registry = Example("Distance=\"5\"", "Distance=\"" + distance + "\"");
            Assert.Equal(warning ? 1 : 0, registry.Log.Messages.Count(m => m.Text.Contains("between footprints")));
            if (distance == "bad") Assert.True(registry.Log.ErrorCount > 0);
            else Assert.Equal(0, registry.Disabled);
            Assert.DoesNotContain(Example("Distance=\"10\"", "Distance=\"10001\"").Log.Messages, m => m.Text.Contains("between footprints"));
        }

        [Fact]
        public void InventoryKeepsModOrderAndErrorsRemainSeparate()
        {
            var files = new FakeContentFiles();
            void Add(string name, string body) => files.AddFile(files.AddMod(name), ContentFileReader.ManifestPath,
                "<ScrapyardManifest Id=\"A\" SchemaVersion=\"1\">" + body + "</ScrapyardManifest>");
            Add("first", "<Structure Prefab=\"S\"/><Structure Prefab=\"Bad\" MaxSlope=\"oops\"/>");
            Add("second", "");
            var loaded = ContentLoader.Load(files, new FakeGameData { AnyPrefab = true });
            string inventory = ContentReports.Inventory(loaded).Text;
            Assert.True(inventory.IndexOf("Mod A", StringComparison.Ordinal) < inventory.IndexOf("Skipped mod  second", StringComparison.Ordinal));
            Assert.Contains("REJECTED  A/Bad", inventory);
            Assert.Contains("A/S", inventory);
            var issues = ContentReports.Errors(loaded.Log, null, null);
            Assert.Contains("MaxSlope = \"oops\"", issues.Text);
            Assert.Null(ContentReports.Errors(new ContentLog(), null, null).Text);
            Assert.Null(Inspection.Show(loaded, CommandField.Structure, "Bad", null).Text);
        }

        [Theory]
        [InlineData("failed at C:\\private\\server")]
        [InlineData("\\\\server\\share")]
        [InlineData("file:///admin")]
        [InlineData("at C:/private/server")]
        [InlineData("from\t/private/file")]
        [InlineData("from \u0001/private/file")]
        [InlineData("myfile\u200B/usr/private")]
        [InlineData("foo\0/private/a")]
        [InlineData("mod\u202e/private/a")]
        [InlineData("mod\u200d/private/a")]
        [InlineData("from\U000e0020/private/server")]
        [InlineData("from\U000e0100/private/server")]
        [InlineData("from\u3164/private/server")]
        [InlineData("from\u115f/private/server")]
        [InlineData("from\uffa0/private/server")]
        [InlineData("from\u180e/usr/private")]
        [InlineData("from\u00ad/usr/private")]
        [InlineData("from\u034f/usr/private")]
        [InlineData("Mod/../file")]
        [InlineData("../sy")]
        [InlineData("C:/sy")]
        [InlineData("//sy")]
        [InlineData("https://server/private")]
        [InlineData("from /private/file")]
        [InlineData("user|/etc/passwd")]
        [InlineData("/sy/private")]
        [InlineData("x ../admin")]
        public void WithholdPaths(string value)
        {
            var errors = new ContentLog();
            errors.Error("m", value, "Theme", "A", value);
            Assert.Equal("[path withheld]", ReportText.Safe(value));
            string report = ContentReports.Errors(errors, null, null).Text;
            Assert.DoesNotContain(value, report);
            Assert.DoesNotContain("private", report);
            Assert.Contains("[path withheld]", report);
            Assert.Equal("Scrapyard/More.xml", ReportText.Safe("Scrapyard/More.xml"));
        }

        [Fact]
        public void RecoveryBlockIsAStartupIssueEvenWithAValidMain()
        {
            var disk = new SettingsDisk();
            disk.Files[SettingsDisk.Pending] = new byte[65537];
            disk.Load();
            Assert.True(disk.Store.Blocked);
            Assert.Equal(0, disk.Service.File.Resolution.Log.ErrorCount);
            Assert.Equal(1, disk.Service.StartupIssues.ErrorCount);
            Assert.Contains("Settings writes blocked", ContentReports.Errors(null, disk.Service.StartupIssues, null).Text);
            Assert.Empty(disk.Calls);
        }

        [Fact]
        public void TinyChanceIsNotAnEqualOverride()
        {
            var loaded = Example("Chance=\"0.7\"", "Chance=\"0.000000001\"", "Chance=\"0.5\"", "Chance=\"0\"");
            string report = Inspection.Show(loaded, CommandField.Structure, "Station", null).Text;
            Assert.Contains("Chance  1E-07%", report);
            Assert.Contains("replaces 0%", report);
        }

        [Fact]
        public void SignalWarningsCarryTheResolvedValueAndSource()
        {
            var loaded = Example("Colour=\"#AB12CD\"", "Enabled=\"whoops\" Colour=\"bad\"");
            string errors = ContentReports.Errors(loaded.Log, null, null).Text;
            Assert.Contains("Using true (BuiltIn)", errors);
            Assert.Contains("Using #FFC341 (BuiltIn)", errors);
            Assert.Equal(0, loaded.Log.ErrorCount);
        }

        [Fact]
        public void RejectedStructureNamesTheBadValueOnceAndExplainsTheConsequence()
        {
            var files = new FakeContentFiles();
            files.AddFile(files.AddMod("Test"), ContentFileReader.ManifestPath,
                "<ScrapyardManifest Id=\"Test\" SchemaVersion=\"1\">" +
                "<Structure Id=\"Caf\u00e9\" Prefab=\"S\" MaxSlope=\"f\u00fcnf\"/></ScrapyardManifest>");
            var loaded = ContentLoader.Load(files, new FakeGameData { AnyPrefab = true });
            var report = ContentReports.Errors(loaded.Log, null, null).Text;
            Assert.StartsWith("Errors\n\n1. Structure Caf\u00e9\n   Mod    Test\n   File   Scrapyard/Manifest.xml\n" +
                "   MaxSlope = \"f\u00fcnf\"\n\n   Scrapyard skipped this structure because MaxSlope is invalid.\n" +
                "   Set MaxSlope to a number from 0 to 90 degrees.\n", report);
            Assert.Equal(1, report.Split(new[] { "f\u00fcnf" }, StringSplitOptions.None).Length - 1);
        }

        [Fact]
        public void EmptyExtensionExplainsTheEffectAndHowToFixIt()
        {
            var files = new FakeContentFiles();
            files.AddFile(files.AddMod("Test"), ContentFileReader.ManifestPath,
                @"<ScrapyardManifest Id=""Test"" SchemaVersion=""1""><Pool Id=""P""><Entry Prefab=""S""/></Pool>
                <Pool Mode=""Extend"" Id=""P""/><Theme Id=""Farm"" Owner=""SCRAP""><Anchor Ref=""P""/></Theme>
                </ScrapyardManifest>");
            var loaded = ContentLoader.Load(files, new FakeGameData { AnyPrefab = true });
            Assert.Equal("Warnings\n\n1. Pool extension for P\n   Mod    Test\n   File   Scrapyard/Manifest.xml\n\n" +
                "   This extension leaves the pool unchanged because it has no <Entry> elements.\n" +
                "   Add an <Entry> inside the <Pool> element or remove the empty extension.\n",
                ContentReports.Errors(loaded.Log, null, null).Text);
        }

        [Theory]
        [InlineData("Scrapyard/Cafe\u0301/More.xml")]
        [InlineData("Scrapyard/Mods!/More.xml")]
        [InlineData("Scrapyard/C++/\ud83d\ude80/More.xml")]
        public void RelativeFileSurvivesAllReportRows(string path)
        {
            var files = new FakeContentFiles();
            var folder = files.AddMod("A");
            files.AddFile(folder, ContentFileReader.ManifestPath,
                @"<ScrapyardManifest Id=""A"" SchemaVersion=""1""><File>" + path + "</File></ScrapyardManifest>");
            files.AddFile(folder, path, @"<ScrapyardContent><Structure Prefab=""S""/>
                <Structure Prefab=""Bad"" MaxSlope=""no""/></ScrapyardContent>");
            var loaded = ContentLoader.Load(files, new FakeGameData { AnyPrefab = true });
            Assert.Contains(path, ContentReports.Inventory(loaded).Text);
            Assert.Contains(path, Inspection.Show(loaded, CommandField.Structure, "S", null).Text);
            Assert.Contains(path, ContentReports.Errors(loaded.Log, null, null).Text);
        }

        private static string ExtensionLine(string slots)
        {
            var files = new FakeContentFiles();
            files.AddFile(files.AddMod("A folder"), ContentFileReader.ManifestPath, @"<ScrapyardManifest Id=""A"" SchemaVersion=""1"">
                <Structure Prefab=""Silo"" /><Theme Id=""Farm"" Owner=""SPRT""><Anchor Ref=""Silo"" /></Theme></ScrapyardManifest>");
            files.AddFile(files.AddMod("B folder"), ContentFileReader.ManifestPath, @"<ScrapyardManifest Id=""B"" SchemaVersion=""1"">
                <Theme Id=""A/Farm"" Mode=""Extend"">" + slots + "</Theme></ScrapyardManifest>");
            var loaded = ContentLoader.Load(files, new FakeGameData { AnyPrefab = true });
            return Assert.Single(ContentReports.Inventory(loaded).Text.Split('\n'), line => line.Contains("Extension  "));
        }

        [Fact]
        public void AThemeExtensionTakenOutForARequiredSlotIsSkipped()
        {
            Assert.Equal("  Extension  A/Farm  Scrapyard/Manifest.xml  skipped",
                ExtensionLine(@"<Slot Ref=""Nope"" Required=""true""><Scatter Distance=""5"" /></Slot><Slot Ref=""A/Silo""><Scatter Distance=""5"" /></Slot>"));
        }

        [Fact]
        public void AThemeExtensionThatLostASlotThatIsNotRequiredIsApplied()
        {
            Assert.Equal("  Extension  A/Farm  Scrapyard/Manifest.xml  applied",
                ExtensionLine(@"<Slot Ref=""Nope""><Scatter Distance=""5"" /></Slot><Slot Ref=""A/Silo""><Scatter Distance=""5"" /></Slot>"));
        }

        [Fact]
        public void RelativeFilesAndEmptyExtensionsSurviveInspection()
        {
            var files = new FakeContentFiles();
            var folder = files.AddMod("A");
            const string file = @"Scrapyard\Hut.xml";
            files.AddFile(folder, ContentFileReader.ManifestPath,
                @"<ScrapyardManifest Id=""A"" SchemaVersion=""1""><File>Scrapyard\Hut.xml</File><File>Scrapyard\Missing.xml</File></ScrapyardManifest>");
            files.AddFile(folder, file,
                @"<ScrapyardContent><Pool Id=""P""><Entry Prefab=""S""/></Pool>
                <Pool Mode=""Extend"" Id=""P""/><Pool Mode=""Extend"" Id=""Q""/></ScrapyardContent>");
            var loaded = ContentLoader.Load(files, new FakeGameData { AnyPrefab = true });
            string inventory = ContentReports.Inventory(loaded).Text;
            Assert.Contains("Extension  A/P  Scrapyard/Hut.xml  applied (empty)", inventory);
            Assert.Contains("Extension  A/Q  Scrapyard/Hut.xml  skipped", inventory);
            Assert.Contains("Scrapyard/Hut.xml", Inspection.Show(loaded, CommandField.Structure, "S", null).Text);
            Assert.Contains("Scrapyard/Missing.xml", ContentReports.Errors(loaded.Log, null, null).Text);
        }

        [Fact]
        public void KeepQualifiedUnicodeAndCommandHintsOnOneLine()
        {
            Assert.Equal("Mod/\u00e9\ud83d\ude80  See /sy errors.",
                ReportText.Safe("Mod/\u00e9\ud83d\ude80\u2028\nSee /sy errors."));
            Assert.Equal("Scrapyard/Files/More.xml", ReportText.Safe("Scrapyard/Files/More.xml"));
            Assert.Equal("Scrapyard/C++/\ud83d\ude80/More.xml", ReportText.File("Scrapyard\\C++\\\ud83d\ude80\\More.xml"));
            Assert.Equal("Scrapyard/Files/More.xml", ReportText.File(@".\Scrapyard\Files\\More.xml"));
        }

        [Theory]
        [InlineData(false, 4, 3)]
        [InlineData(true, 5, 4)]
        public void InventoryCountsResolvedMembersOnTheirOwner(bool addon, int entries, int slots)
        {
            var registry = Planning.ExampleContent.Load(addon);
            var report = ContentReports.Inventory(registry).Text;
            Assert.StartsWith(registry.Summary + "\n", report);
            Assert.Contains("ScrapyardExample/BasicLoot  3 rules, 5 block selectors  Scrapyard/Loot.xml", report);
            Assert.Contains("ScrapyardExample/StripLegacyHelpers  3 rules (2 remove, 1 clear)  Scrapyard/Manifest.xml", report);
            Assert.Contains("ScrapyardExample/SettlerStories  2 datapads  Scrapyard/Stories.xml", report);
            Assert.Contains($"ScrapyardExample/FarmAnchors  {entries} entries  Scrapyard/Structures.xml", report);
            Assert.Contains($"ScrapyardExample/Farm  1 anchor, {slots} slots  Scrapyard/Themes.xml", report);
            Assert.Contains("ScrapyardExample/Dumpsters  1 entry  ", report);
            if (!addon) return;
            Assert.Contains("ScrapyardExampleAddOn/DumpsterLoot  1 rule, 1 block selector", report);
            Assert.Contains("ScrapyardExampleAddOn/Clutter  3 entries", report);
            Assert.Contains("Extension  ScrapyardExample/Farm  Scrapyard/Manifest.xml  applied", report);
            Assert.Contains("  1 entry  ", Assert.Single(report.Split('\n'), line => line.Contains("Generated pool")));
        }

        [Fact]
        public void APoolWithoutAWeightShowsItsSum()
        {
            string Outer(string weight)
            {
                var files = new FakeContentFiles();
                files.AddFile(files.AddMod("A"), ContentFileReader.ManifestPath, @"<ScrapyardManifest Id=""A"" SchemaVersion=""1"">
                    <Pool Id=""Inner"" NothingWeight=""1""><Entry Prefab=""S"" Weight=""0.1""/>
                    <Entry Prefab=""M""><Conditions><Planets Allowed=""Moon""/></Conditions></Entry></Pool>
                    <Pool Id=""Outer""><Entry Ref=""Inner""" + weight + @"/></Pool></ScrapyardManifest>");
                var registry = ContentLoader.Load(files, new FakeGameData { AnyPrefab = true });
                return Inspection.Show(registry, CommandField.Pool, "A/Outer", null).Text;
            }

            Assert.Contains("A/Inner  Weight 2.1 [sum of the pool]", Outer(""));
            Assert.Contains("A/Inner  Weight 1 [direct]", Outer(@" Weight=""1"""));
        }

        [Fact]
        public void RejectedPoolEntryAndRemovedLootRuleDoNotCount()
        {
            var files = new FakeContentFiles();
            var folder = files.AddMod("A");
            const string name = "Scrapyard/Caf\u00e9.xml";
            files.AddFile(folder, ContentFileReader.ManifestPath,
                "<ScrapyardManifest Id=\"A\" SchemaVersion=\"1\"><File>" + name + "</File></ScrapyardManifest>");
            files.AddFile(folder, name, @"<ScrapyardContent>
                <Pool Id=""P""><Entry Prefab=""S""/><Entry Ref=""Missing""/></Pool>
                <LootRules Id=""L""><Rule Container=""Bad"" Count=""1""><Block Type=""CargoContainer""/></Rule></LootRules>
                </ScrapyardContent>");
            var game = new FakeGameData { AnyPrefab = true }.WithEmptyContainer("Bad");
            var r = ContentLoader.Load(files, game);
            var text = ContentReports.Inventory(r).Text;
            Assert.Contains("A/P  1 entry  " + name, text);
            Assert.Contains("Rejected entry  A/P #2", text);
            Assert.Contains("A/L  0 rules, 0 block selectors  " + name, text);
        }

        [Fact]
        public void AllAndFilteredSettingsReflectVerifiedMemory()
        {
            var disk = new SettingsDisk();
            disk.Run("Spawn.SamplesPerTick 497");
            disk.Calls.Clear();
            string all = ContentReports.Settings(disk.Service, null).Text;
            Assert.Contains("Spawn.SamplesPerTick = 500 samples (default, pending 497 from world)", all);
            Assert.Contains("pending 497", all);
            foreach (var field in SettingsCatalogue.All)
            {
                var group = ContentReports.Settings(disk.Service, field.Group).Text;
                var row = Assert.Single(group.Split('\n'), line => line.StartsWith(field.Key + " ", StringComparison.Ordinal));
                Assert.Contains(row, all);
                Assert.StartsWith(disk.Run(field.Key).Split('\n')[0] + ", default ", row);
            }
            Assert.Null(ContentReports.Settings(disk.Service, "bad").Text);
            Assert.Empty(disk.Calls);
        }
    }
}
