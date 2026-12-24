using System.Collections.Generic;
using System.IO;
using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Content.Xml;
using Scrapyard.Engine.Loot;
using Scrapyard.Engine.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    /// <summary>The example content mod and its add-on, read from their real files.</summary>
    public class ExampleContentTests
    {
        private static readonly string Folder = Path.Combine(RepositoryPaths.Root, "mods", "ScrapyardExample");
        private static readonly string AddOnFolder = Path.Combine(RepositoryPaths.Root, "mods", "ScrapyardExampleAddOn");

        private static ContentRegistry Load(bool withAddOn = false, bool withExample = true)
        {
            var files = new FolderContentFiles();
            if (withAddOn)
                files.AddMod(AddOnFolder);
            if (withExample)
                files.AddMod(Folder);
            return ContentLoader.Load(files, Scrapyard.UnitTests.Prefabs.ExamplePrefabs.Game());
        }

        [Fact]
        public void BasicLootNeedsASeparateWildcardRuleForACargoOverlap()
        {
            var stock = Load().LootRuleSets["ScrapyardExample/BasicLoot"];
            var fixture = new LootRuleSet();
            fixture.Rules.AddRange(stock.Rules);
            fixture.Rules.Add(new LootRule
            {
                Number = 4, Container = stock.Rules[0].Container, Count = stock.Rules[0].Count,
                Blocks = { new BlockMatch { Type = "CargoContainer" }, stock.Rules[0].Blocks[0] }
            });
            var large = new LootBlock("CargoContainer", "LargeBlockSmallContainer", 1, Vector3I.Zero, 10);
            var small = new LootBlock("CargoContainer", "SmallBlockSmallContainer", 2, Vector3I.Zero, 20);

            var original = new LootTally(stock);
            Assert.Equal(new[] { 1 }, original.Add(large, 1));
            Assert.Equal(new[] { 2 }, original.Add(small, 1));
            Assert.Empty(original.Add(new LootBlock("CargoContainer", "Unmatched", 3, Vector3I.Zero, 30), 1));
            Assert.Equal(0, original.Overlaps);
            var extended = new LootTally(fixture);
            Assert.Equal(new[] { 1, 4 }, extended.Add(large, 1));
            Assert.Equal(new[] { 2, 4 }, extended.Add(small, 1));
            Assert.Equal(2, extended.Overlaps);
            Assert.Equal(2, extended.CountAt(3));
        }

        [Fact]
        public void TheAddOnLoadsWithTheExampleWithoutMessages()
        {
            // The add-on first: an extension finds its target whichever mod is loaded first.
            ContentRegistry registry = Load(withAddOn: true);

            Assert.Empty(registry.Log.Messages.Select(m => m.ToString()));
            Assert.Equal("Scrapyard content: 2 mods, 18 structures, 7 pools, 3 themes, 2 loot rule sets, 1 datapad set, 1 processing rule set; 0 errors, 0 warnings, 0 disabled",
                registry.Summary);
        }

        [Fact]
        public void TheAddOnAddsToTheExampleAndBuildsOnIt()
        {
            ContentRegistry registry = Load(withAddOn: true);
            const string Example = "ScrapyardExample/";
            const string AddOn = "ScrapyardExampleAddOn/";

            // Added to the example's pool and theme.
            Assert.Contains(AddOn + "(NPC-SY) Silo #02", registry.Pools[Example + "FarmAnchors"].Entries.Select(e => e.Ref));
            SlotDef added = registry.Themes[Example + "Farm"].Slots.Last();
            Assert.Equal(AddOn + "Troughs", added.Ref);
            Assert.Equal(10, ((ScatterPlacement)added.Placement).Distance.Max);

            // The example's profile gives its own values; the rest is the add-on's.
            StructureDef silo = registry.Structures[AddOn + "(NPC-SY) Silo #02"];
            Assert.Equal(8f, silo.MaxSlope);
            Assert.Equal(-0.5f, silo.GroundOffset);
            Assert.Equal(new[] { Example + "StripLegacyHelpers" }, silo.Processing);

            // Two pools of one id, one in each mod.
            Assert.Equal(new[] { AddOn + "Troughs", AddOn + "(NPC-SY) Dumpster #02", Example + "Clutter" }, registry.Pools[AddOn + "Clutter"].Entries.Select(e => e.Ref));
            Assert.Equal(2, registry.Pools[Example + "Clutter"].Entries.Count);

            // What they weigh in a draw: a pool without a Weight would bring the sum of its entries.
            Assert.Equal(new[] { 1.0, 1.0, 3.0 }, registry.Pools[AddOn + "Clutter"].Entries.Select(e => PoolPick.WeightOf(registry, e, null, false)));
            Assert.Equal(1, PoolPick.WeightOf(registry, registry.Pools[Example + "Clutter"].Entries.Single(e => e.Ref == Example + "Dumpsters"), null, false));

            ThemeDef paddock = registry.Themes[AddOn + "Paddock"];
            Assert.Equal(Example + "(NPC-SY) Hangar #01", paddock.Anchor.Ref);
            Assert.Equal(Example + "BasicLoot", paddock.Loot);
            Assert.Equal(AddOn + "DumpsterLoot", registry.Structures[AddOn + "(NPC-SY) Dumpster #02"].Loot);
            Assert.Equal(Example + "SettlerStories", registry.LootRuleSets[AddOn + "DumpsterLoot"].Rules.Single().Datapads.From);
        }

        [Fact]
        public void TheAddOnWithoutTheExampleSaysSoOnce()
        {
            ContentRegistry registry = Load(withAddOn: true, withExample: false);

            ContentMessage error = Assert.Single(registry.Log.Messages, m => m.Severity == ContentSeverity.Error);
            Assert.StartsWith("this mod uses content of mod 'ScrapyardExample', which is not loaded, in ", error.Text);
            Assert.Equal("no loaded mod has the id 'ScrapyardExample', so there is nothing to extend. The extension is skipped",
                Assert.Single(registry.Log.Messages, m => m.Severity == ContentSeverity.Warning).Text);
            Assert.Empty(registry.Themes);
        }

        [Fact]
        public void TheExampleModLoadsWithoutMessages()
        {
            ContentRegistry registry = Load();

            Assert.Empty(registry.Log.Messages.Select(m => m.ToString()));
            Assert.Equal("Scrapyard content: 1 mod, 14 structures, 5 pools, 2 themes, 1 loot rule set, 1 datapad set, 1 processing rule set; 0 errors, 0 warnings, 0 disabled",
                registry.Summary);
        }

        [Fact]
        public void TheFarmIsWhatTheFilesSay()
        {
            ContentRegistry registry = Load();

            ThemeDef farm = registry.Themes["ScrapyardExample/Farm"];
            Assert.Equal("SCRAP", farm.Owner);
            Assert.Equal("ScrapyardExample/BasicLoot", farm.Loot);
            Assert.Equal(AtmosphereRule.Required, farm.Conditions.Atmosphere);
            Assert.Equal(4, registry.Pools[farm.Anchor.Ref].Entries.Count);
            Assert.True(farm.Slots[0].Required);
            Assert.Equal(10, ((ScatterPlacement)farm.Slots[0].Placement).Distance.Max);
            Assert.Equal(4f, farm.Slots[1].Spacing);

            StructureDef silo = registry.Structures["ScrapyardExample/(NPC-SY) Silo #01"];
            Assert.Equal(-1.5f, silo.GroundOffset);
            Assert.True(silo.GroundOffsetIsOwn);
            Assert.Equal(8f, silo.MaxSlope);
            Assert.Equal(new[] { "ScrapyardExample/StripLegacyHelpers" }, silo.Processing);
            Assert.Equal("ScrapyardExample/BasicLoot", ValueResolver.LootFor(silo, silo, farm));

            StructureDef hangar = registry.Structures["ScrapyardExample/(NPC-SY) Hangar #01"];
            Assert.Equal(-0.5f, hangar.GroundOffset);
            Assert.False(hangar.GroundOffsetIsOwn);
            Assert.Equal(4, hangar.Slots.Count);
            Assert.Equal(12f, registry.Structures["ScrapyardExample/(NPC-SY) Wheelbarrow"].MaxSlope);

            ThemeDef works = registry.Themes["ScrapyardExample/Works"];
            StructureDef outpost = registry.Structures[works.Anchor.Ref];
            Assert.Equal("P24_Alien1", outpost.Prefab);
            Assert.Equal(-0.5f, outpost.GroundOffset);
            Assert.Equal(new[] { "ScrapyardExample/(NPC-SY) Tower Crane #04", "ScrapyardExample/(NPC-SY) Rail Bridge 1A", "ScrapyardExample/Machines" },
                works.Slots.Select(s => s.Ref));
            Assert.Equal(3, registry.Pools["ScrapyardExample/Machines"].Entries.Count);

            Assert.Equal(2, registry.DatapadSets["ScrapyardExample/SettlerStories"].Entries.Count);
            Assert.StartsWith("The pump failed again last night.", registry.DatapadSets["ScrapyardExample/SettlerStories"].Entries[0].Body);
        }

        [Fact]
        public void EveryFeatureIsUsed()
        {
            var manifest = FakeContentFiles.Deserialize<ManifestXml>(File.ReadAllText(Path.Combine(Folder, ContentFileReader.ManifestPath)));
            var files = new List<ContentXml> { manifest };
            foreach (string listed in manifest.Files)
                files.Add(FakeContentFiles.Deserialize<ContentXml>(File.ReadAllText(Path.Combine(Folder, listed))));

            // Both roots hold content, and a file is listed.
            Assert.NotEmpty(manifest.Files);
            Assert.NotNull(manifest.Defaults);
            Assert.NotNull(manifest.Defaults.Conditions);
            Assert.NotEmpty(manifest.ProcessingRules);
            Assert.NotEmpty(manifest.StructureProfiles);
            Assert.NotEmpty(manifest.SlotProfiles);

            var structures = files.SelectMany(f => f.Structures).ToList();
            var pools = files.SelectMany(f => f.Pools).ToList();
            var themes = files.SelectMany(f => f.Themes).ToList();
            var entries = pools.SelectMany(p => p.Entries).ToList();
            var slots = structures.SelectMany(s => s.Slots).Concat(themes.SelectMany(t => t.Slots)).ToList();
            var rules = files.SelectMany(f => f.LootRules).SelectMany(l => l.Rules).ToList();

            Assert.Contains(structures, s => s.Profile != null);
            Assert.Contains(structures, s => s.Pivot != null);
            Assert.Contains(pools, p => p.Profile != null);
            Assert.Contains(pools, p => p.NothingWeight != null);
            Assert.Contains(entries, e => e.Prefab != null);
            Assert.Contains(entries, e => e.Ref != null);
            Assert.Contains(entries, e => e.Weight != null);
            Assert.Contains(entries, e => e.GroundOffset != null);
            Assert.Contains(entries, e => e.Conditions != null);

            Assert.All(themes, t => Assert.NotNull(t.Anchor));
            Assert.Contains(slots, s => s.Scatter != null);
            Assert.Contains(slots, s => s.Pinned != null && s.Pinned.OnGround == null);
            Assert.Contains(slots, s => s.Pinned != null && s.Pinned.OnGround == "true");
            Assert.Contains(slots, s => s.Line != null);
            Assert.Contains(slots, s => s.Profile != null);
            Assert.Contains(slots, s => s.Required != null);
            Assert.Contains(slots, s => s.Spacing != null);
            Assert.Contains(slots, s => s.Count != null);
            Assert.Contains(slots, s => s.Chance != null);

            Assert.Contains(rules, r => r.Count != null);
            Assert.Contains(rules, r => r.Fraction != null);
            Assert.Contains(rules, r => r.Datapads != null);
            Assert.NotEmpty(files.SelectMany(f => f.DatapadSets));
        }
    }
}
