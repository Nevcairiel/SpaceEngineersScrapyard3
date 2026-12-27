using System;
using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Reports;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    /// <summary>
    /// A name the schema doesn't have normally costs the part it is written in.
    /// SignalContentTests covers the field-by-field fallback inside Signal.
    /// </summary>
    public class UnknownNameEffectTests : PipelineTestBase
    {
        private ModContent Build(string inManifest, string inFile1 = null)
        {
            return TestContent.Build(Log, inManifest, inFile1);
        }

        private const string EntryCost = ". The entry is left out, with the structure if it defines one";

        private void AssertOneUnknownNameError(string name, string cost = UnknownNameScan.NotUsed)
        {
            ContentMessage message = TestContent.OnlyError(Log);
            Assert.Contains(name, message.Text);
            Assert.EndsWith(cost, message.Text);
        }

        [Fact]
        public void OnAPoolRejectsThePool()
        {
            ModContent content = Build("<Pool Id=\"Sheds\" NothingWieght=\"10\"><Entry Prefab=\"Shed\" /></Pool>");

            AssertOneUnknownNameError("NothingWieght");
            Assert.Empty(content.Pools);
            Assert.True(content.IsRejected("Pool", "Sheds"));
            // The structure written in it is a structure in its own right.
            Assert.Equal("Shed", content.Structures.Single().Id);
        }

        [Fact]
        public void OnARefEntryDropsTheEntryOnly()
        {
            ModContent content = Build("<Pool Id=\"P\"><Entry Ref=\"A\" Wieght=\"0.1\" /><Entry Ref=\"B\" /></Pool>");

            AssertOneUnknownNameError("Wieght", EntryCost);
            Assert.Equal("Scrap/B", content.Pools.Single().Def.Entries.Single().Ref);
        }

        [Fact]
        public void OnAnInlineEntryRejectsThatStructureOnly()
        {
            ModContent content = Build("<Pool Id=\"P\"><Entry Prefab=\"A\" MaxSlop=\"5\" /><Entry Prefab=\"B\" /></Pool>");

            AssertOneUnknownNameError("MaxSlop", EntryCost);
            Assert.Equal("B", content.Structures.Single().Id);
            Assert.True(content.IsRejected("Structure", "A"));
            Assert.Single(content.Pools);
        }

        [Fact]
        public void InTheSecondOfTwoPoolsHitsThatOne()
        {
            // The place in the file decides, also across the manifest and a listed file.
            ModContent content = Build("<Pool Id=\"M1\"><Entry Ref=\"A\" /></Pool>",
                "<Pool Id=\"F1\"><Entry Ref=\"A\" /></Pool><Structure Prefab=\"S\" /><Pool Id=\"F2\" Wieght=\"1\"><Entry Ref=\"A\" /></Pool><Pool Id=\"F3\"><Entry Ref=\"A\" /></Pool>");

            Assert.Equal(TestContent.File1, TestContent.OnlyError(Log).File);
            Assert.Equal(new[] { "M1", "F1", "F3" }, content.Pools.Select(p => p.Id));
        }

        [Fact]
        public void OnAStructureRejectsIt()
        {
            ModContent content = Build("<Structure Prefab=\"Silo\" ForceStatik=\"true\" /><Structure Prefab=\"Shed\"><Pivot x=\"0\" y=\"0\" z=\"0\" w=\"1\" /></Structure><Structure Prefab=\"Fine\" />");

            Assert.Equal(2, Log.ErrorCount);
            Assert.Equal("Fine", content.Structures.Single().Id);
        }

        [Fact]
        public void InASlotMakesTheSlotUnusableAndKeepsItsOwner()
        {
            ModContent content = Build("<Structure Prefab=\"Silo\">"
                + "<Slot Ref=\"A\" Chanse=\"0.5\">" + Scatter + "</Slot>"
                + "<Slot Ref=\"B\"><Scatter Distance=\"5\" Yav=\"90\" /></Slot>"
                + "<Slot Ref=\"C\">" + Scatter + "<Conditions><Planet Allowed=\"Mars\" /></Conditions></Slot>"
                + "<Slot Ref=\"D\">" + Scatter + "</Slot></Structure>");

            Assert.Equal(3, Log.ErrorCount);
            RawStructure silo = content.Structures.Single();
            Assert.Equal(new[] { true, true, true, false }, silo.Slots.Select(s => s.Invalid));
        }

        [Fact]
        public void OnAnEntryInASlotDropsThatEntryOnly()
        {
            ModContent content = Build("<Structure Prefab=\"Silo\"><Slot><Entry Ref=\"A\" Wieght=\"2\" /><Entry Ref=\"B\" />" + Scatter + "</Slot></Structure>");

            AssertOneUnknownNameError("Wieght", EntryCost);
            RawSlot slot = content.Structures.Single().Slots.Single();
            Assert.False(slot.Invalid);
            Assert.Equal("Scrap/B", slot.Def.OwnPool.Entries.Single().Ref);
        }

        [Fact]
        public void ARequiredSlotWithAnUnknownNameTakesItsOwnerWithIt()
        {
            ContentRegistry registry = Load("<Structure Prefab=\"Silo\" /><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Silo\" Required=\"true\" Spasing=\"2\">" + Scatter + "</Slot></Theme>");

            Assert.Equal(2, Errors.Count);
            Assert.Empty(registry.Themes);
        }

        [Fact]
        public void AMistypedRequiredCostsTheSlotOnly()
        {
            // "Requried" is an unknown name, so the slot is left out. Its owner stays: a
            // mistyped name doesn't make a slot Required (decided by the maintainer).
            ContentRegistry registry = Load("<Structure Prefab=\"Silo\" /><Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Silo\" Requried=\"true\">" + Scatter + "</Slot></Theme>");

            Assert.Single(Errors);
            Assert.Empty(registry.Themes["A/Farm"].Slots);
        }

        [Theory]
        [InlineData("<Theme Id=\"Farm\" Owner=\"SPRT\" Wieght=\"2\"><Anchor Ref=\"A\" /></Theme>")]
        [InlineData("<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"A\" Chanse=\"1\" /></Theme>")]
        [InlineData("<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"A\" /><Condition /></Theme>")]
        [InlineData("<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"A\" /><Conditions><Atmosfere>Any</Atmosfere></Conditions></Theme>")]
        public void OnAThemeOrItsAnchorRejectsTheTheme(string xml)
        {
            ModContent content = Build(xml);

            Assert.Contains(" is not used", TestContent.OnlyError(Log).Text);
            Assert.Empty(content.Themes);
            Assert.True(content.IsRejected("Theme", "Farm"));
        }

        [Fact]
        public void TwoAnchorsRejectTheTheme()
        {
            ModContent content = Build("<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"A\" /><Anchor Ref=\"B\" /></Theme>");

            Assert.Contains("<Anchor> appears more than once in <Theme>", TestContent.OnlyError(Log).Text);
            Assert.Empty(content.Themes);
        }

        [Fact]
        public void InALootRuleSet()
        {
            const string block = "<Block Type=\"CargoContainer\" />";
            ModContent content = Build(
                "<LootRules Id=\"SetLevel\" Mod=\"x\"><Rule Container=\"C\" Count=\"1\">" + block + "</Rule></LootRules>"
                + "<LootRules Id=\"RuleLevel\"><Rule Container=\"C\" Cuont=\"1\" Count=\"1\">" + block + "</Rule><Rule Container=\"D\" Count=\"1\">" + block + "</Rule>"
                + "<Rule Container=\"E\" Count=\"1\"><Block Type=\"X\" Subtipe=\"Y\" /></Rule></LootRules>"
                + "<LootRules Id=\"DatapadLevel\"><Rule Container=\"C\" Count=\"1\">" + block + "<Datapads From=\"S\" Chanse=\"0.2\" /></Rule></LootRules>");

            Assert.Equal(4, Log.ErrorCount);
            Assert.True(content.IsRejected("LootRules", "SetLevel"));
            Assert.Equal(new[] { "RuleLevel", "DatapadLevel" }, content.LootRuleSets.Select(s => s.Id));
            Assert.Equal("D", content.LootRuleSets[0].Rules.Single().Container);
            // The rule keeps its loot and drops no datapads.
            LootRule rule = content.LootRuleSets[1].Rules.Single();
            Assert.Equal("C", rule.Container);
            Assert.Null(rule.Datapads);
        }

        [Fact]
        public void InADatapadSetOrProcessingRules()
        {
            ModContent content = Build(
                "<DatapadSet Id=\"Stories\"><Datapad Title=\"A\" Wieght=\"2\">Text</Datapad><Datapad Title=\"B\">Text</Datapad></DatapadSet>"
                + "<DatapadSet Id=\"Bad\" Weight=\"1\"><Datapad Title=\"A\">Text</Datapad></DatapadSet>"
                + "<ProcessingRules Id=\"Strip\"><RemoveBlocks Nmae=\"X\" Type=\"Beacon\" /><RemoveBlocks Type=\"Antenna\" /></ProcessingRules>"
                + "<ProcessingRules Id=\"Bad\"><RemoveBlock Type=\"Beacon\" /></ProcessingRules>");

            // A datapad is left out on its own; a processing rule takes its set with it.
            Assert.Equal(6, Log.ErrorCount);
            Assert.Equal("B", content.DatapadSets.Single().Entries.Single().Title);
            Assert.Empty(content.ProcessingRuleSets);
            Assert.True(content.IsRejected("DatapadSet", "Bad"));
            Assert.True(content.IsRejected("ProcessingRules", "Bad"));
            Assert.True(content.IsRejected("ProcessingRules", "Strip"));
        }

        [Fact]
        public void DirectlyInAFilesRootRejectsNothing()
        {
            ModContent content = Build("", "<Strukture Prefab=\"X\" /><Structure Prefab=\"Silo\" />");

            ContentMessage message = TestContent.OnlyError(Log);
            Assert.Equal("unknown element <Strukture> in <ScrapyardContent>", message.Text);
            Assert.Equal("Silo", content.Structures.Single().Id);
        }

        [Theory]
        [InlineData("<Default Owner=\"SPRT\" Processing=\"Strip\" />")]
        [InlineData("<Defaults xmlns=\"urn:x\" Owner=\"SPRT\" />")]
        [InlineData("<Strukture Prefab=\"X\" />")]
        public void WhatIsNotReadInTheManifestMayBeTheDefaultsSoTheModIsLeftOut(string xml)
        {
            // Every structure would otherwise lose the Processing the author gave it.
            ModFiles files = TestContent.Read(Log, "Scrap", xml + "<Structure Prefab=\"Silo\" />");

            Assert.Null(DefinitionBuilder.Build(files, Log));
            Assert.Equal(2, Log.ErrorCount);
            Assert.Equal("Defaults", Log.Messages[1].Kind);
            Assert.StartsWith("an element of the manifest is not read (see above) and the mod has no <Defaults>", Log.Messages[1].Text);
        }

        [Fact]
        public void WithDefaultsReadAnUnknownElementInTheManifestRejectsNothing()
        {
            ModContent content = Build("<Defaults Owner=\"SPRT\" /><Strukture Prefab=\"X\" /><Structure Prefab=\"Silo\" />");

            Assert.Contains("unknown element <Strukture>", TestContent.OnlyError(Log).Text);
            Assert.Equal("Silo", content.Structures.Single().Id);
        }

        [Fact]
        public void InAnInlineEntrysConditionsDropsTheEntryAndKeepsItsStructure()
        {
            // The conditions are the entry's, exactly as a wrong value in them is.
            ModContent content = Build("<Pool Id=\"P\"><Entry Prefab=\"a\"><Conditions><Bogus /></Conditions></Entry><Entry Prefab=\"b\" /></Pool>");

            AssertOneUnknownNameError("Bogus", ". The entry is left out");
            Assert.Equal(new[] { "a", "b" }, content.Structures.Select(s => s.Id));
            Assert.Equal("Scrap/b", content.Pools.Single().Def.Entries.Single().Ref);
        }

        [Theory]
        [InlineData("<Pool Ix=\"P\"><Entry Ref=\"a\" /></Pool>")]
        [InlineData("<Structure Prefba=\"x\" />")]
        [InlineData("<Pool Id=\"P\"><Entry Reff=\"a\" /><Entry Ref=\"b\" /></Pool>")]
        [InlineData("<Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"a\" /><Slot Reff=\"a\">" + Scatter + "</Slot></Theme>")]
        public void AMistypedAttributeThatIsNeededGivesOneError(string xml)
        {
            // Not also "needs a ...": the attribute is there, under a wrong name.
            Build(xml);

            Assert.StartsWith("unknown attribute", TestContent.OnlyError(Log).Text.Replace("<Entry>: ", "").Replace("<Slot>: ", ""));
        }

        [Fact]
        public void ADefinitionWithoutAnIdIsPointedAtByItsPlace()
        {
            Build("<Pool Id=\"A\"><Entry Ref=\"x\" /></Pool><Pool NothingWeight=\"1\"><Entry Ref=\"x\" /></Pool><Structure Profile=\"B\" />"
                + "<Pool Id=\"C\"><Entry Ref=\"x\" /><Entry Prefab=\"\" /></Pool>");

            Assert.Equal(3, Log.ErrorCount);
            Assert.Equal("<Structure> number 1 of this file: a structure needs a Prefab", Log.Messages[0].Text);
            Assert.StartsWith("<Pool> number 2 of this file: Id is missing: expected a name", Log.Messages[1].Text);
            Assert.Equal("<Entry> number 2 in <Pool> number 3 of this file: a structure needs a Prefab", Log.Messages[2].Text);
            Assert.All(Log.Messages, m => Assert.Null(m.Id));
        }

        [Theory]
        [InlineData("<Structure Prefab=\"h\" Id=\"a/b\"><Slot><Entry Prefab=\"car\" />" + Scatter + "</Slot></Structure>")]
        [InlineData("<Pool><Entry Prefab=\"car\" /></Pool>")]
        [InlineData("<Theme><Anchor><Entry Prefab=\"car\" /></Anchor></Theme>")]
        [InlineData("<Theme><Anchor Ref=\"x\" /><Slot><Entry Prefab=\"car\" />" + Scatter + "</Slot></Theme>")]
        [InlineData("<Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"x\" /><Slot Ref=\"y\"><Entry Prefab=\"car\" />" + Scatter + "</Slot></Theme>")]
        public void AStructureWrittenInWhatIsNotReadIsStillDefined(string xml)
        {
            // It is a structure in its own right; a reference to it must not say it doesn't exist.
            ModContent content = Build(xml + "<Pool Id=\"P\"><Entry Ref=\"car\" /></Pool>");

            Assert.Equal(1, Log.ErrorCount);
            Assert.Equal("car", content.Structures.Single().Id);
        }

        [Fact]
        public void ANameTheScanCantTellFromXmlDoesNotMisplaceWhatFollows()
        {
            // The first tag was once taken for text, and every later mistake judged in the wrong place.
            ModContent content = Build("<Pool Id=\"P2\" a\u00B7b=\"1\"><Entry Ref=\"x\" /></Pool><Pool Id=\"P3\"><Entry Prefab=\"c\" Wieght=\"3\" /><Entry Ref=\"x\" /></Pool>");

            Assert.Equal(2, Log.ErrorCount);
            Assert.Equal("unknown attribute 'a\u00B7b'" + UnknownNameScan.NotUsed, Log.Messages[0].Text);
            Assert.Equal("<Entry>: unknown attribute 'Wieght'" + EntryCost, Log.Messages[1].Text);
            Assert.Equal("P3", content.Pools.Single().Id);
            // The entry goes with its structure when the values are resolved.
            Assert.True(content.IsRejected("Structure", "c"));
        }

        [Theory]
        [InlineData("A &amp; B", "A & B")]
        [InlineData("A &#38; B &#x26; C", "A & B & C")]
        public void ADefinitionIsNamedByItsIdAsRead(string written, string read)
        {
            ContentRegistry registry = Load("<Structure Prefab=\"" + written + "\" Foo=\"1\" />");

            ContentMessage error = Errors.Single();
            Assert.Equal(read, error.Id);
            Assert.Equal("unknown attribute 'Foo'" + UnknownNameScan.NotUsed, error.Text);
            Assert.Contains("1. Structure " + read + "\n", ContentReports.Errors(Log, null, null).Text);
            // The inventory lists the error under the definition it rejects.
            string inventory = ContentReports.Inventory(registry).Text;
            int at = inventory.IndexOf("REJECTED  A/" + read, StringComparison.Ordinal);
            Assert.True(at >= 0, inventory);
            Assert.Contains("unknown attribute 'Foo'", inventory.Substring(at).Split('\n')[1]);
        }

        [Theory]
        [InlineData("Id", "&amp;", "&")]
        [InlineData("Id", "&lt;", "<")]
        [InlineData("Id", "&gt;", ">")]
        [InlineData("Id", "&quot;", "\"")]
        [InlineData("Id", "&apos;", "'")]
        [InlineData("Prefab", "&amp;", "&")]
        [InlineData("Prefab", "&lt;", "<")]
        [InlineData("Prefab", "&gt;", ">")]
        [InlineData("Prefab", "&quot;", "\"")]
        [InlineData("Prefab", "&apos;", "'")]
        public void EachPredefinedEntityInAnIdOrPrefabIsReadInTheScansMessage(string attribute, string written, string read)
        {
            string xml = attribute == "Id"
                ? "<Pool Id=\"x" + written + "y\" Foo=\"1\"><Entry Prefab=\"S\" /></Pool>"
                : "<Structure Prefab=\"x" + written + "y\" Foo=\"1\" />";
            Load(xml);

            ContentMessage scan = Assert.Single(Errors, m => m.Text.StartsWith("unknown attribute 'Foo'", StringComparison.Ordinal));
            Assert.Equal("x" + read + "y", scan.Id);
        }

        [Fact]
        public void ManifestSettingsGetOneErrorWithoutLosingSiblingDefinitions()
        {
            ModContent content = Build("<Settings><Setting Id=\"Density\" Default=\"1\" /></Settings><Structure Prefab=\"Silo\" />");

            Assert.Equal(1, Log.ErrorCount);
            Assert.Contains("ScrapyardSettings.xml", Assert.Single(Log.Messages).Text);
            Assert.Equal("Silo", content.Structures.Single().Id);
        }
    }
}
