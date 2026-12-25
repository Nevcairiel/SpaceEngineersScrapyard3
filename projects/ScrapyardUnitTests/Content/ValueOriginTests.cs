using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Settings;
using Scrapyard.UnitTests.Prefabs;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    public class ValueOriginTests
    {
        private readonly ContentLog _log = new ContentLog();

        private ModContent Build(string id, string manifest, string extra = null)
        {
            return DefinitionBuilder.Build(TestContent.Read(_log, id, manifest, extra), _log);
        }

        private ContentRegistry Resolve(params ModContent[] mods)
        {
            var byId = mods.ToDictionary(m => m.Id);
            foreach (var mod in mods) ValueResolver.Resolve(mod, byId, _log);
            Assert.Empty(_log.Messages);
            return RegistryMerger.Merge(mods, _log);
        }

        private static void Origin(ValueOrigins origins, string key, OriginKind kind, string mod, string file, string id)
        {
            var selected = origins[key];
            Assert.Equal(kind, selected.Kind);
            Assert.Equal(mod, selected.Location?.Mod);
            Assert.Equal(file, selected.Location?.File);
            Assert.Equal(id, selected.Location?.Id);
        }

        [Fact]
        public void EveryInheritableFieldHasAnOriginEvenWhenOmitted()
        {
            var registry = Resolve(Build("Base", "<Structure Prefab='Silo'/>" +
                "<Theme Id='Farm' Owner='SPRT'><Anchor Ref='Silo'/></Theme>"));
            var s = registry.Structures["Base/Silo"].Origins;
            var t = registry.Themes["Base/Farm"];
            var slot = t.Anchor.Origins;
            foreach (var f in typeof(StructureValues).GetFields())
                Assert.Equal(OriginKind.BuiltIn, s[f.Name].Kind);
            foreach (var f in typeof(SlotValues).GetFields())
                Assert.Equal(OriginKind.BuiltIn, slot[f.Name].Kind);
            foreach (var f in typeof(SignalValues).GetFields())
                Assert.Equal(OriginKind.BuiltIn, t.Origins["Signal." + f.Name].Kind);
            foreach (var f in typeof(ModDefaults).GetFields())
            {
                if (f.FieldType == typeof(StructureValues) || f.FieldType == typeof(SignalValues)) continue;
                if (f.Name == "Spacing") Assert.Equal(OriginKind.BuiltIn, slot[f.Name].Kind);
                else Assert.Equal(f.Name == "Owner" ? OriginKind.Direct : OriginKind.BuiltIn, t.Origins[f.Name].Kind);
            }
            Assert.Equal(OriginKind.BuiltIn, t.Origins["Loot"].Kind);
            Assert.Null(s["DefaultLoot"].Location);
        }

        [Fact]
        public void EqualValuesRetainTheDeclaringModAndPoolProfile()
        {
            var other = Build("Other", "", "<StructureProfile Id='P' MaxSlope='25' GroundOffset='0' Processing='Clean' Loot='Basic'/>");
            var mod = Build("Base", "<Defaults MaxSlope='25' MaxHeightVariation='3'/>" +
                "<Pool Id='Sheds' Profile='Other/P'><Entry Prefab='Silo' GroundOffset='0'/></Pool>" +
                "<Structure Prefab='Barn' Profile='Other/P' Processing='' Loot=''/>");
            var registry = Resolve(mod, other);
            var s = registry.Structures["Base/Silo"];
            Origin(s.Origins, "MaxSlope", OriginKind.PoolProfile, "Other", TestContent.File1, "P");
            Origin(s.Origins, "GroundOffset", OriginKind.Direct, "Base", ContentFileReader.ManifestPath, "Silo");
            Assert.Equal(OriginKind.ModDefaults, s.Origins["MaxHeightVariation"].Kind);
            Assert.Equal(OriginKind.PoolProfile, s.Origins["Processing"].Kind);
            Assert.Equal("Other/Clean", Assert.Single(s.Processing));
            Assert.Equal("Other/Basic", s.Loot);
            Assert.Equal("Other", s.ProcessingFrom.Value.Mod);
            Assert.Equal("Other", s.LootFrom.Value.Mod);

            var barn = registry.Structures["Base/Barn"];
            Origin(barn.Origins, "MaxSlope", OriginKind.Profile, "Other", TestContent.File1, "P");
            Assert.Equal(OriginKind.Direct, barn.Origins["Processing"].Kind);
            Assert.Empty(barn.Processing);
            Assert.Equal(OriginKind.Direct, ValueResolver.LootOriginFor(barn, s, null).Kind);
            Assert.Null(ValueResolver.LootFor(barn, s, null));
        }

        [Fact]
        public void PosesSayWhichDeclarationTheyComeFrom()
        {
            var registry = Resolve(Build("Base", "<StructureProfile Id='P'><Pose /><Pose Roll='90'/></StructureProfile>" +
                "<Structure Prefab='Truck' Profile='P'/><Structure Prefab='Van' Profile='P'><Pose /></Structure>" +
                "<Pool Id='Cars' Profile='P'><Entry Prefab='Cart'/></Pool>"));
            Origin(registry.Structures["Base/Truck"].Origins, "Poses", OriginKind.Profile, "Base", ContentFileReader.ManifestPath, "P");
            Origin(registry.Structures["Base/Van"].Origins, "Poses", OriginKind.Direct, "Base", ContentFileReader.ManifestPath, "Van");
            Origin(registry.Structures["Base/Cart"].Origins, "Poses", OriginKind.PoolProfile, "Base", ContentFileReader.ManifestPath, "P");
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ExtendedSlotKeepsItsOwnSourcesAndReplacesProfilePlacement(bool extensionFirst)
        {
            var owner = Build("Base", "<SlotProfile Id='P' Chance='1' Count='1' Required='false'><Scatter Distance='2'/></SlotProfile>" +
                "<Theme Id='Farm' Owner='SPRT'><Anchor Ref='Silo'/></Theme>");
            var extra = Build("Extra", "<Defaults Spacing='0'/>",
                "<Theme Id='Base/Farm' Mode='Extend'><Slot Ref='Car' Profile='Base/P' Chance='1' Required='false'>" +
                "<Line Distance='4'/></Slot></Theme>");
            var registry = extensionFirst ? Resolve(extra, owner) : Resolve(owner, extra);
            var theme = registry.Themes["Base/Farm"];
            var slot = Assert.Single(theme.Slots);
            Assert.Equal("Base", theme.Origins["Owner"].Location.Value.Mod);
            Origin(slot.Origins, "Chance", OriginKind.Extension, "Extra", TestContent.File1, "Base/Farm");
            Origin(slot.Origins, "Count", OriginKind.Profile, "Base", ContentFileReader.ManifestPath, "P");
            Assert.Equal(OriginKind.Extension, slot.Origins["Placement"].Kind);
            Assert.Equal(OriginKind.Extension, slot.Origins["Required"].Kind);
            Assert.Equal(OriginKind.ModDefaults, slot.Origins["Spacing"].Kind);
            Assert.Equal("Extra", slot.Origins["Spacing"].Location.Value.Mod);
        }

        [Fact]
        public void SignalFieldsAndLootFallbackRetainIndependentSources()
        {
            var registry = Resolve(Build("A", "<Defaults Owner='SPRT' Loot='Basic'><Signal Enabled='true' Label='Salvage'/>" +
                "<Conditions><Atmosphere>Required</Atmosphere></Conditions></Defaults><Structure Prefab='Silo'/>" +
                "<Theme Id='Farm' Loot=''><Anchor Ref='Silo'/><Signal Label='Salvage'/></Theme>" +
                "<Theme Id='Other'><Anchor Ref='Silo'/></Theme>"), Build("B", "<Structure Prefab='Car'/>"));
            var farm = registry.Themes["A/Farm"];
            var anchor = registry.Structures["A/Silo"];
            var child = registry.Structures["B/Car"];
            Assert.Equal(OriginKind.ModDefaults, farm.Origins["Owner"].Kind);
            Assert.Equal(OriginKind.ModDefaults, farm.Origins["Conditions"].Kind);
            Assert.Equal(OriginKind.ModDefaults, farm.Origins["Signal.Enabled"].Kind);
            Assert.Equal(OriginKind.Direct, farm.Origins["Signal.Label"].Kind);
            Assert.Equal(OriginKind.BuiltIn, farm.Origins["Signal.Colour"].Kind);
            Assert.Null(ValueResolver.LootFor(child, anchor, farm));
            Assert.Equal(OriginKind.Direct, ValueResolver.LootOriginFor(child, anchor, farm).Kind);
            Assert.Equal(OriginKind.ModDefaults, registry.Themes["A/Other"].Origins["Loot"].Kind);
            Assert.Equal("A/Basic", ValueResolver.LootFor(child, anchor, null));
            Assert.Equal("A", ValueResolver.LootOriginFor(child, anchor, null).Location.Value.Mod);
        }

        [Theory]
        [InlineData("<Settings/>", 1)]
        [InlineData("<Settings xmlns='x'><Unknown/></Settings>", 1)]
        [InlineData("<Settings><Signals><Enabled>true</Enabled></Signals></Settings><Settings/>", 2)]
        public void ManifestSettingsCannotInfluenceWorldOrCostSiblings(string invalid, int errors)
        {
            var files = new FakeContentFiles();
            files.AddFile(files.AddMod("Folder"), ContentFileReader.ManifestPath,
                "<ScrapyardManifest SchemaVersion='1' Id='Base'>" + invalid +
                "<Structure Prefab='Silo'/><Theme Id='Farm' Owner='SPRT'><Anchor Ref='Silo'/></Theme></ScrapyardManifest>");
            var registry = ContentLoader.Load(files, new FakeGameData { AnyPrefab = true });
            Assert.Equal(errors, registry.Log.ErrorCount);
            Assert.All(registry.Log.Messages, m =>
            {
                Assert.Equal("Base", m.Mod);
                Assert.Equal(ContentFileReader.ManifestPath, m.File);
                Assert.Contains("admin-only", m.Text);
            });
            Assert.Single(registry.Structures);
            Assert.Single(registry.Themes);
            Assert.False(new WorldSettings().Signals.Enabled);
        }

        [Fact]
        public void UnsupportedSettingsKeepTheSameManifestsContentDefaults()
        {
            var files = new FakeContentFiles();
            files.AddFile(files.AddMod("Folder"), ContentFileReader.ManifestPath,
                "<ScrapyardManifest SchemaVersion='1' Id='Base'>" +
                "<Defaults Owner='SPRT' MaxSlope='12'><Signal Label='Wreck'/></Defaults>" +
                "<Settings><Director Enabled='false'/></Settings>" +
                "<Structure Prefab='Silo'/><Theme Id='Farm'><Anchor Ref='Silo'/></Theme></ScrapyardManifest>");
            var registry = ContentLoader.Load(files, new FakeGameData { AnyPrefab = true });
            Assert.Contains("admin-only", TestContent.OnlyError(registry.Log).Text);
            Assert.Equal(12f, registry.Structures["Base/Silo"].MaxSlope);
            Assert.Equal("SPRT", registry.Themes["Base/Farm"].Owner);
            Assert.Equal("Wreck", registry.Themes["Base/Farm"].Signal.Label);
            Assert.Equal(OriginKind.ModDefaults, registry.Themes["Base/Farm"].Origins["Signal.Label"].Kind);
        }

        [Fact]
        public void RejectedAndDuplicateManifestsCannotChangeTheWinner()
        {
            var files = new FakeContentFiles();
            files.AddFile(files.AddMod("Wrong version"), ContentFileReader.ManifestPath,
                "<ScrapyardManifest SchemaVersion='2' Id='Bad'><Settings/></ScrapyardManifest>");
            files.AddFile(files.AddMod("First"), ContentFileReader.ManifestPath,
                "<ScrapyardManifest SchemaVersion='1' Id='Base'><Defaults MaxSlope='25'/>" +
                "<Structure Prefab='Silo'/></ScrapyardManifest>");
            files.AddFile(files.AddMod("Second"), ContentFileReader.ManifestPath,
                "<ScrapyardManifest SchemaVersion='1' Id='Base'><Settings/>" +
                "<Structure Prefab='Silo' MaxSlope='1'/></ScrapyardManifest>");
            var registry = ContentLoader.Load(files, new FakeGameData { AnyPrefab = true });
            Assert.Single(registry.Mods);
            Assert.Equal(25f, registry.Structures["Base/Silo"].MaxSlope);
            Assert.Equal(OriginKind.ModDefaults, registry.Structures["Base/Silo"].Origins["MaxSlope"].Kind);
            Assert.Contains(registry.Log.Messages, m => m.Text.Contains("same manifest Id"));
            Assert.Contains(registry.Log.Messages, m => m.Text.Contains("SchemaVersion"));
        }

        [Fact]
        public void MisplacedSettingsFollowOrdinaryUnknownChildRules()
        {
            var mod = Build("Base", "<Structure Prefab='A'><Settings/></Structure><Structure Prefab='B'/>");
            Assert.Equal("B", Assert.Single(mod.Structures).Id);
            Assert.Contains("unknown element <Settings>", TestContent.OnlyError(_log).Text);
        }
    }
}
