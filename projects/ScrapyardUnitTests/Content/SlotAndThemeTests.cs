using System.Linq;
using Scrapyard.Engine;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    public class SlotAndThemeTests
    {
        private readonly ContentLog _log = new ContentLog();

        private ModContent Build(string inManifest, string inFile1 = null)
        {
            return TestContent.Build(_log, inManifest, inFile1);
        }

        // The first slot of a structure "S" with the given slot XML.
        private RawSlot Slot(string slotXml)
        {
            var content = Build("<Structure Prefab=\"S\">" + slotXml + "</Structure>");
            return content.Structures.Single(s => s.Id == "S").Slots[0];
        }

        private RawSlot BadSlot(string slotXml, string expectedInMessage)
        {
            RawSlot slot = Slot(slotXml);
            var message = TestContent.OnlyError(_log);
            Assert.Equal("Structure", message.Kind);
            Assert.Equal("S", message.Id);
            Assert.StartsWith("slot 1: ", message.Text);
            Assert.Contains(expectedInMessage, message.Text);
            Assert.True(slot.Invalid);
            return slot;
        }

        // --- what a slot places -------------------------------------------------------

        [Fact]
        public void SlotWithARef()
        {
            RawSlot slot = Slot("<Slot Ref=\"Cars\"><Scatter Distance=\"5-10\" /></Slot>");

            Assert.Empty(_log.Messages);
            Assert.False(slot.Invalid);
            Assert.False(slot.IsAnchor);
            Assert.Equal("slot 1", slot.Label);
            Assert.Equal("Scrap/Cars", slot.Def.Ref);
            Assert.Equal("Scrap", slot.Def.Mod);
            Assert.Null(slot.Values.Count);
            Assert.Null(slot.Values.Chance);
            Assert.Null(slot.Values.Spacing);
            Assert.Null(slot.Values.Required);
            Assert.Null(slot.Values.Poses);
        }

        [Fact]
        public void SlotWithRefAndEntriesIsAnError()
        {
            BadSlot("<Slot Ref=\"Cars\"><Entry Ref=\"A\" /><Scatter Distance=\"5\" /></Slot>", "both Ref=\"Cars\" and <Entry>");
        }

        [Fact]
        public void SlotWithNeitherIsAnError()
        {
            BadSlot("<Slot><Scatter Distance=\"5\" /></Slot>", "needs a Ref");
        }

        [Fact]
        public void BadRefIsAnError()
        {
            BadSlot("<Slot Ref=\"Other/Cars/Twice\"><Scatter Distance=\"5\" /></Slot>", "Ref=\"Other/Cars/Twice\"");
        }

        [Fact]
        public void InlineEntriesBecomeAGeneratedPool()
        {
            var content = Build("<Structure Prefab=\"S\"><Slot Ref=\"X\"><Scatter Distance=\"1\" /></Slot>"
                + "<Slot><Entry Prefab=\"Car\" Weight=\"3\" /><Entry Ref=\"Wreck\" /><Scatter Distance=\"5\" /></Slot></Structure>");

            Assert.Empty(_log.Messages);
            RawSlot slot = content.Structures.Single(s => s.Id == "S").Slots[1];
            Assert.Equal("Scrap/S/#slot2", slot.Def.Ref);

            // The pool belongs to its slot; it is not among the mod's written pools.
            Assert.Empty(content.Pools);
            PoolDef pool = slot.Def.OwnPool;
            Assert.True(pool.Generated);
            Assert.Equal("S/#slot2", pool.Id);
            Assert.Equal("Scrap/S/#slot2", pool.Key);
            Assert.Equal(new[] { "Scrap/Car", "Scrap/Wreck" }, pool.Entries.Select(e => e.Ref));
            Assert.Equal(3f, pool.Entries[0].Weight);

            RawStructure car = content.Structures.Single(s => s.Id == "Car");
            Assert.Equal("slot 2 of structure 'S'", car.InlineIn);
            Assert.Null(car.PoolProfile);
        }

        [Fact]
        public void BadEntryInASlotIsDroppedAndTheSlotStays()
        {
            var content = Build("<Structure Prefab=\"S\"><Slot><Entry Ref=\"A\" Weight=\"x\" /><Entry Ref=\"B\" /><Scatter Distance=\"5\" /></Slot></Structure>");

            Assert.Contains("slot 1: entry 1: Weight=\"x\"", TestContent.OnlyError(_log).Text);
            Assert.False(content.Structures[0].Slots[0].Invalid);
            Assert.Equal("Scrap/B", Assert.Single(content.Structures[0].Slots[0].Def.OwnPool.Entries).Ref);
        }

        [Fact]
        public void SlotsOfAnInlineStructureAreRead()
        {
            var content = Build("<Pool Id=\"P\"><Entry Prefab=\"Hangar\"><Slot Ref=\"Cars\"><Pinned><Offset x=\"0\" y=\"3\" z=\"5\" /></Pinned></Slot></Entry></Pool>");

            Assert.Empty(_log.Messages);
            Assert.Equal("Scrap/Cars", content.Structures.Single(s => s.Id == "Hangar").Slots[0].Def.Ref);
        }

        // --- a slot's own values ------------------------------------------------------

        [Fact]
        public void CountChanceSpacingRequiredPosesAreRead()
        {
            RawSlot slot = Slot("<Slot Ref=\"A\" Count=\"3-4\" Chance=\"0.5\" Spacing=\"2.5\" Required=\"true\" Poses=\"false\"><Scatter Distance=\"5\" /></Slot>");

            Assert.Empty(_log.Messages);
            Assert.Equal(3, slot.Values.Count.Value.Min);
            Assert.Equal(4, slot.Values.Count.Value.Max);
            Assert.Equal(0.5f, slot.Values.Chance);
            Assert.Equal(2.5f, slot.Values.Spacing);
            Assert.True(slot.Values.Required);
            Assert.False(slot.Values.Poses);
        }

        [Theory]
        [InlineData("Count=\"2.5\"", "Count=\"2.5\"")]
        [InlineData("Count=\"4-3\"", "Count=\"4-3\"")]
        [InlineData("Chance=\"1.5\"", "Chance=\"1.5\"")]
        [InlineData("Chance=\"-0.1\"", "Chance=\"-0.1\"")]
        [InlineData("Spacing=\"-1\"", "Spacing=\"-1\"")]
        [InlineData("Required=\"yes\"", "Required=\"yes\"")]
        [InlineData("Poses=\"no\"", "Poses=\"no\"")]
        public void BadOwnValueIsAnError(string attribute, string expected)
        {
            BadSlot("<Slot Ref=\"A\" " + attribute + "><Scatter Distance=\"5\" /></Slot>", expected);
        }

        [Fact]
        public void AStructureKeepsItsGoodSlotsNextToABadOne()
        {
            var content = Build("<Structure Prefab=\"S\"><Slot Ref=\"A\" Chance=\"2\"><Scatter Distance=\"5\" /></Slot><Slot Ref=\"B\"><Scatter Distance=\"5\" /></Slot></Structure>");

            Assert.Equal(1, _log.ErrorCount);
            var slots = Assert.Single(content.Structures).Slots;
            Assert.True(slots[0].Invalid);
            Assert.False(slots[1].Invalid);
            Assert.Equal("slot 2", slots[1].Label);
        }

        // --- placements ---------------------------------------------------------------

        [Fact]
        public void SlotWithoutPlacementIsReadAsHavingNone()
        {
            // Its profile may supply one; that is checked when profiles are known.
            RawSlot slot = Slot("<Slot Ref=\"A\" Profile=\"NearAnchor\" />");

            Assert.Empty(_log.Messages);
            Assert.False(slot.Invalid);
            Assert.Null(slot.Values.Placement);
        }

        [Theory]
        [InlineData("<Scatter Distance=\"5\" /><Pinned><Offset x=\"0\" y=\"0\" z=\"0\" /></Pinned>")]
        [InlineData("<Scatter Distance=\"5\" /><Line Distance=\"5\" />")]
        public void TwoPlacementsOnOneSlotIsAnError(string placements)
        {
            BadSlot("<Slot Ref=\"A\">" + placements + "</Slot>", "more than one placement");
        }

        [Fact]
        public void ScatterIsRead()
        {
            var scatter = Assert.IsType<ScatterPlacement>(Slot("<Slot Ref=\"A\"><Scatter Distance=\"35-40\" Yaw=\"90\" /></Slot>").Values.Placement);

            Assert.Empty(_log.Messages);
            Assert.Equal(35, scatter.Distance.Min);
            Assert.Equal(40, scatter.Distance.Max);
            Assert.Equal(90f, scatter.Yaw);
            Assert.False(scatter.FaceParent);
        }

        [Fact]
        public void ScatterWithASingleDistanceAndFaceParent()
        {
            var scatter = Assert.IsType<ScatterPlacement>(Slot("<Slot Ref=\"A\"><Scatter Distance=\"10\" FaceParent=\"true\" /></Slot>").Values.Placement);

            Assert.Equal(10, scatter.Distance.Min);
            Assert.Equal(10, scatter.Distance.Max);
            Assert.Null(scatter.Yaw);
            Assert.True(scatter.FaceParent);
        }

        [Fact]
        public void ScatterNeedsADistance()
        {
            BadSlot("<Slot Ref=\"A\"><Scatter /></Slot>", "<Scatter> needs a Distance");
        }

        [Theory]
        [InlineData("40-35")]
        [InlineData("-5")]
        [InlineData("near")]
        public void BadDistanceIsAnError(string distance)
        {
            BadSlot("<Slot Ref=\"A\"><Scatter Distance=\"" + distance + "\" /></Slot>", "<Scatter> Distance=\"" + distance + "\"");
        }

        [Fact]
        public void AScatterTakesYawWithFaceParent()
        {
            var scatter = (ScatterPlacement)Slot("<Slot Ref=\"A\"><Scatter Distance=\"5\" Yaw=\"90\" FaceParent=\"true\" /></Slot>").Values.Placement;

            Assert.Empty(_log.Messages);
            Assert.Equal(90f, scatter.Yaw);
            Assert.True(scatter.FaceParent);
        }

        [Fact]
        public void ALineTakesYawWithFaceParent()
        {
            var line = (LinePlacement)Slot("<Slot Ref=\"A\"><Line Distance=\"5\" Yaw=\"-90\" FaceParent=\"true\" /></Slot>").Values.Placement;

            Assert.Empty(_log.Messages);
            Assert.Equal(-90f, line.Yaw);
            Assert.True(line.FaceParent);
        }

        [Fact]
        public void YawWithFaceParentFalseIsFine()
        {
            RawSlot slot = Slot("<Slot Ref=\"A\"><Scatter Distance=\"5\" Yaw=\"0\" FaceParent=\"false\" /></Slot>");

            Assert.Empty(_log.Messages);
            Assert.Equal(0f, ((ScatterPlacement)slot.Values.Placement).Yaw);
        }

        [Fact]
        public void YawOutOfRangeIsAnError()
        {
            BadSlot("<Slot Ref=\"A\"><Scatter Distance=\"5\" Yaw=\"400\" /></Slot>", "Yaw=\"400\"");
        }

        // --- several yaws --------------------------------------------------------------

        // The yaw and the yaws of a slot with a scatter, a pin on the ground or a fixed one.
        private static void Yaws(Placement placement, out float? yaw, out System.Collections.Generic.List<float> yaws)
        {
            var scatter = placement as ScatterPlacement;
            yaw = scatter != null ? scatter.Yaw : ((PinnedPlacement)placement).Yaw;
            yaws = scatter != null ? scatter.Yaws : ((PinnedPlacement)placement).Yaws;
        }

        private const string ScatterYaw = "<Slot Ref='A'><Scatter Distance='5' Yaw='{0}' /></Slot>";
        private const string GroundYaw = "<Slot Ref='A'><Pinned OnGround='true' Yaw='{0}'><Offset x='1' z='2' /></Pinned></Slot>";
        private const string FixedYaw = "<Slot Ref='A'><Pinned Yaw='{0}'><Offset x='1' y='3' z='2' /></Pinned></Slot>";

        [Theory]
        [InlineData(ScatterYaw)]
        [InlineData(GroundYaw)]
        [InlineData(FixedYaw)]
        public void SeveralYawsAreRead(string slot)
        {
            foreach (var given in new[]
            {
                new { Text = "0 180", Yaws = new[] { 0f, 180 } },
                new { Text = "90 -22.5", Yaws = new[] { 90, -22.5f } },
                new { Text = "360 -360   +1", Yaws = new[] { 360f, -360, 1 } },
                // A number written twice counts twice.
                new { Text = "0 0 180", Yaws = new[] { 0f, 0, 180 } },
            })
            {
                float? yaw;
                System.Collections.Generic.List<float> yaws;
                Yaws(Slot(string.Format(slot, given.Text)).Values.Placement, out yaw, out yaws);

                Assert.Empty(_log.Messages);
                Assert.Equal(given.Yaws, yaws);
                Assert.Equal(given.Yaws[0], yaw);
            }
        }

        [Theory]
        [InlineData(ScatterYaw)]
        [InlineData(GroundYaw)]
        [InlineData(FixedYaw)]
        public void OneYawIsNoChoice(string slot)
        {
            float? yaw;
            System.Collections.Generic.List<float> yaws;
            Yaws(Slot(string.Format(slot, "90")).Values.Placement, out yaw, out yaws);

            Assert.Empty(_log.Messages);
            Assert.Null(yaws);
            Assert.Equal(90f, yaw);
        }

        [Fact]
        public void AFixedPinWithSeveralYawsHasTheAxesOfTheFirst()
        {
            var pin = (PinnedPlacement)Slot(string.Format(FixedYaw, "90 0")).Values.Placement;

            Assert.Equal(Vector3.Up, pin.Up);
            Assert.Equal(Vector3.Right, pin.Forward);
        }

        [Theory]
        [InlineData("0,180")]
        [InlineData("0, 180")]
        [InlineData("0 361")]
        [InlineData("-361 0")]
        [InlineData("0 left")]
        [InlineData("0-180")]
        [InlineData(" 90")]
        [InlineData("90 ")]
        [InlineData(" ")]
        [InlineData("")]
        public void AWrongListOfYawsIsAnError(string yaws)
        {
            foreach (string slot in new[] { ScatterYaw, GroundYaw, FixedYaw })
            {
                // Each with a log of its own.
                new SlotAndThemeTests().BadSlot(string.Format(slot, yaws),
                    "Yaw=\"" + yaws + "\": expected one or more numbers from -360 to 360, with spaces between them");
            }
        }

        [Fact]
        public void ALineTakesOneYaw()
        {
            BadSlot("<Slot Ref='A'><Line Distance='5' Yaw='0 180' /></Slot>", "<Line> Yaw=\"0 180\": expected a number from -360 to 360");
        }

        [Fact]
        public void AStructureTakesOneYaw()
        {
            var content = Build("<Structure Prefab='S' Yaw='0 180' />");

            Assert.Contains("Yaw=\"0 180\": expected a number from -360 to 360", TestContent.OnlyError(_log).Text);
        }

        [Theory]
        [InlineData("<Up x='0' y='1' z='0'/>")]
        [InlineData("<Forward x='1' y='0' z='0'/>")]
        public void SeveralYawsDoNotGoWithAxesEither(string axes)
        {
            BadSlot("<Slot Ref='A'><Pinned Yaw='0 180'><Offset x='1' y='0' z='2'/>" + axes + "</Pinned></Slot>", "either Yaw");
        }

        [Fact]
        public void PinnedIsRead()
        {
            var pinned = Assert.IsType<PinnedPlacement>(Slot(
                "<Slot Ref=\"A\"><Pinned><Offset x=\"0\" y=\"3\" z=\"5\" /><Forward x=\"2\" y=\"0\" z=\"0\" /><Up x=\"0\" y=\"1\" z=\"0\" /></Pinned></Slot>").Values.Placement);

            Assert.Empty(_log.Messages);
            Assert.Equal(new Vector3(0, 3, 5), pinned.Offset);
            Assert.Equal(new Vector3(1, 0, 0), pinned.Forward);
            Assert.Equal(new Vector3(0, 1, 0), pinned.Up);
            Assert.False(pinned.OnGround);
        }

        [Fact]
        public void PinnedWithoutDirectionsFacesTheParentsWay()
        {
            var pinned = (PinnedPlacement)Slot("<Slot Ref=\"A\"><Pinned><Offset x=\"0\" y=\"3\" z=\"5\" /></Pinned></Slot>").Values.Placement;

            Assert.Empty(_log.Messages);
            Assert.Null(pinned.Forward);
            Assert.Null(pinned.Up);
        }

        [Fact]
        public void PinnedNeedsAnOffset()
        {
            BadSlot("<Slot Ref=\"A\"><Pinned /></Slot>", "<Pinned> <Offset> is missing");
        }

        [Fact]
        public void PlainPinnedOffsetNeedsY()
        {
            BadSlot("<Slot Ref=\"A\"><Pinned><Offset x=\"0\" z=\"5\" /></Pinned></Slot>", "expected x, y and z");
        }

        [Fact]
        public void GroundAndLineOffsetsMayLeaveOutY()
        {
            var content = Build("<Structure Prefab=\"S\">"
                + "<Slot Ref=\"A\"><Pinned OnGround=\"true\" Yaw=\"90\"><Offset x=\"14\" z=\"-3\" /></Pinned></Slot>"
                + "<Slot Ref=\"B\"><Line><Offset x=\"12\" z=\"0\" /></Line></Slot>"
                + "<Slot Ref=\"C\"><Pinned OnGround=\"true\"><Offset x=\"1\" y=\"7\" z=\"2\" /></Pinned></Slot></Structure>");

            Assert.Empty(_log.Messages);
            var slots = content.Structures[0].Slots;
            var ground = (PinnedPlacement)slots[0].Values.Placement;
            Assert.True(ground.OnGround);
            Assert.Equal(new Vector3(14, 0, -3), ground.Offset);
            Assert.Equal(90f, ground.Yaw);
            Assert.Equal(new Vector3(12, 0, 0), ((LinePlacement)slots[1].Values.Placement).Offset);
            // A height written there is accepted, so measure output pastes in, and dropped.
            Assert.Equal(new Vector3(1, 0, 2), ((PinnedPlacement)slots[2].Values.Placement).Offset);
        }

        [Theory]
        [InlineData("<Forward x=\"1\" y=\"0\" z=\"0\" /><Up x=\"0\" y=\"1\" z=\"0\" />")]
        [InlineData("<Up x=\"0\" y=\"1\" z=\"0\" />")]
        public void ForwardAndUpWithOnGroundIsAnError(string directions)
        {
            BadSlot("<Slot Ref=\"A\"><Pinned OnGround=\"true\"><Offset x=\"1\" z=\"2\" />" + directions + "</Pinned></Slot>", "<Forward> and <Up> don't apply");
        }

        [Theory]
        [InlineData("", "90", 1, 0)]
        [InlineData(" OnGround='false'", "-90", -1, 0)]
        [InlineData("", "0", 0, -1)]
        [InlineData("", "360", 0, -1)]
        [InlineData("", "-360", 0, -1)]
        [InlineData("", "22.5", 0.382683f, -0.92388f)]
        public void FixedYawUsesThePrefabShorthandInTheParentFrame(string mode, string yaw, float x, float z)
        {
            var slot = Slot($"<Slot Ref='A'><Pinned{mode} Yaw='{yaw}'><Offset x='1' y='3' z='2'/></Pinned></Slot>");
            var pin = Assert.IsType<PinnedPlacement>(slot.Values.Placement);
            Assert.Empty(_log.Messages);
            Assert.False(pin.OnGround);
            Assert.Equal(new Vector3(1, 3, 2), pin.Offset);
            Assert.Equal(Vector3.Up, pin.Up);
            Assert.Equal(Vector3.Normalize(new Vector3(x, 0, z)), pin.Forward);
            Assert.Equal(float.Parse(yaw, System.Globalization.CultureInfo.InvariantCulture), pin.Yaw);
        }

        [Theory]
        [InlineData("<Up x='0' y='1' z='0'/>")]
        [InlineData("<Forward x='1' y='0' z='0'/>")]
        [InlineData("<Up x='0' y='1' z='0'/><Forward x='1' y='0' z='0'/>")]
        public void FixedYawRejectsEvenOneExplicitAxis(string axes)
        {
            BadSlot($"<Slot Ref='A'><Pinned Yaw='0'><Offset x='1' y='0' z='2'/>{axes}</Pinned></Slot>", "either Yaw");
        }

        [Theory]
        [InlineData("360.1")]
        [InlineData("-360.1")]
        [InlineData("1E1")]
        [InlineData("")]
        [InlineData("90,5")]
        public void FixedYawUsesTheAngleField(string yaw)
        {
            BadSlot($"<Slot Ref='A'><Pinned Yaw='{yaw}'><Offset x='1' y='0' z='2'/></Pinned></Slot>", "from -360 to 360");
        }

        [Fact]
        public void FixedYawStillNeedsHeight()
        {
            BadSlot("<Slot Ref='A'><Pinned Yaw='90'><Offset x='1' z='2'/></Pinned></Slot>", "expected x, y and z");
        }

        [Theory]
        [InlineData("<Up x=\"0\" y=\"1\" z=\"0\" />", "only <Up> is given")]
        [InlineData("<Forward x=\"0\" y=\"1\" z=\"0\" /><Up x=\"0\" y=\"1\" z=\"0\" />", "right angle")]
        [InlineData("<Forward x=\"0\" y=\"0\" z=\"0\" /><Up x=\"0\" y=\"1\" z=\"0\" />", "<Forward> has no length")]
        public void PinnedForwardAndUpAreCheckedLikeAStructures(string directions, string expected)
        {
            RawSlot slot = Slot("<Slot Ref=\"A\"><Pinned><Offset x=\"1\" y=\"0\" z=\"2\" />" + directions + "</Pinned></Slot>");

            Assert.Contains(expected, TestContent.OnlyError(_log).Text);
            Assert.True(slot.Invalid);
        }

        [Fact]
        public void LineWithARingIsRead()
        {
            var line = Assert.IsType<LinePlacement>(Slot("<Slot Ref=\"A\" Count=\"4-6\"><Line Distance=\"25-60\" Direction=\"90\" Gap=\"0.5-2\" /></Slot>").Values.Placement);

            Assert.Empty(_log.Messages);
            Assert.Equal(25, line.Distance.Value.Min);
            Assert.Equal(60, line.Distance.Value.Max);
            Assert.Null(line.Offset);
            Assert.Null(line.Yaw);
            Assert.Equal(90f, line.Direction);
            Assert.Equal(0.5, line.Gap.Min);
            Assert.Equal(2, line.Gap.Max);
        }

        [Fact]
        public void LineDefaults()
        {
            var line = (LinePlacement)Slot("<Slot Ref=\"A\"><Line Yaw=\"0\"><Offset x=\"12\" y=\"0\" z=\"0\" /></Line></Slot>").Values.Placement;

            Assert.Empty(_log.Messages);
            Assert.Null(line.Distance);
            Assert.Equal(new Vector3(12, 0, 0), line.Offset);
            Assert.Equal(0f, line.Yaw);
            Assert.Equal(0f, line.Direction);
            Assert.Equal(0, line.Gap.Min);
            Assert.Equal(0, line.Gap.Max);
        }

        [Fact]
        public void LineWithRingAndOffsetIsAnError()
        {
            BadSlot("<Slot Ref=\"A\"><Line Distance=\"5\"><Offset x=\"1\" z=\"2\" /></Line></Slot>", "both a Distance and an <Offset>");
        }

        [Theory]
        [InlineData("Gap=\"-1\"", "Gap=\"-1\"")]
        [InlineData("Gap=\"3-1\"", "Gap=\"3-1\"")]
        [InlineData("Direction=\"east\"", "Direction=\"east\"")]
        public void BadLineValueIsAnError(string attribute, string expected)
        {
            BadSlot("<Slot Ref=\"A\"><Line Distance=\"5\" " + attribute + " /></Slot>", expected);
        }

        // --- themes -------------------------------------------------------------------

        [Fact]
        public void ThemeIsRead()
        {
            var content = Build("<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"FarmAnchors\" /><Slot Ref=\"Sheds\"><Scatter Distance=\"35-40\" /></Slot>"
                + "<Slot Ref=\"Cars\" Profile=\"NearAnchor\" Chance=\"0.3\" /></Theme>");

            Assert.Empty(_log.Messages);
            RawTheme theme = Assert.Single(content.Themes);
            Assert.Equal("Farm", theme.Id);
            Assert.False(theme.Extend);
            Assert.Equal("Farm", theme.Def.Id);
            Assert.Equal("Scrap", theme.Def.Mod);
            Assert.Equal(1f, theme.Def.Weight);
            Assert.True(theme.Anchor.IsAnchor);
            Assert.Equal("anchor", theme.Anchor.Label);
            Assert.Equal("Scrap/FarmAnchors", theme.Anchor.Def.Ref);
            Assert.Null(theme.Anchor.Values.Placement);
            Assert.Equal(new[] { "Scrap/Sheds", "Scrap/Cars" }, theme.Slots.Select(s => s.Def.Ref));
            Assert.Equal(0.3f, theme.Slots[1].Values.Chance);
            Assert.False(theme.Slots[1].IsAnchor);
        }

        [Fact]
        public void ThemeWeightIsRead()
        {
            var content = Build("<Theme Id=\"Farm\" Owner=\"SPRT\" Weight=\"2.5\"><Anchor Ref=\"A\" /></Theme><Theme Id=\"Yard\" Owner=\"SPRT\" Weight=\"-1\"><Anchor Ref=\"A\" /></Theme>");

            Assert.Contains("Weight=\"-1\"", TestContent.OnlyError(_log).Text);
            Assert.Equal(2.5f, Assert.Single(content.Themes).Def.Weight);
            Assert.True(content.IsRejected("Theme", "Yard"));
        }

        [Fact]
        public void ThemeWithoutAnchorIsAnError()
        {
            var content = Build("<Theme Id=\"Farm\" Owner=\"SPRT\"><Slot Ref=\"Sheds\"><Scatter Distance=\"5\" /></Slot></Theme>");

            var message = TestContent.OnlyError(_log);
            Assert.Equal("Theme", message.Kind);
            Assert.Equal("Farm", message.Id);
            Assert.Contains("needs an <Anchor>", message.Text);
            Assert.Empty(content.Themes);
        }

        [Fact]
        public void ThemeWithTwoAnchorsIsAnError()
        {
            Build("<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"A\" /><Anchor Ref=\"B\" /></Theme>");

            Assert.Contains("<Anchor> appears more than once in <Theme>", TestContent.OnlyError(_log).Text);
        }

        [Fact]
        public void ThemeWithABadAnchorIsRejected()
        {
            var content = Build("<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"A\" Count=\"x\" /></Theme>");

            Assert.StartsWith("anchor: Count=\"x\"", TestContent.OnlyError(_log).Text);
            Assert.Empty(content.Themes);
            Assert.True(content.IsRejected("Theme", "Farm"));
        }

        [Fact]
        public void ThemeKeepsItsGoodSlotsNextToABadOne()
        {
            var content = Build("<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"A\" /><Slot Ref=\"B\" Chance=\"7\"><Scatter Distance=\"5\" /></Slot><Slot Ref=\"C\"><Scatter Distance=\"5\" /></Slot></Theme>");

            Assert.Equal(1, _log.ErrorCount);
            RawTheme theme = Assert.Single(content.Themes);
            Assert.True(theme.Slots[0].Invalid);
            Assert.False(theme.Slots[1].Invalid);
        }

        [Fact]
        public void AnchorAndSlotEntriesBecomeGeneratedPools()
        {
            var content = Build("<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor><Entry Prefab=\"Silo\" /></Anchor><Slot><Entry Prefab=\"Shed\" /><Scatter Distance=\"5\" /></Slot></Theme>"
                + "<Structure Prefab=\"Farm\"><Slot><Entry Prefab=\"Car\" /><Scatter Distance=\"5\" /></Slot></Structure>");

            Assert.Empty(_log.Messages);
            // A theme and a structure of the same id get different generated ids.
            Assert.Equal("Scrap/Farm/#slot1", content.Structures.Single(s => s.Id == "Farm").Slots[0].Def.Ref);
            Assert.Equal("Scrap/Farm/#theme-slot1", content.Themes[0].Slots[0].Def.Ref);
            Assert.Equal("Scrap/Farm/#theme-anchor", content.Themes[0].Anchor.Def.Ref);
            Assert.Equal("anchor of theme 'Farm'", content.Structures.Single(s => s.Id == "Silo").InlineIn);
        }

        [Fact]
        public void AnchorLineIsRead()
        {
            var content = Build("<Theme Id=\"Rail\" Owner=\"SPRT\"><Anchor Ref=\"Tracks\" Count=\"10-20\"><Line Direction=\"0\" /></Anchor></Theme>");

            Assert.Empty(_log.Messages);
            var line = Assert.IsType<LinePlacement>(content.Themes[0].Anchor.Values.Placement);
            Assert.Null(line.Distance);
            Assert.Null(line.Offset);
            Assert.Equal(20, content.Themes[0].Anchor.Values.Count.Value.Max);
        }

        [Fact]
        public void ExtendThemeOnlyAddsSlots()
        {
            var content = Build("<Theme Id=\"Farm\" Mode=\"Extend\"><Slot Ref=\"MySheds\"><Scatter Distance=\"20-30\" /></Slot></Theme>");

            Assert.Empty(_log.Messages);
            RawTheme theme = Assert.Single(content.Themes);
            Assert.True(theme.Extend);
            Assert.Null(theme.Anchor);
            Assert.Equal("Scrap/MySheds", Assert.Single(theme.Slots).Def.Ref);
        }

        [Theory]
        [InlineData("Weight=\"2\"", "", "Weight")]
        [InlineData("Owner=\"SCRAP\"", "", "Owner")]
        [InlineData("Loot=\"X\"", "", "Loot")]
        [InlineData("", "<Anchor Ref=\"A\" />", "<Anchor>")]
        [InlineData("", "<Conditions />", "<Conditions>")]
        [InlineData("", "<Signal />", "<Signal>")]
        public void ExtendThemeMayOnlyHoldSlots(string attribute, string element, string name)
        {
            var content = Build("<Theme Id=\"Farm\" Mode=\"Extend\" " + attribute + ">" + element + "<Slot Ref=\"A\"><Scatter Distance=\"5\" /></Slot></Theme>");

            Assert.StartsWith(name + " can't be set by an extension", TestContent.OnlyError(_log).Text);
            Assert.Empty(content.Themes);
        }

        [Fact]
        public void UnknownThemeModeIsAnError()
        {
            var content = Build("<Theme Id=\"Farm\" Mode=\"Add\"><Anchor Ref=\"A\" /></Theme>");

            Assert.Contains("the only Mode is Extend", TestContent.OnlyError(_log).Text);
            Assert.Empty(content.Themes);
        }

        [Fact]
        public void SameThemeIdTwiceInOneModIsAnError()
        {
            var content = Build("<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"A\" /></Theme><Theme Id=\"Yard\" Owner=\"SPRT\"><Anchor Ref=\"A\" /></Theme>", "<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"B\" /></Theme>");

            var message = TestContent.OnlyError(_log);
            Assert.Equal("Farm", message.Id);
            Assert.Contains("defined 2 times", message.Text);
            Assert.Contains(TestContent.File1, message.Text);
            Assert.Equal("Yard", Assert.Single(content.Themes).Id);
            Assert.True(content.IsRejected("Theme", "Farm"));
        }

        [Fact]
        public void AThemeMayShareItsIdWithAPoolOrStructure()
        {
            var content = Build("<Theme Id=\"Farm\" Owner=\"SPRT\"><Anchor Ref=\"Farm\" /></Theme><Pool Id=\"Farm\"><Entry Prefab=\"Silo\" /></Pool>");

            Assert.Empty(_log.Messages);
            Assert.Single(content.Themes);
            Assert.Single(content.Pools);
        }

        [Fact]
        public void StructuresWrittenInARejectedThemeStayDefined()
        {
            var content = Build("<Theme Id=\"Farm\" Owner=\"SPRT\" Weight=\"x\"><Anchor><Entry Prefab=\"Silo\" /></Anchor></Theme>");

            Assert.Equal(1, _log.ErrorCount);
            Assert.Empty(content.Themes);
            Assert.Equal("Silo", Assert.Single(content.Structures).Id);
        }

        // --- rules for a slot as a whole ----------------------------------------------

        private static SlotDef Final(Placement placement, int maxCount = 1, float chance = 1)
        {
            return new SlotDef { Ref = "A", Placement = placement, Count = new IntRange(1, maxCount), Chance = chance };
        }

        private static readonly FloatRange Ring = new FloatRange(5, 10);

        [Fact]
        public void GoodSlotsPassTheRules()
        {
            Assert.Null(SlotRules.Check(Final(new ScatterPlacement { Distance = Ring }, 4, 0.5f), false));
            Assert.Null(SlotRules.Check(Final(new PinnedPlacement()), false));
            Assert.Null(SlotRules.Check(Final(new LinePlacement { Distance = Ring }, 20), false));
            Assert.Null(SlotRules.Check(Final(new LinePlacement { Offset = Vector3.Zero, Yaw = 0 }, 20), false));
            Assert.Null(SlotRules.Check(Final(null), true));
            Assert.Null(SlotRules.Check(Final(new LinePlacement { Direction = 90 }, 20), true));
        }

        [Fact]
        public void SlotWithNoPlacementIsAnError()
        {
            Assert.Contains("needs a placement", SlotRules.Check(Final(null), false));
        }

        [Fact]
        public void CountAbove1OnAPinnedSlotIsAnError()
        {
            Assert.Contains("same spot", SlotRules.Check(Final(new PinnedPlacement(), 2), false));
            Assert.Contains("same spot", SlotRules.Check(Final(new PinnedPlacement { OnGround = true }, 2), false));
        }

        [Fact]
        public void LineWithNeitherRingNorOffsetIsAnError()
        {
            Assert.Contains("a line needs a Distance", SlotRules.Check(Final(new LinePlacement(), 5), false));
        }

        [Fact]
        public void AnchorWithScatterOrPinnedIsAnError()
        {
            Assert.Contains("no placement except a <Line>", SlotRules.Check(Final(new ScatterPlacement { Distance = Ring }), true));
            Assert.Contains("no placement except a <Line>", SlotRules.Check(Final(new PinnedPlacement()), true));
        }

        [Fact]
        public void AnchorLineWithRingOrOffsetIsAnError()
        {
            Assert.Contains("starts at the site", SlotRules.Check(Final(new LinePlacement { Distance = Ring }, 5), true));
            Assert.Contains("starts at the site", SlotRules.Check(Final(new LinePlacement { Offset = Vector3.Zero }, 5), true));
        }

        [Fact]
        public void AnchorWithYawOrFaceParentIsAnError()
        {
            Assert.Contains("always random", SlotRules.Check(Final(new LinePlacement { Yaw = 90 }, 5), true));
            Assert.Contains("always random", SlotRules.Check(Final(new LinePlacement { FaceParent = true }, 5), true));
        }

        [Fact]
        public void AnchorWithChanceBelow1IsAnError()
        {
            Assert.Contains("Chance below 1", SlotRules.Check(Final(null, 1, 0.9f), true));
        }

        [Fact]
        public void AnchorWithCountAbove1AndNoLineIsAnError()
        {
            Assert.Contains("Count above 1 needs a <Line>", SlotRules.Check(Final(null, 2), true));
        }

        [Theory]
        [InlineData("<Up x=\"0\" y=\"1\" z=\"0\" />", "slot 1: <Pinned> <Up> and <Forward> go together")]
        [InlineData("<Forward x=\"0\" y=\"1\" z=\"0\" /><Up x=\"0\" y=\"1\" z=\"0\" />", "slot 1: <Pinned> <Up> and <Forward> must be")]
        [InlineData("<Forward x=\"0\" y=\"0\" z=\"0\" /><Up x=\"0\" y=\"1\" z=\"0\" />", "slot 1: <Pinned> <Forward> has no length")]
        [InlineData("<Forward x=\"a\" y=\"0\" z=\"0\" /><Up x=\"0\" y=\"1\" z=\"0\" />", "slot 1: <Pinned> <Forward> is x=\"a\"")]
        public void PinnedDirectionErrorsSayWhichSlot(string directions, string expectedStart)
        {
            Slot("<Slot Ref=\"A\"><Pinned><Offset x=\"1\" y=\"0\" z=\"2\" />" + directions + "</Pinned></Slot>");

            Assert.StartsWith(expectedStart, TestContent.OnlyError(_log).Text);
        }

        [Fact]
        public void AnUnreadableOnGroundGivesOneError()
        {
            // Not also errors about the offset's y and the Yaw, which depend on it.
            BadSlot("<Slot Ref=\"A\"><Pinned OnGround=\"True\" Yaw=\"90\"><Offset x=\"14\" z=\"-3\" /></Pinned></Slot>", "<Pinned> OnGround=\"True\": expected true or false");
        }

        [Fact]
        public void AnUnreadableRequiredIsRememberedAsUnsure()
        {
            // The resolver then takes the slot as Required.
            RawSlot slot = BadSlot("<Slot Ref=\"A\" Required=\"True\"><Scatter Distance=\"5\" /></Slot>", "Required=\"True\"");

            Assert.Null(slot.Values.Required);
            Assert.True(slot.RequiredUnsure);
        }
    }
}
