using System;
using Scrapyard.Engine;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Tests;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Planning
{
    /// <summary>
    /// The plan checker held against plans that are wrong: a good plan is made, one thing
    /// in it or in its content is changed, and the checker has to name it.
    /// </summary>
    public class PlanCheckerTests
    {
        private static readonly Vector3D Site = new Vector3D(0, 300, 0);

        private readonly PlanContent _content = new PlanContent();
        private readonly FakeTerrain _terrain = new SlopeTerrain(4, new Vector3D(1, 0, 0.4));
        private readonly SlotDef _shed, _cars, _fence, _box, _crate;
        private readonly ThemeDef _theme;

        public PlanCheckerTests()
        {
            // A hall with a shed turned a quarter beside it, two cars, a fence of three
            // panels, a box on its roof and a crate on the ground at its side. The shed has
            // a small grid 2 m above its bottom.
            _content.Structure("Hall", PlanBuilder.Box(20, 8, 30).Static());
            _content.Structure("Shed", PlanBuilder.Box(6, 3, 6).Static().SmallGrid(new BoundingBox(new Vector3(-1, 0, -1), new Vector3(1, 1, 1)), 2));
            _content.Structure("Car", PlanBuilder.Box(4, 2, 6).Limits(25, 3));
            _content.Structure("Panel", PlanBuilder.Box(5, 2, 0.5f).Static());
            _content.Structure("Box", PlanBuilder.Box(1, 1, 1));
            _content.Structure("Crate", PlanBuilder.Box(2, 2, 2).Static());

            _shed = PlanContent.Slot("Shed", new ScatterPlacement { Distance = new FloatRange(3, 10), Yaw = 90 });
            _cars = PlanContent.Slot("Car", PlanContent.Scatter(5, 30), 2, 2);
            _fence = PlanContent.Slot("Panel", new LinePlacement { Distance = new FloatRange(10, 12), Direction = 90, Gap = new FloatRange(0.2, 0.5) }, 3, 3);
            _box = PlanContent.Slot("Box", PlanContent.Pinned(0, 8, 0));
            _crate = PlanContent.Slot("Crate", PlanContent.Pinned(14, 0, 0, true));
            _theme = _content.Theme("Yard", PlanContent.Slot("Hall"), _shed, _cars, _fence, _box, _crate);
        }

        // A plan with every piece of the yard, which the checker finds nothing wrong with:
        // the hall, the shed, two cars, three panels, the box and the crate, in this order.
        private ClusterPlan Good()
        {
            for (int seed = 1; seed <= 50; seed++)
            {
                PlanJob job = PlanRun.ToEnd(ClusterRoll.Roll(_content.Registry, _theme, PlanContent.EarthLike, seed), _terrain, Site);
                if (job.State != PlanState.Planned || job.Plan.Pieces.Count != 9)
                    continue;

                Assert.Null(Check(job.Plan));
                Assert.Equal(new[] { "Hall", "Shed", "Car", "Car", "Panel", "Panel", "Panel", "Box", "Crate" },
                    job.Plan.Pieces.ConvertAll(piece => piece.Structure.Id).ToArray());
                return job.Plan;
            }

            throw new InvalidOperationException("No seed gives the whole yard.");
        }

        private string Check(ClusterPlan plan)
        {
            return PlanChecker.Check(plan, _terrain, 0.001);
        }

        private void Wrong(ClusterPlan plan, string part)
        {
            string found = Check(plan);
            Assert.True(found != null && found.Contains(part), "\"" + part + "\" expected, found: " + (found ?? "nothing wrong"));
        }

        private static void Move(PlannedPiece piece, Vector3D by)
        {
            MatrixD world = piece.World;
            world.Translation += by;
            piece.World = world;
        }

        private sealed class UnreadableTerrain : FakeTerrain
        {
            public override Vector3D UpAt(Vector3D point)
            {
                return Vector3D.Up;
            }

            protected override Vector3D Surface(Vector3D point)
            {
                return new Vector3D(double.NaN);
            }
        }

        // --- values that are no number --------------------------------------------------------

        [Fact]
        public void APlanValueThatIsNoNumberIsFound()
        {
            ClusterPlan plan = Good();
            plan.Radius = double.NaN;
            Wrong(plan, "the plan holds a value that is no number");

            plan = Good();
            plan.RadiusBound = double.PositiveInfinity;
            Wrong(plan, "the plan holds a value that is no number");

            plan = Good();
            plan.Centre = new Vector3D(double.NaN);
            Wrong(plan, "the plan holds a value that is no number");
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(7)]
        public void APieceValueThatIsNoNumberIsFound(int index)
        {
            ClusterPlan plan = Good();
            Move(plan.Pieces[index], new Vector3D(0, double.NaN, 0));
            Wrong(plan, "piece " + index + " (" + plan.Pieces[index].Structure.Id + "): it holds a value that is no number");

            plan = Good();
            plan.Pieces[index].Heading = double.NaN;
            Wrong(plan, "it holds a value that is no number");
        }

        [Fact]
        public void ABottomThatIsNoNumberIsFoundOnAPieceThatStandsOnTheGround()
        {
            ClusterPlan plan = Good();
            plan.Pieces[2].Bottom = double.NaN;
            Wrong(plan, "piece 2 (Car): it holds a value that is no number");
        }

        [Fact]
        public void GroundThatCantBeReadIsFound()
        {
            ClusterPlan plan = Good();

            Assert.Equal("the ground at the site could not be read", PlanChecker.Check(plan, new UnreadableTerrain(), 0.001));
        }

        // --- the plan as a whole ---------------------------------------------------------------

        [Fact]
        public void SeedsThatAreNotDrawnFromThePlansSeedAreFound()
        {
            ClusterPlan plan = Good();
            plan.PlanSeed++;
            Wrong(plan, "PlanSeed and LootSeed are not the first two draws from the seed");

            plan = Good();
            plan.LootSeed++;
            Wrong(plan, "PlanSeed and LootSeed are not the first two draws from the seed");

            plan = Good();
            plan.Seed++;
            Wrong(plan, "PlanSeed and LootSeed are not the first two draws from the seed");
        }

        [Fact]
        public void ARadiusThatIsNotTheFarthestCornerIsFound()
        {
            ClusterPlan plan = Good();
            plan.Radius += 1;
            Wrong(plan, "Radius is ");
        }

        [Fact]
        public void ARadiusOverItsBoundIsFound()
        {
            ClusterPlan plan = Good();
            plan.RadiusBound = plan.Radius - 1;
            Wrong(plan, " is over RadiusBound ");
        }

        [Fact]
        public void AParentThatDoesNotComeBeforeItsPieceIsFound()
        {
            ClusterPlan plan = Good();
            plan.Pieces[3].Parent = 3;
            Wrong(plan, "piece 3 (Car): Parent is 3");
        }

        // --- slots ---------------------------------------------------------------------------

        [Fact]
        public void MorePiecesThanASlotsCountAreFound()
        {
            ClusterPlan plan = Good();
            _cars.Count = new IntRange(1, 1);
            Wrong(plan, "piece 2 (Car): its slot has more pieces than its Count of 1");
        }

        [Fact]
        public void ARequiredSlotWithoutAPieceUnderAStandingOwnerIsFound()
        {
            // The crate is taken out and listed as dropped, as an optional one would be.
            ClusterPlan plan = Good();
            PlannedPiece crate = plan.Pieces[8];
            plan.Pieces.RemoveAt(8);
            plan.Dropped.Add(new DroppedPiece { Structure = crate.Structure, Slot = _crate, Parent = 0, Reason = "it overlaps T/Shed" });
            _crate.Required = true;

            Wrong(plan, "the required slot T/Crate has no piece, yet piece 0 that owns it stands");
        }

        [Fact]
        public void ARequiredSlotThatLostOneOfItsPiecesIsFine()
        {
            // One car of two is listed as dropped: the slot still has a piece.
            ClusterPlan plan = Good();
            plan.Dropped.Add(new DroppedPiece { Structure = plan.Pieces[2].Structure, Slot = _cars, Parent = 0, Reason = "it overlaps T/Shed" });
            _cars.Required = true;

            Assert.Null(Check(plan));
        }

        [Fact]
        public void ASpacingThatIsNotKeptIsFound()
        {
            ClusterPlan plan = Good();
            _cars.Spacing = 500;

            Wrong(plan, "closer than the spacing of 500 m");
        }

        // --- headings ------------------------------------------------------------------------

        [Fact]
        public void AScatteredPieceThatIsNotTurnedByItsYawIsFound()
        {
            ClusterPlan plan = Good();
            ((ScatterPlacement)_shed.Placement).Yaw = 80;

            Wrong(plan, "piece 1 (Shed): Heading is not its parent's turned by its Yaw");
        }

        [Fact]
        public void ALinesFirstPieceInARingThatIsNotTurnedByItsYawIsFound()
        {
            // The plan is made without a yaw; any yaw the slot then names is not the one it has.
            ClusterPlan plan = Good();
            ((LinePlacement)_fence.Placement).Yaw = 10;

            Wrong(plan, "piece 4 (Panel): Heading is not its parent's turned by its Yaw");
        }

        // --- lines ---------------------------------------------------------------------------

        [Fact]
        public void AGapOverTheLargestInALineWithEveryPieceIsFound()
        {
            ClusterPlan plan = Good();
            var line = (LinePlacement)_fence.Placement;
            line.Gap = new FloatRange(0, 0.1);

            Wrong(plan, "more than its line's largest Gap of 0.1, though no piece of the line is missing");

            // With room for a fourth piece a wider gap can be a hole.
            _fence.Count = new IntRange(3, 4);
            Assert.Null(Check(plan));
        }

        [Fact]
        public void AGapUnderTheSmallestInALineIsFound()
        {
            ClusterPlan plan = Good();
            ((LinePlacement)_fence.Placement).Gap = new FloatRange(0.6, 1);

            Wrong(plan, "less than its line's smallest Gap of 0.6");
        }

        // --- how a piece stands -----------------------------------------------------------------

        [Fact]
        public void AStaticPieceThatIsNotSunkIsFound()
        {
            ClusterPlan plan = Good();
            PlannedPiece shed = plan.Pieces[1];
            Move(shed, shed.World.Up * 0.3);
            shed.Bottom += 0.3;

            Wrong(plan, "piece 1 (Shed): its bottom is only ");
        }

        [Fact]
        public void ADynamicPieceThatFloatsIsFound()
        {
            ClusterPlan plan = Good();
            PlannedPiece car = plan.Pieces[2];
            Move(car, car.World.Up * 0.3);
            car.Bottom += 0.3;

            Wrong(plan, "piece 2 (Car): it floats 0.3 m higher than the rule says");
        }

        [Fact]
        public void ABottomThatDoesNotSayWhereThePieceIsIsFound()
        {
            ClusterPlan plan = Good();
            plan.Pieces[2].Bottom += 0.3;

            Wrong(plan, "piece 2 (Car): Bottom does not say where its bottom is");
        }

        [Fact]
        public void ASmallGridInTheGroundIsFound()
        {
            // The plan is made with the small grid 2 m above the shed's bottom. Starting
            // 0.2 m above it, it is in the ground: the shed is sunk half a metre at least.
            ClusterPlan plan = Good();
            GridMeasure grid = plan.Pieces[1].Structure.Piece.Grids[1];
            grid.Box = new BoundingBox(new Vector3(-1, 0.2f, -1), new Vector3(1, 1, 1));

            Wrong(plan, "piece 1 (Shed): a small grid of it starts ");
        }

        [Fact]
        public void AFootprintWiderThanADynamicPieceAsItLiesIsFound()
        {
            ClusterPlan plan = Good();
            PlannedPiece car = plan.Pieces[2];
            car.Footprint = new MapRect(car.Footprint.Centre, car.Footprint.Half + new Vector2D(0.3, 0.3), car.Footprint.Heading);

            Wrong(plan, "piece 2 (Car): its footprint is not the rectangle around its box as it lies");
        }

        [Fact]
        public void TheLevelFootprintOfADynamicPieceOnASlopeIsFound()
        {
            ClusterPlan plan = Good();
            PlannedPiece car = plan.Pieces[2];
            car.Footprint = PieceStand.FootprintAt(car.Structure, car.Spot, car.Heading);

            Wrong(plan, "piece 2 (Car): its footprint is not the rectangle around its box as it lies");
        }

        [Fact]
        public void APinnedPieceThatIsNotWhereItsSlotPinsItIsFound()
        {
            ClusterPlan plan = Good();
            Move(plan.Pieces[7], new Vector3D(0, 0.5, 0));

            Wrong(plan, "piece 7 (Box): it is not where its slot pins it in its parent's frame");
        }

        [Fact]
        public void APieceOnTheGroundThatIsNotAtItsOffsetIsFound()
        {
            ClusterPlan plan = Good();
            ((PinnedPlacement)_crate.Placement).Offset = new Vector3(14, 0, 1);

            Wrong(plan, "piece 8 (Crate): Spot is not at its slot's offset from its parent");
        }
    }
}
