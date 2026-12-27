using Scrapyard.Engine.Authoring;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Settings;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Commands
{
    public class CommandCatalogueTests
    {
        private static readonly CommandCatalogue Catalogue = CommandCatalogue.Default;

        private static AdminCommand Parse(string text, CommandCatalogue catalogue = null)
        {
            AdminCommand result;
            string error;
            Assert.True(AdminCommands.TryParse(catalogue ?? Catalogue, text, out result, out error), text + " " + error);
            Assert.Null(error);
            return result;
        }

        private static void Reject(string text, CommandCatalogue catalogue = null)
        {
            AdminCommand result;
            string error;
            Assert.False(AdminCommands.TryParse(catalogue ?? Catalogue, text, out result, out error), text);
            Assert.Null(result);
            Assert.False(string.IsNullOrEmpty(error));
        }

        [Fact]
        public void ReferenceCoversEveryKindAndField()
        {
            Assert.Empty(Catalogue.Problems());
            Assert.Equal(Enum.GetValues(typeof(CommandKind)).Cast<CommandKind>(), Catalogue.All.Select(d => d.Kind).OrderBy(k => k));
            Assert.Equal("spawn, theme, structure, clusters, repeat, director, settings, diagnostics, content, errors, show, debug, measure, tool, ground, loot or help", Catalogue.Names());
            Assert.Equal(CommandKind.Help, Catalogue.Find(null).Kind);
            Assert.Equal("Commands (/sy [help])", Catalogue.HelpTopic);
            Assert.Null(Catalogue.Find(""));
            var fields = new HashSet<CommandField>();
            foreach (var command in Catalogue.All)
            {
                Assert.Same(command, Catalogue.Find(command.Name.ToUpperInvariant()));
                Assert.Equal("Server admin", command.Permission);
                Assert.False(string.IsNullOrWhiteSpace(command.Purpose));
                Assert.False(string.IsNullOrWhiteSpace(command.Effect));
                Assert.NotEmpty(command.Examples);
                Assert.All(command.Examples, example => Assert.Equal(command.Kind, Parse(example).Kind));
                if (!command.Bare)
                    foreach (var form in command.Forms)
                        Assert.Single(Catalogue.HelpLines(), line => line.StartsWith(command.Syntax(form), StringComparison.Ordinal));
                foreach (var group in command.Forms.SelectMany(f => f.Groups))
                {
                    Assert.False(string.IsNullOrWhiteSpace(group.Name));
                    Assert.NotEmpty(group.Choices);
                    if (group.Optional)
                        Assert.False(string.IsNullOrWhiteSpace(group.Default));
                    foreach (var argument in group.Choices)
                    {
                        fields.Add(argument.Field);
                        Assert.False(string.IsNullOrWhiteSpace(argument.Description));
                        Assert.NotEmpty(argument.ValueTypes);
                        Assert.Equal(argument.ValueTypes.Contains(CommandValue.Flag), argument.Placeholder == null);
                        if (argument.Keyword != null)
                            Assert.Equal(argument.Field, command.Option(argument.Keyword.ToUpperInvariant()));
                    }
                }
            }
            Assert.Equal(Enum.GetValues(typeof(CommandField)).Cast<CommandField>().Where(f => f != CommandField.None),
                fields.OrderBy(f => f));
        }

        [Fact]
        public void ReferenceDescribesSharedRulesAndDefaults()
        {
            var theme = Catalogue.Find("theme").Forms.Single().Groups.ToArray();
            Assert.Equal(theme, Catalogue.Find("structure").Forms.Single().Groups.ToArray());
            Assert.False(theme[0].Optional);
            Assert.Equal("the choices are new each time", theme[1].Default);
            Assert.Equal("ahead of you, the same as here", theme[2].Default);
            var repeat = Catalogue.Find("repeat").Forms.Single().Groups.Last();
            Assert.Equal("the place of the old cluster, even if that is still there", repeat.Default);
            Assert.Equal(theme[2].Choices.ToArray(), repeat.Choices.ToArray());
            Assert.Equal("m", repeat.Choices.Last().Units);
            var range = Catalogue.Find("clusters").Forms.Single().Groups.Single();
            Assert.Equal(ClusterList.DefaultWithin.ToString(CultureInfo.InvariantCulture) + " m", range.Default);
            Assert.Equal("m", range.Choices.Single().Units);
            var director = Catalogue.Find("director");
            Assert.Equal("it shows the status", director.Forms.Single().Groups.Single().Default);
            Assert.Contains("saved setting Director.Enabled doesn't change", director.Effect);
            Assert.All(director.Forms.Single().Groups.Single().Choices, option => Assert.Contains("until the next restart", option.Description));
            Assert.Contains("a space after /sy", CommandCatalogue.LexicalRules);
            Assert.Contains("Upper and lower case don't matter in the words of a command", CommandCatalogue.LexicalRules);
            Assert.Contains("exponent", CommandCatalogue.Coordinates);
            Assert.Contains("can't have an exponent", CommandCatalogue.Gps);
        }

        // Every published example has an independent expected result, including omitted values.
        [Fact]
        public void ExamplesParseExactlyWithoutExecuting()
        {
            var site = new Vector3D(1, 2, 3);
            var expected = new Dictionary<string, AdminCommand>
            {
                { "/sy diag", new AdminCommand { Kind = CommandKind.Diagnostics } },
                { "/sy diagnostics", new AdminCommand { Kind = CommandKind.Diagnostics } },
                { "/sy content", new AdminCommand { Kind = CommandKind.Content } },
                { "/sy errors", new AdminCommand { Kind = CommandKind.Errors } },
                { "/sy show theme Farm", new AdminCommand { Kind = CommandKind.Show, Inspect = CommandField.Theme, Id = "Farm" } },
                { "/sy show slot theme Farm 1", new AdminCommand { Kind = CommandKind.Show, Inspect = CommandField.Theme, Id = "Farm", Slot = 1 } },
                { "/sy show slot theme Farm anchor", new AdminCommand { Kind = CommandKind.Show, Inspect = CommandField.Theme, Id = "Farm", Slot = 0 } },
                { "/sy show structure Shed", new AdminCommand { Kind = CommandKind.Show, Inspect = CommandField.Structure, Id = "Shed" } },
                { "/sy show slot structure Shed 1", new AdminCommand { Kind = CommandKind.Show, Inspect = CommandField.Structure, Id = "Shed", Slot = 1 } },
                { "/sy show pool Clutter", new AdminCommand { Kind = CommandKind.Show, Inspect = CommandField.Pool, Id = "Clutter" } },
                { "/sy measure parent", new AdminCommand { Kind = CommandKind.Measure, Measure = MeasureAction.From } },
                { "/sy measure fixed as A/B", new AdminCommand { Kind = CommandKind.Measure, Measure = MeasureAction.Fixed, Id = "A/B" } },
                { "/sy measure ground", new AdminCommand { Kind = CommandKind.Measure, Measure = MeasureAction.Ground } },
                { "/sy measure", new AdminCommand { Kind = CommandKind.Measure, Measure = MeasureAction.Auto } },
                { "/sy loot inspect", new AdminCommand { Kind = CommandKind.Loot, Loot = LootOperation.Inspect } },
                { "/sy loot preview A/B", new AdminCommand { Kind = CommandKind.Loot, Loot = LootOperation.Preview, Id = "A/B" } },
                { "/sy loot overlaps", new AdminCommand { Kind = CommandKind.Loot, Loot = LootOperation.Overlaps } },
                { "/sy loot clear", new AdminCommand { Kind = CommandKind.Loot, Loot = LootOperation.Clear } },
                { "/sy ground", new AdminCommand { Kind = CommandKind.Ground } },
                { "/sy ground -1.75", new AdminCommand { Kind = CommandKind.Ground, Offset = -1.75f } },
                { "/sy ground copy", new AdminCommand { Kind = CommandKind.Ground, Ground = GroundAction.Copy } },
                { "/sy ground clear", new AdminCommand { Kind = CommandKind.Ground, Ground = GroundAction.Clear } },
                { "/sy tool", new AdminCommand { Kind = CommandKind.Tool } },
                { "/sy measure clear", new AdminCommand { Kind = CommandKind.Measure, Measure = MeasureAction.Clear } },
                { "/sy debug on", new AdminCommand { Kind = CommandKind.Debug, Setting = SettingsCatalogue.Find("Logging.Debug"), SettingValue = "true" } },
                { "/sy debug off", new AdminCommand { Kind = CommandKind.Debug, Setting = SettingsCatalogue.Find("Logging.Debug"), SettingValue = "false" } },
                { "/sy settings", new AdminCommand { Kind = CommandKind.Settings } },
                { "/sy settings Director", new AdminCommand { Kind = CommandKind.Settings, SettingsGroup = "Director" } },
                { "/sy settings Director.Enabled", new AdminCommand { Kind = CommandKind.Settings, Setting = SettingsCatalogue.Find("Director.Enabled") } },
                { "/sy settings reset Director.Enabled", new AdminCommand { Kind = CommandKind.Settings, Setting = SettingsCatalogue.Find("Director.Enabled"), Reset = true } },
                { "/sy settings Spawn.SamplesPerTick 497", new AdminCommand { Kind = CommandKind.Settings, Setting = SettingsCatalogue.Find("Spawn.SamplesPerTick"), SettingValue = "497" } },
                { "/sy", new AdminCommand { Kind = CommandKind.Help } },
                { "/sy help", new AdminCommand { Kind = CommandKind.Help } },
                { "/sy theme Farm", new AdminCommand { Kind = CommandKind.Theme, Id = "Farm" } },
                { "/sy theme ScrapyardExample/Farm seed +110 here", new AdminCommand { Kind = CommandKind.Theme, Id = "ScrapyardExample/Farm", Here = true, Seed = 110 } },
                { "/sy theme Farm at 1.5 -2 3e3 seed -7", new AdminCommand { Kind = CommandKind.Theme, Id = "Farm", Seed = -7, At = new Vector3D(1.5, -2, 3000) } },
                { "/sy theme Farm at GPS:My Base:1:2:3:", new AdminCommand { Kind = CommandKind.Theme, Id = "Farm", At = site } },
                { "/sy structure \"(NPC-SY) Hangar #01\"", new AdminCommand { Kind = CommandKind.Structure, Id = "(NPC-SY) Hangar #01" } },
                { "/sy structure Shed here seed 5", new AdminCommand { Kind = CommandKind.Structure, Id = "Shed", Here = true, Seed = 5 } },
                { "/sy structure Shed at 1 2 3", new AdminCommand { Kind = CommandKind.Structure, Id = "Shed", At = site } },
                { "/sy structure Shed seed 0 at GPS:Site:1:2:3:", new AdminCommand { Kind = CommandKind.Structure, Id = "Shed", Seed = 0, At = site } },
                { "/sy repeat 7", new AdminCommand { Kind = CommandKind.Repeat, Cluster = 7 } },
                { "/sy repeat 7 here", new AdminCommand { Kind = CommandKind.Repeat, Cluster = 7, Here = true } },
                { "/sy repeat 7 at 1 2 3", new AdminCommand { Kind = CommandKind.Repeat, Cluster = 7, At = site } },
                { "/sy repeat 7 at GPS:Site:1:2:3:", new AdminCommand { Kind = CommandKind.Repeat, Cluster = 7, At = site } },
                { "/sy clusters", new AdminCommand { Kind = CommandKind.Clusters } },
                { "/sy clusters within 2500.5", new AdminCommand { Kind = CommandKind.Clusters, Within = 2500.5 } },
                { "/sy director", new AdminCommand { Kind = CommandKind.Director } },
                { "/sy spawn", new AdminCommand { Kind = CommandKind.Spawn } },
                { "/sy director on", new AdminCommand { Kind = CommandKind.Director, Switch = true } },
                { "/sy director off", new AdminCommand { Kind = CommandKind.Director, Switch = false } },
            };
            foreach (string input in Catalogue.All.SelectMany(d => d.Examples))
            {
                CheckParsed(input, expected[input]);
                expected.Remove(input);
            }
            Assert.Empty(expected);
        }

        private static void CheckParsed(string input, AdminCommand wanted)
        {
            var actual = Parse(input);
            Assert.Equal(wanted.Kind, actual.Kind);
            Assert.Equal(wanted.Id, actual.Id);
            Assert.Equal(wanted.At, actual.At);
            Assert.Equal(wanted.Here, actual.Here);
            Assert.Equal(wanted.Seed, actual.Seed);
            Assert.Equal(wanted.Cluster, actual.Cluster);
            Assert.Equal(wanted.Within, actual.Within);
            Assert.Equal(wanted.Switch, actual.Switch);
            Assert.Same(wanted.Setting, actual.Setting);
            Assert.Equal(wanted.Inspect, actual.Inspect);
            Assert.Equal(wanted.Measure, actual.Measure);
            Assert.Equal(wanted.Loot, actual.Loot);
            Assert.Equal(wanted.Ground, actual.Ground);
            Assert.Equal(wanted.Offset, actual.Offset);
            Assert.Equal(wanted.Slot, actual.Slot);
            Assert.Equal(wanted.Kind == CommandKind.Show || wanted.Kind == CommandKind.Content || wanted.Kind == CommandKind.Errors ||
                wanted.Kind == CommandKind.Measure && wanted.Measure != MeasureAction.From && wanted.Measure != MeasureAction.Clear ||
                wanted.Kind == CommandKind.Loot && wanted.Loot == LootOperation.Inspect ||
                wanted.Kind == CommandKind.Ground && wanted.Ground == GroundAction.Copy || wanted.Kind == CommandKind.Diagnostics || wanted.Kind == CommandKind.Settings && wanted.Setting == null, actual.Copy);
            Assert.Equal(wanted.SettingsGroup, actual.SettingsGroup);
            Assert.Equal(wanted.SettingValue, actual.SettingValue);
            Assert.Equal(wanted.Reset, actual.Reset);
        }

        private static IEnumerable<string> Alternatives(CommandGroup group)
        {
            if (group.Optional)
                yield return "";
            foreach (var option in group.Choices)
            foreach (var type in option.ValueTypes)
            {
                string word = option.Keyword == null ? "" : " " + option.Keyword;
                switch (type)
                {
                    case CommandValue.SettingsGroup: yield return word + " Director"; break;
                    case CommandValue.SlotNumber: yield return word + " 1"; break;
                    case CommandValue.SettingKey: yield return word + " Director.Enabled"; break;
                    case CommandValue.SettingValue: yield return word + " false"; break;
                    case CommandValue.Int32: yield return word + " -1"; break;
                    case CommandValue.Flag: yield return word; break;
                    case CommandValue.Int64: yield return word + " 7"; break;
                    case CommandValue.ContentId: yield return word + " A/B"; break;
                    case CommandValue.Double: yield return word + " 0.5"; break;
                    case CommandValue.Coordinates: yield return word + " 1 2 3"; break;
                    case CommandValue.Gps: yield return word + " GPS:My Base:4:5:6:"; break;
                    default: throw new InvalidOperationException(type.ToString());
                }
            }
        }

        // Existing commands have at most two unordered options, after any positional argument.
        private static IEnumerable<string> Expand(CommandDefinition command)
        {
            if (command.Bare)
                yield return CommandCatalogue.Prefix;
            foreach (var form in command.Forms)
            foreach (var input in Expand(command, form))
                yield return input;
        }

        private static IEnumerable<string> Expand(CommandDefinition command, CommandForm form)
        {
            var order = form.Groups.ToArray();
            var sequences = new List<CommandGroup[]> { order };
            if (command.AnyOptionOrder)
            {
                Assert.Equal(2, order.Count(g => g.Optional));
                sequences.Add(order.Where(g => !g.Optional).Concat(order.Where(g => g.Optional).Reverse()).ToArray());
            }
            foreach (var sequence in sequences)
            {
                IEnumerable<string> inputs = new[] { command.Name, command.Alias }.Where(name => name != null)
                    .Select(name => CommandCatalogue.Prefix + " " + name);
                foreach (var group in sequence)
                    inputs = inputs.SelectMany(start => Alternatives(group), (start, suffix) => start + suffix);
                foreach (var input in inputs)
                    yield return input;
            }
        }

        [Fact]
        public void EveryDeclaredFormMatchesTheSupportedSyntaxInBothDirections()
        {
            var expected = new Dictionary<string, AdminCommand>
            {
                { "/sy diag", new AdminCommand { Kind = CommandKind.Diagnostics } },
                { "/sy diagnostics", new AdminCommand { Kind = CommandKind.Diagnostics } },
                { "/sy content", new AdminCommand { Kind = CommandKind.Content } },
                { "/sy errors", new AdminCommand { Kind = CommandKind.Errors } },
                { "/sy show theme A/B", new AdminCommand { Kind = CommandKind.Show, Inspect = CommandField.Theme, Id = "A/B" } },
                { "/sy show slot theme A/B 1", new AdminCommand { Kind = CommandKind.Show, Inspect = CommandField.Theme, Id = "A/B", Slot = 1 } },
                { "/sy show slot theme A/B anchor", new AdminCommand { Kind = CommandKind.Show, Inspect = CommandField.Theme, Id = "A/B", Slot = 0 } },
                { "/sy show structure A/B", new AdminCommand { Kind = CommandKind.Show, Inspect = CommandField.Structure, Id = "A/B" } },
                { "/sy show slot structure A/B 1", new AdminCommand { Kind = CommandKind.Show, Inspect = CommandField.Structure, Id = "A/B", Slot = 1 } },
                { "/sy show pool A/B", new AdminCommand { Kind = CommandKind.Show, Inspect = CommandField.Pool, Id = "A/B" } },
                { "/sy measure parent", new AdminCommand { Kind = CommandKind.Measure, Measure = MeasureAction.From } },
                { "/sy measure parent as A/B", new AdminCommand { Kind = CommandKind.Measure, Measure = MeasureAction.From, Id = "A/B" } },
                { "/sy measure fixed", new AdminCommand { Kind = CommandKind.Measure, Measure = MeasureAction.Fixed } },
                { "/sy measure fixed as A/B", new AdminCommand { Kind = CommandKind.Measure, Measure = MeasureAction.Fixed, Id = "A/B" } },
                { "/sy measure ground", new AdminCommand { Kind = CommandKind.Measure, Measure = MeasureAction.Ground } },
                { "/sy measure ground as A/B", new AdminCommand { Kind = CommandKind.Measure, Measure = MeasureAction.Ground, Id = "A/B" } },
                { "/sy measure", new AdminCommand { Kind = CommandKind.Measure, Measure = MeasureAction.Auto } },
                { "/sy measure as A/B", new AdminCommand { Kind = CommandKind.Measure, Measure = MeasureAction.Auto, Id = "A/B" } },
                { "/sy loot inspect", new AdminCommand { Kind = CommandKind.Loot, Loot = LootOperation.Inspect } },
                { "/sy loot preview", new AdminCommand { Kind = CommandKind.Loot, Loot = LootOperation.Preview } },
                { "/sy loot preview A/B", new AdminCommand { Kind = CommandKind.Loot, Loot = LootOperation.Preview, Id = "A/B" } },
                { "/sy loot overlaps", new AdminCommand { Kind = CommandKind.Loot, Loot = LootOperation.Overlaps } },
                { "/sy loot overlaps A/B", new AdminCommand { Kind = CommandKind.Loot, Loot = LootOperation.Overlaps, Id = "A/B" } },
                { "/sy loot clear", new AdminCommand { Kind = CommandKind.Loot, Loot = LootOperation.Clear } },
                { "/sy ground", new AdminCommand { Kind = CommandKind.Ground } },
                { "/sy ground 0.5", new AdminCommand { Kind = CommandKind.Ground, Offset = 0.5f } },
                { "/sy ground copy", new AdminCommand { Kind = CommandKind.Ground, Ground = GroundAction.Copy } },
                { "/sy ground clear", new AdminCommand { Kind = CommandKind.Ground, Ground = GroundAction.Clear } },
                { "/sy tool", new AdminCommand { Kind = CommandKind.Tool } },
                { "/sy measure clear", new AdminCommand { Kind = CommandKind.Measure, Measure = MeasureAction.Clear } },
                { "/sy debug on", new AdminCommand { Kind = CommandKind.Debug, Setting = SettingsCatalogue.Find("Logging.Debug"), SettingValue = "true" } },
                { "/sy debug off", new AdminCommand { Kind = CommandKind.Debug, Setting = SettingsCatalogue.Find("Logging.Debug"), SettingValue = "false" } },
                { "/sy settings", new AdminCommand { Kind = CommandKind.Settings } },
                { "/sy settings Director", new AdminCommand { Kind = CommandKind.Settings, SettingsGroup = "Director" } },
                { "/sy settings Director.Enabled", new AdminCommand { Kind = CommandKind.Settings, Setting = SettingsCatalogue.Find("Director.Enabled") } },
                { "/sy settings reset Director.Enabled", new AdminCommand { Kind = CommandKind.Settings, Setting = SettingsCatalogue.Find("Director.Enabled"), Reset = true } },
                { "/sy settings Director.Enabled false", new AdminCommand { Kind = CommandKind.Settings, Setting = SettingsCatalogue.Find("Director.Enabled"), SettingValue = "false" } },
                { "/sy", new AdminCommand { Kind = CommandKind.Help } },
                { "/sy help", new AdminCommand { Kind = CommandKind.Help } },
                { "/sy director", new AdminCommand { Kind = CommandKind.Director } },
                { "/sy spawn", new AdminCommand { Kind = CommandKind.Spawn } },
                { "/sy director on", new AdminCommand { Kind = CommandKind.Director, Switch = true } },
                { "/sy director off", new AdminCommand { Kind = CommandKind.Director, Switch = false } },
                { "/sy clusters", new AdminCommand { Kind = CommandKind.Clusters } },
                { "/sy clusters within 0.5", new AdminCommand { Kind = CommandKind.Clusters, Within = 0.5 } },
            };
            foreach (var location in new Dictionary<string, Vector3D?>
            {
                { "", null }, { " here", null },
                { " at 1 2 3", new Vector3D(1, 2, 3) },
                { " at GPS:My Base:4:5:6:", new Vector3D(4, 5, 6) },
            })
            {
                string suffix = location.Key;
                bool here = suffix == " here";
                expected.Add("/sy repeat 7" + suffix, new AdminCommand
                    { Kind = CommandKind.Repeat, Cluster = 7, Here = here, At = location.Value });
                foreach (var kind in new[] { CommandKind.Theme, CommandKind.Structure })
                {
                    string start = kind == CommandKind.Theme ? "/sy theme A/B" : "/sy structure A/B";
                    expected.Add(start + suffix, new AdminCommand
                        { Kind = kind, Id = "A/B", Here = here, At = location.Value });
                    var seeded = new AdminCommand { Kind = kind, Id = "A/B", Here = here, At = location.Value, Seed = -1 };
                    expected.Add(start + " seed -1" + suffix, seeded);
                    if (suffix != "")
                        expected.Add(start + suffix + " seed -1", seeded);
                }
            }

            var actual = new HashSet<string>();
            foreach (var definition in Catalogue.All)
            foreach (string input in Expand(definition))
            {
                Assert.Equal(definition.Kind, expected[input].Kind);
                CheckParsed(input, expected[input]);
                actual.Add(input);
            }
            Assert.Equal(expected.Keys.OrderBy(s => s), actual.OrderBy(s => s));
        }

        [Fact]
        public void OtherCommandsCannotUseAnUndeclaredOption()
        {
            var options = Catalogue.All.SelectMany(d => d.Forms).SelectMany(f => f.Groups).SelectMany(g => g.Choices)
                .Where(a => a.Keyword != null).GroupBy(a => a.Keyword).Select(g => g.First());
            foreach (var command in Catalogue.All)
            {
                string start = Expand(command).First();
                // Bare help takes a command name, so test the explicit help form instead.
                if (command.Bare)
                    start = "/sy help";
                foreach (var option in options)
                {
                    if (command.Option(option.Keyword) != CommandField.None)
                        continue;
                    var group = new CommandGroup("foreign", null, option);
                    foreach (string suffix in Alternatives(group))
                        Reject(start + suffix);
                }
            }
        }

        [Theory]
        [InlineData("/sy repeat 7 seed 1")]
        [InlineData("/sy theme A/B within 1")]
        [InlineData("/sy structure A/B off")]
        [InlineData("/sy clusters here")]
        [InlineData("/sy director seed 1")]
        [InlineData("/sy help theme")]
        [InlineData("/sy \"director\"")]
        [InlineData("/sy \"\"")]
        [InlineData("/sy director \"on\"")]
        [InlineData("/sy repeat 0")]
        [InlineData("/sy repeat +1")]
        [InlineData("/sy repeat -1")]
        [InlineData("/sy clusters within 0")]
        [InlineData("/sy theme a at GPS:Site:1e2:1:0:")]
        [InlineData("/sy theme a at gps:Site:1:1:0:")]
        [InlineData("/sy theme a at +1 2 3 here")]
        [InlineData("/sy theme a at 1 2 3 seed 1 seed 2")]
        [InlineData("/sy diag x")]
        [InlineData("/sy \"diag\"")]
        [InlineData("/sy dia")]
        [InlineData("/sy diagnostics x")]
        [InlineData("/sy settings 2")]
        [InlineData("/sy settings Director 2")]
        [InlineData("/sy show structure Shed page 1")]
        [InlineData("/sy show slot structure Shed anchor")]
        [InlineData("/sy show slot theme Farm 0")]
        [InlineData("/sy show slot pool Clutter 1")]
        [InlineData("/sy tool 2")]
        [InlineData("/sy tool player")]
        [InlineData("/sy tool \"\"")]
        [InlineData("/sy \"tool\"")]
        [InlineData("/sy debug true")]
        [InlineData("/sy director copy")]
        public void UndeclaredAndConflictingFormsAreErrors(string input)
        {
            Reject(input);
        }

        [Fact]
        public void TheValueReadersHonorDocumentedBoundaries()
        {
            Assert.Equal(int.MinValue, Parse("/sy theme \"seed\" seed -2147483648").Seed);
            Assert.Equal(int.MaxValue, Parse("/sy theme A seed +2147483647").Seed);
            Assert.Equal(long.MaxValue, Parse("/sy repeat 9223372036854775807").Cluster);
            Assert.Equal(new Vector3D(100, 2, 3), Parse("/SY ThEmE \"at\" AT 1e2 2 3").At);
            string gps = "GPS:" + new string('a', CommandCatalogue.MostGpsName) + ":1:2:3:";
            Assert.Equal(new Vector3D(1, 2, 3), Parse("/sy repeat 1 at \"" + gps + "\"").At);
            Reject("/sy repeat 1 at " + gps.Replace("GPS:", "GPS:b"));
            AdminCommand ignored;
            string error;
            Assert.False(AdminCommands.TryParse(Catalogue, "/system", out ignored, out error));
            Assert.Null(error);
            Assert.Null(ignored);
        }

        private static CommandDefinition Switch(string name, string enable)
        {
            return new CommandDefinition(CommandKind.Director, name, 6, "Test switch", "Test only",
                new[] { new CommandGroup("state", "Show status",
                    new CommandArgument(CommandField.On, enable, null, "Enable", null, CommandValue.Flag),
                    new CommandArgument(CommandField.Off, "off", null, "Disable", null, CommandValue.Flag)) },
                new[] { "/sy " + name });
        }

        [Fact]
        public void HelpAndParserUseTheSuppliedNamesAndOptionsWithoutChangingProduction()
        {
            var commands = Catalogue.All.Where(d => d.Kind != CommandKind.Director).ToList();
            commands.Add(Switch("placement", "enable"));
            var variant = new CommandCatalogue(commands);
            commands.Clear();
            Assert.Empty(variant.Problems());
            Assert.Contains("/sy placement [enable | off]", variant.HelpLines());
            Assert.True(Parse("/sy PLACEMENT EnAbLe", variant).Switch);
            Reject("/sy placement on", variant);
            Reject("/sy director on", variant);
            Assert.True(Parse("/sy director on").Switch);
            Reject("/sy placement enable");
        }

        [Theory]
        [InlineData("")]
        [InlineData("two words")]
        [InlineData("DiAgNoStIcS")]
        [InlineData("HELP")]
        [InlineData("bad\"quote")]
        public void AliasHasOneOwnerAndMustBeAWord(string alias)
        {
            var def = new CommandDefinition(CommandKind.Diagnostics, "diagnostics", 1, "Copy", "Copy",
                Array.Empty<CommandGroup>(), new[] { "/sy diagnostics" }, copy: true, alias: alias);
            Assert.NotEmpty(new CommandCatalogue(new[] { Catalogue.Find(null), def }).Problems());
            Assert.NotEmpty(new CommandCatalogue(new[] { def, Catalogue.Find(null) }).Problems());
            Assert.Same(Catalogue.Find("diagnostics"), Catalogue.Find("DiAg"));
            Assert.Single(Catalogue.HelpLines(), line => line.Contains("or /sy diag"));
        }

        [Fact]
        public void InvalidDefinitionsAreReportedBeforeUsingThem()
        {
            var help = Catalogue.Find(null);
            var duplicate = new CommandCatalogue(new[] { help, help, Switch("HELP", "OFF") });
            var problems = duplicate.Problems().ToArray();
            Assert.Contains(problems, s => s.Contains("duplicate name"));
            Assert.Contains(problems, s => s.Contains("Duplicate kind"));
            Assert.Contains(problems, s => s.Contains("bare prefix alias"));
            Assert.Contains(problems, s => s.Contains("duplicate option"));
            var unreachable = new CommandCatalogue(new[] { help, Switch("two words", "on") });
            Assert.Contains(unreachable.Problems(), s => s.Contains("Invalid or duplicate name"));
            Reject("/sy two words", unreachable);
            Assert.Contains(new CommandCatalogue(new[] { Switch("director", "on") }).Problems(),
                s => s.Contains("bare prefix alias"));
        }
    }
}
