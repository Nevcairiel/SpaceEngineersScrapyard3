using System;
using Scrapyard.Engine.Prefabs;
using VRageMath;
using Xunit;
using Dir = VRageMath.Base6Directions.Direction;

namespace Scrapyard.UnitTests.Prefabs
{
    public class OrientationPickTests
    {
        private static OrientationPick Pick(PrefabBuilder prefab)
        {
            return OrientationPick.From(prefab.Build());
        }

        private static void IsBlock(OrientationPick pick, int grid, int block)
        {
            Assert.Equal(OrientationSource.Block, pick.Source);
            Assert.Equal(grid + "/" + block, pick.Grid + "/" + pick.Block);
        }

        private static void Same(Vector3D expected, Vector3D actual)
        {
            Assert.True(Vector3D.Distance(expected, actual) < 1e-6, "expected " + expected + ", got " + actual);
        }

        private static Action<BlockData> Seat = b => b.ShipControl = false;
        private static Action<BlockData> Broken = b => b.Functional = false;

        // ---- The game's rule, within the grids asked ----

        [Fact]
        public void AControllingCockpitBeatsARemoteControl()
        {
            IsBlock(Pick(new PrefabBuilder("P").Grid().Remote(0, 0, 0).Cockpit(1, 0, 0)), 0, 1);
        }

        [Fact]
        public void ASeatLosesToARemoteControl()
        {
            IsBlock(Pick(new PrefabBuilder("P").Grid().Cockpit(0, 0, 0, Seat).Remote(1, 0, 0)), 0, 1);
        }

        [Fact]
        public void ASeatIsTakenWhenThereIsNoRemoteControl()
        {
            IsBlock(Pick(new PrefabBuilder("P").Grid().Armor(0, 0, 0).Cockpit(1, 0, 0, Seat)), 0, 1);
        }

        [Fact]
        public void ACockpitThatIsNotFunctionalIsIgnored()
        {
            IsBlock(Pick(new PrefabBuilder("P").Grid().Cockpit(0, 0, 0, Broken).Remote(1, 0, 0)), 0, 1);
            IsBlock(Pick(new PrefabBuilder("P").Grid().Cockpit(0, 0, 0, Broken).Cockpit(1, 0, 0, Seat)), 0, 1);
        }

        [Fact]
        public void TheMainCockpitComesFirst()
        {
            IsBlock(Pick(new PrefabBuilder("P").Grid().Cockpit(0, 0, 0).Cockpit(1, 0, 0, b => b.Main = true)), 0, 1);
        }

        [Fact]
        public void AMainSeatComesBeforeAControllingCockpitAndThenLosesToARemoteControl()
        {
            Action<BlockData> mainSeat = b => { b.Main = true; b.ShipControl = false; };

            // The game sorts the main one to the front and only asks that one whether it controls.
            IsBlock(Pick(new PrefabBuilder("P").Grid().Cockpit(0, 0, 0).Cockpit(1, 0, 0, mainSeat).Remote(2, 0, 0)), 0, 2);
            IsBlock(Pick(new PrefabBuilder("P").Grid().Cockpit(0, 0, 0).Cockpit(1, 0, 0, mainSeat)), 0, 1);
        }

        [Fact]
        public void AControllingCockpitComesBeforeASeat()
        {
            IsBlock(Pick(new PrefabBuilder("P").Grid().Cockpit(0, 0, 0, Seat).Cockpit(1, 0, 0).Remote(2, 0, 0)), 0, 1);
        }

        [Fact]
        public void OfTwoCockpitsThatTieTheFirstInTheFileIsTaken()
        {
            IsBlock(Pick(new PrefabBuilder("P").Grid().Armor(0, 0, 0).Cockpit(1, 0, 0).Cockpit(2, 0, 0)), 0, 1);
        }

        [Fact]
        public void ARemoteControlThatIsNotFunctionalStillCounts()
        {
            IsBlock(Pick(new PrefabBuilder("P").Grid().Cockpit(0, 0, 0, Seat).Remote(1, 0, 0, Broken)), 0, 1);
        }

        [Fact]
        public void TheMainRemoteControlIsTakenElseTheFirst()
        {
            IsBlock(Pick(new PrefabBuilder("P").Grid().Remote(0, 0, 0).Remote(1, 0, 0)), 0, 0);
            IsBlock(Pick(new PrefabBuilder("P").Grid().Remote(0, 0, 0).Remote(1, 0, 0, b => b.Main = true)), 0, 1);
        }

