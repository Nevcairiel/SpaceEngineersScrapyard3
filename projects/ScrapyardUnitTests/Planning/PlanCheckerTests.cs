using System;
using System.Reflection;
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

        // Stands a piece afresh at another spot and heading, as the planner would stand it there.
        private void StandAt(ClusterPlan plan, PlannedPiece piece, Vector2D spot, double heading)
        {
            Standing standing = PieceStand.At(_terrain, new MapFrame(_terrain, plan.Site), piece.Structure, spot, heading, false);
            Assert.Null(standing.Failure);
            piece.Spot = spot;
            piece.Heading = heading;
            piece.World = standing.World;
            piece.Footprint = standing.Footprint;
            piece.Bottom = standing.Bottom;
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

        [Fact]
        public void APlanWithoutAPieceIsFound()
        {
            ClusterPlan plan = Good();
            plan.Pieces.Clear();

            Assert.Equal("the plan has no piece", Check(plan));
        }

        [Fact]
        public void ACentreThatIsNotTheGroundAtTheSiteIsFound()
        {
            ClusterPlan plan = Good();
            plan.Centre += plan.Up * 0.01;

            Assert.Equal("Centre is not the ground at the site", Check(plan));
        }

        [Fact]
        public void AnUpThatIsNotTheTerrainsIsFound()
        {
            ClusterPlan plan = Good();
            plan.Up = Vector3D.Normalize(plan.Up + new Vector3D(0.01, 0, 0));

            Assert.Equal("Up is not the terrain's at the site", Check(plan));
        }

        [Fact]
        public void AnAnchorThatIsNotAtTheSiteIsFound()
        {
            ClusterPlan plan = Good();
            plan.Pieces[0].Spot = new Vector2D(1, 0);

            Wrong(plan, "piece 0 (Hall): the anchor is not at the site");
        }

        [Fact]
        public void AKindThatIsNotHowItsSlotPlacesIsFound()
        {
            ClusterPlan plan = Good();
            plan.Pieces[2].Kind = PieceKind.Anchor;
            Assert.Equal("piece 2 (Car): Kind is Anchor", Check(plan));

            plan = Good();
            plan.Pieces[0].Kind = PieceKind.Scatter;
            Assert.Equal("piece 0 (Hall): Kind is Scatter", Check(plan));

            plan = Good();
            plan.Pieces[2].Kind = PieceKind.LineNext;
            Assert.Equal("piece 2 (Car): Kind is LineNext, which is not how its slot places", Check(plan));
        }

        [Fact]
        public void ADroppedPieceThatIsNotRightIsFound()
        {
            ClusterPlan plan = Good();
            plan.Dropped.Add(new DroppedPiece { Structure = plan.Pieces[2].Structure, Slot = _cars, Parent = 9, Reason = "it overlaps T/Shed" });
            Assert.Equal("a dropped Car has Parent 9", Check(plan));

            plan = Good();
            plan.Dropped.Add(new DroppedPiece { Structure = plan.Pieces[2].Structure, Slot = _cars, Parent = 0, Reason = "" });
            Assert.Equal("a dropped Car has no reason", Check(plan));

            // The shed has no slot of its own: the cars' slot is the theme's.
            plan = Good();
            plan.Dropped.Add(new DroppedPiece { Structure = plan.Pieces[2].Structure, Slot = _cars, Parent = 1, Reason = "it overlaps T/Shed" });
            Assert.Equal("a dropped Car has Parent 1, which does not own its slot", Check(plan));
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

        [Fact]
        public void AScatteredPieceOutsideItsDistanceIsFound()
        {
            ClusterPlan plan = Good();
            ((ScatterPlacement)_shed.Placement).Distance = new FloatRange(30, 40);

            Wrong(plan, "piece 1 (Shed): its gap to its parent is ");
            Wrong(plan, " m, outside its Distance of 30 to 40");

            // And too far: the shed lies 3 m from the hall at least.
            ((ScatterPlacement)_shed.Placement).Distance = new FloatRange(0, 1);

            Wrong(plan, "piece 1 (Shed): its gap to its parent is ");
            Wrong(plan, " m, outside its Distance of 0 to 1");
        }

        // --- overlap -------------------------------------------------------------------------

        [Fact]
        public void TwoPiecesThatLieOnOneSpotAreFound()
        {
            ClusterPlan plan = Good();
            PlannedPiece car = plan.Pieces[2];
            StandAt(plan, plan.Pieces[3], car.Spot, car.Heading);

            Assert.Equal("piece 3 (Car) and piece 2 (Car): they overlap", Check(plan));
        }

        [Fact]
        public void AStaticPieceOnAnotherIsFound()
        {
            ClusterPlan plan = Good();
            PlannedPiece shed = plan.Pieces[1];
            StandAt(plan, shed, plan.Pieces[0].Spot, shed.Heading);

            Assert.Equal("piece 1 (Shed) and piece 0 (Hall): they overlap", Check(plan));
        }

        [Fact]
        public void TwoPinnedPiecesWhoseBoxesOverlapAreFound()
        {
            // A second box on the hall's roof, from a slot of its own pinned where the first is.
            ClusterPlan plan = Good();
            PlannedPiece box = plan.Pieces[7];
            plan.Pieces.Add(new PlannedPiece
            {
                Structure = box.Structure,
                Slot = PlanContent.Slot("Box", PlanContent.Pinned(0, 8, 0)),
                Kind = PieceKind.Pinned,
                Parent = 0,
                World = box.World,
                Spot = box.Spot,
                Heading = box.Heading,
                Footprint = box.Footprint,
                Bottom = box.Bottom,
            });

            Assert.Equal("piece 9 (Box) and piece 7 (Box): their boxes overlap", Check(plan));
        }

        // --- headings ------------------------------------------------------------------------

        [Fact]
        public void AScatteredPieceThatIsNotTurnedByItsYawIsFound()
        {
            ClusterPlan plan = Good();
            ((ScatterPlacement)_shed.Placement).Yaw = 80;

            Wrong(plan, "piece 1 (Shed): Heading is not its parent's turned by its Yaw");
        }

        [Theory]
        [InlineData("Shed", "piece 1 (Shed): Heading is not its parent's turned by its Yaw")]
        [InlineData("Box", "piece 7 (Box): it is not where its slot pins it in its parent's frame")]
        [InlineData("Crate", "piece 8 (Crate): Heading is not its parent's turned by its Yaw")]
        public void APieceTurnedByAnotherYawOfItsListIsFound(string id, string expected)
        {
            var yaws = new System.Collections.Generic.List<float> { 90, 180 };
            var shed = (ScatterPlacement)_shed.Placement;
            var box = (PinnedPlacement)_box.Placement;
            var crate = (PinnedPlacement)_crate.Placement;
            shed.Yaws = box.Yaws = crate.Yaws = yaws;
            shed.Yaw = box.Yaw = crate.Yaw = 90;
            box.Up = Vector3.Up;
            box.Forward = Vector3.Right;

            ClusterPlan plan = Good();
            PlannedPiece piece = plan.Pieces.Find(p => p.Structure.Id == id);
            float? drawn = piece.Yaw;
            piece.Yaw = drawn == 90 ? 180 : 90;
            Wrong(plan, expected);

            foreach (float? other in new float?[] { null, 45 })
            {
                piece.Yaw = other;
                Wrong(plan, "Yaw is not one its slot has to draw from");
            }

            piece.Yaw = drawn;
            Assert.Null(Check(plan));
            plan.Pieces.Find(p => p.Structure.Id == "Car").Yaw = 0;
            Wrong(plan, "(Car): Yaw is not one its slot has to draw from");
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

        [Fact]
        public void APieceOffItsLineIsFound()
        {
            // Half a metre the way the panel looks: across its line, which runs to its side.
            ClusterPlan plan = Good();
            PlannedPiece panel = plan.Pieces[5];
            StandAt(plan, panel, panel.Spot + Headings.Direction(panel.Heading) * 0.5, panel.Heading);

            Assert.Equal("piece 5 (Panel): its pivot is not on its line", Check(plan));
        }

        [Fact]
        public void APieceOfALineThatLooksAnotherWayIsFound()
        {
            ClusterPlan plan = Good();
            PlannedPiece panel = plan.Pieces[5];
            StandAt(plan, panel, panel.Spot, panel.Heading + 0.05);

            Assert.Equal("piece 5 (Panel): it does not look the way its line's first piece does", Check(plan));
        }

        [Fact]
        public void APieceInALineThoughItsSlotPlacesNoneIsFound()
        {
            ClusterPlan plan = Good();
            plan.Pieces[2].Line = 2;
            Assert.Equal("piece 2 (Car): it is in a line though its slot places none", Check(plan));

            plan = Good();
            plan.Pieces[2].LineByOffset = true;
            Assert.Equal("piece 2 (Car): it is in a line though its slot places none", Check(plan));
        }

        [Fact]
        public void ALineThatDoesNotNameItsFirstPieceIsFound()
        {
            ClusterPlan plan = Good();
            plan.Pieces[5].Line = 6;
            Assert.Equal("piece 5 (Panel): Line is 6", Check(plan));

            plan = Good();
            plan.Pieces[5].Line = 2;
            Assert.Equal("piece 5 (Panel): Line does not name the first piece of its line", Check(plan));

            // A piece of its own line that is not the first.
            plan = Good();
            plan.Pieces[6].Line = 5;
            Assert.Equal("piece 6 (Panel): Line does not name the first piece of its line", Check(plan));
        }

        [Fact]
        public void ALineByOffsetThatIsNotTheSlotsIsFound()
        {
            ClusterPlan plan = Good();
            plan.Pieces[5].LineByOffset = true;

            Assert.Equal("piece 5 (Panel): LineByOffset is not what its slot says", Check(plan));
        }

        [Fact]
        public void ALineWhoseFirstPieceIsNotAtItsOffsetIsFound()
        {
            // The fence at an offset from the hall, then the offset a metre further.
            var line = (LinePlacement)_fence.Placement;
            line.Distance = null;
            line.Offset = new Vector3(40, 0, 0);
            ClusterPlan plan = Good();
            line.Offset = new Vector3(41, 0, 0);

            Assert.Equal("piece 4 (Panel): Spot is not at its line's offset from its parent", Check(plan));
        }

        [Fact]
        public void APieceOfALineWithAnotherParentIsFound()
        {
            ClusterPlan plan = Good();
            plan.Pieces[5].Parent = 1;

            Assert.Equal("piece 5 (Panel): its parent is not its line's", Check(plan));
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

        [Theory]
        [InlineData(0.5f)]
        [InlineData(1.0f)]
        [InlineData(0.2f)]
        public void AStaticPieceIsJudgedByItsStructuresOwnBurial(float burial)
        {
            // Content load stamps the world's burial on each structure; the planner sinks a
            // static piece by that, and so the checker has to judge it by that too.
            FieldInfo minimumBurial = typeof(StructureDef).GetField("MinimumBurial", BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (StructureDef structure in _content.Registry.Structures.Values)
                minimumBurial.SetValue(structure, burial);

            Assert.Null(Check(Good()));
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

        [Fact]
        public void APinnedPieceWithABottomIsFound()
        {
            ClusterPlan plan = Good();
            plan.Pieces[7].Bottom = 0;

            Assert.Equal("piece 7 (Box): Bottom is a number, though it stands on no ground", Check(plan));
        }

        [Fact]
        public void APinnedPieceWhoseSpotIsNotUnderItsPivotIsFound()
        {
            ClusterPlan plan = Good();
            plan.Pieces[7].Spot += new Vector2D(1, 0);

            Assert.Equal("piece 7 (Box): Spot is not under its pivot", Check(plan));
        }

        [Fact]
        public void APinnedPieceWhoseHeadingIsNotTheWayItLooksIsFound()
        {
            ClusterPlan plan = Good();
            plan.Pieces[7].Heading += 0.1;

            Assert.Equal("piece 7 (Box): Heading is not the way it looks seen from above", Check(plan));
        }

        [Fact]
        public void AFootprintNotTurnedToItsPiecesHeadingIsFound()
        {
            ClusterPlan plan = Good();
            PlannedPiece box = plan.Pieces[7];
            box.Footprint = new MapRect(box.Footprint.Centre, box.Footprint.Half, box.Footprint.Heading + 0.1);
            Assert.Equal("piece 7 (Box): its footprint is not turned to its heading", Check(plan));

            plan = Good();
            PlannedPiece car = plan.Pieces[2];
            car.Footprint = new MapRect(car.Footprint.Centre, car.Footprint.Half, car.Footprint.Heading + 0.1);
            Assert.Equal("piece 2 (Car): its footprint is not turned to its heading", Check(plan));
        }

        [Theory]
        [InlineData("up")]
        [InlineData("up and right")]
        [InlineData("forward and right")]
        [InlineData("right turned round")]
        public void AWorldThatIsNotAFrameIsFound(string change)
        {
            // Scaled with Up or Forward, Right is still their cross product: each of the
            // frame's three rules is the only one that holds the change.
            ClusterPlan plan = Good();
            PlannedPiece car = plan.Pieces[2];
            MatrixD world = car.World;
            if (change.StartsWith("up"))
                world.Up *= 1.01;
            if (change == "forward and right")
                world.Forward *= 1.01;
            if (change.EndsWith("and right"))
                world.Right *= 1.01;
            if (change == "right turned round")
                world.Right = -world.Right;
            car.World = world;

            Assert.Equal("piece 2 (Car): World is not a frame", Check(plan));
        }

        [Fact]
        public void APieceThatDoesNotLookAlongItsHeadingIsFound()
        {
            ClusterPlan plan = Good();
            plan.Pieces[2].Heading += 0.1;

            Assert.Equal("piece 2 (Car): it does not look along its heading", Check(plan));
        }

        [Fact]
        public void APivotThatIsNotOverItsSpotIsFound()
        {
            ClusterPlan plan = Good();
            PlannedPiece car = plan.Pieces[2];
            Move(car, car.World.Right * 0.3);

            Assert.Equal("piece 2 (Car): its pivot is not over its spot", Check(plan));
        }

        [Fact]
        public void AStaticPieceThatIsNotUprightIsFound()
        {
            // Turned by a degree about its own forward, through its pivot.
            ClusterPlan plan = Good();
            PlannedPiece shed = plan.Pieces[1];
            Vector3D pivot = shed.World.Translation;
            shed.World *= MatrixD.CreateTranslation(-pivot) * MatrixD.CreateFromAxisAngle(shed.World.Forward, Math.PI / 180) * MatrixD.CreateTranslation(pivot);

            Assert.Equal("piece 1 (Shed): it is not upright", Check(plan));
        }

        [Fact]
        public void ADynamicPieceOffThePlaneOfItsGroundIsFound()
        {
            // Turned by a degree about its own forward, through its pivot.
            ClusterPlan plan = Good();
            PlannedPiece car = plan.Pieces[2];
            Vector3D pivot = car.World.Translation;
            car.World *= MatrixD.CreateTranslation(-pivot) * MatrixD.CreateFromAxisAngle(car.World.Forward, Math.PI / 180) * MatrixD.CreateTranslation(pivot);

            Assert.Equal("piece 2 (Car): it does not lie on the slope", Check(plan));
        }

        [Fact]
        public void ATiltOverMaxSlopeIsFound()
        {
            // The ground slopes by 4°; the car lies on it.
            ClusterPlan plan = Good();
            plan.Pieces[2].Structure.MaxSlope = 2;

            Wrong(plan, "piece 2 (Car): it is tilted by 4°, over MaxSlope 2");
        }

        [Fact]
        public void GroundSteeperThanMaxSlopeIsFound()
        {
            // A static piece stands upright: the slope is the ground's.
            ClusterPlan plan = Good();
            plan.Pieces[1].Structure.MaxSlope = 2;

            Wrong(plan, "piece 1 (Shed): the ground slopes by 4°, over MaxSlope 2");
        }

        [Fact]
        public void GroundThatDiffersOverMaxHeightVariationIsFound()
        {
            ClusterPlan plan = Good();
            plan.Pieces[1].Structure.MaxHeightVariation = 0.1f;

            Wrong(plan, "piece 1 (Shed): the ground under it differs by ");
            Wrong(plan, " m, over MaxHeightVariation 0.1");
        }

        [Fact]
        public void GroundOverTheBottomOfADynamicPieceIsFound()
        {
            ClusterPlan plan = Good();
            PlannedPiece car = plan.Pieces[2];
            Move(car, car.World.Up * -0.3);
            car.Bottom -= 0.3;

            Wrong(plan, "piece 2 (Car): ground reaches 0.3 m over where its bottom may be");
        }

        [Fact]
        public void AStaticPieceSunkDeeperThanTheRuleIsFound()
        {
            ClusterPlan plan = Good();
            PlannedPiece shed = plan.Pieces[1];
            Move(shed, shed.World.Up * -0.3);
            shed.Bottom -= 0.3;

            Wrong(plan, "piece 1 (Shed): it is sunk deeper than the rule says: 0.8 m under the lowest ground and ");
        }

        [Fact]
        public void AStaticPieceSunkLessThanItsGroundOffsetAsksIsFound()
        {
            ClusterPlan plan = Good();
            plan.Pieces[1].Structure.GroundOffset = -5;

            Wrong(plan, "piece 1 (Shed): the highest ground is only ");
            Wrong(plan, " m over its bottom, less than its GroundOffset asks");
        }

        [Fact]
        public void APieceThatReachesFurtherFromItsPivotThanItsLimitsAllowIsFound()
        {
            // The box's pivot 3 m beside it, on a pillar 30 m high on a slope: the box lies far
            // from its pivot, which its limits allow until its MaxHeightVariation is lowered.
            var slope = new SlopeTerrain(20, new Vector3D(0, 0, -1));
            var terrain = new BumpTerrain(slope, Vector3D.Zero, 2, 30);
            _content.Structure("Tall", PlanBuilder.Box(10, 4, 10).PivotAt(8, 0).Limits(25, 50));
            ThemeDef theme = _content.Theme("Reach", PlanContent.Slot("Tall"));
            ClusterPlan plan = PlanRun.ToEnd(ClusterRoll.Roll(_content.Registry, theme, PlanContent.EarthLike, 1), terrain, Site).Plan;
            Assert.Null(PlanChecker.Check(plan, terrain, 0.001));

            plan.Pieces[0].Structure.MaxHeightVariation = 0.5f;

            Assert.Equal("piece 0 (Tall): it reaches further from its pivot than its limits allow", PlanChecker.Check(plan, terrain, 0.001));
        }

        [Fact]
        public void AStaticFootprintThatIsNotTheRectangleUnderItIsFound()
        {
            ClusterPlan plan = Good();
            PlannedPiece shed = plan.Pieces[1];
            shed.Footprint = new MapRect(shed.Footprint.Centre, shed.Footprint.Half + new Vector2D(0.3, 0.3), shed.Footprint.Heading);

            Assert.Equal("piece 1 (Shed): its footprint is not the rectangle under it", Check(plan));
            // Its centre moved, or the rectangle turned, by a millionth: each alone.
            plan = Good();
            shed = plan.Pieces[1];
            shed.Footprint = new MapRect(shed.Footprint.Centre + new Vector2D(1e-6, 0), shed.Footprint.Half, shed.Footprint.Heading);
            Assert.Equal("piece 1 (Shed): its footprint is not the rectangle under it", Check(plan));

            plan = Good();
            shed = plan.Pieces[1];
            shed.Footprint = new MapRect(shed.Footprint.Centre, shed.Footprint.Half, shed.Footprint.Heading + 1e-6);
            Assert.Equal("piece 1 (Shed): its footprint is not the rectangle under it", Check(plan));
        }
    }
}
