using System.Linq;
using Scrapyard.Engine.Content;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    /// <summary>
    /// An id belongs to the mod that defines it first. A later mod can't replace the
    /// definition, and what it wrote for its own never ends up meaning the other mod's.
    /// </summary>
    public class IdsAcrossModsTests : PipelineTestBase
    {
        private const string Taken = "mod 'A', which is loaded before this one, already has a ";

        [Fact]
        public void AnInlineEntryWhoseStructureFindsItsIdTakenIsLeftOut()
        {
            // B's entry would otherwise draw from A's pool, and B's anchor reach "nothing".
            ContentRegistry registry = Load(
                "<Pool Id=\"X\" NothingWeight=\"1\"><Entry Prefab=\"a\" /></Pool>",
                "<Pool Id=\"Q\"><Entry Prefab=\"X\" /><Entry Prefab=\"b\" /></Pool><Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"Q\" /></Theme>");

            Assert.Equal(2, Errors.Count);
            Assert.StartsWith(Taken + "pool with this id", Errors[0].Text);
            Assert.Equal("Structure", Errors[0].Kind);
            Assert.Equal("B", Errors[1].Mod);
            Assert.Equal("Q", Errors[1].Id);
            Assert.Equal("entry 'X' is dropped: this mod's 'X' is not used (see its error)", Errors[1].Text);
            Assert.Equal("b", registry.Pools["Q"].Entries.Single().Ref);
            Assert.True(registry.Themes.ContainsKey("T"));
            Assert.Equal(1, registry.Disabled);
        }

        [Fact]
        public void AnEntryInASlotWhoseStructureFindsItsIdTakenIsLeftOut()
        {
            ContentRegistry registry = Load(
                "<Pool Id=\"X\"><Entry Prefab=\"a\" /></Pool>",
                "<Structure Prefab=\"h\"><Slot><Entry Prefab=\"X\" /><Entry Prefab=\"b\" />" + Scatter + "</Slot></Structure>"
                + "<Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"h\" /></Theme>");

            Assert.Equal(2, Errors.Count);
            Assert.Equal("slot 1: entry 'X' is dropped: this mod's 'X' is not used (see its error)", Errors[1].Text);
            Assert.Equal("b", registry.Structures["h"].Slots.Single().OwnPool.Entries.Single().Ref);
        }

        [Fact]
        public void AReferenceToTheModsOwnDefinitionThatFoundItsIdTakenLeadsNowhere()
        {
            // B wrote a pool X and meant it; A's structure X is not what its theme asked for.
            ContentRegistry registry = Load(
                "<Structure Prefab=\"X\" /><Theme Id=\"A1\" Owner=\"SPRT\"><Anchor Ref=\"X\" /></Theme>",
                "<Pool Id=\"X\"><Entry Prefab=\"c\" /></Pool><Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"X\" /></Theme>");

            Assert.Equal(2, Errors.Count);
            Assert.StartsWith(Taken + "structure with this id", Errors[0].Text);
            Assert.Equal("Theme", Errors[1].Kind);
            Assert.Contains("this mod's 'X' is not used (see its error)", Errors[1].Text);
            Assert.Equal("A1", registry.Themes.Keys.Single());
            Assert.Equal(2, registry.Disabled);
        }

        [Fact]
        public void ASetOfTheModsOwnThatFoundItsIdTakenIsNotStoodInFor()
        {
            ContentRegistry registry = Load(
                "<LootRules Id=\"L\" /><ProcessingRules Id=\"S\" /><Structure Prefab=\"a\" Loot=\"L\" Processing=\"S\" /><Theme Id=\"A1\" Owner=\"SPRT\"><Anchor Ref=\"a\" /></Theme>",
                "<LootRules Id=\"L\" /><ProcessingRules Id=\"S\" /><Structure Prefab=\"b\" Loot=\"L\" /><Structure Prefab=\"c\" Processing=\"S\" />"
                + "<Pool Id=\"P\"><Entry Ref=\"b\" /><Entry Ref=\"c\" /></Pool><Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"P\" /></Theme>");

            // The loot is only lost; the structure without its processing is not used.
            Assert.Equal("", registry.Structures["b"].Loot);
            Assert.False(registry.Structures.ContainsKey("c"));
            Assert.Equal("L", registry.Structures["a"].Loot);
            Assert.Equal(4, Errors.Count);
            Assert.All(Errors, m => Assert.Equal("B", m.Mod));
        }

        [Fact]
        public void NothingIsCalledUnreferencedNextToAMistypedReference()
        {
            // "Nothing refers to Tower" would send the author the wrong way: the typo does.
            Load("<Structure Prefab=\"Tower\" /><Pool Id=\"Anchors\"><Entry Ref=\"Towr\" /><Entry Prefab=\"Hut\" /></Pool>"
                + "<Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"Anchors\" /></Theme>",
                "<Structure Prefab=\"Lone\" />");

            Assert.Equal("entry 'Towr' is dropped: no structure or pool has the id 'Towr'", Assert.Single(Errors).Text);
            // A mod without an error still hears it.
            var warning = Assert.Single(Warnings);
            Assert.Equal("B", warning.Mod);
            Assert.Equal("Lone", warning.Id);
            Assert.Same(warning, Log.Messages.Last());
        }

        [Fact]
        public void AnotherModsPoolHearsWhyItsEntryIsGone()
        {
            ContentRegistry registry = Load(
                "<Structure Prefab=\"s\" Processing=\"Nope\" />",
                "<Pool Id=\"PB\"><Entry Ref=\"s\" /><Entry Prefab=\"t\" /></Pool><Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"PB\" /></Theme>");

            Assert.Equal(2, Errors.Count);
            Assert.Equal("A", Errors[0].Mod);
            Assert.Equal("B", Errors[1].Mod);
            Assert.Equal("PB", Errors[1].Id);
            Assert.StartsWith("entry 's' is dropped: 's' is not used", Errors[1].Text);
            Assert.Equal("t", registry.Pools["PB"].Entries.Single().Ref);
        }
    }
}
