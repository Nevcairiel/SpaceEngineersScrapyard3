using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Planning;
using Scrapyard.UnitTests.Planning;
using Scrapyard.UnitTests.Prefabs;
using VRageMath;
using Xunit;
using Dir = VRageMath.Base6Directions.Direction;

namespace Scrapyard.UnitTests.Content
{
    /// <summary>The validator reads and measures the prefab of every structure.</summary>
    public class MeasureStepTests : PipelineTestBase
    {
        private const string Theme = "<Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"Shed\" /></Theme>";

        public MeasureStepTests()
        {
            Game = new FakeGameData { AnyDefinition = true };
        }

        private static PrefabBuilder Building(string name)
        {
            return new PrefabBuilder(name).Grid(isStatic: true).Armor(0, 0, 0);
        }

        private static PrefabBuilder Loose(string name)
        {
            return new PrefabBuilder(name).Grid().Armor(0, 0, 0);
        }

        // What is said at the structure, as "E: text" or "W: text".
        private List<string> About(string id)
        {
            return Log.Messages.Where(m => m.Kind == Kinds.Structure && m.Id == id)
                .Select(m => (m.Severity == ContentSeverity.Error ? "E: " : "W: ") + m.Text).ToList();
        }

        [Theory]
        [InlineData(0.25f, false)]
        [InlineData(0.75f, true)]
        public void WorldBurialAppliesToBothMeasurementAndStanding(float burial, bool warning)
        {
            Game.With(Building("Shed").Grid(large: false, saved: MatrixD.CreateTranslation(5, -0.5, 0)).Armor(0, 0, 0).Build());
            Game.With(Loose("Cart").Build());
            var files = new FakeContentFiles();
            files.AddFile(files.AddMod("A"), ContentFileReader.ManifestPath,
                "<ScrapyardManifest SchemaVersion='1' Id='A'><Structure Prefab='Shed' GroundOffset='0'/>" +
                "<Structure Prefab='Cart' GroundOffset='0'/>" + Theme + "</ScrapyardManifest>");
            var registry = ContentLoader.Load(files, Game, burial);
            Assert.Equal(warning, registry.Log.Messages.Any(m => m.Text.Contains("below the ground on flat terrain")));
            var terrain = new FlatTerrain();
            var frame = new MapFrame(terrain, new Vector3D(0, 300, 0));
            Assert.Equal(-burial, PieceStand.At(terrain, frame, registry.Structures["A/Shed"], Vector2D.Zero, 0, true).Bottom);
            Assert.Equal(0, PieceStand.At(terrain, frame, registry.Structures["A/Cart"], Vector2D.Zero, 0, true).Bottom);
        }

        [Fact]
        public void AStructureGetsItsMeasure()
        {
            Game.With(Building("Shed").Armor(1, 0, 0).Build());

            ContentRegistry registry = Load("<Structure Prefab=\"Shed\" GroundOffset=\"-0.5\" />" + Theme);

            Assert.Empty(Log.Messages);
            PieceMeasure piece = registry.Structures["A/Shed"].Piece;
            Assert.Equal(new Vector3(-2.5f, 0, -1.25f), piece.Box.Min);
            Assert.Equal(new Vector3(2.5f, 2.5f, 1.25f), piece.Box.Max);
            Assert.True(piece.HasStatic);
            Assert.Equal(1, registry.PrefabsRead);
        }

        [Fact]
        public void ProcessingIsAppliedBeforeMeasuring()
        {
            Game.With(Building("Shed").Remote(1, 0, 0, b => b.Forward = Dir.Right).Build());

            ContentRegistry registry = Load("<ProcessingRules Id=\"Strip\"><RemoveBlocks Type=\"RemoteControl\" /></ProcessingRules>"
                + "<ProcessingRules Id=\"More\"><RemoveBlocks Name=\"Nothing\" /></ProcessingRules>"
                + "<Structure Prefab=\"Shed\" GroundOffset=\"-0.5\" Processing=\"More, Strip\" />" + Theme);

            Assert.Empty(Log.Messages);
            PieceMeasure piece = registry.Structures["A/Shed"].Piece;
            Assert.Equal(OrientationSource.Block, piece.Source);
            Assert.Equal(1, piece.Blocks);
            Assert.Equal(new[] { 1 }, piece.Grids[0].Removed);
        }