        [Fact]
        public void AFlightBlockIsTakenOnlyWhenThereIsNeither()
        {
            Action<BlockData> flight = b => b.Role = BlockRole.FlightMovement;

            IsBlock(Pick(new PrefabBuilder("P").Grid().Block("FlightMovementBlock", "X", 0, 0, 0, flight).Block("FlightMovementBlock", "X", 1, 0, 0, flight)), 0, 0);
            IsBlock(Pick(new PrefabBuilder("P").Grid().Block("FlightMovementBlock", "X", 0, 0, 0, flight).Remote(1, 0, 0)), 0, 1);
            IsBlock(Pick(new PrefabBuilder("P").Grid().Block("FlightMovementBlock", "X", 0, 0, 0, flight).Cockpit(1, 0, 0, Seat)), 0, 1);
        }

        [Fact]
        public void ABlockTheGameDoesNotKnowIsNotAsked()
        {
            IsBlock(Pick(new PrefabBuilder("P").Grid().Cockpit(0, 0, 0, b => b.Known = false).Remote(1, 0, 0, b => b.Known = false).Remote(2, 0, 0)), 0, 2);
        }

        // ---- The main grid first ----

        [Fact]
        public void ARemoteControlOnTheStaticGridBeatsAWorkingCockpitOnASubgrid()
        {
            // The tower crane: the cockpit sits on the top that turns.
            IsBlock(Pick(new PrefabBuilder("P")
                .Grid().Cockpit(0, 0, 0, b => b.Main = true).Armor(1, 0, 0).Armor(2, 0, 0)
                .Grid(isStatic: true).Armor(0, 0, 0).Remote(1, 0, 0)), 1, 1);
        }

        [Fact]
        public void ASeatOnTheMainGridIsTakenWhateverTheSubgridsHold()
        {
            IsBlock(Pick(new PrefabBuilder("P")
                .Grid(isStatic: true).Cockpit(0, 0, 0, Seat)
                .Grid().Remote(0, 0, 0).Cockpit(1, 0, 0)), 0, 0);
        }

        [Fact]
        public void AMainGridThatGivesNoBlockLeavesItToAllGrids()
        {
            // Nothing with a role on the main grid.
            IsBlock(Pick(new PrefabBuilder("P")
                .Grid(isStatic: true).Armor(0, 0, 0)
                .Grid().Remote(0, 0, 0)
                .Grid().Cockpit(0, 0, 0)), 2, 0);

            // Only a cockpit that is not functional.
            IsBlock(Pick(new PrefabBuilder("P")
                .Grid(isStatic: true).Cockpit(0, 0, 0, Broken)
                .Grid().Cockpit(0, 0, 0, Seat)
                .Grid().Remote(0, 0, 0)), 2, 0);
        }

        [Fact]
        public void WithoutAStaticGridTheGridWithTheMostBlocksIsAskedFirst()
        {
            IsBlock(Pick(new PrefabBuilder("P")
                .Grid().Cockpit(0, 0, 0)
                .Grid().Armor(0, 0, 0).Armor(1, 0, 0).Remote(2, 0, 0)), 1, 2);
        }

        [Fact]
        public void WithoutAnySuchBlockTheMainGridItselfIsTheSource()
        {
            MatrixD tilted = MatrixD.CreateFromYawPitchRoll(0.3, 0.2, 0.1);
            OrientationPick pick = Pick(new PrefabBuilder("P")
                .Grid().Armor(0, 0, 0)
                .Grid(isStatic: true, saved: tilted * MatrixD.CreateTranslation(5, 6, 7)).Armor(0, 0, 0));

            Assert.Equal(OrientationSource.MainGrid, pick.Source);
            Assert.Equal(1, pick.Grid);
            Assert.Equal(-1, pick.Block);
            Assert.False(pick.Ambiguous);
            Same(tilted.Forward, pick.Rotation.Forward);
            Same(tilted.Up, pick.Rotation.Up);
            Same(Vector3D.Zero, pick.Rotation.Translation);
        }

        [Fact]
        public void APrefabWithoutGridsGivesNothing()
        {
            Assert.Null(OrientationPick.From(new PrefabData { Name = "P" }));
            Assert.Equal(-1, OrientationPick.MainGrid(new PrefabData { Name = "P" }));
        }

        // ---- Which grid is the main grid ----

