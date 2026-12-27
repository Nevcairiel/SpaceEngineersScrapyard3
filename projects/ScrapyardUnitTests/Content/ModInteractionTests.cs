using System.Collections.Generic;
using System.Linq;
using System.Text;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Xml;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    /// <summary>What mods mean to each other: a mod that isn't there, extensions, and who pays for a mistake.</summary>
    public class ModInteractionTests : PipelineTestBase
    {
        private const string Silo = "<Structure Prefab=\"Silo\" />";

        private static string Theme(string id, string anchor)
        {
            return "<Theme Id=\"" + id + "\" Owner=\"SPRT\"><Anchor Ref=\"" + anchor + "\" /></Theme>";
        }

        // --- a mod that isn't there ---------------------------------------------------

        [Fact]
        public void AModThatIsNotLoadedGivesOneErrorHoweverManyPlacesNeedIt()
        {
            ContentRegistry registry = Load(
                "<Structure Prefab=\"H1\" Profile=\"Base/Building\" /><Structure Prefab=\"H2\" Profile=\"Base/Building\" /><Structure Prefab=\"H3\" Profile=\"Base/Building\" />"
                + "<Pool Id=\"Mine\"><Entry Ref=\"H1\" /><Entry Ref=\"H2\" /><Entry Ref=\"H3\" /></Pool>" + Theme("Y", "Mine"));

            // The structures, the pool entries for them and the theme whose anchor pool is left with nothing.
            ContentMessage error = Assert.Single(Log.Messages);
            Assert.Equal("this mod uses content of mod 'Base', which is not loaded, in 7 places, for example: Scrapyard/Manifest.xml: Structure 'H1': Profile=\"Base/Building\". "
                + "What needs it is not used; a structure or rule that only takes its loot or datapads from it stays and gets none. In a reference, what stands before '/' is the id of a mod", error.Text);
            Assert.Null(error.File);
            Assert.Empty(registry.Structures);
            Assert.Empty(registry.Pools);
            Assert.Empty(registry.Themes);
            Assert.Equal(5, registry.Disabled);
        }

        [Fact]
        public void APoolThatAlsoLostAnEntryToAnErrorIsStillSaidToBeEmpty()
        {
            Load("<Pool Id=\"Mine\"><Entry Ref=\"Base/Shed\" /><Entry Ref=\"Nope\" /></Pool><Pool Id=\"Other\"><Entry Ref=\"Base/Shed\" /><Entry Prefab=\"Hut\" MaxSlope=\"x\" /></Pool>");

            Assert.Equal(new[] { "Mine: entry 'Nope' is dropped: no structure or pool has the id 'Nope'", "Mine: none of its entries can be used, so it can never give a grid. It is not used",
                "Other: none of its entries can be used, so it can never give a grid. It is not used" },
                Errors.Where(m => m.Kind == "Pool").Select(m => m.Id + ": " + m.Text));
        }

        [Fact]
        public void EveryKindOfReferenceIntoAModThatIsNotLoadedIsPartOfThatError()
        {
            ContentRegistry registry = Load(
                "<Defaults Owner=\"SPRT\" Loot=\"Base/Loot\" Processing=\"Base/Strip\" />"
                + "<Structure Prefab=\"TakesTheDefault\" />"
                + "<Structure Prefab=\"NeedsASlot\" Processing=\"\"><Slot Ref=\"Base/Sheds\" Required=\"true\">" + Scatter + "</Slot></Structure>"
                + "<Structure Prefab=\"NeedsAProfile\" Processing=\"\"><Slot Ref=\"Own\" Profile=\"Base/Near\" /></Structure>"
                + "<LootRules Id=\"L\"><Rule Container=\"C\" Count=\"1\"><Block Type=\"CargoContainer\" /><Datapads From=\"Base/Stories\" /></Rule></LootRules>"
                + "<Pool Id=\"Mine\"><Entry Ref=\"TakesTheDefault\" /><Entry Ref=\"NeedsASlot\" /><Entry Ref=\"NeedsAProfile\" /><Entry Ref=\"Base/Silo\" /><Entry Prefab=\"Own\" Processing=\"\" Loot=\"L\" /></Pool>"
                + "<Theme Id=\"Y\"><Anchor Ref=\"Mine\" /><Slot Ref=\"Base/Sheds\">" + Scatter + "</Slot></Theme><Theme Id=\"Z\"><Anchor Ref=\"Base/Anchors\" /></Theme>");

            ContentMessage error = Assert.Single(Errors);
            Assert.StartsWith("this mod uses content of mod 'Base', which is not loaded, in 11 places, for example: Scrapyard/Manifest.xml: Defaults: Loot names 'Base/Loot'",
                error.Text);
            Assert.Empty(Warnings);

            // What doesn't need the mod is used.
            Assert.Equal(new[] { "A/Own" }, registry.Structures.Keys);
            Assert.Equal(new[] { "A/Own" }, registry.Pools["A/Mine"].Entries.Select(e => e.Ref));
            Assert.Equal(new[] { "A/Y" }, registry.Themes.Keys);
            Assert.Empty(registry.Themes["A/Y"].Slots);
            Assert.Null(registry.Themes["A/Y"].Loot);
            Assert.Null(registry.LootRuleSets["A/L"].Rules.Single().Datapads);
        }

        [Fact]
        public void AnErrorOfItsOwnIsStillSaidNextToAModThatIsNotLoaded()
        {
            Load("<Structure Prefab=\"S\"><Slot Ref=\"Base/Sheds\" Required=\"true\">" + Scatter + "</Slot><Slot Ref=\"Nope\" Required=\"true\">" + Scatter + "</Slot></Structure>"
                + "<Pool Id=\"P\"><Entry Ref=\"S\" /><Entry Prefab=\"Ok\" /></Pool>" + Theme("T", "P"));

            Assert.Equal(new[]
            {
                "this mod uses content of mod 'Base', which is not loaded, in 1 place: Scrapyard/Manifest.xml: Structure 'S': the Required slot for 'Base/Sheds'. "
                    + "What needs it is not used; a structure or rule that only takes its loot or datapads from it stays and gets none. In a reference, what stands before '/' is the id of a mod",
                "the Required slot for 'Nope' can't be placed: no structure or pool has the id 'Nope'. So this structure is not used either",
                "entry 'S' is dropped: 'S' is not used (see its error)",
            }, Errors.Select(m => m.Text));
        }

        private const string NeedsOpt = "this mod uses content of mod 'Opt', which is not loaded, in 1 place: Scrapyard/Manifest.xml: ";
        private const string NeedsOptEnd = ". What needs it is not used; a structure or rule that only takes its loot or datapads from it stays and gets none. "
            + "In a reference, what stands before '/' is the id of a mod";

        [Fact]
        public void ASkippedPoolExtensionThatNamesAStructureOfTheMissingModIsAnError()
        {
            Load("<Pool Id=\"Opt/Sheds\" Mode=\"Extend\"><Entry Ref=\"Silo\" /><Entry Ref=\"Opt/Barn\" /></Pool>");

            Assert.Equal("no loaded mod has the id 'Opt', so there is nothing to extend. The extension is skipped", Assert.Single(Warnings).Text);
            Assert.Equal(NeedsOpt + "Pool 'Opt/Sheds': entry 'Opt/Barn'" + NeedsOptEnd, Assert.Single(Errors).Text);
        }

        [Theory]
        [InlineData("<Slot Ref=\"Opt/Barn\" Required=\"true\">", "the Required slot for 'Opt/Barn'")]
        [InlineData("<Slot><Entry Ref=\"Opt/Barn\" />", "slot 1: entry 'Opt/Barn'")]
        public void ASkippedThemeExtensionThatNamesAStructureOfTheMissingModIsAnError(string slot, string place)
        {
            Load("<Theme Id=\"Opt/Farm\" Mode=\"Extend\">" + slot + Scatter + "</Slot></Theme>");

            Assert.Equal("no loaded mod has the id 'Opt', so there is nothing to extend. The extension is skipped", Assert.Single(Warnings).Text);
            Assert.Equal(NeedsOpt + "Theme 'Opt/Farm': " + place + NeedsOptEnd, Assert.Single(Errors).Text);
        }

        [Fact]
        public void ASkippedExtensionThatNamesNothingElseOfTheMissingModIsOnlyAWarning()
        {
            Load(Silo + "<Pool Id=\"Opt/Sheds\" Mode=\"Extend\"><Entry Ref=\"Silo\" /><Entry Prefab=\"Barn\" /></Pool>"
                + "<Theme Id=\"Opt/Farm\" Mode=\"Extend\"><Slot Ref=\"Silo\">" + Scatter + "</Slot><Slot><Entry Ref=\"Silo\" />" + Scatter + "</Slot></Theme>");

            Assert.Empty(Errors);
            Assert.Equal(new[] { "Pool", "Theme" }, Warnings.Select(m => m.Kind));
            Assert.All(Warnings, m => Assert.Equal("no loaded mod has the id 'Opt', so there is nothing to extend. The extension is skipped", m.Text));
        }

        [Fact]
        public void AModRejectedAtItsManifestIsKnownByItsIdAndCounted()
        {
            var files = new FakeContentFiles();
            files.AddFile(files.AddMod("Base folder"), ContentFileReader.ManifestPath, "<ScrapyardManifest SchemaVersion=\"2\" Id=\"Base\"><Structure Prefab=\"Silo\" /></ScrapyardManifest>");
            files.AddFile(files.AddMod("AddOn folder"), ContentFileReader.ManifestPath,
                "<ScrapyardManifest SchemaVersion=\"1\" Id=\"AddOn\"><Structure Prefab=\"Hut\" /><Pool Id=\"Base/Sheds\" Mode=\"Extend\"><Entry Ref=\"Hut\" /></Pool>" + Theme("Y", "Base/Silo") + "</ScrapyardManifest>");
            files.AddFile(files.AddMod("Copy folder"), ContentFileReader.ManifestPath, "<ScrapyardManifest SchemaVersion=\"1\" Id=\"AddOn\" />");
            files.AddFile(files.AddMod("NoId folder"), ContentFileReader.ManifestPath, "<ScrapyardManifest SchemaVersion=\"1\" />");
            files.AddMod("Not a Scrapyard mod");

            ContentRegistry registry = ContentLoader.Load(files, new Scrapyard.UnitTests.Prefabs.FakeGameData { AnyPrefab = true });
            var texts = registry.Log.Messages.Select(m => m.ToString()).ToList();

            Assert.Contains("ERROR Base: Scrapyard/Manifest.xml: SchemaVersion=\"2\": this engine reads SchemaVersion=\"1\" only. This mod's content is not used", texts);
            Assert.Contains("ERROR AddOn: this mod uses content of mod 'Base', whose content is not used (see its error), in 1 place: Scrapyard/Manifest.xml: Theme 'Y': the anchor, 'Base/Silo'. What needs it is not used; a structure or rule that only takes its loot or datapads from it stays and gets none", texts);
            Assert.Contains("WARNING AddOn: Scrapyard/Manifest.xml: Pool 'Base/Sheds': the content of mod 'Base' is not used (see its error), so there is nothing to extend. The extension is skipped", texts);
            Assert.EndsWith("3 mods left out", registry.Summary);
        }

        [Fact]
        public void AModWhoseContentCantBeBuiltIsKnownByItsIdToo()
        {
            var files = new FilesWithABrokenMod();
            files.AddFile(files.AddMod("Base folder"), ContentFileReader.ManifestPath, "<ScrapyardManifest SchemaVersion=\"1\" Id=\"Base\"><File>Scrapyard/More.xml</File></ScrapyardManifest>");
            files.AddFile(files.Mods[0], "Scrapyard/More.xml", "<ScrapyardContent />");
            files.AddFile(files.AddMod("AddOn folder"), ContentFileReader.ManifestPath,
                "<ScrapyardManifest SchemaVersion=\"1\" Id=\"AddOn\"><Structure Prefab=\"Hut\" Profile=\"Base/Building\" /></ScrapyardManifest>");

            ContentRegistry registry = ContentLoader.Load(files, new Scrapyard.UnitTests.Prefabs.FakeGameData { AnyPrefab = true });

            Assert.Contains(registry.Log.Messages, m => m.Mod == "Base" && m.Text.StartsWith("this mod's content is not used, because reading it failed unexpectedly"));
            Assert.Contains(registry.Log.Messages, m => m.Mod == "AddOn" && m.Text.StartsWith("this mod uses content of mod 'Base', whose content is not used (see its error)"));
            Assert.EndsWith("1 mod left out", registry.Summary);
        }

        // Hands out a content file the builder can't walk.
        private sealed class FilesWithABrokenMod : IContentFiles
        {
            private readonly FakeContentFiles _files = new FakeContentFiles();

            public IList<ContentMod> Mods
            {
                get { return _files.Mods; }
            }

            public ContentMod AddMod(string name)
            {
                return _files.AddMod(name);
            }

            public void AddFile(ContentMod mod, string path, string text)
            {
                _files.AddFile(mod, path, text);
            }

            public bool Exists(ContentMod mod, string path)
            {
                return _files.Exists(mod, path);
            }

            public string Read(ContentMod mod, string path)
            {
                return _files.Read(mod, path);
            }

            public T FromXml<T>(string xml)
            {
                T result = _files.FromXml<T>(xml);
                var content = result as ContentXml;
                if (content != null && !(result is ManifestXml))
                    content.Structures = null;
                return result;
            }
        }

        [Fact]
        public void ASecondModWithTheSameIdDoesNotCountAgainstTheFirst()
        {
            var files = new FakeContentFiles();
            files.AddFile(files.AddMod("One"), ContentFileReader.ManifestPath, "<ScrapyardManifest SchemaVersion=\"1\" Id=\"A\"><Structure Prefab=\"Lonely\" /></ScrapyardManifest>");
            files.AddFile(files.AddMod("Two"), ContentFileReader.ManifestPath, "<ScrapyardManifest SchemaVersion=\"1\" Id=\"A\" />");

            ContentRegistry registry = ContentLoader.Load(files, new Scrapyard.UnitTests.Prefabs.FakeGameData { AnyPrefab = true });

            // The first mod has no mistake, so it still hears what nothing refers to.
            ContentMessage error = Assert.Single(registry.Log.Messages, m => m.Severity == ContentSeverity.Error);
            Assert.Equal("Two", error.Mod);
            Assert.Equal("this mod has the same manifest Id as the mod 'One', which is loaded before it. Its content is not used; give it an Id of its own", error.Text);
            Assert.Equal("A", Assert.Single(registry.Log.Messages, m => m.Severity == ContentSeverity.Warning).Mod);
            Assert.EndsWith("1 mod left out", registry.Summary);
        }

        // --- who pays -----------------------------------------------------------------

        [Fact]
        public void WhatAModAddsToItsOwnPoolIsNotLeftOutForAnotherModsAnchor()
        {
            // B chose a pool that can come up empty for its anchor: that is B's mistake,
            // the same as when A had written the entry in the pool itself.
            ContentRegistry registry = Load(
                "<Structure Prefab=\"s\" /><Pool Id=\"N\" NothingWeight=\"1\"><Entry Ref=\"s\" /></Pool><Pool Id=\"P\"><Entry Ref=\"s\" /></Pool><Pool Id=\"P\" Mode=\"Extend\"><Entry Ref=\"N\" /></Pool>"
                + "<Structure Prefab=\"h\"><Slot Ref=\"P\">" + Scatter + "</Slot></Structure>" + Theme("T", "h"),
                Theme("U", "A/P"));

            ContentMessage error = Assert.Single(Errors);
            Assert.Equal("B", error.Mod);
            Assert.StartsWith("the anchor draws from pool 'A/N', which has a NothingWeight", error.Text);
            Assert.Equal(new[] { "A/s", "A/N" }, registry.Pools["A/P"].Entries.Select(e => e.Ref));
            Assert.False(registry.Themes.ContainsKey("B/U"));
        }

        [Fact]
        public void WhatAModAddsToItsOwnThemeCountsAsWrittenInIt()
        {
            ContentRegistry registry = Load(Silo + Theme("T", "Silo") + "<Theme Id=\"T\" Mode=\"Extend\"><Slot Ref=\"Nope\" Required=\"true\">" + Scatter + "</Slot></Theme>");

            Assert.Equal("the Required slot for 'Nope' can't be placed: no structure or pool has the id 'Nope'. So this theme is not used either", Assert.Single(Errors).Text);
            Assert.Empty(registry.Themes);
        }

        [Theory]
        [InlineData("<Slot Ref=\"Silo\" Required=\"true\" />", "slot 1: needs a placement")]
        [InlineData("<Slot Ref=\"Silo\" Required=\"true\" Count=\"x\">" + Scatter + "</Slot>", "slot 1: Count=\"x\"")]
        [InlineData("<Slot Ref=\"Silo\" Profile=\"Nope\">" + Scatter + "</Slot>", "slot 1: Profile=\"Nope\"")]
        public void ASlotAModAddsToItsOwnThemeCostsTheThemeWhateverIsWrongWithIt(string slot, string firstError)
        {
            ContentRegistry registry = Load(Silo + Theme("T", "Silo") + "<Theme Id=\"T\" Mode=\"Extend\">" + slot + "</Theme>");

            Assert.Equal(2, Errors.Count);
            Assert.StartsWith(firstError, Errors[0].Text);
            Assert.EndsWith("this theme is not used either", Errors[1].Text);
            Assert.Empty(Warnings);
            Assert.Empty(registry.Themes);
            Assert.Equal(1, registry.Disabled);
        }

        [Fact]
        public void AnExtensionOfItsOwnThemeThatOnlyLacksAModIsPartOfThatError()
        {
            ContentRegistry registry = Load(Silo + Theme("T", "Silo") + "<Theme Id=\"T\" Mode=\"Extend\"><Slot Ref=\"Silo\" Profile=\"X/Near\" /></Theme>");

            Assert.StartsWith("this mod uses content of mod 'X', which is not loaded, in 1 place: Scrapyard/Manifest.xml: Theme 'T': slot 1: Profile=\"X/Near\"",
                Assert.Single(Log.Messages).Text);
            Assert.Empty(registry.Themes);
        }

        [Fact]
        public void WhatAModsOwnExtensionOfAPoolLostCountsForThePool()
        {
            Load("<Pool Id=\"P\" /><Pool Id=\"P\" Mode=\"Extend\"><Entry Ref=\"X/S\" /><Entry Prefab=\"Hut\" MaxSlope=\"x\" /></Pool>" + Theme("T", "P"));

            Assert.Contains(Errors, m => m.Kind == "Pool" && m.Text == "none of its entries can be used, so it can never give a grid. It is not used");
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ThePlaceShownForAMissingModDoesNotDependOnTheLoadOrder(bool reversed)
        {
            string a = "A|<Structure Prefab=\"Ok\" /><Pool Id=\"P1\"><Entry Ref=\"B/Q\" /><Entry Ref=\"X/Other\" /><Entry Ref=\"Ok\" /></Pool>" + Theme("TA", "P1") + Theme("TB", "X/Anchors");
            string b = "B|<Pool Id=\"Q\"><Entry Ref=\"X/S\" /></Pool>";
            if (reversed)
                LoadNamed(b, a);
            else
                LoadNamed(a, b);

            Assert.Contains(Errors, m => m.Mod == "A" && m.Text.StartsWith("this mod uses content of mod 'X', which is not loaded, in 2 places, for example: Scrapyard/Manifest.xml: Pool 'P1': entry 'X/Other'"));
        }

        [Fact]
        public void AModIsNotToldItUsesAModItNeverNames()
        {
            LoadNamed("A|<Pool Id=\"P\"><Entry Ref=\"B/Q\" /></Pool>" + Theme("T", "P"), "B|<Pool Id=\"Q\"><Entry Ref=\"X/S\" /></Pool>");

            Assert.Equal(new[]
            {
                "entry 'B/Q' is dropped: 'B/Q' is not used: it needs content of mod 'X', which is not loaded",
                "none of its entries can be used, so it can never give a grid. It is not used",
                "the anchor can't be placed: 'P' is not used (see its error). A theme can't do without its anchor, so it is not used",
            }, Errors.Where(m => m.Mod == "A").Select(m => m.Text));
            Assert.StartsWith("this mod uses content of mod 'X'", Assert.Single(Errors, m => m.Mod == "B").Text);
        }

        [Theory]
        [InlineData("")]
        [InlineData(" Owner=\"X\"")]
        public void EveryExtensionOfATargetThatIsNotUsedCountsWheneverTheTargetWent(string owner)
        {
            // Without an Owner the theme is rejected before the mods are merged; with one, the validator takes it out for its anchor.
            ContentRegistry registry = LoadNamed("A|<Theme Id=\"T\"" + owner + "><Anchor Ref=\"Nope\" /></Theme>",
                "B|" + Silo + "<Theme Id=\"A/T\" Mode=\"Extend\"><Slot Ref=\"Silo\">" + Scatter + "</Slot></Theme><Theme Id=\"A/T\" Mode=\"Extend\"><Slot Ref=\"Silo\">" + Scatter + "</Slot></Theme>");

            Assert.Equal(2, Warnings.Count(m => m.Mod == "B" && m.Text.Contains("skipped")));
            Assert.Equal(3, registry.Disabled);
        }

        [Fact]
        public void NothingMoreIsSaidAboutTheSlotEntriesOfAStructureThatIsNotUsed()
        {
            Load("<Structure Prefab=\"S\" Processing=\"Nope\"><Slot><Entry Ref=\"Gone\" /><Entry Ref=\"X/Far\" />" + Scatter + "</Slot></Structure>");

            Assert.StartsWith("Processing names 'Nope'", Assert.Single(Log.Messages, m => m.Severity == ContentSeverity.Error).Text);
        }

        [Fact]
        public void AnEntryForAStructureLostToAnotherModsProfileIsSaidToBeDropped()
        {
            LoadNamed("A|<StructureProfile Id=\"f\" Processing=\"X/r\" /><Pool Id=\"P\"><Entry Ref=\"B/S\" /></Pool>" + Theme("T", "P"), "B|<Structure Prefab=\"S\" Profile=\"A/f\" />");

            Assert.Contains(Errors, m => m.Mod == "A" && m.Text == "entry 'B/S' is dropped: 'B/S' is not used (see its error)");
        }

        [Fact]
        public void ASlotPoolGoesWithTheExtensionItsSlotIsIn()
        {
            ContentRegistry registry = Load(
                Silo + "<Structure Prefab=\"Shed\" /><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Shed\">" + Scatter + "</Slot></Theme>",
                "<Theme Id=\"A/Farm\" Mode=\"Extend\"><Slot><Entry Prefab=\"Car\" />" + Scatter + "</Slot><Slot Ref=\"Nope\" Required=\"true\">" + Scatter + "</Slot></Theme>");

            Assert.Single(Errors);
            Assert.DoesNotContain(registry.Pools.Values, p => p.Generated);
        }

        [Fact]
        public void AThemeThatLacksAModSaysNothingAboutAStructureOfItsId()
        {
            Load(Silo + "<Structure Id=\"Farm\" Prefab=\"F\"><Slot Ref=\"Nope\" Required=\"true\">" + Scatter + "</Slot></Structure>"
                + "<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Z/Car\" Required=\"true\">" + Scatter + "</Slot></Theme>"
                + "<Pool Id=\"P\"><Entry Ref=\"Silo\" /><Entry Ref=\"Farm\" /></Pool>" + Theme("T", "P"));

            Assert.Contains(Errors, m => m.Text == "entry 'Farm' is dropped: 'Farm' is not used (see its error)");
            Assert.Contains(Errors, m => m.Text.StartsWith("this mod uses content of mod 'Z', which is not loaded, in 1 place: "));
        }

        [Theory]
        [InlineData("Nope, Z/r")]
        [InlineData("Z/r, Nope")]
        public void AStructureWithAWrongSetIsNotCoveredByAModItAlsoLacks(string processing)
        {
            Load("<Structure Prefab=\"S\" Processing=\"" + processing + "\" /><Pool Id=\"P\"><Entry Ref=\"S\" /></Pool>" + Theme("T", "P"));

            Assert.Contains(Errors, m => m.Text.StartsWith("Processing names 'Nope': no processing rule set has the id 'Nope'"));
            Assert.Contains(Errors, m => m.Kind == "Pool" && m.Text == "none of its entries can be used, so it can never give a grid. It is not used");
            Assert.Contains(Errors, m => m.Text.StartsWith("this mod uses content of mod 'Z', which is not loaded, in 1 place: "));
        }

        [Fact]
        public void APoolWhoseOnlyEntryNeverCountedIsNotCoveredByTheModThatEntryLacks()
        {
            Load("<Pool Id=\"P\"><Entry Ref=\"Z/S\" Weight=\"0\" /></Pool>" + Theme("T", "P"));

            Assert.Contains(Errors, m => m.Kind == "Pool" && m.Text == "none of its entries can be used, so it can never give a grid. It is not used");
        }

        [Fact]
        public void AnAnchorThatLacksAModDoesNotHideAWrongSlot()
        {
            Load("<Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"Z/S\" /><Slot Ref=\"Nope\" Required=\"true\">" + Scatter + "</Slot></Theme>");

            Assert.Contains(Errors, m => m.Text == "the Required slot for 'Nope' can't be placed: no structure or pool has the id 'Nope'. So this theme is not used either");
        }

        [Theory]
        [InlineData("<Theme Id=\"T\"><Anchor Ref=\"Silo\" /></Theme>")]
        [InlineData("<Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"Nope\" /></Theme>")]
        public void WhatAModAddsToItsOwnThemeIsNeverCountedOnItsOwn(string theme)
        {
            // Rejected for its missing Owner before the mods are merged, or taken out for its anchor after.
            ContentRegistry registry = Load(Silo + theme + "<Theme Id=\"T\" Mode=\"Extend\"><Slot Ref=\"Silo\">" + Scatter + "</Slot></Theme>"
                + "<Theme Id=\"A/T\" Mode=\"Extend\"><Slot Ref=\"Silo\" Required=\"true\" Profile=\"Nope\" /></Theme>");

            Assert.DoesNotContain(Warnings, m => m.Text.Contains("skipped"));
            Assert.Equal(1, registry.Disabled);
        }

        [Fact]
        public void EveryExtensionOfAThemeThatWasNeverWrittenCounts()
        {
            ContentRegistry registry = Load(Silo + "<Theme Id=\"T\" Mode=\"Extend\"><Slot Ref=\"Silo\" Required=\"true\" Profile=\"Nope\" /></Theme>"
                + "<Theme Id=\"T\" Mode=\"Extend\"><Slot Ref=\"Silo\" Required=\"true\" Profile=\"Nope\" /></Theme>"
                + "<Theme Id=\"T\" Mode=\"Extend\"><Slot Ref=\"Silo\">" + Scatter + "</Slot></Theme>");

            Assert.Equal(3, registry.Disabled);
            Assert.All(Errors.Where(m => m.Text.Contains("not used either")), m => Assert.EndsWith("this extension is not used either", m.Text));
            Assert.Equal("no theme has the id 'T', so there is nothing to extend. The extension is skipped", Assert.Single(Warnings, m => m.Text.Contains("skipped")).Text);
        }

        [Theory]
        [InlineData(0, 1, 2)]
        [InlineData(2, 1, 0)]
        [InlineData(1, 0, 2)]
        public void AnExtensionOfAThemeThatGoesIsToldSoInEveryLoadOrder(int first, int second, int third)
        {
            string[] mods =
            {
                "A|<Pool Id=\"p\"><Entry Ref=\"B/q\" /></Pool><Theme Id=\"t\" Owner=\"X\"><Anchor Ref=\"p\" /></Theme>",
                "B|<Pool Id=\"q\"><Entry Ref=\"nope\" /></Pool>",
                "C|<Theme Id=\"A/t\" Mode=\"Extend\"><Slot Ref=\"nope\" Required=\"true\">" + Scatter + "</Slot></Theme>",
            };

            ContentRegistry registry = LoadNamed(mods[first], mods[second], mods[third]);

            // Never "the theme itself stays" for a theme that goes.
            ContentMessage toC = Assert.Single(registry.Log.Messages, m => m.Mod == "C");
            Assert.Equal("this mod's extension is skipped: the theme of mod 'A' it adds to is not used (see its error)", toC.Text);
            Assert.EndsWith("5 errors, 1 warning, 4 disabled", registry.Summary);
        }

        [Fact]
        public void AnExtensionThatLosesARequiredSlotGoesAndTheThemeStays()
        {
            ContentRegistry registry = Load(Silo + Theme("t", "Silo"),
                "<Structure Prefab=\"u\" /><Theme Id=\"A/t\" Mode=\"Extend\"><Slot Ref=\"nope\" Required=\"true\">" + Scatter + "</Slot><Slot Ref=\"u\">" + Scatter + "</Slot></Theme>"
                + "<Theme Id=\"A/t\" Mode=\"Extend\"><Slot Ref=\"u\">" + Scatter + "</Slot></Theme>");

            Assert.Equal("the Required slot for 'nope' can't be placed: no structure or pool has the id 'nope'. So this extension of the theme is not used; the theme itself stays", Assert.Single(Errors).Text);
            Assert.Equal("B/u", registry.Themes["A/t"].Slots.Single().Ref);
            Assert.Equal(1, registry.Disabled);
        }

        [Fact]
        public void ACycleTwoModsCloseTogetherTellsEachAboutTheOther()
        {
            ContentRegistry registry = Load(
                Silo + "<Pool Id=\"Sheds\"><Entry Ref=\"Silo\" /></Pool><Pool Id=\"Anchors\"><Entry Ref=\"Silo\" /></Pool>" + Theme("Farm", "Anchors"),
                "<Pool Id=\"PA\"><Entry Prefab=\"A1\" /><Entry Ref=\"A/Sheds\" /></Pool><Pool Id=\"A/Anchors\" Mode=\"Extend\"><Entry Ref=\"PA\" /></Pool>",
                "<Pool Id=\"A/Sheds\" Mode=\"Extend\"><Entry Ref=\"A/Anchors\" /></Pool>");

            Assert.Equal(new[]
            {
                "B: the entry 'PA' this extension adds is left out: it closes a reference cycle ('A/Anchors' -> 'PA' -> 'A/Sheds' -> 'A/Anchors'; "
                    + "it is there only together with what mod 'C' adds to 'A/Sheds'), so it would lead back to itself without end",
                "C: the entry 'A/Anchors' this extension adds is left out: it closes a reference cycle ('A/Sheds' -> 'A/Anchors' -> 'B/PA' -> 'A/Sheds'; "
                    + "it is there only together with what mod 'B' adds to 'A/Anchors'), so it would lead back to itself without end",
            }, Errors.Select(m => m.Mod + ": " + m.Text).OrderBy(t => t));
            Assert.Single(registry.Pools["A/Anchors"].Entries);
            Assert.Single(registry.Pools["A/Sheds"].Entries);
        }

        [Fact]
        public void AnExtensionThatNamesItsOwnTargetClosesACycleOfOne()
        {
            Load(Silo + "<Pool Id=\"Sheds\"><Entry Ref=\"Silo\" /></Pool>" + Theme("Farm", "Sheds"), "<Pool Id=\"A/Sheds\" Mode=\"Extend\"><Entry Ref=\"A/Sheds\" /></Pool>");

            Assert.Equal("the entry 'A/Sheds' this extension adds is left out: it closes a reference cycle ('A/Sheds' -> 'A/Sheds'), so it would lead back to itself without end", Assert.Single(Errors).Text);
        }

        [Fact]
        public void ALongChainOfPoolsIsWalkedWithoutRunningOutOfStack()
        {
            var xml = new StringBuilder(Silo + Theme("T", "p0"));
            const int Length = 20000;
            for (int i = 0; i < Length; i++)
                xml.Append("<Pool Id=\"p" + i + "\"><Entry Ref=\"" + (i + 1 < Length ? "p" + (i + 1) : "Silo") + "\" /></Pool>");

            ContentRegistry registry = Load(xml.ToString());

            Assert.Empty(Log.Messages);
            Assert.Equal(Length, registry.Pools.Count);
        }

        // --- extensions ---------------------------------------------------------------

        [Fact]
        public void AnExtensionThatIsSkippedCountsAsDisabled()
        {
            ContentRegistry registry = Load(Silo + "<Pool Id=\"Sheds\"><Entry Ref=\"Silo\" /></Pool>" + Theme("Farm", "Sheds"),
                "<Pool Id=\"Sheds\" Mode=\"Extend\"><Entry Prefab=\"Hut\" /></Pool><Theme Id=\"Farm\" Mode=\"Extend\"><Slot Ref=\"Hut\">" + Scatter + "</Slot></Theme>");

            Assert.Empty(Errors);
            Assert.Equal(new[]
            {
                "no pool has the id 'Sheds' (mod 'A' has one of that id; to mean that one, write Id=\"A/Sheds\"), so there is nothing to extend. The extension is skipped",
                "no theme has the id 'Farm' (mod 'A' has one of that id; to mean that one, write Id=\"A/Farm\"), so there is nothing to extend. The extension is skipped",
            }, Warnings.Select(m => m.Text));
            Assert.EndsWith("0 errors, 2 warnings, 2 disabled", registry.Summary);
        }

        [Fact]
        public void AnExtensionThatGoesWithItsTargetCountsAsDisabled()
        {
            ContentRegistry registry = Load("<Pool Id=\"Sheds\"><Entry Ref=\"Nope\" /></Pool>", "<Pool Id=\"A/Sheds\" Mode=\"Extend\"><Entry Prefab=\"Hut\" /></Pool>");

            Assert.Equal("this mod's extension is skipped: the pool of mod 'A' it adds to is not used (see its error)", Assert.Single(Warnings).Text);
            Assert.Equal(2, registry.Disabled);
        }

        [Fact]
        public void AnExtensionWithNothingInItSaysSo()
        {
            Load(Silo + "<Pool Id=\"Sheds\"><Entry Ref=\"Silo\" /></Pool>" + Theme("Farm", "Sheds"), "<Pool Id=\"A/Sheds\" Mode=\"Extend\" /><Theme Id=\"A/Farm\" Mode=\"Extend\" />");

            Assert.Empty(Errors);
            Assert.Equal(new[] { "this extension has no entries, so it adds nothing", "this extension has no slots, so it adds nothing" }, Warnings.Select(m => m.Text));
        }

        [Fact]
        public void AnExtensionIsToldEverythingItCantSetAtOnce()
        {
            Load(Silo + Theme("Farm", "Silo"),
                "<Structure Prefab=\"Hut\" /><Theme Id=\"A/Farm\" Mode=\"Extend\" Weight=\"3\" Owner=\"SPRT\"><Anchor Ref=\"Hut\" /><Slot Ref=\"Hut\">" + Scatter + "</Slot></Theme>");

            Assert.Equal("Weight, Owner, <Anchor> can't be set by an extension; they belong to the theme that is extended. An extension only adds slots, and this one is not used", Assert.Single(Errors).Text);
        }

        [Fact]
        public void AnEntryIsARepeatByWhatItStandsFor()
        {
            Load(Silo + "<Structure Prefab=\"Hut\" /><Pool Id=\"P\"><Entry Ref=\"Hut\" /><Entry Ref=\"A/Hut\" /><Entry Ref=\"Silo\" /></Pool>"
                + "<Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"P\" /><Slot><Entry Ref=\"A/Silo\" /><Entry Ref=\"Silo\" />" + Scatter + "</Slot></Theme>",
                // Adding what the pool already has makes it more likely there, which an extension can't do by Weight.
                "<Pool Id=\"A/P\" Mode=\"Extend\"><Entry Ref=\"A/Hut\" /></Pool>");

            Assert.Empty(Errors);
            Assert.Equal(new[] { "'Hut' is listed more than once; use Weight to make an entry more likely", "slot 1: 'Silo' is listed more than once; use Weight to make an entry more likely" },
                Warnings.Select(m => m.Text));
        }

        // --- names in profiles and defaults -------------------------------------------

        [Fact]
        public void ANameInAProfileOrTheDefaultsIsCheckedAlsoWhenNothingTakesIt()
        {
            Load("<Defaults Loot=\"NoLoot\" Processing=\"Gone\" /><StructureProfile Id=\"Building\" Processing=\"Stripp\" Loot=\"BasicLoots\" />");

            Assert.Equal(new[]
            {
                "Defaults: Loot names 'NoLoot': no loot rule set has the id 'NoLoot'. What takes it from here gets no loot from it",
                "Defaults: Processing names 'Gone': no processing rule set has the id 'Gone'. A structure that takes it from here is not used",
                "StructureProfile: Loot names 'BasicLoots': no loot rule set has the id 'BasicLoots'. What takes it from here gets no loot from it",
                "StructureProfile: Processing names 'Stripp': no processing rule set has the id 'Stripp'. A structure that takes it from here is not used",
            }, Errors.Select(m => m.Kind + ": " + m.Text));
            Assert.Empty(Warnings);
        }

        [Fact]
        public void AStructureThatNothingRefersToStillHearsThatAnotherModsProfileCostIt()
        {
            ContentRegistry registry = Load("<StructureProfile Id=\"Prof\" Processing=\"Strip\" />", "<Structure Prefab=\"b\" Profile=\"A/Prof\" /><Structure Prefab=\"ok\" />" + Theme("T", "ok"));

            ContentMessage error = Assert.Single(Errors, m => m.Mod == "B");
            Assert.Equal("b", error.Id);
            Assert.Equal("is not used: the profile 'A/Prof' it takes its Processing from names 'A/Strip', which can't be used (see the error at mod 'A'). A pool entry for it is not used either", error.Text);
            Assert.False(registry.Structures.ContainsKey("B/b"));
        }

        // --- names that are written wrongly -------------------------------------------

        [Theory]
        [InlineData("/Building")]
        [InlineData("B/")]
        [InlineData(" Building")]
        [InlineData("B/Near/")]
        public void AProfileNameThatIsNoReferenceIsSaidAsSuch(string profile)
        {
            ContentRegistry registry = Load(Silo + "<Structure Prefab=\"Hut\" Profile=\"" + profile + "\" /><Pool Id=\"P\" Profile=\"" + profile + "\"><Entry Prefab=\"In\" /><Entry Ref=\"Silo\" /></Pool>"
                + "<Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Silo\" Profile=\"" + profile + "\">" + Scatter + "</Slot></Theme>");

            string expected = "Profile=\"" + profile + "\": expected an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end";
            Assert.Equal(new[]
            {
                expected,
                expected + ". The structures written in this pool without a Profile of their own are not used",
                "slot 1: " + expected,
                "slot 1 can't be used (see its error), and whether it is Required can't be told, so it is taken as Required and this theme is not used either",
            }, Errors.Select(m => m.Text));
            Assert.Equal(new[] { "A/Silo" }, registry.Structures.Keys);
        }

        [Fact]
        public void TheHintForALeftOutModIdDoesNotNameADefinitionThatIsRejected()
        {
            Load("<Structure Prefab=\"Shed\" MaxSlope=\"x\" />", "<Pool Id=\"Q\"><Entry Ref=\"Shed\" /><Entry Prefab=\"k\" /></Pool>" + Theme("T", "Q"));

            Assert.Contains(Errors, m => m.Mod == "B" && m.Text == "entry 'Shed' is dropped: no structure or pool has the id 'Shed'");
        }

        [Fact]
        public void AnIdOfADefinitionWrittenWithAModIdSaysWhatToWrite()
        {
            Load(Silo, "<Pool Id=\"B/Mine\"><Entry Prefab=\"Hut\" /></Pool><Structure Id=\"A/Silo\" Prefab=\"Silo\" /><Theme Id=\"A/Farm\"><Anchor Ref=\"Hut\" /></Theme>");

            Assert.Equal(new[]
            {
                "<Structure> number 1 of this file: Id=\"A/Silo\": expected a name without '/' or ',' and without spaces at the start or end. "
                    + "An id belongs to this mod, and of another mod's content only a pool or a theme can be added to (Mode=\"Extend\"); the rest is used as it is, or written anew in this mod",
                "<Pool> number 1 of this file: Id=\"B/Mine\": expected a name without '/' or ',' and without spaces at the start or end. "
                    + "Write Id=\"Mine\": the Id of a definition is written without the mod id; only a reference and the Id of an extension take one",
                "<Theme> number 1 of this file: Id=\"A/Farm\": expected a name without '/' or ',' and without spaces at the start or end. An id belongs to this mod; to add to another mod's theme, set Mode=\"Extend\"",
            }, Errors.Select(m => m.Text));
        }

        [Fact]
        public void AStructureIsNotLostWithoutAMessageWhenTwoPoolsOfOneIdNameMissingProfiles()
        {
            Load(Silo + "<Pool Id=\"P\" Profile=\"Nope\" Bogus=\"1\"><Entry Prefab=\"Shed\" /></Pool><Pool Id=\"P\" Mode=\"Extend\" Profile=\"Gone\"><Entry Ref=\"Silo\" /></Pool>");

            Assert.Contains(Errors, m => m.Id == "Shed" && m.Text == "Profile=\"Nope\" of pool 'P': no structure profile has the id 'Nope'");
        }
    }
}