        [Fact]
        public void TheClearingRulesOfEveryNamedSetApplyTogether()
        {
            // Blocks 1 and 3 are cleared, each by another set; block 2 by none. All stay.
            Game.With(Building("Shed").Block("CargoContainer", "Small", 1, 0, 0).Block("CargoContainer", "Big", 2, 0, 0)
                .Block("Reactor", "Small", 3, 0, 0).Build());

            ContentRegistry registry = Load("<ProcessingRules Id=\"Cargo\"><ClearInventories Subtype=\"Small\" Type=\"CargoContainer\" /></ProcessingRules>"
                + "<ProcessingRules Id=\"Power\"><ClearInventories Type=\"Reactor\" /></ProcessingRules>"
                + "<Structure Prefab=\"Shed\" GroundOffset=\"-0.5\" Processing=\"Power, Cargo\" />" + Theme);

            Assert.Empty(Log.Messages);
            PieceMeasure piece = registry.Structures["A/Shed"].Piece;
            Assert.Equal(4, piece.Blocks);
            Assert.Empty(piece.Grids[0].Removed);
            Assert.Equal(new[] { 1, 3 }, piece.Grids[0].Cleared);
        }

        // ---- Errors: the structure is not used ----

        [Fact]
        public void APrefabTheGameDoesNotHaveIsAnError()
        {
            ContentRegistry registry = Load("<Structure Prefab=\"Shed\" />" + Theme);

            Assert.Equal(new[] { "E: Prefab=\"Shed\": the game has no prefab with this name. The structure is not used, and neither is a pool entry for it" }, About("Shed"));
            Assert.Empty(registry.Structures);
            Assert.Equal(0, registry.PrefabsRead);
        }

        [Fact]
        public void APrefabWhoseFileCantBeReadIsAnError()
        {
            Game.WithUnreadable("Shed");

            Load("<Structure Prefab=\"Shed\" />" + Theme);

            Assert.Equal(new[] { "E: Prefab=\"Shed\": the prefab's file could not be read: the file is broken. The structure is not used, and neither is a pool entry for it" }, About("Shed"));
        }

        [Fact]
        public void APrefabThatCantBeMeasuredIsAnError()
        {
            Game.With(Building("Shed").Grid(large: false, isStatic: true).Armor(0, 0, 0).Build());

            ContentRegistry registry = Load("<Structure Prefab=\"Shed\" />" + Theme);

            Assert.Equal(new[] { "E: grid 2 of the prefab is a small grid that is set static, and a small grid can't be static. The structure is not used, and neither is a pool entry for it" }, About("Shed"));
            Assert.Empty(registry.Structures);
        }

        [Fact]
        public void RulesThatRemoveEveryBlockAreAnError()
        {
            Game.With(Building("Shed").Build());

            Load("<ProcessingRules Id=\"Strip\"><RemoveBlocks Type=\"CubeBlock\" /></ProcessingRules><Structure Prefab=\"Shed\" Processing=\"Strip\" />" + Theme);

            Assert.Equal(new[] { "E: its processing rules remove every block of the prefab. The structure is not used, and neither is a pool entry for it" }, About("Shed"));
        }

        [Fact]
        public void AStructureWithoutAUsablePrefabGoesThroughTheCascade()
        {
            Game.With(Loose("Cart").Build());

            ContentRegistry registry = Load("<Structure Prefab=\"Shed\" /><Structure Prefab=\"Cart\" />"
                + "<Pool Id=\"P\"><Entry Ref=\"Shed\" /><Entry Ref=\"Cart\" /></Pool>"
                + Theme + "<Theme Id=\"U\" Owner=\"SPRT\"><Anchor Ref=\"P\" /></Theme>");

            Assert.Equal(new[]
            {
                "Structure Shed: Prefab=\"Shed\": the game has no prefab with this name. The structure is not used, and neither is a pool entry for it",
                "Theme T: the anchor can't be placed: 'Shed' is not used (see its error). A theme can't do without its anchor, so it is not used",
            }, Errors.Select(m => m.Kind + " " + m.Id + ": " + m.Text));
            Assert.Equal(new[] { "A/Cart" }, registry.Structures.Keys);
            Assert.Equal(new[] { "A/Cart" }, registry.Pools["A/P"].Entries.Select(e => e.Ref));
            Assert.Equal(new[] { "A/U" }, registry.Themes.Keys);
            Assert.Equal(2, registry.Disabled);
        }

