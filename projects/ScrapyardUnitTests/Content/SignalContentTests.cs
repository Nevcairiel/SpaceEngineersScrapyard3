using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.UnitTests.Prefabs;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    public class SignalContentTests : PipelineTestBase
    {
        private const string Silo = "<Structure Prefab='Silo' />";
        private const string Custom = "<Signal Enabled='false' Label='Old site' Colour='#01aBcD' />";
        private const string Defaults = "<Defaults>" + Custom + "</Defaults>";

        private static string Theme(string signal = "", string id = "Farm")
        {
            return "<Theme Id='" + id + "' Owner='SPRT'><Anchor Ref='Silo' />" + signal + "</Theme>";
        }

        private SignalDef Read(string signal, string defaults = "", int warnings = 0)
        {
            ContentRegistry registry = Load(defaults + Silo + Theme(signal));
            Assert.Empty(Errors);
            Assert.Equal(0, registry.Disabled);
            Assert.Equal(warnings, Warnings.Count);
            return registry.Themes["A/Farm"].Signal;
        }

        private static void Check(SignalDef signal, bool enabled, string label, int colour)
        {
            Assert.Equal(enabled, signal.Enabled);
            Assert.Equal(label, signal.Label);
            Assert.Equal(colour, signal.Colour);
        }

        [Theory]
        [InlineData("")]
        [InlineData("<Signal />")]
        public void MissingAndEmptyInheritEverything(string signal)
        {
            Check(Read(signal), true, "Salvage", 0xFFC341);
            Check(Read(signal, Defaults), false, "Old site", 0x01ABCD);
        }

        [Theory]
        [InlineData("Enabled='true'", true, "Old site", 0x01ABCD)]
        [InlineData("Label='  Lost  Cargo  '", false, "Lost  Cargo", 0x01ABCD)]
        [InlineData("Colour='#000000'", false, "Old site", 0)]
        public void EachFieldCanBeOverriddenAlone(string field, bool enabled, string label, int colour)
        {
            Check(Read("<Signal " + field + " />", Defaults), enabled, label, colour);
        }

        [Theory]
        [InlineData("False")]
        [InlineData("0")]
        [InlineData("TRUE")]
        [InlineData(" true ")]
        [InlineData("")]
        public void BadSwitchInheritsEvenWhenTheInheritedValueIsFalse(string value)
        {
            string signal = "<Signal Enabled='" + value + "' Label='Keep' />";
            Check(Read(signal, Defaults, 1), false, "Keep", 0x01ABCD);
            Assert.Contains("Enabled", Assert.Single(Warnings).Text);
            Check(Read(signal, "", 1), true, "Keep", 0xFFC341);
        }

        [Theory]
        [InlineData("")]
        [InlineData("#123")]
        [InlineData("ABCDEF")]
        [InlineData("#abcdef00")]
        [InlineData("#abcdeg")]
        [InlineData("# 12345")]
        [InlineData("#１２３４５６")]
        public void BadColourInheritsWithoutAffectingOtherFields(string value)
        {
            Check(Read("<Signal Enabled='true' Label='Site' Colour='" + value + "' />", Defaults, 1), true, "Site", 0x01ABCD);
            Assert.Contains("Colour", Assert.Single(Warnings).Text);
        }

        [Theory]
        [InlineData("")]
        [InlineData(" &#160; ")]
        [InlineData("&#9;A")]
        [InlineData("A&#10;B")]
        [InlineData("A&#13;")]
        [InlineData("A&#x7F;B")]
        [InlineData("A&#x85;B")]
        [InlineData("A&#x200B;B")]
        [InlineData("A&#x2028;B")]
        [InlineData("A&#x2029;B")]
        [InlineData("A&#x202D;B")]
        [InlineData("A&#x202E;B")]
        public void BadLabelFallsBackAsOneField(string label)
        {
            Check(Read("<Signal Label='" + label + "' Colour='#ffffff' />", Defaults, 1), false, "Old site", 0xFFFFFF);
            Assert.Contains("Label", Assert.Single(Warnings).Text);
        }

        [Fact]
        public void LabelLimitIsInUtf8BytesAfterTrimming()
        {
            string limit = new string('é', 32);
            Assert.Equal(limit, Read("<Signal Label=' " + limit + " ' />").Label);
            Assert.Equal("Salvage", Read("<Signal Label='" + limit + "A' />", "", 1).Label);
            Assert.DoesNotContain(limit, Assert.Single(Warnings).Text);
            Assert.Equal("Épave A B", Read("<Signal Label='Épave\nA\tB' />").Label);
        }

        [Theory]
        [InlineData("&#0;")]
        [InlineData("&#x1F;")]
        public void InvalidXmlStillCostsTheFile(string reference)
        {
            ContentRegistry registry = Load(Silo + Theme("<Signal Label='" + reference + "' />"));
            Assert.NotEmpty(Errors);
            Assert.Empty(registry.Structures);
            Assert.Empty(registry.Themes);
        }

        [Fact]
        public void ASharedBadDefaultWarnsOnlyOnceAndTheThemeCanAlsoFallBack()
        {
            ContentRegistry registry = Load("<Defaults><Signal Label='Site' Colour='red' /></Defaults>" + Silo
                + Theme("<Signal Colour='blue' Enabled='false' />") + Theme("", "Other"));
            Assert.Empty(Errors);
            Assert.Equal(0, registry.Disabled);
            Assert.Equal(2, Warnings.Count);
            Assert.Single(Warnings, m => m.Kind == "Defaults" && m.Id == null);
            Assert.Single(Warnings, m => m.Kind == "Theme" && m.Id == "Farm");
            Assert.All(Warnings, m => Assert.True(m.Mod == "A" && m.File == ContentFileReader.ManifestPath && m.Text.Contains("Colour")));
            Check(registry.Themes["A/Farm"].Signal, false, "Site", 0xFFC341);
            Check(registry.Themes["A/Other"].Signal, true, "Site", 0xFFC341);
        }

        [Fact]
        public void TheThemeTakesItsOwnModsDefaultsAcrossFilesAndMods()
        {
            var files = new FakeContentFiles();
            ContentMod a = files.AddMod("A");
            ContentMod b = files.AddMod("B");
            files.AddFile(a, ContentFileReader.ManifestPath, "<ScrapyardManifest Id='A' SchemaVersion='1'>" + Silo
                + "<Theme Id='B/Farm' Mode='Extend'><Slot Ref='Silo'>" + Scatter + "</Slot></Theme></ScrapyardManifest>");
            files.AddFile(b, ContentFileReader.ManifestPath, "<ScrapyardManifest Id='B' SchemaVersion='1'>" + Defaults
                + "<File>" + TestContent.File1 + "</File></ScrapyardManifest>");
            files.AddFile(b, TestContent.File1, "<ScrapyardContent><Theme Id='Farm' Owner='SPRT'><Anchor Ref='A/Silo' />"
                + "<Signal Label='Site' Colour='bad' /></Theme></ScrapyardContent>");

            ContentRegistry registry = ContentLoader.Load(files, FakeGameData.For());
            ContentMessage warning = TestContent.OnlyWarning(registry.Log);
            Assert.Equal(TestContent.File1, warning.File);
            Assert.Equal("B", warning.Mod);
            Assert.Equal("Farm", warning.Id);
            ThemeDef theme = registry.Themes["B/Farm"];
            Assert.Single(theme.Slots);
            Check(theme.Signal, false, "Site", 0x01ABCD);
        }

        [Fact]
        public void DuplicatesInDefaultsLeaveTheModAndInheritAllBuiltIns()
        {
            Check(Read("", "<Defaults>" + Custom + "<Signal Label='Other' /></Defaults>", 1), true, "Salvage", 0xFFC341);
            Assert.Contains("inherited", Assert.Single(Warnings).Text);
        }

        [Fact]
        public void RepeatedSignalsInAListedFileWarnOnceAndLeaveTheManifestThemeAlone()
        {
            var files = new FakeContentFiles();
            ContentMod mod = files.AddMod("A");
            files.AddFile(mod, ContentFileReader.ManifestPath, "<ScrapyardManifest Id='A' SchemaVersion='1'>"
                + Defaults + Silo + Theme("<Signal Label='Keep' />", "Other")
                + "<File>" + TestContent.File1 + "</File></ScrapyardManifest>");
            files.AddFile(mod, TestContent.File1, "<ScrapyardContent>"
                + Theme("<Signal Enabled='true' /><Signal Label='X' /><Signal Colour='#FFFFFF' />")
                + "</ScrapyardContent>");

            ContentRegistry registry = ContentLoader.Load(files, FakeGameData.For());
            ContentMessage warning = TestContent.OnlyWarning(registry.Log);
            Assert.Equal(TestContent.File1, warning.File);
            Assert.Equal("Farm", warning.Id);
            Check(registry.Themes["A/Farm"].Signal, false, "Old site", 0x01ABCD);
            Check(registry.Themes["A/Other"].Signal, false, "Keep", 0x01ABCD);
        }

        [Fact]
        public void RepeatedSignalsStillRejectTheExtension()
        {
            ContentRegistry registry = Load(Silo + Theme(Custom)
                + "<Theme Id='Farm' Mode='Extend'><Signal /><Signal /><Signal /></Theme>");
            Assert.Contains("All copies are ignored", Assert.Single(Warnings).Text);
            Assert.Contains("<Signal> can't be set", Assert.Single(Errors).Text);
            Check(registry.Themes["A/Farm"].Signal, false, "Old site", 0x01ABCD);
        }

        [Fact]
        public void DuplicatesInAThemeDoNotAffectItsSibling()
        {
            ContentRegistry registry = Load(Defaults + Silo + Theme("<Signal Label='OK' />", "Other")
                + Theme("<Signal Enabled='true' /><Signal Label='X' Colour='#112233' />"));
            Assert.Equal("Farm", TestContent.OnlyWarning(Log).Id);
            Assert.Equal(0, registry.Disabled);
            Check(registry.Themes["A/Farm"].Signal, false, "Old site", 0x01ABCD);
            Check(registry.Themes["A/Other"].Signal, false, "OK", 0x01ABCD);
        }

        [Theory]
        [InlineData("Lable='X'", "")]
        [InlineData("VisibleRange='1'", "")]
        [InlineData("IntervalSeconds='1'", "")]
        [InlineData("", "text")]
        [InlineData("", "<![CDATA[hidden]]>")]
        [InlineData("", "<Range xmlns='u' />")]
        [InlineData("", "<Range><Signal Label='Inner' /></Range>")]
        public void UnknownInputOnlyCostsItself(string attributes, string child)
        {
            string signal = "\n<Signal Enabled='false' Label='X' " + attributes + ">" + child + "</Signal>";
            Check(Read(signal, "", 1), false, "X", 0xFFC341);
            ContentMessage warning = Assert.Single(Warnings);
            Assert.Equal(2, warning.Line);
            Assert.Equal("Farm", warning.Id);
            Check(Read("", "<Defaults>" + signal + "</Defaults>", 1), false, "X", 0xFFC341);
            Assert.Equal("Defaults", Assert.Single(Warnings).Kind);
        }

        [Fact]
        public void OnlyTheDuplicateSignalMarksAPath()
        {
            string xml = "<ScrapyardManifest><Defaults><Signal Enabled='false' Typo='x'>text<Range xmlns='u' /></Signal></Defaults>"
                + Theme("<Signal xmlns='u' /><Signal />") + Theme("<Signal /><Signal />", "Other") + "</ScrapyardManifest>";
            var bad = UnknownNameScan.Run(xml, "A", ContentFileReader.ManifestPath, Log);

            Assert.Equal("Theme[1]/Signal[0]", Assert.Single(bad));
            Assert.Empty(Errors);
            Assert.Equal(5, Warnings.Count);
            Assert.DoesNotContain(Warnings, m => m.Text.Contains("not used"));
        }

        [Fact]
        public void NamespacedSignalTakesNoPlaceAmongSiblings()
        {
            const string foreign = "<Signal xmlns='u' Enabled='false' />";
            Check(Read(foreign + "<Signal Label='A' />", "", 1), true, "A", 0xFFC341);
            Check(Read("", "<Defaults>" + foreign + "</Defaults>", 1), true, "Salvage", 0xFFC341);
        }

        [Theory]
        [InlineData("Farm", false)]
        [InlineData("A/Farm", false)]
        [InlineData("A/Farm", true)]
        public void ASignalRejectsOnlyTheExtension(string id, bool external)
        {
            string original = Silo + Theme(Custom);
            string extension = "<Theme Id='" + id + "' Mode='Extend'><Signal Enabled='true' />"
                + "<Slot Ref='A/Silo'>" + Scatter + "</Slot></Theme>";
            ContentRegistry registry = external ? Load(original, extension) : Load(original + extension);
            Assert.Contains("<Signal> can't be set", TestContent.OnlyError(Log).Text);
            Assert.Equal(1, registry.Disabled);
            Assert.Empty(registry.Themes["A/Farm"].Slots);
            Check(registry.Themes["A/Farm"].Signal, false, "Old site", 0x01ABCD);
        }

        [Theory]
        [InlineData("", 1)]
        [InlineData("<Signal />", 0)]
        public void OnlyRecognisedSignalsCountAsAnExtensionSetting(string extra, int slots)
        {
            ContentRegistry registry = Load(Silo + Theme() + "<Theme Id='Farm' Mode='Extend'><Signal xmlns='u' />" + extra
                + "<Slot Ref='Silo'>" + Scatter + "</Slot></Theme>");
            Assert.Single(Warnings);
            Assert.Equal(1 - slots, Errors.Count);
            Assert.Equal(slots, registry.Themes["A/Farm"].Slots.Count);
        }

        [Theory]
        [InlineData("<Defaults><Siganl /></Defaults>")]
        [InlineData("<Defaults Typo='X'><Signal /></Defaults>")]
        [InlineData("<Defaults><Signal /><Signal /></Defaults><Defaults />")]
        public void UnrelatedErrorsInDefaultsStillRejectTheMod(string defaults)
        {
            ContentRegistry registry = Load(defaults + Silo + Theme());
            Assert.NotEmpty(Errors);
            Assert.Empty(registry.Themes);
            Assert.Empty(registry.Structures);
        }
    }
}
