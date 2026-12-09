using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    public class ContentLoaderTests
    {
        private readonly FakeContentFiles _files = new FakeContentFiles();

        private void AddMod(string id, string content)
        {
            ContentMod mod = _files.AddMod(id + " folder");
            _files.AddFile(mod, ContentFileReader.ManifestPath, "<ScrapyardManifest SchemaVersion=\"1\" Id=\"" + id + "\">" + content + "</ScrapyardManifest>");
        }

        [Fact]
        public void NoModsGivesAnEmptyRegistryAndASummary()
        {
            ContentRegistry registry = ContentLoader.Load(_files, new Scrapyard.UnitTests.Prefabs.FakeGameData { AnyPrefab = true });

            Assert.Empty(registry.Log.Messages);
            Assert.Empty(registry.Structures);
            Assert.StartsWith("Scrapyard content: 0 mods, 0 structures", registry.Summary);
        }

        [Fact]
        public void ModsWithoutManifestAreSkipped()
        {
            _files.AddMod("Some other mod");
            AddMod("Scrap", "<Structure Prefab=\"Silo\" /><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /></Theme>");
            _files.AddMod("Another");

            ContentRegistry registry = ContentLoader.Load(_files, new Scrapyard.UnitTests.Prefabs.FakeGameData { AnyPrefab = true });

            Assert.Empty(registry.Log.Messages);
            Assert.Equal("Scrap", registry.Mods.Single().Id);
            Assert.True(registry.Themes.ContainsKey("Scrap/Farm"));
        }

        [Fact]
        public void OneBrokenModDoesNotStopTheOthers()
        {
            ContentMod broken = _files.AddMod("Broken");
            _files.AddFile(broken, ContentFileReader.ManifestPath, "<ScrapyardManifest SchemaVersion=\"1\" Id=\"Broken\"><Structure Prefab=");
            AddMod("Scrap", "<Structure Prefab=\"Silo\" /><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /></Theme>");

            ContentRegistry registry = ContentLoader.Load(_files, new Scrapyard.UnitTests.Prefabs.FakeGameData { AnyPrefab = true });

            Assert.Equal("Broken", TestContent.OnlyError(registry.Log).Mod);
            Assert.True(registry.Structures.ContainsKey("Scrap/Silo"));
            Assert.Single(registry.Mods);
        }

        [Fact]
        public void AllStepsRunAcrossMods()
        {
            AddMod("Base", "<Defaults MaxSlope=\"20\" /><StructureProfile Id=\"Building\" MaxSlope=\"8\" />"
                + "<Pool Id=\"Anchors\"><Entry Prefab=\"Silo\" Profile=\"Building\" /></Pool><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Anchors\" /></Theme>");
            AddMod("AddOn", "<Pool Id=\"Base/Anchors\" Mode=\"Extend\"><Entry Prefab=\"Barn\" Profile=\"Base/Building\" /><Entry Prefab=\"Hut\" /><Entry Ref=\"Gone\" /></Pool>");

            ContentRegistry registry = ContentLoader.Load(_files, new Scrapyard.UnitTests.Prefabs.FakeGameData { AnyPrefab = true });

            Assert.Equal("entry 'Gone' is dropped: no structure or pool has the id 'Gone'", TestContent.OnlyError(registry.Log).Text);
            Assert.Equal("AddOn", registry.Log.Messages[0].Mod);
            Assert.Equal("Base/Anchors", registry.Log.Messages[0].Id);
            Assert.Equal(new[] { "Base/Silo", "AddOn/Barn", "AddOn/Hut" }, registry.Pools["Base/Anchors"].Entries.Select(e => e.Ref));
            Assert.Equal(8f, registry.Structures["AddOn/Barn"].MaxSlope);
            Assert.Equal(10f, registry.Structures["AddOn/Hut"].MaxSlope);
        }

        [Fact]
        public void TwoModsWithOneIdTheFirstIsUsed()
        {
            AddMod("Scrap", "<Structure Prefab=\"Silo\" /><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /></Theme>");
            _files.AddFile(_files.AddMod("Copy"), ContentFileReader.ManifestPath, "<ScrapyardManifest SchemaVersion=\"1\" Id=\"Scrap\"><Structure Prefab=\"Barn\" /></ScrapyardManifest>");

            ContentRegistry registry = ContentLoader.Load(_files, new Scrapyard.UnitTests.Prefabs.FakeGameData { AnyPrefab = true });

            Assert.Contains("has the same manifest Id as the mod 'Scrap folder'", TestContent.OnlyError(registry.Log).Text);
            Assert.Equal("Scrap/Silo", registry.Structures.Keys.Single());
        }

        [Fact]
        public void ExceptionInAStepBecomesOneError()
        {
            ContentRegistry registry = ContentLoader.Load(new ThrowingFiles(), new Scrapyard.UnitTests.Prefabs.FakeGameData { AnyPrefab = true });

            ContentMessage message = TestContent.OnlyError(registry.Log);
            Assert.Equal("Scrapyard", message.Mod);
            Assert.StartsWith("no content is used, because loading it failed unexpectedly: System.InvalidOperationException: the mod list is gone", message.Text);
            Assert.Empty(registry.Structures);
            Assert.EndsWith("1 error, 0 warnings, 0 disabled", registry.Summary);
        }

        private sealed class ThrowingFiles : IContentFiles
        {
            public IList<ContentMod> Mods
            {
                get { throw new InvalidOperationException("the mod list is gone"); }
            }

            public bool Exists(ContentMod mod, string path)
            {
                return false;
            }

            public string Read(ContentMod mod, string path)
            {
                return null;
            }

            public T FromXml<T>(string xml)
            {
                return default(T);
            }
        }

        [Fact]
        public void AFailureInOneModIsOneErrorAndTheOthersLoad()
        {
            // A mod entry the loader can't work with at all stands for any unexpected failure.
            _files.Mods.Add(null);
            AddMod("Scrap", "<Structure Prefab=\"Silo\" /><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /></Theme>");

            ContentRegistry registry = ContentLoader.Load(_files, new Scrapyard.UnitTests.Prefabs.FakeGameData { AnyPrefab = true });

            Assert.StartsWith("this mod's content is not used, because reading it failed unexpectedly: System.NullReferenceException", TestContent.OnlyError(registry.Log).Text);
            Assert.True(registry.Themes.ContainsKey("Scrap/Farm"));
        }

        [Fact]
        public void TheSecondModWithAnIdIsNotBuilt()
        {
            AddMod("Scrap", "<Structure Prefab=\"Silo\" /><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /></Theme>");
            _files.AddFile(_files.AddMod("Copy"), ContentFileReader.ManifestPath,
                "<ScrapyardManifest SchemaVersion=\"1\" Id=\"Scrap\"><Structure Prefab=\"Barn\" MaxSlope=\"x\" Profile=\"Nope\" /></ScrapyardManifest>");

            ContentRegistry registry = ContentLoader.Load(_files, new Scrapyard.UnitTests.Prefabs.FakeGameData { AnyPrefab = true });

            // No messages about content that isn't used.
            Assert.Contains("has the same manifest Id", TestContent.OnlyError(registry.Log).Text);
            Assert.Equal(0, registry.Disabled);
        }

        [Fact]
        public void AModWithWrongDefaultsIsLeftOutAndTheOthersLoad()
        {
            AddMod("Base", "<Defaults MaxSlope=\"8,5\" /><Structure Prefab=\"Silo\" /><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /></Theme>");
            AddMod("Other", "<Structure Prefab=\"Hut\" /><Theme Id=\"Camp\" Owner=\"SPRT\"><Anchor Ref=\"Hut\" /></Theme>");

            ContentRegistry registry = ContentLoader.Load(_files, new Scrapyard.UnitTests.Prefabs.FakeGameData { AnyPrefab = true });

            Assert.Equal(2, registry.Log.ErrorCount);
            Assert.All(registry.Log.Messages, m => Assert.Equal("Base", m.Mod));
            Assert.Equal("Other", registry.Mods.Single().Id);
            Assert.Equal("Other/Camp", registry.Themes.Keys.Single());
        }

        [Fact]
        public void TheSecondModWithAnIdSaysNothingAboutItsFiles()
        {
            AddMod("Scrap", "<Structure Prefab=\"Silo\" /><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /></Theme>");
            _files.AddFile(_files.AddMod("Copy"), ContentFileReader.ManifestPath,
                "<ScrapyardManifest SchemaVersion=\"1\" Id=\"Scrap\"><File>Scrapyard/Missing.xml</File><Pool Id=\"P\" Wieght=\"1\" /></ScrapyardManifest>");

            ContentRegistry registry = ContentLoader.Load(_files, new Scrapyard.UnitTests.Prefabs.FakeGameData { AnyPrefab = true });

            Assert.Contains("has the same manifest Id", TestContent.OnlyError(registry.Log).Text);
        }

        [Fact]
        public void AModLeftOutForItsDefaultsIsInTheSummaryAndKnownToOthers()
        {
            AddMod("Base", "<Defaults MaxSlope=\"8,5\" /><StructureProfile Id=\"Building\" MaxSlope=\"8\" />");
            AddMod("Other", "<Structure Prefab=\"Hut\" Profile=\"Base/Building\" />");

            ContentRegistry registry = ContentLoader.Load(_files, new Scrapyard.UnitTests.Prefabs.FakeGameData { AnyPrefab = true });

            Assert.EndsWith("1 disabled, 1 mod left out", registry.Summary);
            Assert.Contains(registry.Log.Messages, m => m.Mod == "Other" && m.Text == "this mod uses content of mod 'Base', whose content is not used (see its error), "
                + "in 1 place: Scrapyard/Manifest.xml: Structure 'Hut': Profile=\"Base/Building\". What needs it is not used; a structure or rule that only takes its loot or datapads from it stays and gets none");
        }
    }
}