        [Fact]
        public void AnUnreadablePrefabCostsOnlyItsStructures()
        {
            Game.WithUnreadable("Broken").With(Building("Shed").Build());

            ContentRegistry registry = Load("<Structure Prefab=\"Shed\" GroundOffset=\"-0.5\" /><Structure Id=\"One\" Prefab=\"Broken\" /><Structure Id=\"Two\" Prefab=\"Broken\" />" + Theme);

            Assert.Equal(2, Errors.Count);
            Assert.Single(About("One"));
            Assert.Single(About("Two"));
            Assert.Equal(new[] { "A/Shed" }, registry.Structures.Keys);
            Assert.Equal(new[] { "A/T" }, registry.Themes.Keys);
            Assert.Equal(new[] { "Shed", "Broken" }, Game.Read);
        }

        [Fact]
        public void AMistypedPrefabInAPoolEntryIsOneError()
        {
            Game.With(Loose("Cart").Build());

            ContentRegistry registry = Load("<Pool Id=\"P\"><Entry Prefab=\"Typo\" /><Entry Prefab=\"Cart\" /></Pool><Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"P\" /></Theme>");

            Assert.Equal("Prefab=\"Typo\": the game has no prefab with this name. The structure is not used, and neither is a pool entry for it", Assert.Single(Log.Messages).Text);
            Assert.Single(registry.Pools["A/P"].Entries);
        }

        [Fact]
        public void APrefabThatMakesMeasuringFailCostsOnlyItsStructures()
        {
            Game.WithFailing("Odd").With(Building("Shed").Build());

            ContentRegistry registry = Load("<Structure Prefab=\"Shed\" GroundOffset=\"-0.5\" /><Structure Prefab=\"Odd\" />" + Theme);

            string error = Assert.Single(About("Odd"));
            Assert.StartsWith("E: Prefab=\"Odd\": measuring the prefab failed unexpectedly: System.InvalidOperationException: boom", error);
            Assert.EndsWith(". The structure is not used, and neither is a pool entry for it", error);
            Assert.Single(Errors);
            Assert.Equal(new[] { "A/Shed" }, registry.Structures.Keys);
            Assert.Equal(new[] { "Odd", "Shed" }, Game.Freed.OrderBy(n => n));
        }

        [Fact]
        public void AStructureAlreadyOutIsNotMeasured()
        {
            Load("<Structure Prefab=\"Shed\" Processing=\"Nope\" />" + Theme);

            Assert.Empty(Game.Read);
            string error = Assert.Single(About("Shed"));
            Assert.StartsWith("E: Processing names 'Nope'", error);
        }

        // ---- Reading and freeing ----

        [Fact]
        public void TwoStructuresOfOnePrefabReadItOnce()
        {
            Game.With(Loose("Cart").Build());

            ContentRegistry registry = Load("<Structure Id=\"Shed\" Prefab=\"Cart\" /><Structure Id=\"Other\" Prefab=\"Cart\" MaxSlope=\"3\" />" + Theme);

            Assert.Equal(new[] { "Cart" }, Game.Read);
            Assert.Equal(new[] { "Cart" }, Game.Freed);
            Assert.Equal(1, registry.PrefabsRead);
            Assert.NotNull(registry.Structures["A/Shed"].Piece);
            Assert.NotNull(registry.Structures["A/Other"].Piece);
            Assert.NotSame(registry.Structures["A/Shed"].Piece, registry.Structures["A/Other"].Piece);
        }