        [Fact]
        public void TheMainGridIsTheStaticGridWithTheMostBlocks()
        {
            // The rail bridge: a train car has more blocks than the bridge.
            PrefabData prefab = new PrefabBuilder("P")
                .Grid().Armor(0, 0, 0).Armor(1, 0, 0).Armor(2, 0, 0)
                .Grid(isStatic: true).Armor(0, 0, 0)
                .Grid(isStatic: true).Armor(0, 0, 0).Armor(1, 0, 0)
                .Grid(isStatic: true).Armor(0, 0, 0).Armor(1, 0, 0)
                .Build();

            Assert.Equal(2, OrientationPick.MainGrid(prefab));
        }

        [Fact]
        public void WithoutAStaticGridTheMainGridHasTheMostBlocksAndIsTheFirstOnATie()
        {
            PrefabData prefab = new PrefabBuilder("P")
                .Grid().Armor(0, 0, 0)
                .Grid().Armor(0, 0, 0).Block("Modded", "Thing", 1, 0, 0, b => b.Known = false)
                .Grid().Armor(0, 0, 0).Armor(1, 0, 0)
                .Build();

            // A block the game doesn't know counts: the file is counted as it is.
            Assert.Equal(1, OrientationPick.MainGrid(prefab));
        }

        // ---- The rotation ----

        [Fact]
        public void ABlockOnAnUprightGridGivesItsOwnDirections()
        {
            OrientationPick pick = Pick(new PrefabBuilder("P").Grid().Remote(3, 2, 1, b => { b.Forward = Dir.Right; b.Up = Dir.Backward; }));

            Same(Vector3D.Right, pick.Rotation.Forward);
            Same(Vector3D.Backward, pick.Rotation.Up);
            Same(Vector3D.Zero, pick.Rotation.Translation);
        }

        [Fact]
        public void ABlockOnATiltedGridIsTurnedWithItsGrid()
        {
            // The grid's forward points along +x and its up along +z.
            MatrixD saved = MatrixD.CreateWorld(new Vector3D(10, 20, 30), Vector3D.Right, Vector3D.Backward);

            OrientationPick straight = Pick(new PrefabBuilder("P").Grid(saved: saved).Remote(0, 0, 0));
            Same(Vector3D.Right, straight.Rotation.Forward);
            Same(Vector3D.Backward, straight.Rotation.Up);

            // The block looks along the grid's up, with the grid's back above it.
            OrientationPick turned = Pick(new PrefabBuilder("P").Grid(saved: saved).Remote(0, 0, 0, b => { b.Forward = Dir.Up; b.Up = Dir.Backward; }));
            Same(Vector3D.Backward, turned.Rotation.Forward);
            Same(Vector3D.Left, turned.Rotation.Up);
            Same(Vector3D.Zero, turned.Rotation.Translation);
        }

        [Fact]
        public void ABlockWhoseUpAndForwardShareAnAxisCountsAsNotTurned()
        {
            OrientationPick pick = Pick(new PrefabBuilder("P").Grid().Remote(0, 0, 0, b => { b.Forward = Dir.Forward; b.Up = Dir.Backward; }));

            Same(Vector3D.Forward, pick.Rotation.Forward);
            Same(Vector3D.Up, pick.Rotation.Up);
        }

        [Fact]
        public void AGridSavedWithNoOrientationCountsAsUpright()
        {
            var broken = MatrixD.Identity;
            broken.Up = broken.Forward;

            OrientationPick pick = Pick(new PrefabBuilder("P").Grid(saved: broken).Armor(0, 0, 0));

            Assert.Equal(OrientationSource.MainGrid, pick.Source);
            Same(Vector3D.Forward, pick.Rotation.Forward);
            Same(Vector3D.Up, pick.Rotation.Up);
        }

        // ---- Several equally good candidates ----

        [Fact]
        public void TwoRemoteControlsFacingDifferentWaysAreAmbiguous()
        {
            Assert.True(Pick(new PrefabBuilder("P").Grid().Remote(0, 0, 0).Remote(1, 0, 0, b => b.Forward = Dir.Left)).Ambiguous);
        }

        [Fact]
        public void TwoRemoteControlsThatLookTheSameWayButAreRolledAreAmbiguous()
        {
            Assert.True(Pick(new PrefabBuilder("P").Grid().Remote(0, 0, 0).Remote(1, 0, 0, b => b.Up = Dir.Right)).Ambiguous);
        }

