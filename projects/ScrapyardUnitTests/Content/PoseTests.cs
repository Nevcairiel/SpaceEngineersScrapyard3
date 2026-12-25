using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    /// <summary>The poses of a structure: reading them, taking them from a profile, and what they exclude.</summary>
    public class PoseTests
    {
        private const string Three = "<Pose Weight=\"6\" /><Pose Roll=\"90\" /><Pose Roll=\"-90\" />";
        private const string Profile = "<StructureProfile Id=\"Tipped\">" + Three + "</StructureProfile>";

        private readonly ContentLog _log = new ContentLog();

        private ModContent Resolve(string xml)
        {
            ModContent mod = TestContent.Build(_log, xml);
            ValueResolver.Resolve(mod, new Dictionary<string, ModContent> { { mod.Id, mod } }, _log);
            return mod;
        }

        private static StructureDef Structure(ModContent mod, string id)
        {
            return mod.Structures.Single(s => s.Id == id).Def;
        }

        // Each pose as "number: roll pitch yaw xweight".
        private static string[] Poses(StructureDef def)
        {
            return def.Poses.Select(p => p.Number + ": " + p.Roll + " " + p.Pitch + " " + p.Yaw + " x" + p.Weight.ToString(CultureInfo.InvariantCulture)).ToArray();
        }

        // ---- Reading ----

        [Fact]
        public void PosesAreReadInOrder()
        {
            StructureDef def = Structure(Resolve(
                "<Structure Prefab=\"Truck\"><Pose /><Pose Roll=\"90\" Pitch=\"-20\" Yaw=\"360\" Weight=\"2.5\" /><Pose Yaw=\"-45\" /></Structure>"), "Truck");

            Assert.Empty(_log.Messages);
            Assert.Equal(new[] { "1: 0 0 0 x1", "2: 90 -20 360 x2.5", "3: 0 0 -45 x1" }, Poses(def));
            Assert.Equal(new[] { false, true, true }, def.Poses.Select(p => p.Turned));
            Assert.True(def.HasTurnedPose);
            Assert.Null(def.Pose);
            Assert.Equal("", def.PoseText);
        }

        [Fact]
        public void WithoutPosesTheListIsEmpty()
        {
            StructureDef def = Structure(Resolve("<Structure Prefab=\"Truck\" />"), "Truck");

            Assert.Empty(_log.Messages);
            Assert.Empty(def.Poses);
            Assert.False(def.HasTurnedPose);
        }

        [Fact]
        public void OwnPosesReplaceAllOfTheProfiles()
        {
            ModContent mod = Resolve(Profile + "<Structure Prefab=\"Truck\" Profile=\"Tipped\"><Pose Pitch=\"90\" /></Structure>"
                + "<Structure Prefab=\"Van\" Profile=\"Tipped\" />");

            Assert.Empty(_log.Messages);
            Assert.Equal(new[] { "1: 0 90 0 x1" }, Poses(Structure(mod, "Truck")));
            Assert.Equal(new[] { "1: 0 0 0 x6", "2: 90 0 0 x1", "3: -90 0 0 x1" }, Poses(Structure(mod, "Van")));
        }

        [Fact]
        public void ASinglePoseMeansAsBuilt()
        {
            StructureDef def = Structure(Resolve(Profile + "<Structure Prefab=\"Truck\" Profile=\"Tipped\"><Pose /></Structure>"), "Truck");

            Assert.Empty(_log.Messages);
            Assert.False(Assert.Single(def.Poses).Turned);
            Assert.False(def.HasTurnedPose);
        }

        [Fact]
        public void AnEntryTakesThePosesOfItsPoolsProfile()
        {
            ModContent mod = Resolve(Profile + "<Pool Id=\"Cars\" Profile=\"Tipped\"><Entry Prefab=\"Truck\" /><Entry Prefab=\"Van\"><Pose /></Entry></Pool>");

            Assert.Empty(_log.Messages);
            Assert.Equal(3, Structure(mod, "Truck").Poses.Count);
            Assert.Single(Structure(mod, "Van").Poses);
        }

        [Fact]
        public void EachStructureHasPosesOfItsOwn()
        {
            // Each is measured for its own prefab.
            ModContent mod = Resolve(Profile + "<Structure Prefab=\"Truck\" Profile=\"Tipped\" /><Structure Prefab=\"Van\" Profile=\"Tipped\" />");

            List<PoseDef> truck = Structure(mod, "Truck").Poses, van = Structure(mod, "Van").Poses;
            Assert.Equal(3, truck.Count);
            Assert.Equal(3, van.Count);
            Assert.DoesNotContain(truck, van.Contains);
        }

        // ---- Mistakes ----

        [Theory]
        [InlineData("Roll=\"361\"")]
        [InlineData("Pitch=\"x\"")]
        [InlineData("Yaw=\"-361\"")]
        [InlineData("Weight=\"-1\"")]
        public void AWrongAngleCostsTheStructure(string attribute)
        {
            ModContent mod = Resolve("<Structure Prefab=\"Truck\"><Pose /><Pose " + attribute + " /></Structure><Structure Prefab=\"Van\" />");

            ContentMessage error = TestContent.OnlyError(_log);
            Assert.StartsWith("pose 2: " + attribute + ": expected ", error.Text);
            Assert.Equal("Truck", error.Id);
            Assert.Equal("Van", Assert.Single(mod.Structures).Id);
        }

        [Fact]
        public void AMistypedAngleCostsTheStructure()
        {
            ModContent mod = Resolve("<Structure Prefab=\"Truck\"><Pose Rol=\"90\" /></Structure>");

            Assert.Contains("Rol", TestContent.OnlyError(_log).Text);
            Assert.Empty(mod.Structures);
        }

        [Fact]
        public void AWrongPoseInAProfileCostsTheProfile()
        {
            ModContent mod = Resolve("<StructureProfile Id=\"Tipped\"><Pose Roll=\"x\" /></StructureProfile><Structure Prefab=\"Truck\" Profile=\"Tipped\" />");

            Assert.Contains(_log.Messages, m => m.Severity == ContentSeverity.Error && m.Kind == Kinds.StructureProfile && m.Id == "Tipped" && m.Text.StartsWith("pose 1: Roll=\"x\""));
            Assert.Empty(mod.Structures);
        }

        [Fact]
        public void AWeightOfZeroLeavesThePoseOut()
        {
            StructureDef def = Structure(Resolve("<Structure Prefab=\"Truck\"><Pose /><Pose Roll=\"90\" Weight=\"0\" /><Pose Roll=\"-90\" /></Structure>"), "Truck");

            Assert.Equal("pose 2: its Weight is 0, so the piece never lies that way", TestContent.OnlyWarning(_log).Text);
            Assert.Equal(new[] { "1: 0 0 0 x1", "3: -90 0 0 x1" }, Poses(def));
        }

        [Fact]
        public void OnlyWeightsOfZeroAreAnError()
        {
            ModContent mod = Resolve("<Structure Prefab=\"Truck\"><Pose Weight=\"0\" /><Pose Roll=\"90\" Weight=\"0\" /></Structure>");

            Assert.Equal("none of its poses has a Weight above 0", _log.Messages.Single(m => m.Severity == ContentSeverity.Error).Text);
            Assert.Empty(mod.Structures);
        }

        [Fact]
        public void APoseOnARefEntryDropsTheEntry()
        {
            ModContent mod = Resolve("<Structure Prefab=\"Truck\" /><Structure Prefab=\"Van\" /><Pool Id=\"Cars\"><Entry Ref=\"Truck\"><Pose Roll=\"90\" /></Entry><Entry Ref=\"Van\" /></Pool>");

            Assert.Contains("<Pose>", TestContent.OnlyError(_log).Text);
            Assert.Equal("Scrap/Van", Assert.Single(mod.Pools.Single().Def.Entries).Ref);
            Assert.Empty(Structure(mod, "Truck").Poses);
        }

        [Fact]
        public void DefaultsTakeNoPose()
        {
            TestContent.Build(_log, "<Defaults><Pose Roll=\"90\" /></Defaults><Structure Prefab=\"Truck\" />");

            Assert.Contains("element <Pose> is not allowed in <Defaults>", _log.Messages[0].Text);
            Assert.Equal(ContentSeverity.Error, _log.Messages[0].Severity);
        }

        // ---- What names a point on the piece ----

        private const string SlotProfiles = "<SlotProfile Id=\"Fixed\"><Pinned><Offset x=\"1\" y=\"0\" z=\"0\" /></Pinned></SlotProfile><Structure Prefab=\"Crate\" />";

        [Theory]
        [InlineData("<Footprint><Min x=\"-1\" y=\"0\" z=\"-1\" /><Max x=\"1\" y=\"1\" z=\"1\" /></Footprint>", "a <Footprint>")]
        [InlineData("<Pivot x=\"1\" y=\"0\" z=\"0\" />", "a <Pivot>")]
        [InlineData("<Slot Ref=\"Crate\"><Pinned><Offset x=\"1\" y=\"0\" z=\"0\" /></Pinned></Slot>", "a pinned slot (slot 1)")]
        [InlineData("<Slot Ref=\"Crate\"><Pinned OnGround=\"true\"><Offset x=\"1\" z=\"0\" /></Pinned></Slot>", "a pinned slot (slot 1)")]
        [InlineData("<Slot Ref=\"Crate\"><Scatter Distance=\"5\" /></Slot><Slot Ref=\"Crate\" Profile=\"Fixed\" />", "a pinned slot (slot 2)")]
        [InlineData("<Slot Ref=\"Crate\"><Line Direction=\"0\"><Offset x=\"1\" z=\"0\" /></Line></Slot>", "a line with an <Offset> (slot 1)")]
        public void ATurnedPoseExcludesPointsOnThePiece(string setting, string what)
        {
            string text = "its poses turn it, so it can't have " + what + ", which fits one pose only. Take that out, or write a single <Pose /> to have the piece as built";
            // <Pose> and <Slot> may be in any order.
            string own = "<Structure Prefab=\"Truck\"><Pose /><Pose Roll=\"90\" />" + setting + "</Structure>";
            string profiled = "<Structure Prefab=\"Van\" Profile=\"Tipped\">" + setting + "</Structure>";
            string asBuilt = "<Structure Prefab=\"Lorry\" Profile=\"Tipped\"><Pose />" + setting + "</Structure>";

            ModContent mod = Resolve(SlotProfiles + Profile + own + profiled + asBuilt);

            Assert.Equal(new[] { "Truck: " + text, "Van: " + text }, _log.Messages.Select(m => m.Id + ": " + m.Text));
            Assert.All(_log.Messages, m => Assert.Equal(ContentSeverity.Error, m.Severity));
            Assert.Equal(new[] { "Crate", "Lorry" }, mod.Structures.Select(s => s.Id));
        }

        [Fact]
        public void ScatterAndALineByDistanceAreFineAroundAPose()
        {
            StructureDef def = Structure(Resolve(SlotProfiles + "<Structure Prefab=\"Truck\"><Pose Roll=\"90\" />"
                + "<Slot Ref=\"Crate\"><Scatter Distance=\"5\" /></Slot><Slot Ref=\"Crate\"><Line Direction=\"0\" Distance=\"5\" /></Slot></Structure>"), "Truck");

            Assert.Empty(_log.Messages);
            Assert.Equal(2, def.Slots.Count);
        }

        [Theory]
        [InlineData("<Pose /><Pose Weight=\"2\" />")]
        [InlineData("<Pose Yaw=\"360\" /><Pose Roll=\"-360\" />")]
        public void APoseThatIsntTurnedExcludesNothing(string poses)
        {
            StructureDef def = Structure(Resolve(SlotProfiles + "<Structure Prefab=\"Truck\">" + poses
                + "<Pivot x=\"1\" y=\"0\" z=\"0\" /><Slot Ref=\"Crate\" Profile=\"Fixed\" /></Structure>"), "Truck");

            Assert.Empty(_log.Messages);
            Assert.False(def.HasTurnedPose);
            Assert.Single(def.Slots);
        }
    }
}