        [Fact]
        public void EveryPrefabReadIsFreed()
        {
            Game.With(Loose("Cart").Build())
                .With(Building("Bad").Grid(large: false, isStatic: true).Armor(0, 0, 0).Build())
                .WithUnreadable("Broken");

            ContentRegistry registry = Load("<Structure Id=\"Shed\" Prefab=\"Cart\" /><Structure Prefab=\"Bad\" /><Structure Prefab=\"Broken\" /><Structure Prefab=\"Missing\" />" + Theme);

            Assert.Equal(new[] { "Bad", "Broken", "Cart" }, Game.Freed.OrderBy(n => n));
            Assert.Equal(2, registry.PrefabsRead);
        }

        // ---- Warnings ----

        [Fact]
        public void WhatTheMeasuringWarnsAboutIsSaidAtTheStructure()
        {
            Game.With(Loose("Shed").Remote(1, 0, 0).Remote(2, 0, 0, b => b.Forward = Dir.Left).Build());

            ContentRegistry registry = Load("<Structure Prefab=\"Shed\" />" + Theme);

            string warning = Assert.Single(About("Shed"));
            Assert.StartsWith("W: the prefab has several blocks that are equally good to take its orientation from", warning);
            Assert.NotNull(registry.Structures["A/Shed"].Piece);
        }

        [Fact]
        public void AWarningAboutAStructureThatGoesIsNotSaid()
        {
            Game.With(Loose("Shed").Remote(1, 0, 0).Remote(2, 0, 0, b => b.Forward = Dir.Left).Build());

            ContentRegistry registry = Load("<Structure Prefab=\"Shed\" GroundOffset=\"-1\"><Slot Ref=\"Nope\" Required=\"true\">" + Scatter + "</Slot></Structure>" + Theme);

            Assert.Empty(registry.Structures);
            Assert.DoesNotContain(Warnings, m => m.Id == "Shed" && (m.Text.Contains("equally good") || m.Text.Contains("GroundOffset")));
        }

        [Fact]
        public void SinkingAStructureWithoutAStaticGridIsAWarning()
        {
            Game.With(Loose("Shed").Build());

            Load("<Structure Prefab=\"Shed\" GroundOffset=\"-1\" />" + Theme);

            Assert.Equal(new[] { "W: GroundOffset=\"-1\": the structure has no static grid, so it can't be sunk into the ground; this has no effect" }, About("Shed"));
        }

        [Fact]
        public void LiftingAStructureWithAStaticGridIsAWarning()
        {
            Game.With(Building("Shed").Build());

            Load("<Structure Prefab=\"Shed\" GroundOffset=\"1.5\" />" + Theme);

            Assert.Equal(new[] { "W: GroundOffset=\"1.5\": the structure has a static grid, so it can't be lifted off the ground; this has no effect" }, About("Shed"));
        }

        [Theory]
        [InlineData("")]
        [InlineData(" GroundOffset=\"0\"")]
        [InlineData(" Profile=\"Up\"")]
        public void AStaticStructureThatIsNotSunkIsFine(string attributes)
        {
            Game.With(Building("Shed").Build());

            Load("<StructureProfile Id=\"Up\" GroundOffset=\"1\" /><Structure Prefab=\"Shed\"" + attributes + " />" + Theme);

            Assert.Empty(About("Shed"));
        }

        [Fact]
        public void AnInheritedGroundOffsetIsNotReported()
        {
            Game.With(Loose("Shed").Build());

            Load("<StructureProfile Id=\"Sunk\" GroundOffset=\"-1\" /><Structure Prefab=\"Shed\" Profile=\"Sunk\" />" + Theme);

            Assert.Empty(Log.Messages);
        }

        [Fact]
        public void AStructureWithoutAStaticGridMayBeLifted()
        {
            Game.With(Loose("Shed").Build());

            Load("<Structure Prefab=\"Shed\" GroundOffset=\"0.5\" />" + Theme);

            Assert.Empty(Log.Messages);
        }

