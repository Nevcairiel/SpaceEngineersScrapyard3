using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Tests;
using Scrapyard.Tests.Content;
using Scrapyard.UnitTests.Planning;
using Xunit;

namespace Scrapyard.UnitTests.ContentChecks
{
    public class CheckLinesTests
    {
        private readonly PlanContent _content = new PlanContent();
        private readonly StructureDef _hangar;

        public CheckLinesTests()
        {
            _hangar = _content.Structure("Hangar");
        }

        // A loose piece of one grid with 87 blocks that lies quietly.
        private PieceStanding Quiet(string id = "Truck")
        {
            StructureDef structure = _content.Structure(id);
            structure.Piece.Blocks = 87;
            return new PieceStanding
            {
                Index = 1,
                Piece = new PlannedPiece { Structure = structure },
                Expected = 1,
                Found = 1,
                GridsNow = 1,
                BlocksAtAdd = 87,
                BlocksNow = 87,
                Moved = 0.034,
                Turned = 0.44,
                OffParent = double.NaN,
            };
        }

        private string Stood(PieceStanding stand)
        {
            return CheckLines.Stood(PlanContent.Mod, _hangar, 17, 3.14, stand);
        }

        private static string Over(string line)
        {
            int at = line.IndexOf(" OVER: ");
            return at < 0 ? "" : line.Substring(at + 7);
        }

        [Fact]
        public void TellsWhatAPieceDid()
        {
            Assert.Equal("Hangar, place 17, slope 3.1°, piece 1 Truck: moved 0.03 m, turned 0.4°, blocks 87 then 87, parts 1", Stood(Quiet()));
        }

        [Fact]
        public void NamesAPieceOfAnotherModInFull()
        {
            Assert.Contains("T/Hangar, place 17, slope 3.1°, piece 1 T/Truck: ", CheckLines.Stood("Other", _hangar, 17, 3.14, Quiet()));
        }

        [Theory]
        [InlineData(1.0, 15.0, "")]
        [InlineData(1.32, 16.04, "moved 1.32 m; turned 16.0°")]
        public void HoldsALoosePieceToItsLimits(double moved, double turned, string over)
        {
            PieceStanding stand = Quiet();
            stand.Moved = moved;
            stand.Turned = turned;

            Assert.Equal(over, Over(Stood(stand)));
        }

        [Theory]
        [InlineData(2.0, 2.5, "")]
        [InlineData(2.1, 2.7, "moved 2.10 m; others moved 2.7 m")]
        public void APieceOfSeveralGridsMayMoveFurther(double moved, double others, string over)
        {
            PieceStanding stand = Quiet();
            stand.Expected = stand.Found = stand.GridsNow = 2;
            stand.Moved = moved;
            stand.OthersMoved = others;

            Assert.Equal(over, Over(Stood(stand)));
        }

        [Theory]
        [InlineData(0.01, 0.1, "")]
        [InlineData(0.02, 0.2, "static moved 0.02 m; static turned 0.2°")]
        public void AStaticGridStaysWhereItIs(double moved, double turned, string over)
        {
            // Whatever the piece's largest grid is: a train car can be larger than its bridge.
            PieceStanding stand = Quiet();
            stand.StaticMoved = moved;
            stand.StaticTurned = turned;

            Assert.Equal(over, Over(Stood(stand)));
        }

        [Fact]
        public void APieceOnALooseOneIsMeasuredFromItsPlaceOnIt()
        {
            PieceStanding stand = Quiet();
            stand.Moved = 3;
            stand.Turned = 40;
            stand.OffParent = 0.5;

            Assert.Equal("Hangar, place 17, slope 3.1°, piece 1 Truck: moved 0.50 m, turned 40.0°, blocks 87 then 87, parts 1", Stood(stand));

            stand.OffParent = 1.2;
            Assert.Equal("moved 1.20 m", Over(Stood(stand)));
        }

        [Theory]
        [InlineData(0.1, "")]
        [InlineData(0.32, "still moving 0.32 m/s")]
        [InlineData(double.NaN, "")]
        public void APieceComesToRest(double speed, string over)
        {
            // One that creeps down a slope has not gone a metre yet.
            PieceStanding stand = Quiet();
            stand.Speed = speed;

            Assert.Equal(over, Over(Stood(stand)));
        }

        [Fact]
        public void CountsPartsAndLostBlocks()
        {
            PieceStanding stand = Quiet();
            stand.Parts = 2;
            stand.BlocksNow = 84;

            string line = Stood(stand);
            Assert.Contains("blocks 87 then 84, parts 3", line);
            Assert.Equal("blocks lost 3", Over(line));
        }

