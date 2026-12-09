using System.Collections.Generic;
using System.IO;
using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Content.Xml;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    /// <summary>The example content mod, read from its real files.</summary>
    public class ExampleContentTests
    {
        private static readonly string Folder = Path.Combine(RepositoryPaths.Root, "mods", "ScrapyardExample");

        private static ContentRegistry Load()
        {
            var files = new FolderContentFiles();
            files.AddMod(Folder);
            return ContentLoader.Load(files);
        }

        [Fact]
        public void TheExampleModLoadsWithoutMessages()
        {
            ContentRegistry registry = Load();

            Assert.Empty(registry.Log.Messages.Select(m => m.ToString()));
            Assert.Equal("Scrapyard content: 1 mod, 8 structures, 4 pools, 1 theme, 1 loot rule set, 1 datapad set, 1 processing rule set; 0 errors, 0 warnings, 0 disabled",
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
            Assert.Equal("ScrapyardExample/BasicLoot", ValueResolver.LootFor(silo, farm));

            StructureDef hangar = registry.Structures["ScrapyardExample/(NPC-SY) Hangar #01"];
            Assert.Equal(-0.5f, hangar.GroundOffset);
            Assert.False(hangar.GroundOffsetIsOwn);
            Assert.Equal(2, hangar.Slots.Count);
            Assert.Equal(15f, registry.Structures["ScrapyardExample/(NPC-SY) Wheelbarrow"].MaxSlope);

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