        [Theory]
        [InlineData(-0.7, "W: a small grid of this static structure reaches 0.20 m below the ground on flat terrain, where the structure is sunk by 0.5 m")]
        [InlineData(-0.57, "W: a small grid of this static structure reaches 0.07 m below the ground on flat terrain, where the structure is sunk by 0.5 m")]
        [InlineData(-0.55, null)]
        [InlineData(0.0, null)]
        public void ASmallGridOfAStaticStructureInTheGroundIsAWarning(double height, string expected)
        {
            // The large block's bottom is the piece's, 1.25 m below its grid's origin, and the
            // piece is sunk by 0.5 m: the ground is 0.75 m below that origin. The small grid
            // reaches 0.25 m below its own origin, and 0.05 m in the ground is let pass.
            Game.With(Building("Shed").Grid(large: false, saved: MatrixD.CreateTranslation(5, height, 0)).Armor(0, 0, 0).Build());

            Load("<Structure Prefab=\"Shed\" GroundOffset=\"-0.5\" />" + Theme);

            Assert.Equal(expected == null ? new string[0] : new[] { expected }, About("Shed"));
        }

        [Theory]
        [InlineData("0", -0.57, "W: a small grid of this static structure reaches 0.07 m below the ground on flat terrain, where the structure is sunk by 0.5 m")]
        [InlineData("0", -0.55, null)]
        [InlineData("-0.2", -0.57, "W: a small grid of this static structure reaches 0.07 m below the ground on flat terrain, where the structure is sunk by 0.5 m")]
        [InlineData("1", -0.57, "W: a small grid of this static structure reaches 0.07 m below the ground on flat terrain, where the structure is sunk by 0.5 m")]
        public void TheSmallGridWarningCountsTheHalfMetreEveryStaticStructureIsBuried(string offset, double height, string expected)
        {
            // As above: a static structure is 0.5 m in the ground whatever its offset says less.
            Game.With(Building("Shed").Grid(large: false, saved: MatrixD.CreateTranslation(5, height, 0)).Armor(0, 0, 0).Build());

            Load("<Structure Prefab=\"Shed\" GroundOffset=\"" + offset + "\" />" + Theme);

            var all = new List<string>(About("Shed"));
            all.RemoveAll(m => m.Contains("can't be lifted"));
            Assert.Equal(expected == null ? new string[0] : new[] { expected }, all);
        }

        [Theory]
        [InlineData(0.5, "W: a large dynamic grid of this static structure reaches 1.50 m below the ground on flat terrain, where the structure is sunk by 2 m")]
        [InlineData(1.93, "W: a large dynamic grid of this static structure reaches 0.07 m below the ground on flat terrain, where the structure is sunk by 2 m")]
        [InlineData(1.95, null)]
        [InlineData(3.0, null)]
        public void ALargeLooseGridOfAStaticStructureInTheGroundIsAWarning(double height, string expected)
        {
            // The bottom of the static grid is 1.25 m below its origin and sunk by 2 m: the
            // ground is 0.75 m above that origin. The dynamic block, too, reaches 1.25 m below its own.
            Game.With(Building("Shed").Armor(0, 1, 0).Grid(saved: MatrixD.CreateTranslation(5, height, 0)).Armor(0, 0, 0).Build());

            Load("<Structure Prefab=\"Shed\" GroundOffset=\"-2\" />" + Theme);

            Assert.Equal(expected == null ? new string[0] : new[] { expected }, About("Shed"));
        }

        [Fact]
        public void ASecondStaticGridMayReachIntoTheGround()
        {
            Game.With(Building("Shed").Armor(0, 1, 0).Grid(isStatic: true, saved: MatrixD.CreateTranslation(5, 0.5, 0)).Armor(0, 0, 0).Build());

            Load("<Structure Prefab=\"Shed\" GroundOffset=\"-2\" />" + Theme);

            Assert.Empty(About("Shed"));
        }

        [Fact]
        public void ASmallAndALargeGridInTheGroundAreBothReportedEachByItsDeepest()
        {
            Game.With(Building("Shed").Armor(0, 1, 0)
                .Grid(saved: MatrixD.CreateTranslation(5, 1.5, 0)).Armor(0, 0, 0)
                .Grid(large: false, saved: MatrixD.CreateTranslation(-5, 0.5, 0)).Armor(0, 0, 0)
                .Grid(saved: MatrixD.CreateTranslation(0, 1, 5)).Armor(0, 0, 0)
                .Grid(large: false, saved: MatrixD.CreateTranslation(-5, 0.25, 5)).Armor(0, 0, 0)
                .Grid(saved: MatrixD.CreateTranslation(0, 1.5, -5)).Armor(0, 0, 0)
                .Grid(large: false, saved: MatrixD.CreateTranslation(-5, 0.5, -5)).Armor(0, 0, 0).Build());

            Load("<Structure Prefab=\"Shed\" GroundOffset=\"-2\" />" + Theme);

            Assert.Equal(new[]
            {
                "W: a small grid of this static structure reaches 0.75 m below the ground on flat terrain, where the structure is sunk by 2 m",
                "W: a large dynamic grid of this static structure reaches 1.00 m below the ground on flat terrain, where the structure is sunk by 2 m"
            }, About("Shed"));
        }

