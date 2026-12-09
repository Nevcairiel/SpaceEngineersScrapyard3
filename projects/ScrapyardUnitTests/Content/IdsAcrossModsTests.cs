using System.Linq;
using Scrapyard.Engine.Content;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    /// <summary>
    /// Ids are local to a mod. A reference without a mod id means the mod's own definition
    /// and nothing else; another mod's is named as "ModId/Id".
    /// </summary>
    public class IdsAcrossModsTests : PipelineTestBase
    {
        private static string Theme(string id, string anchor)
        {
            return "<Theme Id=\"" + id + "\" Owner=\"SPRT\"><Anchor Ref=\"" + anchor + "\" /></Theme>";
        }

        [Fact]
        public void TwoModsThatWriteTheSamePrefabEachHaveTheirOwnStructure()
        {
            // The most common thing two independent add-ons do.
            ContentRegistry registry = Load(
                "<Pool Id=\"P\"><Entry Prefab=\"Shed\" MaxSlope=\"1\" /></Pool>" + Theme("T", "P"),
                "<Pool Id=\"P\"><Entry Prefab=\"Shed\" MaxSlope=\"2\" /></Pool>" + Theme("T", "P"));

            Assert.Empty(Log.Messages);
            Assert.Equal(1f, registry.Structures["A/Shed"].MaxSlope);
            Assert.Equal(2f, registry.Structures["B/Shed"].MaxSlope);
            Assert.Equal("B/Shed", registry.Pools["B/P"].Entries.Single().Ref);
            Assert.Equal("B/P", registry.Themes["B/T"].Anchor.Ref);
        }

        [Fact]
        public void AnotherModsDefinitionIsNamedWithItsModId()
        {
            ContentRegistry registry = Load(
                "<Structure Prefab=\"Shed\" /><Pool Id=\"P\"><Entry Ref=\"Shed\" /></Pool><LootRules Id=\"L\" /><ProcessingRules Id=\"R\" /><DatapadSet Id=\"D\" />" + Theme("T", "P"),
                "<Structure Prefab=\"b\" Loot=\"A/L\" Processing=\"A/R, R\"><Slot Ref=\"A/P\">" + Scatter + "</Slot></Structure><ProcessingRules Id=\"R\" />"
                + "<LootRules Id=\"L\"><Rule Container=\"Locker\" Fraction=\"0.5\"><Block Type=\"CargoContainer\" Subtype=\"LargeBlockLockers\" /><Datapads From=\"A/D\" /></Rule></LootRules>"
                + "<Pool Id=\"Q\"><Entry Ref=\"A/Shed\" /><Entry Ref=\"b\" /></Pool><Theme Id=\"T\" Owner=\"SPRT\" Loot=\"L\"><Anchor Ref=\"Q\" /></Theme>");

            Assert.Empty(Errors);
            Assert.Equal(new[] { "A/Shed", "B/b" }, registry.Pools["B/Q"].Entries.Select(e => e.Ref));
            Assert.Equal("A/P", registry.Structures["B/b"].Slots.Single().Ref);
            Assert.Equal("A/L", registry.Structures["B/b"].Loot);
            Assert.Equal(new[] { "A/R", "B/R" }, registry.Structures["B/b"].Processing);
            Assert.Equal("A/D", registry.LootRuleSets["B/L"].Rules.Single().Datapads.From);
            Assert.Equal("B/L", registry.Themes["B/T"].Loot);
        }

        [Fact]
        public void WithoutAModIdAReferenceNeverReachesAnotherMod()
        {
            // B's entry does not fall through to A's Shed; the message says how to mean it.
            ContentRegistry registry = Load(
                "<Structure Prefab=\"Shed\" /><LootRules Id=\"L\" />" + Theme("T", "Shed"),
                "<Pool Id=\"Q\"><Entry Ref=\"Shed\" /><Entry Prefab=\"b\" Loot=\"L\" /></Pool>" + Theme("T", "Q"));

            Assert.Equal(2, Errors.Count);
            Assert.All(Errors, m => Assert.Equal("B", m.Mod));
            Assert.Equal("Loot names 'L': no loot rule set has the id 'L' (mod 'A' has one of that id; to mean that one, write Loot=\"A/L\"). It gets no loot from it", Errors[0].Text);
            Assert.Equal("entry 'Shed' is dropped: no structure or pool has the id 'Shed' (mod 'A' has one of that id; to mean that one, write Ref=\"A/Shed\")", Errors[1].Text);
            Assert.Equal("B/b", registry.Pools["B/Q"].Entries.Single().Ref);
            Assert.Equal("", registry.Structures["B/b"].Loot);
        }

        [Fact]
        public void AReferenceIntoAModThatIsNotLoadedSaysSo()
        {
            ContentRegistry registry = Load("<Pool Id=\"Q\"><Entry Ref=\"Nope/Shed\" /><Entry Ref=\"A/Gone\" /><Entry Prefab=\"b\" /></Pool>" + Theme("T", "Q"),
                "<Pool Id=\"Q\"><Entry Ref=\"A/Gone\" /><Entry Prefab=\"b\" /></Pool>" + Theme("T", "Q"));

            Assert.Equal(new[]
            {
                "entry 'Gone' is dropped: no structure or pool has the id 'Gone'",
                "this mod uses content of mod 'Nope', which is not loaded, in 1 place: Scrapyard/Manifest.xml: Pool 'Q': entry 'Nope/Shed'. "
                + "What needs it is not used; a structure or rule that only takes its loot or datapads from it stays and gets none. In a reference, what stands before '/' is the id of a mod",
                "entry 'A/Gone' is dropped: mod 'A' has no structure or pool with the id 'Gone'",
            }, Errors.Select(m => m.Text).OrderBy(t => t.Contains("A/Gone")).ThenBy(t => t.Contains("Nope")));
            Assert.True(registry.Themes.ContainsKey("A/T"));
        }

        [Fact]
        public void ANameInAProfileMeansTheSetOfTheProfilesMod()
        {
            // B has sets of the same ids; the profile's names are A's all the same.
            ContentRegistry registry = Load(
                "<LootRules Id=\"L\" /><ProcessingRules Id=\"R\" /><StructureProfile Id=\"Prof\" Loot=\"L\" Processing=\"R\" /><Structure Prefab=\"a\" Profile=\"Prof\" />" + Theme("T", "a"),
                "<LootRules Id=\"L\" /><ProcessingRules Id=\"R\" /><Structure Prefab=\"b\" Profile=\"A/Prof\" /><Pool Id=\"P\" Profile=\"A/Prof\"><Entry Prefab=\"c\" /><Entry Ref=\"b\" /></Pool>"
                + Theme("T", "P"));

            Assert.Empty(Errors);
            Assert.Equal("A/L", registry.Structures["B/b"].Loot);
            Assert.Equal(new[] { "A/R" }, registry.Structures["B/b"].Processing);
            Assert.Equal("A/L", registry.Structures["B/c"].Loot);
            Assert.Equal(new[] { "A/R" }, registry.Structures["B/c"].Processing);
        }

        [Fact]
        public void AStructureThatGoesForAnotherModsProfileIsToldAtItsOwnModToo()
        {
            // The mistake is in A's profile; B must still hear why its entry is gone.
            ContentRegistry registry = Load(
                "<StructureProfile Id=\"Prof\" Processing=\"Nope\" />",
                "<Structure Prefab=\"b\" Profile=\"A/Prof\" /><Pool Id=\"PB\"><Entry Ref=\"b\" /><Entry Prefab=\"t\" /></Pool>" + Theme("T", "PB"));

            Assert.Equal(2, Errors.Count);
            Assert.Equal("A", Errors[0].Mod);
            Assert.Equal("StructureProfile", Errors[0].Kind);
            Assert.Equal("Processing names 'Nope': no processing rule set has the id 'Nope'. structure 'B/b' takes it from here and is not used, and neither is a pool entry for it", Errors[0].Text);

            // At the structure, which names nothing itself: one line, and none more for its pool entry.
            Assert.Equal("B", Errors[1].Mod);
            Assert.Equal("b", Errors[1].Id);
            Assert.Equal("is not used: the profile 'A/Prof' it takes its Processing from names 'A/Nope', which can't be used (see the error at mod 'A'). A pool entry for it is not used either", Errors[1].Text);
            Assert.Equal("B/t", registry.Pools["B/PB"].Entries.Single().Ref);
            Assert.Equal(1, registry.Disabled);
        }

        [Fact]
        public void AnotherModsPoolHearsWhyItsEntryIsGone()
        {
            ContentRegistry registry = Load(
                "<Structure Prefab=\"s\" Processing=\"Nope\" /><Pool Id=\"PA\"><Entry Ref=\"s\" /><Entry Prefab=\"u\" /></Pool>" + Theme("T", "PA"),
                "<Pool Id=\"PB\"><Entry Ref=\"A/s\" /><Entry Prefab=\"t\" /></Pool>" + Theme("T", "PB"));

            // A's own pool entry needs no second line; B's does.
            Assert.Equal(2, Errors.Count);
            Assert.Equal("A", Errors[0].Mod);
            Assert.Equal("Structure", Errors[0].Kind);
            Assert.Equal("B", Errors[1].Mod);
            Assert.Equal("PB", Errors[1].Id);
            Assert.Equal("entry 'A/s' is dropped: 'A/s' is not used (see its error)", Errors[1].Text);
            Assert.Equal("B/t", registry.Pools["B/PB"].Entries.Single().Ref);
            Assert.Equal("A/u", registry.Pools["A/PA"].Entries.Single().Ref);
        }

        [Fact]
        public void AnExtensionWithoutAModIdAddsToTheModsOwnPoolWhateverOtherModsHave()
        {
            ContentRegistry registry = Load(
                "<Pool Id=\"P\"><Entry Prefab=\"a\" /></Pool>" + Theme("T", "P"),
                "<Pool Id=\"P\"><Entry Prefab=\"b\" /></Pool><Pool Id=\"P\" Mode=\"Extend\"><Entry Prefab=\"c\" /></Pool>" + Theme("T", "P"));

            Assert.Empty(Log.Messages);
            Assert.Equal("A/a", registry.Pools["A/P"].Entries.Single().Ref);
            Assert.Equal(new[] { "B/b", "B/c" }, registry.Pools["B/P"].Entries.Select(e => e.Ref));
        }

        [Fact]
        public void AnAnchorLedToNothingCostsTheExtensionThatBroughtTheNothingIn()
        {
            // B's entry only leads to A's P2, which is fine; C's entry in P2 leads to "nothing".
            string a = "<Pool Id=\"P1\"><Entry Prefab=\"a\" /></Pool><Pool Id=\"P2\"><Entry Prefab=\"a2\" /></Pool>";
            const string b = "<Pool Id=\"A/P1\" Mode=\"Extend\"><Entry Ref=\"A/P2\" /></Pool>";
            const string c = "<Pool Id=\"P3\" NothingWeight=\"1\"><Entry Prefab=\"c\" /></Pool><Pool Id=\"A/P2\" Mode=\"Extend\"><Entry Ref=\"P3\" /></Pool>";

            foreach (string themes in new[] { Theme("TA", "P1") + Theme("TA2", "P2"), Theme("TA2", "P2") + Theme("TA", "P1"), Theme("TA", "P1") })
            {
                Log.Messages.Clear();
                ContentRegistry registry = Load(a + themes, b, c);

                var error = Assert.Single(Errors);
                Assert.Equal("C", error.Mod);
                Assert.Equal("A/P2", error.Id);
                Assert.StartsWith("the entry 'P3' this extension adds is left out: the anchor of theme 'A/TA", error.Text);
                Assert.Equal(new[] { "A/a", "A/P2" }, registry.Pools["A/P1"].Entries.Select(e => e.Ref));
                Assert.Equal("A/a2", registry.Pools["A/P2"].Entries.Single().Ref);
            }
        }

        [Fact]
        public void NothingIsCalledUnreferencedNextToAMistypedReference()
        {
            // "Nothing refers to Tower" would send the author the wrong way: the typo does.
            Load("<Structure Prefab=\"Tower\" /><Pool Id=\"Anchors\"><Entry Ref=\"Towr\" /><Entry Prefab=\"Hut\" /></Pool>" + Theme("T", "Anchors"),
                "<Structure Prefab=\"Lone\" />");

            Assert.Equal("entry 'Towr' is dropped: no structure or pool has the id 'Towr'", Assert.Single(Errors).Text);
            // A mod without an error still hears it.
            var warning = Assert.Single(Warnings);
            Assert.Equal("B", warning.Mod);
            Assert.Equal("Lone", warning.Id);
            Assert.Same(warning, Log.Messages.Last());
        }
    }
}
