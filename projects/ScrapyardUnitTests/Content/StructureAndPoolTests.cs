using System;
using System.Linq;
using Scrapyard.Engine.Content;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    public class StructureAndPoolTests
    {
        private readonly ContentLog _log = new ContentLog();

        private ModContent Build(string inManifest, string inFile1 = null, string inFile2 = null)
        {
            return TestContent.Build(_log, inManifest, inFile1, inFile2);
        }

        // --- structures ---------------------------------------------------------------

        [Fact]
        public void StructureIdDefaultsToThePrefab()
        {
            var content = Build("<Structure Prefab=\"(NPC-SY) Hangar #01\" /><Structure Prefab=\"(NPC-SY) Hangar #01\" Id=\"OpenHangar\" />");

            Assert.Empty(_log.Messages);
            Assert.Equal(new[] { "(NPC-SY) Hangar #01", "OpenHangar" }, content.Structures.Select(s => s.Id));
            var def = content.Structures[1].Def;
            Assert.Equal("OpenHangar", def.Id);
            Assert.Equal("(NPC-SY) Hangar #01", def.Prefab);
            Assert.Equal("Scrap", def.Mod);
            Assert.Equal(ContentFileReader.ManifestPath, def.File);
            Assert.False(def.ForceStatic);
            Assert.Null(def.Up);
            Assert.Null(def.Pivot);
            Assert.Null(def.Footprint);
        }

        [Theory]
        [InlineData("<Structure />")]
        [InlineData("<Structure Prefab=\"\" />")]
        [InlineData("<Structure Id=\"Hangar\" />")]
        public void StructureWithoutPrefabIsAnError(string xml)
        {
            var content = Build(xml);

            Assert.Contains("needs a Prefab", TestContent.OnlyError(_log).Text);
            Assert.Empty(content.Structures);
        }

        [Theory]
        [InlineData("A/B")]
        [InlineData("A,B")]
        [InlineData(" A")]
        public void PrefabNameThatCannotBeAnIdNeedsAnId(string prefab)
        {
            var bad = Build("<Structure Prefab=\"" + prefab + "\" />");
            Assert.Contains("give the structure an Id", TestContent.OnlyError(_log).Text);
            Assert.Empty(bad.Structures);

            var log = new ContentLog();
            var good = TestContent.Build(log, "<Structure Prefab=\"" + prefab + "\" Id=\"Fine\" />");
            Assert.Empty(log.Messages);
            Assert.Equal(prefab, good.Structures[0].Def.Prefab);
        }

        [Fact]
        public void BadStructureIdIsAnError()
        {
            var content = Build("<Structure Prefab=\"A\" Id=\"Mod/A\" />");

            Assert.Contains("Id=\"Mod/A\"", TestContent.OnlyError(_log).Text);
            Assert.Empty(content.Structures);
        }

        [Fact]
        public void ForceStaticMustBeABoolean()
        {
            var content = Build("<Structure Prefab=\"A\" ForceStatic=\"true\" /><Structure Prefab=\"B\" ForceStatic=\"yes\" />");

            var message = TestContent.OnlyError(_log);
            Assert.Equal("Structure", message.Kind);
            Assert.Equal("B", message.Id);
            Assert.Contains("ForceStatic=\"yes\"", message.Text);
            Assert.True(Assert.Single(content.Structures).Def.ForceStatic);
            Assert.True(content.IsRejected("Structure", "B"));
            Assert.False(content.IsRejected("Structure", "A"));
        }

        [Fact]
        public void UpAndForwardAreRead()
        {
            var content = Build("<Structure Prefab=\"A\"><Up x=\"0\" y=\"0\" z=\"1\" /><Forward x=\"1\" y=\"0\" z=\"0\" /></Structure>");

            Assert.Empty(_log.Messages);
            Assert.Equal(new Vector3(0, 0, 1), content.Structures[0].Def.Up);
            Assert.Equal(new Vector3(1, 0, 0), content.Structures[0].Def.Forward);
        }

        [Theory]
        [InlineData("0", 0, -1)]
        [InlineData("90", 1, 0)]
        [InlineData("180", 0, 1)]
        [InlineData("-90", -1, 0)]
        [InlineData("270", -1, 0)]
        [InlineData("360", 0, -1)]
        public void YawIsAQuarterTurnInWholeNumbers(string yaw, float x, float z)
        {
            // Clockwise seen from above: a quarter turn looks along the grid's right.
            var content = Build("<Structure Prefab=\"A\" Yaw=\"" + yaw + "\" />");

            Assert.Empty(_log.Messages);
            Assert.Equal(new Vector3(0, 1, 0), content.Structures[0].Def.Up);
            Assert.Equal(new Vector3(x, 0, z), content.Structures[0].Def.Forward);

            // No zero with a minus sign, which would be printed as -0 in places.
            Vector3 forward = content.Structures[0].Def.Forward.Value;
            Assert.False(1 / forward.X < 0 && forward.X == 0);
            Assert.False(1 / forward.Z < 0 && forward.Z == 0);
        }

        [Fact]
        public void YawOfAnyAngleGivesAForwardOfLengthOne()
        {
            var content = Build("<Structure Prefab=\"A\" Yaw=\"30\" />");

            Vector3 forward = content.Structures[0].Def.Forward.Value;
            Assert.Equal(0.5, forward.X, 6);
            Assert.Equal(0, forward.Y, 6);
            Assert.Equal(-Math.Sqrt(3) / 2, forward.Z, 6);
            Assert.InRange(forward.Length(), 1 - 2e-7, 1 + 2e-7);
        }

        [Theory]
        [InlineData("<Up x=\"0\" y=\"1\" z=\"0\" /><Forward x=\"1\" y=\"0\" z=\"0\" />")]
        [InlineData("<Up x=\"0\" y=\"1\" z=\"0\" />")]
        [InlineData("<Forward x=\"1\" y=\"0\" z=\"0\" />")]
        public void YawWithUpOrForwardIsAnError(string inner)
        {
            var content = Build("<Structure Prefab=\"A\" Yaw=\"90\">" + inner + "</Structure>");

            Assert.Contains("has both Yaw and <Up> / <Forward>", TestContent.OnlyError(_log).Text);
            Assert.Empty(content.Structures);
        }

        [Theory]
        [InlineData("east")]
        [InlineData("400")]
        [InlineData("")]
        public void AYawThatIsNoAngleIsAnError(string yaw)
        {
            var content = Build("<Structure Prefab=\"A\" Yaw=\"" + yaw + "\" />");

            Assert.Contains("Yaw", TestContent.OnlyError(_log).Text);
            Assert.Empty(content.Structures);
        }

        [Fact]
        public void AnEntryThatWritesItsStructureTakesAYaw()
        {
            var content = Build("<Pool Id=\"P\"><Entry Prefab=\"A\" Yaw=\"90\" /></Pool>");

            Assert.Empty(_log.Messages);
            Assert.Equal(new Vector3(1, 0, 0), content.Structures[0].Def.Forward);
        }

        [Fact]
        public void YawOnAnEntryThatNamesAStructureIsAnError()
        {
            Build("<Structure Prefab=\"A\" /><Pool Id=\"P\"><Entry Ref=\"A\" Yaw=\"90\" /></Pool>");

            Assert.Contains("Yaw is a structure setting", TestContent.OnlyError(_log).Text);
        }

        [Theory]
        [InlineData("<Up x=\"0\" y=\"1\" z=\"0\" />", "only <Up> is given")]
        [InlineData("<Forward x=\"0\" y=\"0\" z=\"-1\" />", "only <Forward> is given")]
        public void UpWithoutForwardIsAnError(string inner, string expected)
        {
            var content = Build("<Structure Prefab=\"A\">" + inner + "</Structure>");

            Assert.Contains(expected, TestContent.OnlyError(_log).Text);
            Assert.Empty(content.Structures);
        }

        [Theory]
        [InlineData("<Up x=\"0\" y=\"1\" z=\"0\" /><Forward x=\"0\" y=\"1\" z=\"0\" />")]
        [InlineData("<Up x=\"0\" y=\"1\" z=\"0\" /><Forward x=\"0\" y=\"0.1\" z=\"-1\" />")]
        public void UpAndForwardNotPerpendicularIsAnError(string inner)
        {
            var content = Build("<Structure Prefab=\"A\">" + inner + "</Structure>");

            Assert.Contains("right angle", TestContent.OnlyError(_log).Text);
            Assert.Empty(content.Structures);
        }

        [Theory]
        [InlineData("<Up x=\"0\" y=\"0\" z=\"0\" /><Forward x=\"0\" y=\"0\" z=\"-1\" />", "<Up> has no length")]
        [InlineData("<Up x=\"0\" y=\"1\" z=\"0\" /><Forward x=\"0\" y=\"0\" z=\"0\" />", "<Forward> has no length")]
        public void ZeroLengthDirectionIsAnError(string inner, string expected)
        {
            var content = Build("<Structure Prefab=\"A\">" + inner + "</Structure>");

            Assert.Contains(expected, TestContent.OnlyError(_log).Text);
            Assert.Empty(content.Structures);
        }

        [Fact]
        public void SlightlyOffLengthVectorsAreNormalisedSilently()
        {
            var content = Build("<Structure Prefab=\"A\"><Up x=\"0\" y=\"1.02\" z=\"0.005\" /><Forward x=\"0\" y=\"0\" z=\"-3\" /></Structure>");

            Assert.Empty(_log.Messages);
            Assert.Equal(1f, content.Structures[0].Def.Up.Value.Length(), 4);
            Assert.Equal(new Vector3(0, 0, -1), content.Structures[0].Def.Forward);
        }

        [Fact]
        public void PivotIsRead()
        {
            var content = Build("<Structure Prefab=\"A\"><Pivot x=\"-12.5\" y=\"0\" z=\"2\" /></Structure><Structure Prefab=\"B\"><Pivot x=\"1\" /></Structure>");

            Assert.Contains("<Pivot>", TestContent.OnlyError(_log).Text);
            Assert.Equal(new Vector3(-12.5f, 0, 2), Assert.Single(content.Structures).Def.Pivot);
        }

        [Fact]
        public void FootprintIsRead()
        {
            var content = Build("<Structure Prefab=\"A\"><Footprint><Min x=\"-5\" y=\"0\" z=\"-5\" /><Max x=\"5\" y=\"20\" z=\"5\" /></Footprint></Structure>");

            Assert.Empty(_log.Messages);
            Assert.Equal(new Vector3(-5, 0, -5), content.Structures[0].Def.Footprint.Min);
            Assert.Equal(new Vector3(5, 20, 5), content.Structures[0].Def.Footprint.Max);
        }

        [Theory]
        [InlineData("<Min x=\"5\" y=\"0\" z=\"-5\" /><Max x=\"-5\" y=\"20\" z=\"5\" />", "below")]
        [InlineData("<Min x=\"-5\" y=\"0\" z=\"-5\" /><Max x=\"5\" y=\"0\" z=\"5\" />", "below")]
        [InlineData("<Min x=\"-5\" y=\"0\" z=\"-5\" />", "Footprint/Max")]
        [InlineData("", "Footprint/Min")]
        public void FootprintWithMinAboveMaxOrACornerMissingIsAnError(string inner, string expected)
        {
            var content = Build("<Structure Prefab=\"A\"><Footprint>" + inner + "</Footprint></Structure>");

            Assert.Contains(_log.Messages, m => m.Text.Contains(expected));
            Assert.Empty(content.Structures);
        }

        [Fact]
        public void SameStructureIdTwiceInOneModIsAnError()
        {
            var content = Build("", "<Structure Prefab=\"A\" /><Structure Prefab=\"Other\" />", "<Structure Prefab=\"B\" Id=\"A\" />");

            var message = TestContent.OnlyError(_log);
            Assert.Equal("Structure", message.Kind);
            Assert.Equal("A", message.Id);
            Assert.Contains("defined 2 times", message.Text);
            Assert.Contains(TestContent.File1, message.Text);
            Assert.Contains(TestContent.File2, message.Text);
            Assert.Equal("Other", Assert.Single(content.Structures).Id);
            Assert.True(content.IsRejected("Structure", "A"));
        }

        [Fact]
        public void SamePrefabInlineAndStandaloneIsAnError()
        {
            var content = Build("<Structure Prefab=\"A\" /><Pool Id=\"P\"><Entry Prefab=\"A\" /></Pool>");

            var message = TestContent.OnlyError(_log);
            Assert.Contains("in pool 'P'", message.Text);
            Assert.Contains("refer to it with Ref", message.Text);
            Assert.Empty(content.Structures);
            // The pool stays; its entry now points at a rejected structure, which validation reports.
            Assert.Equal("Scrap/A", Assert.Single(content.Pools).Def.Entries[0].Ref);
        }

        // --- pools --------------------------------------------------------------------

        [Fact]
        public void PoolWithReferences()
        {
            var content = Build("<Pool Id=\"Sheds\" NothingWeight=\"10\"><Entry Ref=\"A\" Weight=\"2\" /><Entry Ref=\"Other\" /></Pool>");

            Assert.Empty(_log.Messages);
            var pool = Assert.Single(content.Pools);
            Assert.False(pool.Extend);
            Assert.Equal("Sheds", pool.Def.Id);
            Assert.Equal("Scrap", pool.Def.Mod);
            Assert.Equal(10f, pool.Def.NothingWeight);
            Assert.Equal(new[] { "Scrap/A", "Scrap/Other" }, pool.Def.Entries.Select(e => e.Ref));
            Assert.Equal(new[] { 2f, 1f }, pool.Def.Entries.Select(e => e.Weight));
            Assert.Equal("Scrap", pool.Def.Entries[0].Mod);
            Assert.Empty(content.Structures);
        }

        [Fact]
        public void InlineEntryDefinesAStructureAndReferencesIt()
        {
            var content = Build("<Pool Id=\"Sheds\"><Entry Prefab=\"Shed #01\" Weight=\"3\" ForceStatic=\"true\" /><Entry Prefab=\"Shed #01\" Id=\"Leaning\" /></Pool>");

            Assert.Empty(_log.Messages);
            Assert.Equal(new[] { "Shed #01", "Leaning" }, content.Structures.Select(s => s.Id));
            Assert.True(content.Structures[0].Def.ForceStatic);
            Assert.Equal("pool 'Sheds'", content.Structures[0].InlineIn);
            Assert.Equal(new[] { "Scrap/Shed #01", "Scrap/Leaning" }, content.Pools[0].Def.Entries.Select(e => e.Ref));
            Assert.Equal(3f, content.Pools[0].Def.Entries[0].Weight);
        }

        [Fact]
        public void InlineEntryRemembersThePoolsProfile()
        {
            var content = Build("<Pool Id=\"Sheds\" Profile=\"Building\"><Entry Prefab=\"A\" /><Entry Prefab=\"B\" Profile=\"Own\" /></Pool><Structure Prefab=\"C\" />");

            Assert.Equal("Building", content.Structures.Single(s => s.Id == "A").PoolProfile);
            Assert.Equal("Building", content.Structures.Single(s => s.Id == "B").PoolProfile);
            Assert.Equal("Own", content.Structures.Single(s => s.Id == "B").Profile);
            Assert.Null(content.Structures.Single(s => s.Id == "C").PoolProfile);
        }

        [Fact]
        public void EntryWithBothRefAndPrefabIsAnError()
        {
            var content = Build("<Pool Id=\"P\"><Entry Ref=\"A\" Prefab=\"B\" /><Entry Ref=\"C\" /></Pool>");

            var message = TestContent.OnlyError(_log);
            Assert.Equal("Pool", message.Kind);
            Assert.Equal("P", message.Id);
            Assert.Contains("entry 1", message.Text);
            Assert.Equal("Scrap/C", Assert.Single(content.Pools[0].Def.Entries).Ref);
            Assert.Empty(content.Structures);
        }

        [Fact]
        public void EntryWithNeitherIsAnError()
        {
            var content = Build("<Pool Id=\"P\"><Entry Ref=\"C\" /><Entry Weight=\"2\" /></Pool>");

            Assert.Contains("entry 2: needs a Ref", TestContent.OnlyError(_log).Text);
            Assert.Single(content.Pools[0].Def.Entries);
        }

        [Theory]
        [InlineData("GroundOffset=\"-1\"", "GroundOffset")]
        [InlineData("Profile=\"Building\"", "Profile")]
        [InlineData("Id=\"X\"", "Id")]
        [InlineData("Loot=\"\"", "Loot")]
        public void StructureSettingsOnARefEntryAreAnError(string attribute, string name)
        {
            var content = Build("<Pool Id=\"P\"><Entry Ref=\"A\" " + attribute + " /></Pool>");

            var message = TestContent.OnlyError(_log);
            Assert.Contains("entry 1: " + name + " is a structure setting", message.Text);
            Assert.Empty(content.Pools[0].Def.Entries);
        }

        [Fact]
        public void StructureElementsOnARefEntryAreAnError()
        {
            Build("<Pool Id=\"P\"><Entry Ref=\"A\"><Pivot x=\"0\" y=\"0\" z=\"0\" /></Entry></Pool>");

            Assert.Contains("<Pivot> is a structure setting", TestContent.OnlyError(_log).Text);
        }

        [Fact]
        public void WeightDefaultsTo1()
        {
            var content = Build("<Pool Id=\"P\"><Entry Ref=\"A\" /><Entry Prefab=\"B\" /><Entry Ref=\"C\" Weight=\"0\" /></Pool>");

            Assert.Empty(_log.Messages);
            Assert.Equal(new[] { 1f, 1f, 0f }, content.Pools[0].Def.Entries.Select(e => e.Weight));
            Assert.Equal(0f, content.Pools[0].Def.NothingWeight);
        }

        [Theory]
        [InlineData("-1")]
        [InlineData("heavy")]
        [InlineData("")]
        public void BadWeightDropsTheEntry(string weight)
        {
            var content = Build("<Pool Id=\"P\"><Entry Ref=\"A\" Weight=\"" + weight + "\" /><Entry Ref=\"B\" /></Pool>");

            Assert.Contains("entry 1: Weight=\"" + weight + "\"", TestContent.OnlyError(_log).Text);
            Assert.Equal("Scrap/B", Assert.Single(content.Pools[0].Def.Entries).Ref);
        }

        [Fact]
        public void BadNothingWeightRejectsThePool()
        {
            var content = Build("<Pool Id=\"P\" NothingWeight=\"-2\"><Entry Prefab=\"A\" /></Pool>");

            Assert.Contains("NothingWeight=\"-2\"", TestContent.OnlyError(_log).Text);
            Assert.Empty(content.Pools);
            Assert.True(content.IsRejected("Pool", "P"));
            // A structure written in a pool is a structure in its own right.
            Assert.Equal("A", Assert.Single(content.Structures).Id);
        }

        [Theory]
        [InlineData("<Pool><Entry Ref=\"A\" /></Pool>")]
        [InlineData("<Pool Id=\"\"><Entry Ref=\"A\" /></Pool>")]
        [InlineData("<Pool Id=\"Other/Sheds\"><Entry Ref=\"A\" /></Pool>")]
        public void PoolWithoutAProperIdIsAnError(string xml)
        {
            var content = Build(xml);

            Assert.Equal("Pool", TestContent.OnlyError(_log).Kind);
            Assert.Empty(content.Pools);
        }

        [Fact]
        public void RepeatedEntryIsAWarning()
        {
            var content = Build("<Pool Id=\"P\"><Entry Ref=\"A\" /><Entry Ref=\"B\" /><Entry Ref=\"A\" /></Pool>");

            var message = TestContent.OnlyWarning(_log);
            Assert.Contains("'A' is listed more than once", message.Text);
            Assert.Equal(3, content.Pools[0].Def.Entries.Count);
        }

        [Fact]
        public void ModeExtendIsRemembered()
        {
            var content = Build("<Pool Id=\"Sheds\" Mode=\"Extend\" Profile=\"Mine\"><Entry Prefab=\"A\" /></Pool><Pool Id=\"Other\" />");

            Assert.Empty(_log.Messages);
            Assert.True(content.Pools[0].Extend);
            Assert.False(content.Pools[1].Extend);
            Assert.Equal("Mine", content.Structures[0].PoolProfile);
        }

        [Theory]
        [InlineData("Append")]
        [InlineData("Replace")]
        public void AnyModeButExtendIsAnError(string mode)
        {
            // A mod can't replace a definition, its own or another mod's.
            var content = Build("<Pool Id=\"Sheds\" Mode=\"" + mode + "\"><Entry Ref=\"A\" /></Pool>");

            Assert.Contains("the only Mode is Extend", TestContent.OnlyError(_log).Text);
            Assert.Empty(content.Pools);
        }

        [Fact]
        public void ExtendPoolWithNothingWeightIsAnError()
        {
            var content = Build("<Pool Id=\"Sheds\" Mode=\"Extend\" NothingWeight=\"5\"><Entry Ref=\"A\" /></Pool>");

            Assert.Contains("NothingWeight can't be set by an extension", TestContent.OnlyError(_log).Text);
            Assert.Empty(content.Pools);
        }

        [Fact]
        public void SamePoolIdTwiceInOneModIsAnError()
        {
            var content = Build("<Pool Id=\"Keep\" />", "<Pool Id=\"P\"><Entry Ref=\"A\" /></Pool>", "<Pool Id=\"P\"><Entry Ref=\"B\" /></Pool>");

            var message = TestContent.OnlyError(_log);
            Assert.Equal("P", message.Id);
            Assert.Contains(TestContent.File1, message.Text);
            Assert.Contains(TestContent.File2, message.Text);
            Assert.Equal("Keep", Assert.Single(content.Pools).Id);
            Assert.True(content.IsRejected("Pool", "P"));
        }

        [Fact]
        public void StructureAndPoolWithTheSameIdIsAnError()
        {
            var content = Build("<Structure Prefab=\"Sheds\" /><Structure Prefab=\"Fine\" />", "<Pool Id=\"Sheds\"><Entry Ref=\"Fine\" /></Pool>");

            var message = TestContent.OnlyError(_log);
            Assert.Equal("Pool", message.Kind);
            Assert.Equal("Sheds", message.Id);
            Assert.Contains("a structure has the same id", message.Text);
            Assert.Empty(content.Pools);
            Assert.Equal("Fine", Assert.Single(content.Structures).Id);
            Assert.True(content.IsRejected("Pool", "Sheds"));
            Assert.True(content.IsRejected("Structure", "Sheds"));
        }

        [Fact]
        public void ContentInTheManifestAndInFilesIsOneMod()
        {
            var content = Build("<Structure Prefab=\"A\" />", "<Structure Prefab=\"B\" />", "<Pool Id=\"P\"><Entry Ref=\"A\" /><Entry Ref=\"B\" /></Pool>");

            Assert.Empty(_log.Messages);
            Assert.Equal(new[] { "A", "B" }, content.Structures.Select(s => s.Id));
            Assert.Equal(TestContent.File1, content.Structures[1].Def.File);
            Assert.Equal(TestContent.File2, content.Pools[0].Def.File);
        }
    }
}
