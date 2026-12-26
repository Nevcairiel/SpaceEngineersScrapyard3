using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Tests;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Planning
{
    public class PlanJobPinnedTests : PlanJobTestBase
    {
        private static readonly float Slanted = (float)Math.Sqrt(0.5);


        public PlanJobPinnedTests()
        {
            // A hangar is 20 m wide, 8 high and 30 long. What is pinned plainly has no static grid.
            Content.Structure("Post", PlanBuilder.Box(1, 3, 1).Static());
            Content.Structure("Car", PlanBuilder.Box(4, 2, 6));
            Content.Structure("Box", PlanBuilder.Box(1, 1, 1));
            Content.Structure("Drum", PlanBuilder.Box(2, 2, 2));
            Content.Structure("Dumpster", PlanBuilder.Box(2, 2, 3).Static().Limits(90, 0.5f));
            Content.Structure("Crate", PlanBuilder.Box(4, 2, 4).Static().Limits(90, 0.5f));
        }

        private static PinnedPlacement At(float x, float y, float z, Vector3? forward = null, Vector3? up = null)
        {
            return new PinnedPlacement { Offset = new Vector3(x, y, z), Forward = forward, Up = up };
        }

        private static PinnedPlacement OnGround(float x, float z, float yaw = 0)
        {
            return new PinnedPlacement { Offset = new Vector3(x, 0, z), OnGround = true, Yaw = yaw };
        }

        private static SlotDef Pin(string id, PinnedPlacement placement, float spacing = 0, bool required = false)
        {
            return PlanContent.Slot(id, placement, spacing: spacing, required: required);
        }

        private void Hangar(params SlotDef[] slots)
        {
            Content.Structure("Hangar", PlanBuilder.Box(20, 8, 30).Static(), slots);
        }

        private static string[] Ids(ClusterPlan plan)
        {
            return plan.Pieces.Select(piece => piece.Structure.Id).ToArray();
        }

        private static void Near(Vector3D expected, Vector3D actual, double within = 1e-9)
        {
            Assert.True(Vector3D.Distance(expected, actual) <= within, expected + " expected, " + actual + " found");
        }

        private static void Near(Vector2D expected, Vector2D actual)
        {
            Assert.True(Vector2D.Distance(expected, actual) <= 1e-9, expected + " expected, " + actual + " found");
        }

        // A point given in a piece's frame, in the world.
        private static Vector3D In(PlannedPiece piece, double right, double up, double forward)
        {
            MatrixD world = piece.World;
            return world.Translation + world.Right * right + world.Up * up + world.Forward * forward;
        }

        // --- plain pinned: where the piece is ---------------------------------------------------

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void APinnedPieceIsAtItsOffsetInItsParentsFrame(int seed)
        {
            Hangar(Pin("Car", At(2, 1, -3)));
            ThemeDef theme = Theme("Hangar");
            Content.Structure("Empty", PlanBuilder.Box(20, 8, 30).Static());
            ThemeDef empty = Theme("Empty");

            PlanJob without = Run(empty, seed);
            int before = Terrain.Calls;
            PlanJob job = Run(theme, seed);
            int calls = Terrain.Calls - before;
            ClusterPlan plan = job.Plan;

            Assert.Null(PlanChecker.Check(plan, Terrain, 0.001));
            Assert.Equal(new[] { "Hangar", "Car" }, Ids(plan));
            PlannedPiece hangar = plan.Pieces[0], car = plan.Pieces[1];
            Assert.Equal(PieceKind.Pinned, car.Kind);
            Assert.Equal(0, car.Parent);
            Near(In(hangar, 2, 1, 3), car.World.Translation);
            Near(hangar.World.Forward, car.World.Forward);
            Near(hangar.World.Up, car.World.Up);
            Assert.True(double.IsNaN(car.Bottom));

            // It lies inside the hangar, and no ground was asked for it.
            Assert.True(MapRect.Overlap(car.Footprint, hangar.Footprint));
            Assert.Equal(without.Samples, job.Samples);
            Assert.Equal(job.Samples, calls);
        }

        [Fact]
        public void TheAnchorsHeadingsDiffer()
        {
            Hangar(Pin("Car", At(2, 1, -3)));
            ThemeDef theme = Theme("Hangar");

            var headings = new HashSet<double>();
            for (int seed = 1; seed <= 3; seed++)
                headings.Add(Plan(theme, seed).Pieces[0].Heading);

            Assert.Equal(3, headings.Count);
        }

        [Fact]
        public void OnASlopeTheOffsetIsStillInTheParentsFrame()
        {
            Terrain = new SlopeTerrain(5, new Vector3D(1, 0, 0.4));
            Hangar(Pin("Car", At(2, 1, -3)));
            ThemeDef theme = Theme("Hangar");

            for (int seed = 1; seed <= 5; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                PlannedPiece hangar = plan.Pieces[0], car = plan.Pieces[1];

                // The hangar is sunk on its high side, and the car with it.
                Assert.True(hangar.Bottom < -0.5);
                Near(In(hangar, 2, 1, 3), car.World.Translation);
                Near(hangar.Spot + Headings.Turn(new Vector2D(2, -3), hangar.Heading), car.Spot);
            }
        }

        [Fact]
        public void WithForwardAndUpItIsTurnedInTheParentsFrame()
        {
            Hangar(
                Pin("Car", At(-5, 1, 0, new Vector3(1, 0, 0), new Vector3(0, 1, 0))),
                Pin("Car", At(5, 4, 0, new Vector3(0, 1, 0), new Vector3(1, 0, 0))));
            ThemeDef theme = Theme("Hangar");

            ClusterPlan plan = Plan(theme, 1);
            PlannedPiece hangar = plan.Pieces[0], turned = plan.Pieces[1], onItsTail = plan.Pieces[2];

            // Looking to the hangar's right.
            Near(hangar.World.Right, turned.World.Forward);
            Near(hangar.World.Up, turned.World.Up);
            Assert.Equal(hangar.Heading + Math.PI / 2, turned.Heading, 12);
            Near(new Vector2D(2, 3), turned.Footprint.Half);

            // Nose up, roof to the hangar's right: its heading is the way its roof looks,
            // and from above it is as wide as it is and as long as it is high.
            Near(hangar.World.Up, onItsTail.World.Forward);
            Near(hangar.World.Right, onItsTail.World.Up);
            Assert.Equal(hangar.Heading + Math.PI / 2, onItsTail.Heading, 12);
            Near(new Vector2D(2, 1), onItsTail.Footprint.Half);
            Near(hangar.Spot + Headings.Turn(new Vector2D(6, 0), hangar.Heading), onItsTail.Footprint.Centre);
        }

        [Theory]
        [InlineData(0.015f)]
        [InlineData(-0.015f)]
        public void AForwardNotQuiteStraightUpDoesNotTurnThePiece(float off)
        {
            var up = Vector3.Normalize(new Vector3(1, off, 0));
            Hangar(Pin("Car", At(5, 4, 0, new Vector3(0, 1, 0), up)));

            ClusterPlan plan = Plan(Theme("Hangar"), 1);

            Assert.Equal(plan.Pieces[0].Heading + Math.PI / 2, plan.Pieces[1].Heading, 12);
        }

        [Fact]
        public void ATurnedBoxOnATurnedCarIsTurnedTwice()
        {
            var right = new Vector3(1, 0, 0);
            var up = new Vector3(0, 1, 0);
            Content.Structure("Loaded", PlanBuilder.Box(4, 2, 6), Pin("Box", At(0, 2, -1, right, up)));
            Hangar(Pin("Loaded", At(2, 1, -3, right, up)));

            ClusterPlan plan = Plan(Theme("Hangar"), 1);
            PlannedPiece hangar = plan.Pieces[0], box = plan.Pieces[2];

            // One metre ahead of the car is one metre to the hangar's right, and the car's right is the hangar's back.
            Near(In(hangar, 3, 3, 3), box.World.Translation);
            Near(hangar.World.Backward, box.World.Forward);
            Assert.Equal(hangar.Heading + Math.PI, box.Heading, 12);
        }

        // --- several yaws -----------------------------------------------------------------------

        // As the loader reads it: the axes of a fixed pin are those of its first yaw.
        private static PinnedPlacement Turned(PinnedPlacement placement, params float[] yaws)
        {
            placement.Yaw = yaws[0];
            placement.Yaws = new List<float>(yaws);
            if (!placement.OnGround)
            {
                placement.Up = Vector3.Up;
                placement.Forward = Scrapyard.Engine.Prefabs.OrientationPick.YawForward(yaws[0]);
            }

            return placement;
        }

        private static double Radians(PlannedPiece piece)
        {
            return piece.Yaw.Value * Math.PI / 180;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AFixedPinIsTurnedByTheYawDrawnAlsoOnATiltedParent(bool tilted)
        {
            // The lorry lies on the slope as it is, so its own up is not the terrain's.
            if (tilted)
                Terrain = new SlopeTerrain(5, new Vector3D(1, 0, 0.4));
            Content.Structure("Lorry", PlanBuilder.Box(4, 2, 6).Limits(25, 3), Pin("Drum", Turned(At(1, 2, -2), 0, 90, 180, -22.5f)));
            ThemeDef theme = Theme("Lorry");

            var seen = new HashSet<float>();
            for (int seed = 1; seed <= 30; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                PlannedPiece lorry = plan.Pieces[0], drum = plan.Pieces[1];

                Assert.Equal(tilted, Vector3D.Dot(lorry.World.Up, plan.Up) < 0.9999);
                Near(In(lorry, 1, 2, 2), drum.World.Translation);
                Near(lorry.World.Up, drum.World.Up, 1e-6);
                Near(lorry.World.Forward * Math.Cos(Radians(drum)) + lorry.World.Right * Math.Sin(Radians(drum)), drum.World.Forward, 1e-6);
                seen.Add(drum.Yaw.Value);
            }

            Assert.Equal(new[] { -22.5f, 0, 90, 180 }, seen.OrderBy(y => y));
        }

        [Fact]
        public void APinOnTheGroundIsTurnedByTheYawDrawn()
        {
            Hangar(Pin("Crate", Turned(OnGround(20, 0), 0, 90, 180)));
            ThemeDef theme = Theme("Hangar");

            var seen = new HashSet<float>();
            for (int seed = 1; seed <= 30; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                PlannedPiece crate = plan.Pieces[1];

                Assert.Equal(0, Math.Sin((plan.Pieces[0].Heading + Radians(crate) - crate.Heading) / 2), 9);
                seen.Add(crate.Yaw.Value);
            }

            Assert.Equal(new[] { 0f, 90, 180 }, seen.OrderBy(y => y));
        }

        [Fact]
        public void APieceOnATurnedPieceTurnsWithIt()
        {
            Content.Structure("Loaded", PlanBuilder.Box(4, 2, 6), Pin("Box", At(1, 2, -2)));
            Hangar(Pin("Loaded", Turned(At(0, 1, 0), 0, 180)));
            ThemeDef theme = Theme("Hangar");

            int turned = 0;
            for (int seed = 1; seed <= 20; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                PlannedPiece hangar = plan.Pieces[0], loaded = plan.Pieces[1], box = plan.Pieces[2];

                int side = loaded.Yaw == 180 ? -1 : 1;
                Near(In(hangar, 1 * side, 3, 2 * side), box.World.Translation, 1e-6);
                Near(hangar.World.Forward * side, box.World.Forward, 1e-6);
                Assert.Null(box.Yaw);
                if (side < 0)
                    turned++;
            }

            Assert.InRange(turned, 4, 16);
        }

        [Fact]
        public void WhereForwardAndUpAreNotQuiteSquareUpStays()
        {
            var up = Vector3.Normalize(new Vector3(0, 1, 0.015f));
            Hangar(Pin("Car", At(2, 1, -3, new Vector3(0, 0, -1), up)));
            ThemeDef theme = Theme("Hangar");

            ClusterPlan plan = Plan(theme, 1);
            PlannedPiece hangar = plan.Pieces[0], car = plan.Pieces[1];

            Near(Vector3D.TransformNormal((Vector3D)up, hangar.World), car.World.Up, 1e-7);
            Assert.Equal(0, Vector3D.Dot(car.World.Forward, car.World.Up), 12);
        }

        [Theory]
        [InlineData(2000)]
        [InlineData(9500)]
        public void OnHigherGroundFarFromTheSiteItsMapPlaceIsInsideItsParents(double radius)
        {
            // The ground is 50 m higher everywhere but for 100 m around the site.
            var centre = new Vector3D(100, -radius, 50);
            var sphere = new SphereTerrain(centre, radius) { SampleStep = GroundSamples.StepFor(radius) };
            Vector3D ground = sphere.SurfaceAt(Site);
            var plateau = new BumpTerrain(sphere, ground, 5000, 50);
            Terrain = new BumpTerrain(plateau, plateau.SurfaceAt(Site), 100, -50);
            Hangar(Pin("Car", At(2, 1, -3)));
            ThemeDef theme = Theme("Post", PlanContent.Slot("Hangar", PlanContent.Scatter(300, 300)));

            for (int seed = 1; seed <= 5; seed++)
            {
                ClusterPlan plan = Plan(theme, seed, 0.02);
                Assert.Equal(new[] { "Post", "Hangar", "Car" }, Ids(plan));
                PlannedPiece hangar = plan.Pieces[1], car = plan.Pieces[2];

                Assert.True(Vector3D.Distance(hangar.World.Translation, centre) > radius + 40);
                Near(hangar.Spot + Headings.Turn(new Vector2D(2, -3), hangar.Heading), car.Footprint.Centre);
                Near(new Vector2D(2, 3), car.Footprint.Half);
                Assert.Equal(hangar.Heading, car.Heading);
                Near(In(hangar, 2, 1, 3), car.World.Translation);
            }
        }

        // --- plain pinned: what it may overlap ---------------------------------------------------

        [Fact]
        public void ABoxOnACarMayOverlapCarAndHangar()
        {
            Content.Structure("Loaded", PlanBuilder.Box(4, 2, 6), Pin("Box", At(0, 1.5f, 1)));
            Hangar(Pin("Loaded", At(2, 1, -3)));

            ClusterPlan plan = Plan(Theme("Hangar"), 1);

            Assert.Equal(new[] { "Hangar", "Loaded", "Box" }, Ids(plan));
            Assert.Equal(1, plan.Pieces[2].Parent);
            Near(In(plan.Pieces[1], 0, 1.5, -1), plan.Pieces[2].World.Translation);
            Near(In(plan.Pieces[0], 2, 2.5, 2), plan.Pieces[2].World.Translation);
        }

        [Fact]
        public void TwoBoxesPinnedIntoEachOtherOnOneCarAreNotBothPlaced()
        {
            Content.Structure("Loaded", PlanBuilder.Box(4, 2, 6), Pin("Box", At(0, 2, 0)), Pin("Box", At(0.5f, 2, 0)));
            Hangar(Pin("Loaded", At(2, 1, -3)));

            ClusterPlan plan = Plan(Theme("Hangar"), 1);

            Assert.Equal(new[] { "Hangar", "Loaded", "Box" }, Ids(plan));
            DroppedPiece dropped = Assert.Single(plan.Dropped);
            Assert.Equal(1, dropped.Parent);
            Assert.Equal("it overlaps T/Box", dropped.Reason);
        }

        [Fact]
        public void TwoCarsMayBePinnedOneAboveTheOther()
        {
            Hangar(Pin("Car", At(2, 0, -3)), Pin("Car", At(2, 6, -3)));

            ClusterPlan plan = Plan(Theme("Hangar"), 1);

            Assert.Equal(new[] { "Hangar", "Car", "Car" }, Ids(plan));
            Assert.True(MapRect.Overlap(plan.Pieces[1].Footprint, plan.Pieces[2].Footprint));
        }

        [Fact]
        public void ACarStandingOnAnotherTouchesItAndIsPlaced()
        {
            Hangar(Pin("Car", At(2, 0, -3)), Pin("Car", At(2, 2, -3)));

            Assert.Equal(new[] { "Hangar", "Car", "Car" }, Ids(Plan(Theme("Hangar"), 1)));
        }

        [Fact]
        public void TwoDrumsSideBySideTouchAndAreBothPlaced()
        {
            Hangar(Pin("Drum", At(0, 0, 0)), Pin("Drum", At(2, 0, 0)), Pin("Drum", At(0, 0, -2)));

            Assert.Equal(new[] { "Hangar", "Drum", "Drum", "Drum" }, Ids(Plan(Theme("Hangar"), 1)));
        }

        [Theory]
        [InlineData(0.5f, false)]
        [InlineData(0.01f, false)]
        [InlineData(-0.01f, true)]
        public void ADrumTurnedHalfwayIsHeldByItsCorner(float into, bool placed)
        {
            // A drum is 2 m wide: turned by 45° its corner is the square root of 2 from its middle.
            var forward = new Vector3(Slanted, 0, -Slanted);
            Hangar(Pin("Drum", At(0, 0, 0)), Pin("Drum", At(1 + (float)Math.Sqrt(2) - into, 0, 0, forward, new Vector3(0, 1, 0))));

            ClusterPlan plan = Plan(Theme("Hangar"), 1);

            Assert.Equal(placed ? 3 : 2, plan.Pieces.Count);
            if (!placed)
                Assert.Equal("it overlaps T/Drum", Assert.Single(plan.Dropped).Reason);
        }

        [Fact]
        public void TurnedHalfwayTheDrumsCornerPassesWhereABoxAroundItWouldNot()
        {
            // Beside the first drum's corner: boxes around the two would overlap, the drums don't.
            var forward = new Vector3(Slanted, 0, -Slanted);
            Hangar(Pin("Drum", At(0, 0, 0)), Pin("Drum", At(2.2f, 0, -2.2f, forward, new Vector3(0, 1, 0))));

            Assert.Equal(3, Plan(Theme("Hangar"), 1).Pieces.Count);
        }

        [Fact]
        public void ABoxOnAnUpperCarIsHeldAgainstTheLowerCarIn3D()
        {
            Content.Structure("Loaded", PlanBuilder.Box(4, 2, 6), Pin("Box", At(0, 2, 0)));
            Hangar(Pin("Car", At(2, 0, -3)), Pin("Loaded", At(2, 6, -3)));

            Assert.Equal(new[] { "Hangar", "Car", "Loaded", "Box" }, Ids(Plan(Theme("Hangar"), 1)));
        }

        [Fact]
        public void ABoxHangingIntoTheLowerCarIsDropped()
        {
            Content.Structure("Loaded", PlanBuilder.Box(4, 2, 6), Pin("Box", At(0, -4.5f, 0)));
            Hangar(Pin("Car", At(2, 0, -3)), Pin("Loaded", At(2, 6, -3)));

            ClusterPlan plan = Plan(Theme("Hangar"), 1);

            Assert.Equal(new[] { "Hangar", "Car", "Loaded" }, Ids(plan));
            Assert.Equal("it overlaps T/Car", Assert.Single(plan.Dropped).Reason);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ACarOnTheUpperDeckAndADumpsterOnTheGroundUnderItAreNotBothPlaced(bool carFirst)
        {
            SlotDef car = Pin("Car", At(2, 6, -3)), dumpster = Pin("Dumpster", OnGround(2, -3));
            Hangar(carFirst ? car : dumpster, carFirst ? dumpster : car);

            ClusterPlan plan = Plan(Theme("Hangar"), 1);

            // One of them stands on the terrain: the map decides, and has no levels.
            Assert.Equal(new[] { "Hangar", carFirst ? "Car" : "Dumpster" }, Ids(plan));
            Assert.Equal("it overlaps T/" + (carFirst ? "Car" : "Dumpster"), Assert.Single(plan.Dropped).Reason);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TwoCarsPinnedIntoEachOtherAreNotBothPlaced(bool required)
        {
            Hangar(Pin("Car", At(2, 0, -3)), Pin("Car", At(3, 1, -3), required: required));

            PlanJob job = Run(Theme("Hangar"), 1);

            if (required)
            {
                Assert.Equal(PlanState.Rejected, job.State);
                Assert.Equal("the required slot T/Car could not be placed: it overlaps T/Car", job.Rejection);
            }
            else
            {
                Assert.Equal(PlanState.Planned, job.State);
                Assert.Null(PlanChecker.Check(job.Plan, Terrain, 0.001));
                Assert.Equal(2, job.Plan.Pieces.Count);
                Assert.Equal("it overlaps T/Car", Assert.Single(job.Plan.Dropped).Reason);
            }
        }

        [Fact]
        public void ABoxOnADumpsterBesideTheHangarMayNotReachOverTheHangar()
        {
            // The bin is pinned to ground from a car in the hangar: what stands on it may
            // overlap the bin and the car, and no more.
            Content.Structure("Bin", PlanBuilder.Box(2, 2, 3).Static(), Pin("Box", At(-1.8f, 2, 0)));
            Content.Structure("Tanker", PlanBuilder.Box(4, 2, 6), Pin("Bin", OnGround(5, 0)));
            Hangar(Pin("Tanker", At(7, 0, 0)));

            ClusterPlan plan = Plan(Theme("Hangar"), 1);

            Assert.Equal(new[] { "Hangar", "Tanker", "Bin" }, Ids(plan));
            Assert.Equal(1, MapRect.Gap(plan.Pieces[2].Footprint, plan.Pieces[0].Footprint), 9);
            Assert.Equal("it overlaps T/Hangar", Assert.Single(plan.Dropped).Reason);
        }

        // --- a pinned piece with a required slot ---------------------------------------------------

        [Fact]
        public void APinnedPieceWhoseRequiredSlotFailsIsTakenBack()
        {
            // The second car's box would hang into the first car's; the drum then takes the second car's place.
            Content.Structure("Loaded", PlanBuilder.Box(4, 2, 6), Pin("Box", At(0, 2, 0)));
            Content.Structure("Needy", PlanBuilder.Box(4, 2, 6), Pin("Drum", At(0, 2, 0)), Pin("Box", At(-5, 2, 0), required: true));
            Hangar(Pin("Loaded", At(-3, 0, 0)), Pin("Needy", At(2, 0, 0)), Pin("Drum", At(2, 0, 0)));

            ClusterPlan plan = Plan(Theme("Hangar"), 1);

            Assert.Equal(new[] { "Hangar", "Loaded", "Box", "Drum" }, Ids(plan));
            Assert.Equal(0, plan.Pieces[3].Parent);
            DroppedPiece dropped = Assert.Single(plan.Dropped);
            Assert.Equal("Needy", dropped.Structure.Id);
            Assert.Equal("the required slot T/Box could not be placed: it overlaps T/Box", dropped.Reason);
        }

        [Fact]
        public void APieceOnTheGroundWhoseRequiredSlotFailsIsTakenBack()
        {
            Content.Structure("Bin", PlanBuilder.Box(2, 2, 3).Static(), Pin("Box", At(0, 2, 0)), Pin("Box", At(0.5f, 2, 0), required: true));
            Hangar(Pin("Bin", OnGround(12, 0)));

            ClusterPlan plan = Plan(Theme("Hangar"), 1);

            Assert.Single(plan.Pieces);
            Assert.Equal("the required slot T/Box could not be placed: it overlaps T/Box", Assert.Single(plan.Dropped).Reason);
        }

        [Fact]
        public void ARequiredPinnedPieceOfTheAnchorThatCantKeepItsOwnRejectsTheSite()
        {
            Content.Structure("Needy", PlanBuilder.Box(4, 2, 6), Pin("Box", At(0, 2, 0)), Pin("Box", At(0.5f, 2, 0), required: true));
            Hangar(Pin("Needy", At(2, 0, 0), required: true));

            PlanJob job = Run(Theme("Hangar"), 1);

            Assert.Equal(PlanState.Rejected, job.State);
            Assert.Equal("the required slot T/Needy could not be placed: the required slot T/Box could not be placed: it overlaps T/Box", job.Rejection);
        }

        // --- what a spot costs -----------------------------------------------------------------

        [Fact]
        public void ASpotThatTakesNoSampleCostsOneAndTheCostIsWhatAStepCounts()
        {
            // A plainly pinned piece takes no sample, and the cars after the first are pinned
            // into it: twenty spots without a sample after the hangar's.
            Hangar(Enumerable.Range(0, 20).Select(i => Pin("Car", At(2, 0, -3))).ToArray());
            ThemeDef theme = Theme("Hangar");

            var job = new PlanJob(Roll(theme, 1), Terrain, Site);
            var costs = new List<int>();
            while (job.State == PlanState.Running)
            {
                int before = job.Cost;
                job.Step(5);
                costs.Add(job.Cost - before);
            }

            Assert.Equal(PlanState.Planned, job.State);
            Assert.Equal(19, job.Plan.Dropped.Count);
            Assert.Equal(job.Samples + 20, job.Cost);

            // The hangar's spot alone, then five spots a step, then the rest and the end.
            Assert.True(costs[0] > 5);
            Assert.Equal(job.Cost - 20, costs[0]);
            Assert.Equal(new[] { 5, 5, 5, 5, 0 }, costs.Skip(1));
        }

        // --- pinned to ground ----------------------------------------------------------------------

        [Fact]
        public void APinnedPieceKeepsNoSpacingItself()
        {
            // The dumpster is 1 m beside the hangar and 2 m from the car in it.
            Hangar(Pin("Car", At(7, 0, 0), 3), Pin("Dumpster", OnGround(12, 0), 3));
            ThemeDef theme = Content.Theme("Spaced", PlanContent.Slot("Hangar", spacing: 3));

            ClusterPlan plan = Plan(theme, 1);

            Assert.Equal(new[] { "Hangar", "Car", "Dumpster" }, Ids(plan));
            Assert.Equal(PieceKind.PinnedToGround, plan.Pieces[2].Kind);
            Assert.Equal(1, MapRect.Gap(plan.Pieces[2].Footprint, plan.Pieces[0].Footprint), 9);
            Assert.Equal(2, MapRect.Gap(plan.Pieces[2].Footprint, plan.Pieces[1].Footprint), 9);
        }

        [Fact]
        public void OnASlopeItStandsUprightOnTheGroundOfItsOwnSpot()
        {
            Terrain = new SlopeTerrain(5, new Vector3D(1, 0, 0.4));
            Content.Structure("Tank", PlanBuilder.Box(2, 2, 3).Static());
            Hangar(Pin("Tank", OnGround(14, 5, 30)));
            ThemeDef theme = Theme("Hangar");

            for (int seed = 1; seed <= 5; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                PlannedPiece hangar = plan.Pieces[0], tank = plan.Pieces[1];

                Near(Vector3D.Up, tank.World.Up);
                Assert.Equal(hangar.Heading + Math.PI / 6, tank.Heading, 9);
                Near(hangar.Spot + Headings.Turn(new Vector2D(14, 5), hangar.Heading), tank.Spot);

                // Not at the hangar's height: the ground under it is its own.
                Assert.True(Math.Abs(tank.World.Translation.Y - hangar.World.Translation.Y) > 0.1);
            }
        }

        [Fact]
        public void OnGroundOverItsLimitsItIsDroppedAfterOneTry()
        {
            // Level for 20 m around the site, furrowed beyond; a dumpster takes half a metre.
            Terrain = new RidgeTerrain(new FlatTerrain(), Vector3D.Zero, 20, 3, 3.7);
            Hangar(Pin("Dumpster", OnGround(25, 0)));
            Content.Structure("Empty", PlanBuilder.Box(20, 8, 30).Static());

            PlanJob without = Run(Theme("Empty"), 1);
            PlanJob job = Run(Theme("Hangar"), 1);

            Assert.Equal(PlanState.Planned, job.State);
            Assert.Single(job.Plan.Pieces);
            Assert.StartsWith("height variation ", Assert.Single(job.Plan.Dropped).Reason);

            // One look at the ground: nine samples under it and the one under its pivot.
            Assert.Equal(without.Samples + 10, job.Samples);
        }

        [Fact]
        public void OverAPieceScatteredBeforeItItIsDropped()
        {
            // The slab lies around the post, where the shed already stands.
            Content.Structure("Shed", PlanBuilder.Box(6, 3, 6).Static());
            Content.Structure("Slab", PlanBuilder.Box(30, 1, 30).Static());
            ThemeDef theme = Theme("Post", PlanContent.Slot("Shed", PlanContent.Scatter(0, 2)), Pin("Slab", OnGround(0, 0)));

            ClusterPlan plan = Plan(theme, 1);

            Assert.Equal(new[] { "Post", "Shed" }, Ids(plan));
            Assert.Equal("it overlaps T/Shed", Assert.Single(plan.Dropped).Reason);
        }

        [Fact]
        public void ItMayOverlapItsParentOnly()
        {
            Content.Structure("Slab", PlanBuilder.Box(30, 1, 30).Static());
            ThemeDef theme = Theme("Post", Pin("Slab", OnGround(0, 0)));

            Assert.Equal(new[] { "Post", "Slab" }, Ids(Plan(theme, 1)));
        }

        [Fact]
        public void UnderAPlainPinnedParentItTakesSpotAndHeadingFromThatParentsMapPlace()
        {
            // The car looks to the hangar's right, and the tank stands 20 m ahead of it.
            Content.Structure("Tank", PlanBuilder.Box(2, 2, 3).Static());
            Content.Structure("Tanker", PlanBuilder.Box(4, 2, 6), Pin("Tank", OnGround(0, -20, 90)));
            Hangar(Pin("Tanker", At(2, 1, -3, new Vector3(1, 0, 0), new Vector3(0, 1, 0))));

            for (int seed = 1; seed <= 3; seed++)
            {
                ClusterPlan plan = Plan(Theme("Hangar"), seed);
                Assert.Equal(new[] { "Hangar", "Tanker", "Tank" }, Ids(plan));
                PlannedPiece hangar = plan.Pieces[0], tank = plan.Pieces[2];

                Assert.Equal(1, tank.Parent);
                Near(hangar.Spot + Headings.Turn(new Vector2D(22, -3), hangar.Heading), tank.Spot);
                Assert.Equal(hangar.Heading + Math.PI, tank.Heading, 9);
            }
        }

        [Fact]
        public void ADynamicPieceLiesOnTheSlopeOfItsSpot()
        {
            Terrain = new SlopeTerrain(8, new Vector3D(1, 0, 0.4));
            Hangar(Pin("Car", OnGround(14, 0)));

            ClusterPlan plan = Plan(Theme("Hangar"), 1);

            Assert.Equal(PieceKind.PinnedToGround, plan.Pieces[1].Kind);
            Assert.True(Vector3D.Dot(plan.Pieces[1].World.Up, Vector3D.Up) < 0.995);
        }

        [Theory]
        [InlineData(0, true)]
        [InlineData(10, false)]
        public void ADynamicPieceIsHeldAgainstTheOthersAsItLies(double slope, bool placed)
        {
            // A mast 20 m high between four walls, each 1 m from it when it stands level.
            // On the slope it leans 3.5 m downhill, whichever way that is from the hangar.
            if (slope > 0)
                Terrain = new SlopeTerrain(slope, new Vector3D(1, 0, 0.4));
            Content.Structure("Mast", PlanBuilder.Box(2, 20, 2));
            Content.Structure("Wall", PlanBuilder.Box(2, 1, 8).Static());
            Content.Structure("End", PlanBuilder.Box(2, 1, 2).Static());
            Hangar(
                Pin("Wall", OnGround(27, 0)), Pin("Wall", OnGround(33, 0)), Pin("End", OnGround(30, -3)), Pin("End", OnGround(30, 3)),
                Pin("Mast", OnGround(30, 0)));

            ClusterPlan plan = Plan(Theme("Hangar"), 1);

            Assert.Equal(placed ? 6 : 5, plan.Pieces.Count);
            if (!placed)
                Assert.StartsWith("it overlaps ", Assert.Single(plan.Dropped).Reason);
        }

        // --- the pieces placed after a pinned one ---------------------------------------------------

        private double NearestCrate(float pinnedSpacing, float crateSpacing, string to)
        {
            Content.Structure("Mast" + Themes, PlanBuilder.Box(1, 3, 1).Static(), Pin("Car", At(-6, 0, 0), pinnedSpacing));
            ThemeDef theme = Theme("Mast" + Themes,
                Pin("Dumpster", OnGround(6, 0), pinnedSpacing),
                PlanContent.Slot("Crate", PlanContent.Scatter(0, 12), 3, 3, spacing: crateSpacing));

            double nearest = double.MaxValue;
            for (int seed = 1; seed <= 200; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                PlannedPiece pinned = Assert.Single(PlanRun.Of(plan, to));
                foreach (PlannedPiece crate in PlanRun.Of(plan, "Crate"))
                    nearest = Math.Min(nearest, MapRect.Gap(crate.Footprint, pinned.Footprint));
            }

            return nearest;
        }

        [Theory]
        [InlineData("Dumpster")]
        [InlineData("Car")]
        public void APinnedSlotsSpacingIsKeptByThePiecesPlacedAfterIt(string pinned)
        {
            Assert.InRange(NearestCrate(5, 0, pinned), 5 - MapRect.Tolerance, 5.5);
            Assert.InRange(NearestCrate(0, 0, pinned), 0, 1);
            Assert.InRange(NearestCrate(0, 4, pinned), 4 - MapRect.Tolerance, 4.5);
        }

        // --- all three kinds together ---------------------------------------------------------------

        // A yard whose pieces carry others: pinned in and on them, pinned to the ground
        // beside them and scattered around them.
        private ThemeDef Mixed(bool offCentre = false)
        {
            PlanBuilder shed = PlanBuilder.Box(6, 3, 6).Static().Limits(25, 3);
            PlanBuilder car = PlanBuilder.Box(4, 2, 6).Limits(25, 3);
            if (offCentre)
            {
                shed.PivotAt(1, -2);
                car.PivotAt(-1, 1.5f);
            }

            Content.Structure("Loaded", car, Pin("Box", At(0, 2, 0)), Pin("Box", At(0, 2, 1.5f, new Vector3(Slanted, 0, -Slanted), new Vector3(0, 1, 0))));
            Content.Structure("Shed", shed,
                Pin("Drum", At(0, 3, 0)),
                Pin("Dumpster", OnGround(6, 0, 90), required: true),
                PlanContent.Slot("Crate", PlanContent.Scatter(1, 3)));
            Hangar(
                Pin("Loaded", At(2, 0, -3)),
                Pin("Car", At(2, 6, -3, new Vector3(1, 0, 0), new Vector3(0, 1, 0))),
                Pin("Dumpster", OnGround(13, 4, 20), 2),
                PlanContent.Slot("Loaded", PlanContent.Scatter(2, 6)));
            return Theme("Hangar",
                PlanContent.Slot("Shed", PlanContent.Scatter(3, 10), 3, 3),
                PlanContent.Slot("Crate", PlanContent.Scatter(5, 30), 3, 3, spacing: 2),
                PlanContent.Slot("Car", PlanContent.Scatter(5, 30), 2, 2));
        }

        private static void EveryShedHasItsDumpster(ClusterPlan plan)
        {
            for (int i = 0; i < plan.Pieces.Count; i++)
            {
                if (plan.Pieces[i].Structure.Id == "Shed")
                    Assert.Contains(plan.Pieces, piece => piece.Parent == i && piece.Structure.Id == "Dumpster");
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void OverManySeedsEveryRuleIsKept(bool ridged)
        {
            if (ridged)
                Terrain = new RidgeTerrain(new FlatTerrain(), Vector3D.Zero, 32, 3, 3.7);
            ThemeDef theme = Mixed();

            var kinds = new Dictionary<PieceKind, int>();
            int dropped = 0;
            for (int seed = 1; seed <= 200; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                EveryShedHasItsDumpster(plan);
                dropped += plan.Dropped.Count;
                foreach (PlannedPiece piece in plan.Pieces)
                {
                    int count;
                    kinds.TryGetValue(piece.Kind, out count);
                    kinds[piece.Kind] = count + 1;
                }
            }

            string found = string.Join(", ", kinds.Select(kind => kind.Key + " " + kind.Value)) + ", dropped " + dropped;

            // Measured: 1800 pinned and 800 pinned to ground, which is every one rolled, and
            // 2397 scattered on level ground, 2239 with the furrows.
            Assert.True(kinds[PieceKind.Pinned] == 1800 && kinds[PieceKind.PinnedToGround] == 800 && kinds[PieceKind.Scatter] > 2100, found);
        }

        [Theory]
        [InlineData(2000)]
        [InlineData(9500)]
        public void OnAPlanetEveryRuleIsKept(double radius)
        {
            Terrain = new SphereTerrain(new Vector3D(100, -radius, 50), radius) { SampleStep = GroundSamples.StepFor(radius) };
            ThemeDef theme = Mixed(true);

            int pieces = 0;
            for (int seed = 1; seed <= 100; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                EveryShedHasItsDumpster(plan);
                pieces += plan.Pieces.Count;
            }

            // Measured: 2599 of the 2600 rolled.
            Assert.True(pieces > 2500, pieces + " pieces");
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(64)]
        public void HoweverAJobIsSteppedItGivesTheSamePlan(int budget)
        {
            ThemeDef theme = Mixed();

            for (int seed = 1; seed <= 20; seed++)
            {
                Func<FakeTerrain> ground = () => new RidgeTerrain(new FlatTerrain(), Vector3D.Zero, 32, 3, 3.7) { Asked = new List<Vector3D>() };
                FakeTerrain whole = ground(), parts = ground();
                RolledCluster rolled = ClusterRoll.Roll(Content.Registry, theme, PlanContent.EarthLike, seed);

                PlanJob atOnce = PlanRun.ToEnd(rolled, whole, Site);
                PlanJob stepped = PlanRun.ToEnd(rolled, parts, Site, budget);

                PlanRun.AssertSame(atOnce, stepped);
                Assert.Equal(whole.Asked, parts.Asked);
                Assert.Equal(atOnce.Samples, whole.Calls);
            }
        }

        // --- the offset's height, a spot without a sample, and dynamic pieces side by side ----------

        [Fact]
        public void OnTheGroundTheHeightOfTheOffsetIsNotUsed()
        {
            Hangar(Pin("Dumpster", new PinnedPlacement { Offset = new Vector3(14, 5, 3), OnGround = true }));

            ClusterPlan plan = Plan(Theme("Hangar"), 1);

            PlannedPiece hangar = plan.Pieces[0];
            Near(hangar.Spot + Headings.Turn(new Vector2D(14, 3), hangar.Heading), plan.Pieces[1].Spot);
            Assert.Equal(-0.5, plan.Pieces[1].Bottom, 9);
        }

        [Fact]
        public void ASpotThatTakesNoSampleCountsAsOneAgainstTheBudget()
        {
            // Five boxes pinned in the hangar: none of them asks the terrain anything.
            Hangar(Pin("Box", At(-4, 0, 0)), Pin("Box", At(-2, 0, 0)), Pin("Box", At(0, 0, 0)), Pin("Box", At(2, 0, 0)), Pin("Box", At(4, 0, 0)));
            ThemeDef theme = Theme("Hangar");

            // With a budget of 1 a step is one spot: the anchor's heading, the five boxes,
            // and the step that finds nothing left.
            Assert.Equal(7, Steps(theme, 1));

            // With 2 it is the anchor, whose samples are over the budget alone, then two
            // boxes, two more, and the last with the end.
            Assert.Equal(4, Steps(theme, 2));
        }

        private int Steps(ThemeDef theme, int budget)
        {
            var job = new PlanJob(ClusterRoll.Roll(Content.Registry, theme, PlanContent.EarthLike, 1), Terrain, Site);
            int steps = 0;
            while (job.State == PlanState.Running)
            {
                job.Step(budget);
                steps++;
            }

            Assert.Equal(6, job.Plan.Pieces.Count);
            return steps;
        }

        [Theory]
        [InlineData(0)]
        [InlineData(5)]
        public void LoosePiecesPinnedSideBySideOnTheGroundAreAllPlacedOnASlope(double slope)
        {
            // Two drums 2 m wide, flush beside each other 5 m from the hangar. On a slope
            // both lean the same way and don't touch, though seen from above one reaches
            // over the other.
            if (slope > 0)
                Terrain = new SlopeTerrain(slope, new Vector3D(1, 0, 0.4));
            Hangar(Pin("Drum", OnGround(16, 0)), Pin("Drum", OnGround(18, 0)), Pin("Drum", OnGround(16, 2)), Pin("Drum", OnGround(18, 2)));
            ThemeDef theme = Theme("Hangar");

            for (int seed = 1; seed <= 20; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                Assert.Equal(5, plan.Pieces.Count);
                Assert.Empty(plan.Dropped);
            }
        }
    }
}
