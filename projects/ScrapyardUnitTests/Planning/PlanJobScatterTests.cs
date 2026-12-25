using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Scrapyard.Engine;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Tests;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Planning
{
    public class PlanJobScatterTests : PlanJobTestBase
    {


        public PlanJobScatterTests()
        {
            Content.Structure("House");
            Content.Structure("Crate", PlanBuilder.Box(4, 2, 4).Static().Limits(90, 0.5f));
            Content.Structure("Car", PlanBuilder.Box(4, 2, 6).Limits(25, 3));
        }

        private static double Gap(PlannedPiece a, PlannedPiece b)
        {
            return MapRect.Gap(a.Footprint, b.Footprint);
        }

        // A point of the map as the anchor sees it: x along its right, y to its back.
        private static Vector2D SeenFrom(PlannedPiece anchor, Vector2D point)
        {
            return Headings.Turn(point - anchor.Footprint.Centre, -anchor.Heading);
        }

        // --- where a scattered piece goes ----------------------------------------------------

        [Fact]
        public void AScatteredPieceIsPlacedAtItsDistance()
        {
            ThemeDef theme = Theme("House", PlanContent.Slot("Crate", PlanContent.Scatter(5, 10)));

            var gaps = new List<double>();
            for (int seed = 1; seed <= 200; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);

                Assert.Equal(2, plan.Pieces.Count);
                Assert.Empty(plan.Dropped);
                PlannedPiece crate = plan.Pieces[1];
                Assert.Equal(PieceKind.Scatter, crate.Kind);
                Assert.Equal(0, crate.Parent);
                Assert.Equal(-0.5, crate.Bottom, 9);
                gaps.Add(Gap(crate, plan.Pieces[0]));
            }

            Assert.InRange(gaps.Min(), 5, 5.3);
            Assert.InRange(gaps.Max(), 9.7, 10.02);
            Assert.InRange(gaps.Average(), 7.2, 7.8);
        }

        [Fact]
        public void WithAYawThePieceIsTurnedFromItsParentsHeading()
        {
            ThemeDef theme = Theme("House", PlanContent.Slot("Crate", new ScatterPlacement { Distance = new FloatRange(5, 10), Yaw = 90 }));

            for (int seed = 1; seed <= 20; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                Assert.Equal(plan.Pieces[0].Heading + Math.PI / 2, plan.Pieces[1].Heading, 12);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void EveryTryUsesTheYawDrawn(bool faceParent)
        {
            // Beyond 16 m the ground is furrowed and refuses the car, so that many need more
            // than one try, and with it more samples than on flat ground.
            var furrowed = new RidgeTerrain(new FlatTerrain(), Vector3D.Zero, 16, 8, 6);
            ThemeDef theme = Theme("House", PlanContent.Slot("Car", new ScatterPlacement
            {
                Distance = new FloatRange(5, 25), FaceParent = faceParent, Yaw = 0, Yaws = new List<float> { 0, 90, 200 },
            }));

            var seen = new HashSet<float>();
            int later = 0;
            for (int seed = 1; seed <= 200; seed++)
            {
                RolledCluster rolled = Roll(theme, seed);
                PlanJob job = PlanRun.ToEnd(rolled, furrowed, Site);
                if (job.Plan.Pieces.Count < 2)
                    continue;

                Assert.Null(PlanChecker.Check(job.Plan, furrowed, 0.001));
                PlannedPiece house = job.Plan.Pieces[0], car = job.Plan.Pieces[1];
                Assert.Equal(rolled.Slots[0].Pieces[0].Yaw, car.Yaw);
                double from = faceParent ? Headings.Of(house.Spot - car.Spot) : house.Heading;
                Assert.Equal(0, Math.Sin((from + car.Yaw.Value * Math.PI / 180 - car.Heading) / 2), 6);
                seen.Add(car.Yaw.Value);
                if (job.Samples > PlanRun.ToEnd(rolled, new FlatTerrain(), Site).Samples)
                    later++;
            }

            Assert.Equal(new[] { 0f, 90, 200 }, seen.OrderBy(y => y));
            Assert.True(later > 20, later + " after the first try");
        }

        [Fact]
        public void APieceThatFacesItsParentLooksAtItFromItsOwnPivot()
        {
            // The crate's pivot is off its middle; the house is square, with its pivot in the middle.
            Content.Structure("Lopsided", PlanBuilder.Box(4, 2, 6).Static().PivotAt(1.5f, -2));
            ThemeDef theme = Theme("House", PlanContent.Slot("Lopsided", new ScatterPlacement { Distance = new FloatRange(5, 10), FaceParent = true }));

            for (int seed = 1; seed <= 50; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                PlannedPiece piece = plan.Pieces[1];

                Vector2D toHouse = Vector2D.Normalize(plan.Pieces[0].Spot - piece.Spot);
                Assert.True(Vector2D.Distance(toHouse, Headings.Direction(piece.Heading)) < 1e-9);
            }
        }

        [Fact]
        public void AroundASquareParentPiecesLieEvenlyAllRound()
        {
            ThemeDef theme = Theme("House", PlanContent.Slot("Crate", PlanContent.Scatter(5, 10)));

            var sectors = new int[8];
            for (int seed = 1; seed <= 2000; seed++)
            {
                ClusterPlan plan = PlanRun.ToEnd(ClusterRoll.Roll(Content.Registry, theme, PlanContent.EarthLike, seed), Terrain, Site).Plan;
                sectors[(int)(Headings.Of(plan.Pieces[1].Spot) / (Math.PI / 4)) % 8]++;
            }

            Assert.All(sectors, count => Assert.InRange(count, 180, 320));
        }

        [Fact]
        public void AlongALongParentPiecesLieEvenly()
        {
            // 60 × 10 m: the ray to a piece starts anywhere on the 50 m of its middle line.
            Content.Structure("Bridge", PlanBuilder.Box(60, 4, 10).Static());
            ThemeDef theme = Theme("Bridge", PlanContent.Slot("Crate", PlanContent.Scatter(5, 10)));

            var sixths = new int[6];
            int beside = 0;
            for (int seed = 1; seed <= 2000; seed++)
            {
                ClusterPlan plan = PlanRun.ToEnd(ClusterRoll.Roll(Content.Registry, theme, PlanContent.EarthLike, seed), Terrain, Site).Plan;
                double along = SeenFrom(plan.Pieces[0], plan.Pieces[1].Spot).X;
                if (Math.Abs(along) < 30)
                {
                    sixths[(int)((along + 30) / 10)]++;
                    beside++;
                }
            }

            Assert.True(beside > 1200, beside + " beside: " + string.Join(" ", sixths));
            Assert.All(sixths, count => Assert.InRange(count * 100.0 / beside, 12, 22));
        }

        [Fact]
        public void APieceFacingItsParentWithAYawIsTurnedFromThere()
        {
            // A quarter to the right of looking at the post: every crate has the post on its left.
            Content.Structure("Post", PlanBuilder.Box(1, 3, 1).Static());
            ThemeDef theme = Theme("Post", PlanContent.Slot("Crate", new ScatterPlacement { Distance = new FloatRange(5, 10), FaceParent = true, Yaw = 90 }));

            for (int seed = 1; seed <= 50; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                PlannedPiece crate = plan.Pieces[1];
                Vector2D toPost = Vector2D.Normalize(plan.Pieces[0].Spot - crate.Spot);
                Vector2D left = Headings.Direction(crate.Heading - Math.PI / 2);
                Assert.True(Vector2D.Dot(left, toPost) > 0.99, "seed " + seed);
            }
        }

        [Fact]
        public void APieceFacingALongParentLooksAtItsMiddleLine()
        {
            Content.Structure("Bridge", PlanBuilder.Box(60, 4, 10).Static());
            ThemeDef theme = Theme("Bridge", PlanContent.Slot("Crate", new ScatterPlacement { Distance = new FloatRange(5, 10), FaceParent = true }));

            var met = new List<double>();
            for (int seed = 1; seed <= 200; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                PlannedPiece bridge = plan.Pieces[0], crate = plan.Pieces[1];

                // Where its line of sight crosses the bridge's long axis.
                Vector2D from = SeenFrom(bridge, crate.Spot);
                Vector2D looking = Headings.Turn(Headings.Direction(crate.Heading), -bridge.Heading);
                double steps = -from.Y / looking.Y;
                Assert.True(steps > 0);
                met.Add(from.X + steps * looking.X);
            }

            Assert.All(met, x => Assert.InRange(x, -25.000001, 25.000001));
            Assert.True(met.Min() < -20 && met.Max() > 20);
        }

        [Fact]
        public void WithADistanceOfZeroThePieceTouchesItsParent()
        {
            ThemeDef theme = Theme("House", PlanContent.Slot("Crate", PlanContent.Scatter(0, 0)));

            for (int seed = 1; seed <= 50; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                Assert.InRange(Gap(plan.Pieces[1], plan.Pieces[0]), 0, RadiusBound.ScatterSlack);
            }
        }

        [Fact]
        public async Task ADistanceTooFarForTheSearchsStepStillEndsThePlan()
        {
            // At 10^15 m two doubles lie 0.125 m apart: the search for the spot can't narrow
            // to its end, and must stop where the middle is one of its ends. On a thread of
            // its own, so that a search that never ends fails the test, not the whole run.
            ThemeDef theme = Theme("House", PlanContent.Slot("Crate", PlanContent.Scatter(1e15, 1e15)));

            Task<PlanJob> run = Task.Run(() => Run(theme, 1));

            Assert.Same(run, await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(10))));
            PlanJob job = await run;
            Assert.Equal(PlanState.Planned, job.State);
            // The search stops a step short of the gap, and the crate is dropped for that.
            Assert.Single(job.Plan.Pieces);
            Assert.Equal("no spot 1000000000000000 m from its parent on the way drawn", Assert.Single(job.Plan.Dropped).Reason);
        }

        [Fact]
        public void APieceWithoutAStaticGridIsScatteredToo()
        {
            Terrain = new SlopeTerrain(15, new Vector3D(1, 0, 3));
            ThemeDef theme = Theme("House", PlanContent.Slot("Car", PlanContent.Scatter(0, 6), 4, 4));

            int cars = 0;
            for (int seed = 1; seed <= 100; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                cars += plan.Pieces.Count - 1;
                foreach (PlannedPiece car in plan.Pieces.Skip(1))
                    Assert.Equal(15, Math.Acos(Vector3D.Dot(car.World.Up, Vector3D.Up)) * 180 / Math.PI, 6);
            }

            Assert.True(cars > 300);
        }

        // --- spacing ----------------------------------------------------------------------------

        [Theory]
        [InlineData(4f, 4.0)]
        [InlineData(5.3f, 5.3)]
        [InlineData(0.1f, 0.1)]
        [InlineData(0.3f, 0.3)]
        [InlineData(7.7f, 7.7)]
        [InlineData(5.3005f, 5.3)]
        public void ADistanceThatEqualsTheSpacingCanBeKept(float spacing, double distance)
        {
            // A spacing is kept as a single-precision number: 5.3 is a little over the distance's 5.3.
            ThemeDef theme = Theme("House", PlanContent.Slot("Crate", PlanContent.Scatter(distance, distance), spacing: spacing));

            for (int seed = 1; seed <= 20; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                Assert.Empty(plan.Dropped);
                Assert.InRange(Gap(plan.Pieces[1], plan.Pieces[0]), distance, distance + RadiusBound.ScatterSlack);
            }
        }

        [Fact]
        public void ASpacingOverTheDistanceByMoreThanTheToleranceCantBeKept()
        {
            ThemeDef theme = Theme("House", PlanContent.Slot("Crate", PlanContent.Scatter(5.3, 5.3), spacing: 5.302f));

            Assert.Single(Run(theme, 1).Plan.Dropped);
        }

        [Fact]
        public void TheLargerSpacingOfTwoPiecesIsKeptWhicheverWasPlacedFirst()
        {
            // Crates that want 4 m, then barrels that want none, in a ring so narrow they meet.
            Content.Structure("Barrel", PlanBuilder.Box(2, 2, 2).Static());
            ThemeDef cratesFirst = Theme("House",
                PlanContent.Slot("Crate", PlanContent.Scatter(4, 6), 3, 3, spacing: 4), PlanContent.Slot("Barrel", PlanContent.Scatter(2, 6), 8, 8));
            ThemeDef barrelsFirst = Theme("House",
                PlanContent.Slot("Barrel", PlanContent.Scatter(2, 6), 8, 8), PlanContent.Slot("Crate", PlanContent.Scatter(4, 6), 3, 3, spacing: 4));

            foreach (ThemeDef theme in new[] { cratesFirst, barrelsFirst })
            {
                int both = 0, dropped = 0;
                double nearestBarrels = double.MaxValue, nearestToCrate = double.MaxValue;
                for (int seed = 1; seed <= 200; seed++)
                {
                    ClusterPlan plan = Plan(theme, seed);
                    List<PlannedPiece> crates = PlanRun.Of(plan, "Crate"), barrels = PlanRun.Of(plan, "Barrel");
                    if (crates.Count > 0 && barrels.Count > 0)
                        both++;
                    dropped += plan.Dropped.Count;

                    foreach (PlannedPiece barrel in barrels)
                    {
                        foreach (PlannedPiece crate in crates)
                            nearestToCrate = Math.Min(nearestToCrate, Gap(barrel, crate));
                        foreach (PlannedPiece other in barrels)
                        {
                            if (other != barrel)
                                nearestBarrels = Math.Min(nearestBarrels, Gap(barrel, other));
                        }
                    }
                }

                Assert.True(both > 170 && dropped > 50, both + " with both, " + dropped + " dropped, nearest " + nearestToCrate + " and " + nearestBarrels);
                Assert.InRange(nearestToCrate, 4 - MapRect.Tolerance, 4.3);
                Assert.True(nearestBarrels < 0.5);
            }
        }

        [Fact]
        public void TheParentsSpacingNarrowsTheDistanceAPieceIsRolledAt()
        {
            ThemeDef theme = Content.Theme("Wide", PlanContent.Slot("House", spacing: 6), PlanContent.Slot("Crate", PlanContent.Scatter(2, 10)));

            var gaps = new List<double>();
            for (int seed = 1; seed <= 200; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                Assert.Equal(2, plan.Pieces.Count);
                gaps.Add(Gap(plan.Pieces[1], plan.Pieces[0]));
            }

            // All of 6 to 10 m is used, and nothing nearer.
            Assert.InRange(gaps.Min(), 6, 6.3);
            Assert.InRange(gaps.Max(), 9.7, 10.02);
            Assert.InRange(gaps.Average(), 7.7, 8.3);
        }

        [Fact]
        public void APieceThatCanNeverKeepTheSpacingToItsParentIsDroppedWithoutATry()
        {
            ThemeDef alone = Content.Theme("WideAlone", PlanContent.Slot("House", spacing: 6));
            ThemeDef theme = Content.Theme("TooNear", PlanContent.Slot("House", spacing: 6), PlanContent.Slot("Crate", PlanContent.Scatter(2, 5), 2, 2));

            PlanJob job = Run(theme, 1);

            Assert.Equal(PlanState.Planned, job.State);
            Assert.Single(job.Plan.Pieces);
            Assert.Equal(2, job.Plan.Dropped.Count);
            Assert.All(job.Plan.Dropped, dropped =>
            {
                Assert.Equal("the spacing of 6 m to its parent is over its largest Distance of 5 m", dropped.Reason);
                Assert.Equal(0, dropped.Parent);
                Assert.Equal("Crate", dropped.Structure.Id);
            });
            Assert.Equal(Run(alone, 1).Samples, job.Samples);
        }

        [Fact]
        public void APieceKeepsItsSpacingFromItsParentsParentToo()
        {
            // Sheds right at the house, each with crates that want 5 m from everything.
            Content.Structure("Shed", PlanBuilder.Box(6, 3, 6).Static(), PlanContent.Slot("Crate", PlanContent.Scatter(5, 6), 2, 2, spacing: 5));
            ThemeDef theme = Theme("House", PlanContent.Slot("Shed", PlanContent.Scatter(1, 2), 2, 2));

            int crates = 0;
            double nearest = double.MaxValue;
            for (int seed = 1; seed <= 100; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                foreach (PlannedPiece crate in PlanRun.Of(plan, "Crate"))
                {
                    crates++;
                    Assert.Equal("Shed", plan.Pieces[crate.Parent].Structure.Id);
                    nearest = Math.Min(nearest, Gap(crate, plan.Pieces[0]));
                }
            }

            Assert.True(crates > 200);
            Assert.InRange(nearest, 5 - MapRect.Tolerance, 5.5);
        }

        // --- ground that takes no piece -------------------------------------------------------------

        // Level and clear around the house, furrowed 3 m deep beyond.
        private void Furrows(double clearRadius)
        {
            Terrain = new RidgeTerrain(new FlatTerrain(), Vector3D.Zero, clearRadius, 3, 3.7);
        }

        [Fact]
        public void AnOptionalPieceThatFindsNoGroundIsDroppedAfterItsTries()
        {
            Furrows(8);
            ThemeDef alone = Theme("House");
            ThemeDef theme = Theme("House", PlanContent.Slot("Crate", PlanContent.Scatter(5, 10)));

            PlanJob job = Run(theme, 1);
            int calls = Terrain.Calls;
            Run(alone, 1);
            int callsAlone = Terrain.Calls - calls;

            Assert.Equal(PlanState.Planned, job.State);
            Assert.Null(PlanChecker.Check(job.Plan, Terrain, 0.001));
            Assert.Single(job.Plan.Pieces);
            DroppedPiece dropped = Assert.Single(job.Plan.Dropped);
            Assert.Equal("Crate", dropped.Structure.Id);
            Assert.StartsWith("height variation ", dropped.Reason);
            Assert.EndsWith(" m over MaxHeightVariation 0.5 m", dropped.Reason);

            // Eight spots, each with a crate's nine samples and the one under its pivot.
            Assert.Equal(job.Samples, calls);
            Assert.Equal(callsAlone + 8 * 10, calls);
        }

        [Fact]
        public void ARequiredSlotThatFindsNoGroundRejectsTheSite()
        {
            Furrows(8);
            ThemeDef theme = Theme("House", PlanContent.Slot("Crate", PlanContent.Scatter(5, 10), required: true));

            PlanJob job = Run(theme, 1);

            Assert.Equal(PlanState.Rejected, job.State);
            Assert.Null(job.Plan);
            Assert.StartsWith("the required slot T/Crate could not be placed: height variation ", job.Rejection);
        }

        [Fact]
        public void ARequiredSlotNeedsOnlyOneOfItsPieces()
        {
            // The clear ground has room for a crate here and there, not for three.
            Furrows(11.5);
            ThemeDef theme = Theme("House", PlanContent.Slot("Crate", PlanContent.Scatter(1, 2), 3, 3, required: true), PlanContent.Slot("Car", PlanContent.Scatter(0, 3)));

            int withDrops = 0;
            for (int seed = 1; seed <= 100; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                int crates = PlanRun.Of(plan, "Crate").Count;
                Assert.InRange(crates, 1, 3);
                Assert.Equal(3 - crates, plan.Dropped.Count(dropped => dropped.Structure.Id == "Crate"));
                if (crates < 3)
                    withDrops++;
            }

            // Every site is taken, though at a quarter of them a crate found no place.
            Assert.InRange(withDrops, 20, 40);
        }

        // --- a planet ---------------------------------------------------------------------------

        [Theory]
        [InlineData(2000)]
        [InlineData(9500)]
        public void OnAPlanetEveryRuleIsKept(double radius)
        {
            // The sample grid a planet of this size gets, and pivots off the middle of their boxes.
            Terrain = new SphereTerrain(new Vector3D(100, -radius, 50), radius) { SampleStep = GroundSamples.StepFor(radius) };
            Content.Structure("Shed", PlanBuilder.Box(6, 3, 6).Static().PivotAt(1, -2).Limits(25, 3), PlanContent.Slot("Crate", PlanContent.Scatter(1, 3), 2, 2));
            Content.Structure("Bridge", PlanBuilder.Box(60, 4, 10).Static().PivotAt(-7, 3).Limits(25, 3));
            Content.Structure("Truck", PlanBuilder.Box(5, 3, 10).PivotAt(1.5f, 2).Limits(25, 3));
            ThemeDef theme = Theme("Bridge",
                PlanContent.Slot("Shed", PlanContent.Scatter(3, 8), 2, 2),
                PlanContent.Slot("Crate", PlanContent.Scatter(10, 40), 4, 4, spacing: 2),
                PlanContent.Slot("Car", PlanContent.Scatter(5, 60), 3, 3),
                PlanContent.Slot("Truck", PlanContent.Scatter(5, 60), 2, 2));

            int pieces = 0;
            for (int seed = 1; seed <= 100; seed++)
                pieces += Plan(theme, seed).Pieces.Count;

            Assert.True(pieces > 1000);
        }

        // --- around a piece that lies on a slope ------------------------------------------------

        [Fact]
        public void AroundAPieceLyingOnASlopeTheDistanceCountsFromWhereItLies()
        {
            // A mast 20 m high leans 3.5 m downhill. The pegs stand 1 m from the ground it
            // covers as it lies, also on the downhill side, where 1 m from its foot would be
            // under it.
            Terrain = new SlopeTerrain(10, new Vector3D(1, 0, 0.4));
            Content.Structure("Mast", PlanBuilder.Box(2, 20, 2).Limits(25, 3));
            Content.Structure("Peg", PlanBuilder.Box(1, 1, 1).Static());
            ThemeDef theme = Theme("Mast", PlanContent.Slot("Peg", PlanContent.Scatter(1, 1), 4, 4));

            int downhill = 0;
            for (int seed = 1; seed <= 50; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                PlannedPiece mast = plan.Pieces[0];
                Vector2D lean = mast.Footprint.Centre - mast.Spot;
                Assert.InRange(lean.Length(), 1.5, 2);
                foreach (PlannedPiece peg in PlanRun.Of(plan, "Peg"))
                {
                    Assert.InRange(Gap(peg, mast), 1 - MapRect.Tolerance, 1 + RadiusBound.ScatterSlack + MapRect.Tolerance);
                    if (Vector2D.Dot(peg.Spot - mast.Spot, lean / lean.Length()) > 4.5)
                        downhill++;
                }
            }

            // Measured: 49 of the 200 pegs rolled.
            Assert.InRange(downhill, 25, 60);
        }

        // --- a required slot whose pool gives nothing ---------------------------------------------

        [Fact]
        public void ARequiredSlotWhosePoolGivesNothingIsNoFailure()
        {
            // That is the content's own choice: nothing was to be placed.
            Content.Pool("Rarely", 1e9f, PlanContent.Entry("Crate"));
            ThemeDef theme = Theme("House", PlanContent.Slot("Rarely", PlanContent.Scatter(5, 10), required: true));

            for (int seed = 1; seed <= 20; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                Assert.Single(plan.Pieces);
                Assert.Empty(plan.Dropped);
            }
        }
    }
}