        [Fact]
        public void ALargeGridThatLosesEveryBlockIsNotReported()
        {
            Game.With(Building("Shed").Armor(0, 1, 0).Grid(saved: MatrixD.CreateTranslation(5, -1, 0)).Block("CargoContainer", "X", 0, 0, 0).Build());

            Load("<ProcessingRules Id=\"Strip\"><RemoveBlocks Type=\"CargoContainer\" /></ProcessingRules><Structure Prefab=\"Shed\" GroundOffset=\"-2\" Processing=\"Strip\" />" + Theme);

            Assert.Empty(About("Shed"));
        }

        [Fact]
        public void ALargeGridOfAStructureWithoutAStaticGridIsNotReported()
        {
            Game.With(Loose("Shed").Grid(saved: MatrixD.CreateTranslation(5, 0, 0)).Armor(0, 0, 0).Build());

            Load("<Structure Prefab=\"Shed\" GroundOffset=\"-2\" />" + Theme);

            Assert.Contains("can't be sunk into the ground", Assert.Single(About("Shed")));
        }

        [Fact]
        public void ASmallGridThatLosesEveryBlockIsNotReported()
        {
            Game.With(Building("Shed").Grid(large: false, saved: MatrixD.CreateTranslation(5, -1.05, 0)).Block("CargoContainer", "X", 0, 0, 0).Build());

            Load("<ProcessingRules Id=\"Strip\"><RemoveBlocks Type=\"CargoContainer\" /></ProcessingRules><Structure Prefab=\"Shed\" GroundOffset=\"-0.5\" Processing=\"Strip\" />" + Theme);

            Assert.Empty(About("Shed"));
        }

        [Fact]
        public void TheSmallGridWarningUsesTheFootprintsBottom()
        {
            // The footprint's bottom is 1 m below the large block's and the pivot 0.5 m above
            // that; sunk by 2.4 m the ground is 1.9 m above the pivot. The small grid's bottom
            // is 1 m above the large block's, so 1.5 m above the pivot.
            Game.With(Building("Shed").Grid(large: false, saved: MatrixD.CreateTranslation(5, 0, 0)).Armor(0, 0, 0).Build());

            Load("<Structure Prefab=\"Shed\" GroundOffset=\"-2.4\"><Footprint><Min x=\"-2\" y=\"-1\" z=\"-2\" /><Max x=\"2\" y=\"3\" z=\"2\" /></Footprint><Pivot x=\"0\" y=\"0.5\" z=\"0\" /></Structure>" + Theme);

            Assert.Equal(new[] { "W: a small grid of this static structure reaches 0.40 m below the ground on flat terrain, where the structure is sunk by 2.4 m" }, About("Shed"));
        }

        // ---- Poses ----

