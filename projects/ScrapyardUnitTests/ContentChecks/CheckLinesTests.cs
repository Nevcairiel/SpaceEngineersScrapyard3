using System;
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

        // A dynamic piece of one grid with 87 blocks that lies quietly.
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

        [Fact]
        public void NamesThePosesAndTheYawThatWasDrawn()
        {
            StructureDef carrier = _content.Posed("Flatliner #01", new PoseDef { Weight = 2 }, new PoseDef { Roll = 90, Weight = 1 }).Poses[1].Structure;
            PieceStanding stand = Quiet();
            stand.Piece.Structure = _content.Posed("Skuda #01", new PoseDef { Roll = 90, Weight = 1 }, new PoseDef { Weight = 1 }, new PoseDef { Roll = 180, Weight = 1 }).Poses[2].Structure;
            stand.Piece.Structure.Piece.Blocks = 87;
            stand.Piece.Yaw = 180;

            Assert.Equal("Flatliner #01, pose 2, place 3, slope 1.0°, yaw 180, piece 1 Skuda #01, pose 3: moved 0.03 m, turned 0.4°, blocks 87 then 87, parts 1",
                CheckLines.Stood(PlanContent.Mod, carrier, 3, 1, stand));
            stand.Piece.Yaw = -22.5f;
            Assert.Contains("°, yaw -22.5, piece 1 ", CheckLines.Stood(PlanContent.Mod, carrier, 3, 1, stand));
            stand.Piece.Yaw = null;
            Assert.StartsWith("T/Flatliner #01, pose 2, place 3, slope 1.0°, piece 1 T/Skuda #01, pose 3: moved ", CheckLines.Stood("Other", carrier, 3, 1, stand));
        }

        [Fact]
        public void EveryLineAboutAStructureNamesItsPose()
        {
            StructureDef truck = _content.Posed("Truck", new PoseDef { Weight = 1 }, new PoseDef { Roll = 90, Weight = 1 }).Poses[1].Structure;
            StructureDef car = _content.Posed("Car", new PoseDef { Roll = 90, Weight = 1 }).Poses[0].Structure;
            var dropped = new DroppedPiece { Structure = car, Slot = PlanContent.Slot("Car", PlanContent.Pinned(0, 0, 1)), Reason = "no room" };

            Assert.Equal("T/Truck, pose 2", CheckLines.Name(truck, "Other"));
            Assert.Equal("Truck, pose 2: stands at 3 of 3", CheckLines.Places(PlanContent.Mod, truck, new[] { 3, 0 }));
            Assert.Equal("Truck, pose 2, piece Car, pose 1: dropped, no room OVER: dropped", CheckLines.Dropped(PlanContent.Mod, truck, dropped));
            Assert.Equal("Truck, pose 2, piece Car, pose 1: no place, slope 9° OVER: no place", CheckLines.NoPlace(PlanContent.Mod, truck, car, "slope 9°"));
            Assert.Equal("Truck, pose 2: never stood OVER: never stood", CheckLines.NeverStood(PlanContent.Mod, truck));

            var plan = new ClusterPlan { Theme = _content.Theme("Yard", PlanContent.Slot("Truck")), Seed = 2 };
            plan.Pieces.Add(new PlannedPiece { Structure = truck });
            Assert.Equal("Truck, pose 2, theme Yard seed 2, place 17", CheckLines.HeadOfCluster(PlanContent.Mod, plan, 0, 17));
            Assert.Equal("Truck, pose 2, theme Yard seed 2, place 17, piece Car, pose 1: dropped, no room OVER: dropped", CheckLines.DroppedInCluster(PlanContent.Mod, plan, 17, dropped));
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
            var dropped = new DroppedPiece { Structure = _content.Structure("Truck"), Slot = PlanContent.Slot("Truck", PlanContent.Pinned(0, 0, 1)), Reason = "no room" };

            Assert.Equal("Hangar, piece Truck: dropped, no room OVER: dropped", CheckLines.Dropped(PlanContent.Mod, _hangar, dropped));
        }

        [Fact]
        public void ADroppedPieceInNoPinnedSlotIsNoLimit()
        {
            var dropped = new DroppedPiece { Structure = _content.Structure("Track"), Slot = PlanContent.Slot("Track", PlanContent.Line(1, 2)), Reason = "no room" };

            Assert.Equal("Hangar, piece Track: dropped, no room", CheckLines.Dropped(PlanContent.Mod, _hangar, dropped));
            dropped.Slot.Placement = PlanContent.Scatter(1, 2);
            Assert.Equal("Hangar, piece Track: dropped, no room", CheckLines.Dropped(PlanContent.Mod, _hangar, dropped));
        }

        // A yard of a theme: a silo, a hangar beside it with two trucks pinned in it, and a car pinned beside the silo by the theme.
        private ClusterPlan Yard()
        {
            SlotDef bay = PlanContent.Slot("Truck", PlanContent.Pinned(0, 0, 1)), second = PlanContent.Slot("Truck", PlanContent.Pinned(0, 0, 9, true));
            SlotDef beside = PlanContent.Slot("Hangar", PlanContent.Scatter(1, 2)), front = PlanContent.Slot("Car", PlanContent.Pinned(0, 0, 40, true));
            _hangar.Slots.AddRange(new[] { bay, second });
            StructureDef silo = _content.Structure("Silo"), truck = _content.Structure("Truck"), car = _content.Structure("Car");
            ThemeDef theme = _content.Theme("Yard", PlanContent.Slot("Silo"), beside, front);
            var plan = new ClusterPlan { Theme = theme, Seed = 2 };
            plan.Pieces.Add(new PlannedPiece { Structure = silo, Slot = theme.Anchor });
            plan.Pieces.Add(new PlannedPiece { Structure = _hangar, Slot = beside, Parent = 0 });
            plan.Pieces.Add(new PlannedPiece { Structure = truck, Slot = bay, Parent = 1 });
            plan.Pieces.Add(new PlannedPiece { Structure = truck, Slot = second, Parent = 1 });
            plan.Pieces.Add(new PlannedPiece { Structure = car, Slot = front, Parent = 0 });
            foreach (PlannedPiece piece in plan.Pieces)
                piece.Structure.Piece.Blocks = 87;
            return plan;
        }

        [Theory]
        [InlineData(0, "Silo, theme Yard seed 2, place 17, slope 3.1°, piece 0 Silo: moved ")]
        [InlineData(1, "Hangar, theme Yard seed 2, place 17, slope 3.1°, piece 0 Hangar: moved ")]
        [InlineData(2, "Hangar, theme Yard seed 2, place 17, slope 3.1°, piece 1 Truck: moved ")]
        [InlineData(3, "Hangar, theme Yard seed 2, place 17, slope 3.1°, piece 2 Truck: moved ")]
        [InlineData(4, "Car, theme Yard seed 2, place 17, slope 3.1°, piece 0 Car: moved ")]
        public void TellsWhatAPieceOfAClusterDid(int index, string start)
        {
            ClusterPlan plan = Yard();
            PieceStanding stand = Quiet("Spare");
            stand.Index = index;
            stand.Piece = plan.Pieces[index];
            stand.Moved = 1.32;

            string line = CheckLines.StoodInCluster(PlanContent.Mod, plan, 17, 3.14, stand);
            Assert.StartsWith(start, line);
            Assert.EndsWith("1.32 m, turned 0.4°, blocks 87 then 87, parts 1 OVER: moved 1.32 m", line);
        }

        [Fact]
        public void TellsOfADroppedPieceOfACluster()
        {
            ClusterPlan plan = Yard();
            Func<int, string> dropped = index => CheckLines.DroppedInCluster(PlanContent.Mod, plan, 17,
                new DroppedPiece { Structure = plan.Pieces[index].Structure, Slot = plan.Pieces[index].Slot, Parent = plan.Pieces[index].Parent, Reason = "no room" });

            Assert.Equal("Hangar, theme Yard seed 2, place 17, piece Truck: dropped, no room OVER: dropped", dropped(2));
            Assert.Equal("Silo, theme Yard seed 2, place 17, piece Hangar: dropped, no room", dropped(1));
            Assert.Equal("Silo, theme Yard seed 2, place 17, piece Car: dropped, no room", dropped(4));
        }

        [Fact]
        public void TellsWhatNeverCame()
        {
            Assert.Equal("Hangar: never stood OVER: never stood", CheckLines.NeverStood(PlanContent.Mod, _hangar));
            Assert.Equal("Theme Yard, seed 2: no place, no site in 96 candidates OVER: no place", CheckLines.NoSite(PlanContent.Mod, Yard().Theme, 2, "no site in 96 candidates"));
        }

        private static ThemeTally Tally(ThemeDef theme, int sites, int missed)
        {
            var tally = new ThemeTally(theme) { Candidates = sites * 11 + 1 };
            for (int i = 0; i < sites; i++)
                tally.Planned(new ClusterPlan());
            for (int i = 0; i < missed; i++)
                tally.NoSite();
            return tally;
        }

        [Fact]
        public void TellsWhatOfAThemeHadRoom()
        {
            ThemeDef theme = _content.Theme("Silo", PlanContent.Slot("Silo"), PlanContent.Slot("Sheds", PlanContent.Scatter(1, 2)), PlanContent.Slot("Cars", PlanContent.Scatter(1, 2)));
            ThemeTally tally = Tally(theme, 100, 25);
            RolledCluster rolled = new RolledCluster { Theme = theme, Anchor = new RolledSlot { Slot = theme.Anchor } };
            tally.Rolled(rolled);
            rolled.Slots.Add(new RolledSlot { Slot = theme.Slots[0], Pieces = { new RolledPiece { Structure = _hangar } } });
            tally.Rolled(rolled);
            tally.Rolled(rolled);

            // At the limit it is no finding, and 5 pieces say nothing.
            tally.Slots[0].Stood = 16;
            tally.Slots[0].Dropped = 4;
            tally.Slots[1].Stood = 2;
            tally.Slots[1].Dropped = 3;
            Assert.Equal(new[]
            {
                "Theme Silo: sites at 100 of 125, 11 candidates on average",
                "Theme Silo, piece slot 1 Sheds: rolled 0.667 a cluster, 20 at the sites, 16 stood",
                "Theme Silo, piece slot 2 Cars: rolled 0.000 a cluster, 5 at the sites, 2 stood",
            }, CheckLines.Theme(PlanContent.Mod, tally));

            tally.Slots[0].Stood = 15;
            tally.Slots[0].Dropped = 5;
            Assert.EndsWith(", 15 stood OVER: no room 25 %", CheckLines.Theme(PlanContent.Mod, tally)[1]);
        }

        [Fact]
        public void TellsWhereAThemeFindsTooFewSites()
        {
            ThemeDef theme = _content.Theme("Silo", PlanContent.Slot("Silo"));

            // 20.05 % is told as more than the 20 it may be.
            Assert.Equal("Theme Silo: sites at 1599 of 2000, 11 candidates on average OVER: sites missed 21 %", CheckLines.Theme(PlanContent.Mod, Tally(theme, 1599, 401))[0]);
            Assert.Equal("Theme Silo: sites at 0 of 1000 OVER: sites missed 100 %", CheckLines.Theme(PlanContent.Mod, Tally(theme, 0, 1000))[0]);
            Assert.Equal("Theme Silo: not on this planet", CheckLines.NoTheme(PlanContent.Mod, theme, "not on this planet"));
        }

        [Fact]
        public void TellsOfAStructureWithoutAPlace()
        {
            Assert.Equal("Hangar: no place, slope 9° OVER: no place", CheckLines.NoPlace(PlanContent.Mod, _hangar, null, "slope 9°"));
            Assert.Equal("Hangar, piece Truck: no place, slope 9° OVER: no place", CheckLines.NoPlace(PlanContent.Mod, _hangar, _content.Structure("Truck"), "slope 9°"));
        }
    }
}