        [Fact]
        public void BlocksAreCountedFromTheMostThereWere()
        {
            PieceStanding stand = Quiet();
            stand.BlocksAtAdd = 90;

            Assert.Equal("blocks lost 3", Over(Stood(stand)));
        }

        [Fact]
        public void BlocksThatNeverCameAreLost()
        {
            PieceStanding stand = Quiet();
            stand.BlocksAtAdd = stand.BlocksNow = 80;

            Assert.Equal("blocks lost 7", Over(Stood(stand)));
        }

        [Fact]
        public void TellsOfGridsThatAreNoLongerWhatTheyWere()
        {
            // Wheels that lie beside their truck, and a building that no longer holds itself up.
            PieceStanding stand = Quiet();
            stand.Expected = stand.Found = stand.GridsNow = 5;
            stand.Unlinked = 1;
            stand.StaticLost = 1;

            Assert.Equal("grids unlinked 1; static lost 1", Over(Stood(stand)));
        }

        [Fact]
        public void TellsOfGridsThatAreGone()
        {
            PieceStanding stand = Quiet();
            stand.Expected = 3;
            stand.Found = 2;
            stand.GridsNow = 1;
            stand.Moved = stand.Turned = double.NaN;

            string line = Stood(stand);
            Assert.Contains("moved ? m, turned ?°", line);
            Assert.Equal("grids missing 2", Over(line));

            // One that never came is missing too.
            stand.GridsNow = 2;
            Assert.Equal("grids missing 1", Over(Stood(stand)));
        }

        [Fact]
        public void TellsHowTheLinesJoin()
        {
            var line = new LineJoins(PlanContent.Key("Track"), 0) { Pieces = 3 };
            line.Steps.AddRange(new[] { 0.123, -0.314 });
            line.Holes.AddRange(new[] { 0, 20.04 });

            Assert.Equal("Hangar, place 17, line Track of piece 0: 3 pieces, steps 0.12 -0.31 m, holes 0.0 20.0 m",
                CheckLines.Line(PlanContent.Mod, "Hangar, place 17", line));
            Assert.Equal("Hangar, place 17, line T/Track of piece 0: 3 pieces, steps 0.12 -0.31 m, holes 0.0 20.0 m",
                CheckLines.Line("Other", "Hangar, place 17", line));
        }

        [Fact]
        public void TellsOfALineThatJoinsNothing()
        {
            Assert.Equal("Fence, line entries: 1 piece", CheckLines.Line(PlanContent.Mod, "Fence", new LineJoins("T/slot 1 of Fence/entries", -1) { Pieces = 1 }));
        }

        [Fact]
        public void TellsWhereAStructureStands()
        {
            var failures = new int[8];
            failures[(int)StandingFailure.None] = 143;
            failures[(int)StandingFailure.SmallGrid] = 4;
            failures[(int)StandingFailure.Variation] = 22;
            failures[(int)StandingFailure.Slope] = 31;

            Assert.Equal("Hangar: stands at 143 of 200; Variation 22, Slope 31, SmallGrid 4", CheckLines.Places(PlanContent.Mod, _hangar, failures));
        }

        [Fact]
        public void TellsOfAStructureThatStandsEverywhereAndNowhere()
        {
            Assert.Equal("Hangar: stands at 200 of 200", CheckLines.Places(PlanContent.Mod, _hangar, new[] { 200, 0, 0 }));
            Assert.Equal("Hangar: stands at 0 of 200; Unreadable 200 OVER: nowhere", CheckLines.Places(PlanContent.Mod, _hangar, new[] { 0, 200, 0 }));
        }

        [Fact]
        public void TellsOfADroppedPiece()
        {
            var dropped = new DroppedPiece { Structure = _content.Structure("Truck"), Reason = "no room" };

            Assert.Equal("Hangar, piece Truck: dropped, no room OVER: dropped", CheckLines.Dropped(PlanContent.Mod, _hangar, dropped));
        }

        [Fact]
        public void TellsOfAStructureWithoutAPlace()
        {
            Assert.Equal("Hangar: no place, slope 9° OVER: no place", CheckLines.NoPlace(PlanContent.Mod, _hangar, null, "slope 9°"));
            Assert.Equal("Hangar, piece Truck: no place, slope 9° OVER: no place", CheckLines.NoPlace(PlanContent.Mod, _hangar, _content.Structure("Truck"), "slope 9°"));
        }
    }
}