        private const string OnItsSide = "<Pose /><Pose Roll=\"90\" />";

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void EveryTurnedPoseIsMeasured(bool oneAsBuilt)
        {
            Game.With(Building("Shed").Armor(1, 0, 0).Build());
            Game.With(Loose("Cart").Build());
            var files = new FakeContentFiles();
            files.AddFile(files.AddMod("A"), ContentFileReader.ManifestPath,
                "<ScrapyardManifest SchemaVersion='1' Id='A'><Defaults Loot='Tools' Processing='Clean'/><Structure Prefab='Cart'/>"
                + "<ProcessingRules Id='Clean'><RemoveBlocks Name='DeleteMe'/></ProcessingRules>"
                + "<LootRules Id='Tools'><Rule Container='Box' Count='1'><Block Type='CubeBlock'/></Rule></LootRules>"
                + "<Structure Prefab='Shed' GroundOffset='-0.5' MaxSlope='12' MaxHeightVariation='4' Loot='Tools'>"
                + "<Pose Pitch='90' Weight='2'/><Pose Roll='90'/>" + (oneAsBuilt ? "<Pose/>" : "")
                + "<Slot Ref='Cart'><Scatter Distance='5'/></Slot></Structure>" + Theme + "</ScrapyardManifest>");

            // Not the default burial: a pose left without it would not show.
            ContentRegistry registry = ContentLoader.Load(files, Game, 1.25f);

            Assert.Empty(registry.Log.Messages.Where(m => m.Severity == ContentSeverity.Error).Select(m => m.Text));
            StructureDef shed = registry.Structures["A/Shed"];
            Assert.Null(shed.Pose);
            Assert.Equal(new Vector3(-2.5f, 0, -1.25f), shed.Piece.Box.Min);
            Assert.Equal(new Vector3(2.5f, 2.5f, 1.25f), shed.Piece.Box.Max);
            Assert.Equal(oneAsBuilt ? 3 : 2, shed.Poses.Count);
            if (oneAsBuilt)
                Assert.Same(shed, shed.Poses[2].Structure);

            // On its tail it is as wide as before; on its side it is as high as it was wide.
            Assert.Equal(new Vector3(2.5f, 2.5f, 1.25f), shed.Poses[0].Structure.Piece.Box.Max);
            Assert.Equal(new Vector3(1.25f, 5, 1.25f), shed.Poses[1].Structure.Piece.Box.Max);
            var terrain = new FlatTerrain();
            var frame = new MapFrame(terrain, new Vector3D(0, 300, 0));
            foreach (PoseDef pose in shed.Poses.Take(2))
            {
                StructureDef posed = pose.Structure;
                Assert.NotSame(shed, posed);
                Assert.Same(pose, posed.Pose);
                Assert.Equal(", pose " + pose.Number, posed.PoseText);
                Assert.Empty(posed.Poses);
                Assert.Equal("A/Shed", posed.Key);
                Assert.Same(shed.Slots, posed.Slots);
                Assert.Same(shed.Processing, posed.Processing);
                Assert.Same(shed.Origins, posed.Origins);
                Assert.Equal("A/Tools", posed.Loot);
                Assert.Equal("A/Tools", posed.DefaultLoot);
                Assert.Equal(12, posed.MaxSlope);
                Assert.Equal(4, posed.MaxHeightVariation);
                Assert.Equal(-0.5f, posed.GroundOffset);
                Assert.Equal(-1.25, PieceStand.At(terrain, frame, posed, Vector2D.Zero, 0, true).Bottom);
            }

            Assert.Equal(2, registry.Structures.Count);
        }

        [Fact]
        public void ThePrefabIsReadOnceForAllPoses()
        {
            Game.With(Building("Shed").Build());

            ContentRegistry registry = Load("<Structure Prefab=\"Shed\">" + OnItsSide + "<Pose Roll=\"-90\" /></Structure>" + Theme);

            Assert.Empty(Log.Messages);
            Assert.Equal(new[] { "Shed" }, Game.Read);
            Assert.Equal(1, registry.PrefabsRead);
        }

        [Fact]
        public void APrefabThatCantBeReadIsOneError()
        {
            Game.WithUnreadable("Shed");

            ContentRegistry registry = Load("<Structure Prefab=\"Shed\">" + OnItsSide + "<Pose Roll=\"-90\" /></Structure>" + Theme);

            Assert.Single(About("Shed"));
            Assert.Empty(registry.Structures);
        }

        [Fact]
        public void AWarningAboutThePrefabIsSaidOnce()
        {
            Game.With(Building("Shed").Block("Modded", "Thing", 1, 0, 0, b => b.Known = false).Build());

            Load("<Structure Prefab=\"Shed\"><Pose Pitch=\"90\" /><Pose Roll=\"90\" /><Pose Roll=\"-90\" /></Structure>" + Theme);

            Assert.StartsWith("W: ", Assert.Single(About("Shed")));
        }

