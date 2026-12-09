using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    /// <summary>
    /// A name the schema doesn't have is a mistake of whatever it is written in: that part
    /// is left out, exactly as for a wrong value, and never used with a default instead.
    /// </summary>
    public class UnknownNameEffectTests : PipelineTestBase
    {
        private ModContent Build(string inManifest, string inFile1 = null)
        {
            return TestContent.Build(Log, inManifest, inFile1);
        }

        private void AssertOneUnknownNameError(string name)
        {
            ContentMessage message = TestContent.OnlyError(Log);
            Assert.Contains(name, message.Text);
            Assert.EndsWith(UnknownNameScan.NotUsed, message.Text);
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

            AssertOneUnknownNameError("Wieght");
            Assert.Equal("B", content.Pools.Single().Def.Entries.Single().Ref);
        }

        [Fact]
        public void OnAnInlineEntryRejectsThatStructureOnly()
        {
            ModContent content = Build("<Pool Id=\"P\"><Entry Prefab=\"A\" MaxSlop=\"5\" /><Entry Prefab=\"B\" /></Pool>");

            AssertOneUnknownNameError("MaxSlop");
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

            AssertOneUnknownNameError("Wieght");
            RawSlot slot = content.Structures.Single().Slots.Single();
            Assert.False(slot.Invalid);
            Assert.Equal("B", slot.Def.OwnPool.Entries.Single().Ref);
        }

        [Fact]
        public void ARequiredSlotWithAnUnknownNameTakesItsOwnerWithIt()
        {
            ContentRegistry registry = Load("<Structure Prefab=\"Silo\" /><Theme Id=\"Farm\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Silo\" Required=\"true\" Spasing=\"2\">" + Scatter + "</Slot></Theme>");

            Assert.Equal(2, Errors.Count);
            Assert.Empty(registry.Themes);
        }

        [Fact]
        public void AMistypedRequiredCostsTheSlotOnly()
        {
            // "Requried" is an unknown name, so the slot is left out. Its owner stays: a
            // mistyped name doesn't make a slot Required (decided with Hendrik).
            ContentRegistry registry = Load("<Structure Prefab=\"Silo\" /><Theme Id=\"Farm\"><Anchor Ref=\"Silo\" /><Slot Ref=\"Silo\" Requried=\"true\">" + Scatter + "</Slot></Theme>");

            Assert.Single(Errors);
            Assert.Empty(registry.Themes["Farm"].Slots);
        }

        [Theory]
        [InlineData("<Theme Id=\"Farm\" Wieght=\"2\"><Anchor Ref=\"A\" /></Theme>")]
        [InlineData("<Theme Id=\"Farm\"><Anchor Ref=\"A\" Chanse=\"1\" /></Theme>")]
        [InlineData("<Theme Id=\"Farm\"><Anchor Ref=\"A\" /><Condition /></Theme>")]
        [InlineData("<Theme Id=\"Farm\"><Anchor Ref=\"A\" /><Conditions><Atmosfere>Any</Atmosfere></Conditions></Theme>")]
        public void OnAThemeOrItsAnchorRejectsTheTheme(string xml)
        {
            ModContent content = Build(xml);

            Assert.EndsWith(UnknownNameScan.NotUsed, TestContent.OnlyError(Log).Text);
            Assert.Empty(content.Themes);
            Assert.True(content.IsRejected("Theme", "Farm"));
        }

        [Fact]
        public void TwoAnchorsRejectTheTheme()
        {
            ModContent content = Build("<Theme Id=\"Farm\"><Anchor Ref=\"A\" /><Anchor Ref=\"B\" /></Theme>");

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
        public void DirectlyInTheRootRejectsNothing()
        {
            ModContent content = Build("<Strukture Prefab=\"X\" /><Structure Prefab=\"Silo\" />");

            ContentMessage message = TestContent.OnlyError(Log);
            Assert.Contains("unknown element <Strukture>", message.Text);
            Assert.DoesNotContain(UnknownNameScan.NotUsed, message.Text);
            Assert.Equal("Silo", content.Structures.Single().Id);
        }
    }
}