        [Fact]
        public void TwoRemoteControlsFacingTheSameWayAreNot()
        {
            Assert.False(Pick(new PrefabBuilder("P").Grid().Remote(0, 0, 0).Remote(1, 0, 0)).Ambiguous);
        }

        [Fact]
        public void AMainRemoteControlAmongThemSettlesIt()
        {
            OrientationPick pick = Pick(new PrefabBuilder("P").Grid().Remote(0, 0, 0).Remote(1, 0, 0, b => { b.Forward = Dir.Left; b.Main = true; }));

            IsBlock(pick, 0, 1);
            Assert.False(pick.Ambiguous);
        }

        [Fact]
        public void OnlyTheKindThatIsUsedCounts()
        {
            // Two Remote Controls that differ, behind a cockpit that wins.
            Assert.False(Pick(new PrefabBuilder("P").Grid().Cockpit(0, 0, 0).Remote(1, 0, 0).Remote(2, 0, 0, b => b.Forward = Dir.Left)).Ambiguous);

            // Two seats that differ, behind a Remote Control that wins.
            Assert.False(Pick(new PrefabBuilder("P").Grid().Remote(0, 0, 0).Cockpit(1, 0, 0, Seat).Cockpit(2, 0, 0, b => { b.ShipControl = false; b.Forward = Dir.Left; })).Ambiguous);
        }

        [Fact]
        public void TwoCockpitsThatTieAndDifferAreAmbiguous()
        {
            Assert.True(Pick(new PrefabBuilder("P").Grid().Cockpit(0, 0, 0).Cockpit(1, 0, 0, b => b.Forward = Dir.Left)).Ambiguous);

            // A seat doesn't tie with a controlling cockpit, nor does one that is not functional.
            Assert.False(Pick(new PrefabBuilder("P").Grid().Cockpit(0, 0, 0).Cockpit(1, 0, 0, b => { b.ShipControl = false; b.Forward = Dir.Left; })).Ambiguous);
            Assert.False(Pick(new PrefabBuilder("P").Grid().Cockpit(0, 0, 0).Cockpit(1, 0, 0, b => { b.Functional = false; b.Forward = Dir.Left; })).Ambiguous);
        }

        [Fact]
        public void CandidatesOnGridsThatWereNotAskedNeverCount()
        {
            Assert.False(Pick(new PrefabBuilder("P")
                .Grid(isStatic: true).Remote(0, 0, 0)
                .Grid().Remote(0, 0, 0, b => b.Forward = Dir.Left)).Ambiguous);
        }

        [Theory]
        [InlineData(0.3, false)]
        [InlineData(0.7, true)]
        public void CandidatesOnDifferentGridsAreComparedInTheFilesCoordinates(double degrees, bool ambiguous)
        {
            // Neither grid is static and both have one block, so the first is asked, gives
            // nothing, and both are asked together.
            OrientationPick pick = Pick(new PrefabBuilder("P")
                .Grid().Armor(0, 0, 0)
                .Grid().Remote(0, 0, 0)
                .Grid(saved: MatrixD.CreateRotationY(MathHelper.ToRadians(degrees))).Remote(0, 0, 0));

            IsBlock(pick, 1, 0);
            Assert.Equal(ambiguous, pick.Ambiguous);
        }

        // ---- The turn of a Yaw ----

        [Theory]
        [InlineData(0, 0, -1)]
        [InlineData(90, 1, 0)]
        [InlineData(180, 0, 1)]
        [InlineData(-90, -1, 0)]
        [InlineData(270, -1, 0)]
        [InlineData(360, 0, -1)]
        public void YawIsAQuarterTurnInWholeNumbers(float yaw, float x, float z)
        {
            // Clockwise seen from above: a quarter turn looks to the right.
            Vector3 forward = OrientationPick.YawForward(yaw);
            Assert.Equal(new Vector3(x, 0, z), forward);

            // No zero with a minus sign, which would be printed as -0 in places.
            Assert.False(1 / forward.X < 0 && forward.X == 0);
            Assert.False(1 / forward.Z < 0 && forward.Z == 0);
        }

        [Fact]
        public void YawOfAnyAngleGivesAForwardOfLengthOne()
        {
            Vector3 forward = OrientationPick.YawForward(30);
            Assert.Equal(0.5, forward.X, 6);
            Assert.Equal(0, forward.Y, 6);
            Assert.Equal(-Math.Sqrt(3) / 2, forward.Z, 6);
            Assert.InRange(forward.Length(), 1 - 2e-7, 1 + 2e-7);
        }
    }
}