        [Fact]
        public void ASmallGridInTheGroundIsReportedForItsPose()
        {
            // The small grid sits at the right side of the block. As built it is 1 m above the
            // bottom. Laid on the right side it is the lowest thing, and all that is sunk is
            // its own 0.5 m, of which 0.05 m stay clear. On the left side it is on top.
            Game.With(Building("Shed").Grid(large: false, saved: MatrixD.CreateTranslation(1.5, 0, 0)).Armor(0, 0, 0).Build());

            Load("<Structure Prefab=\"Shed\" GroundOffset=\"-0.75\">" + OnItsSide + "<Pose Roll=\"-90\" /></Structure>" + Theme);

            Assert.Equal(new[] { "W: pose 2: a small grid of this static structure reaches 0.75 m below the ground on flat terrain, where the structure is sunk by 0.75 m" }, About("Shed"));
        }

        [Fact]
        public void ALargeLooseGridInTheGroundIsReportedForItsPose()
        {
            // As above, with a large block beside it that is 5 m up: on its right side it is
            // the static block that lies 2.5 m higher, and the dynamic one is the lowest.
            Game.With(Building("Shed").Grid(saved: MatrixD.CreateTranslation(2.5, 5, 0)).Armor(0, 0, 0).Build());

            Load("<Structure Prefab=\"Shed\" GroundOffset=\"-0.75\">" + OnItsSide + "<Pose Roll=\"-90\" /></Structure>" + Theme);

            Assert.Equal(new[] { "W: pose 2: a large dynamic grid of this static structure reaches 0.75 m below the ground on flat terrain, where the structure is sunk by 0.75 m" }, About("Shed"));
        }

        [Theory]
        [InlineData(10, 0, "", false)]
        [InlineData(0, 12, "", false)]
        [InlineData(20, 0, "", true)]
        [InlineData(8, 0, "Poses=\"false\"", false)]
        [InlineData(10, 0, "Poses=\"false\"", true)]
        public void AThemesPinFarOutsideIsReportedOnlyIfItIsForEveryPose(double x, double y, string anchor, bool warns)
        {
            // A mast of three blocks, 7.5 m high and 2.5 m wide, grown by 7.5 m. As built, 8.75 m
            // to the side and 15 m up are near enough; on its side, 11.25 m and 10 m.
            Game.With(Building("Shed").Armor(0, 1, 0).Armor(0, 2, 0).Build());
            Game.With(Loose("Cart").Build());

            Load("<Structure Prefab=\"Cart\" /><Structure Prefab=\"Shed\">" + OnItsSide + "</Structure>"
                + "<Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"Shed\" " + anchor + " /><Slot Ref=\"Cart\"><Pinned><Offset x=\"" + x + "\" y=\"" + y + "\" z=\"0\" /></Pinned></Slot></Theme>");

            Assert.Equal(warns ? 1 : 0, Log.Messages.Count(m => m.Text.Contains("far outside the anchor's structure")));
            Assert.Equal(warns ? 1 : 0, Log.Messages.Count);
        }

        [Theory]
        [InlineData("", 1)]
        [InlineData("Poses=\"false\"", 0)]
        public void AThemesPinIsNotHeldAgainstAnAnchorAsBuiltThatNeverStandsSo(string anchor, int warnings)
        {
            // The mast from above, always on its side: 12 m up is out of reach. As built it isn't.
            Game.With(Building("Shed").Armor(0, 1, 0).Armor(0, 2, 0).Build());
            Game.With(Loose("Cart").Build());

            Load("<Structure Prefab=\"Cart\" /><Structure Prefab=\"Shed\"><Pose Roll=\"90\" /></Structure>"
                + "<Theme Id=\"T\" Owner=\"SPRT\"><Anchor Ref=\"Shed\" " + anchor + " /><Slot Ref=\"Cart\"><Pinned><Offset x=\"0\" y=\"12\" z=\"0\" /></Pinned></Slot></Theme>");

            Assert.Equal(warnings, Log.Messages.Count(m => m.Text.Contains("far outside the anchor's structure")));
            Assert.Equal(warnings, Log.Messages.Count);
        }
    }
}
