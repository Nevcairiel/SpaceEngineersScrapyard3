using System;
using System.Linq;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Tests;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Planning
{
    public class PlanJobRequiredTests
    {
        private const string NoTank = "the required slot T/Tank could not be placed: height variation ";

        private static readonly Vector3D Site = new Vector3D(0, 300, 0);

        private readonly PlanContent _content = new PlanContent();
        private FakeTerrain _terrain;
        private int _themes;

        public PlanJobRequiredTests()
        {
            // Level and clear for 15 m around the house, furrowed 3 m deep beyond. A tank
            // and a crate need level ground; the others stand on the furrows too.
            _terrain = new RidgeTerrain(new FlatTerrain(), Vector3D.Zero, 15, 3, 3.7);
            _content.Structure("House");
            _content.Structure("Tank", PlanBuilder.Box(4, 2, 4).Static().Limits(90, 0.5f));
            _content.Structure("Crate", PlanBuilder.Box(4, 2, 4).Static().Limits(90, 0.5f));
            _content.Structure("Car", PlanBuilder.Box(4, 2, 6).Limits(90, 10));
        }

        // A tank 40 m away: never on the level ground, whatever it is scattered from here.
        private static SlotDef FarTank(bool required = true)
        {
            return PlanContent.Slot("Tank", PlanContent.Scatter(40, 50), required: required);
        }

        private void Shed(params SlotDef[] slots)
        {
            _content.Structure("Shed", PlanBuilder.Box(6, 3, 6).Static().Limits(90, 10), slots);
        }

        private ThemeDef Theme(string anchor, params SlotDef[] slots)
        {
            return _content.Theme("Theme" + _themes++, PlanContent.Slot(anchor), slots);
        }

        private RolledCluster Roll(ThemeDef theme, int seed)
        {
            return ClusterRoll.Roll(_content.Registry, theme, PlanContent.EarthLike, seed);
        }

        private PlanJob Run(ThemeDef theme, int seed)
        {
            return PlanRun.ToEnd(Roll(theme, seed), _terrain, Site);
        }

        private ClusterPlan Plan(ThemeDef theme, int seed)
        {
            PlanJob job = Run(theme, seed);
            Assert.Equal(PlanState.Planned, job.State);
            Assert.Null(PlanChecker.Check(job.Plan, _terrain, 0.001));
            return job.Plan;
        }

        // --- a piece whose required slot finds no place -------------------------------------------

        [Fact]
        public void AnOptionalPieceWhoseRequiredSlotFitsNowhereIsDropped()
        {
            Shed(FarTank());
            ThemeDef theme = Theme("House", PlanContent.Slot("Shed", PlanContent.Scatter(2, 4)));

            for (int seed = 1; seed <= 10; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);

                Assert.Equal("House", Assert.Single(plan.Pieces).Structure.Id);
                DroppedPiece dropped = Assert.Single(plan.Dropped);
                Assert.Equal("Shed", dropped.Structure.Id);
                Assert.Equal(0, dropped.Parent);
                Assert.StartsWith(NoTank, dropped.Reason);
            }
        }

        [Fact]
        public void WithoutTheRequirementThePieceStays()
        {
            Shed(FarTank(false));
            ThemeDef theme = Theme("House", PlanContent.Slot("Shed", PlanContent.Scatter(2, 4)));

            ClusterPlan plan = Plan(theme, 1);

            Assert.Equal(2, plan.Pieces.Count);
            Assert.Equal("Tank", Assert.Single(plan.Dropped).Structure.Id);
        }

        [Fact]
        public void EveryTryOfThePieceTriesTheSlotAgain()
        {
            Shed(FarTank());
            ThemeDef alone = Theme("House");
            ThemeDef theme = Theme("House", PlanContent.Slot("Shed", PlanContent.Scatter(2, 4)));

            for (int seed = 1; seed <= 10; seed++)
            {
                int before = _terrain.Calls;
                Run(alone, seed);
                int house = _terrain.Calls - before;
                PlanJob job = Run(theme, seed);

                // Eight spots of the shed with its ten samples, and at each eight of the tank.
                Assert.Equal(house + 8 * 10 + 8 * 8 * 10, job.Samples);
            }
        }

        [Fact]
        public void TheSlotsAfterTheOneThatFailedAreLeft()
        {
            Shed(FarTank(), PlanContent.Slot("Crate", PlanContent.Scatter(40, 50), 2, 2, required: true));
            ThemeDef alone = Theme("House");
            ThemeDef theme = Theme("House", PlanContent.Slot("Shed", PlanContent.Scatter(2, 4)));

            for (int seed = 1; seed <= 10; seed++)
            {
                int before = _terrain.Calls;
                Run(alone, seed);
                int house = _terrain.Calls - before;
                PlanJob job = Run(theme, seed);

                // No spot for the crates: the cost and the reason are the tank's alone.
                Assert.Equal(house + 8 * 10 + 8 * 8 * 10, job.Samples);
                Assert.StartsWith(NoTank, Assert.Single(job.Plan.Dropped).Reason);
            }
        }

        [Fact]
        public void ARequiredPieceInsideAnOptionalOneTakesItAlong()
        {
            Shed(FarTank());
            _content.Structure("Yard", PlanBuilder.Box(8, 1, 8).Static().Limits(90, 10), PlanContent.Slot("Shed", PlanContent.Scatter(1, 2), required: true));
            ThemeDef theme = Theme("House", PlanContent.Slot("Yard", PlanContent.Scatter(2, 4)), PlanContent.Slot("Car", PlanContent.Scatter(0, 3)));

            for (int seed = 1; seed <= 5; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);

                Assert.Equal(new[] { "House", "Car" }, plan.Pieces.Select(piece => piece.Structure.Id));
                DroppedPiece dropped = Assert.Single(plan.Dropped);
                Assert.Equal("Yard", dropped.Structure.Id);

                // The reason is the one of the yard's last spot: there the shed's last spot
                // may have been a crowded one, so the tank is named for seed 1 only.
                Assert.StartsWith("the required slot T/Shed could not be placed: " + (seed == 1 ? NoTank : ""), dropped.Reason);
            }
        }

        [Fact]
        public void InsideARequiredPieceOfTheThemeItRejectsTheSite()
        {
            Shed(FarTank());
            ThemeDef theme = Theme("House", PlanContent.Slot("Shed", PlanContent.Scatter(2, 4), required: true));

            PlanJob job = Run(theme, 1);

            Assert.Equal(PlanState.Rejected, job.State);
            Assert.Null(job.Plan);
            Assert.StartsWith("the required slot T/Shed could not be placed: " + NoTank, job.Rejection);
        }

        [Fact]
        public void AsTheAnchorsOwnSlotItRejectsTheSite()
        {
            _content.Structure("Hall", null, FarTank());
            ThemeDef theme = Theme("Hall");

            PlanJob job = Run(theme, 1);

            Assert.Equal(PlanState.Rejected, job.State);
            Assert.StartsWith(NoTank, job.Rejection);
        }

        [Fact]
        public void WhatWasPlacedUnderThePieceBeforeIsTakenBackWithIt()
        {
            Shed(PlanContent.Slot("Crate", PlanContent.Scatter(1, 2), 2, 2), PlanContent.Slot("Tank", PlanContent.Scatter(40, 50), required: true));
            ThemeDef theme = Theme("House", PlanContent.Slot("Shed", PlanContent.Scatter(2, 4)));

            for (int seed = 1; seed <= 10; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);

                Assert.Single(plan.Pieces);
                Assert.Equal("Shed", Assert.Single(plan.Dropped).Structure.Id);
            }
        }

        [Fact]
        public void TheCratesWouldHaveBeenPlaced()
        {
            Shed(PlanContent.Slot("Crate", PlanContent.Scatter(1, 2), 2, 2), FarTank(false));
            ThemeDef theme = Theme("House", PlanContent.Slot("Shed", PlanContent.Scatter(2, 4)));

            int crates = 0;
            for (int seed = 1; seed <= 10; seed++)
                crates += PlanRun.Of(Plan(theme, seed), "Crate").Count;

            Assert.True(crates >= 10, crates + " crates");
        }

        [Fact]
        public void WhatAFailedSpotDrewStaysDrawn()
        {
            Shed(FarTank());
            ThemeDef with = Theme("House", PlanContent.Slot("Shed", PlanContent.Scatter(2, 4)), PlanContent.Slot("Car", PlanContent.Scatter(0, 3)));
            ThemeDef without = Theme("House", PlanContent.Slot("Car", PlanContent.Scatter(0, 3)));

            for (int seed = 1; seed <= 5; seed++)
            {
                RolledCluster a = Roll(with, seed), b = Roll(without, seed);
                Assert.Equal(a.PlanSeed, b.PlanSeed);

                PlannedPiece car = Assert.Single(PlanRun.Of(Plan(with, seed), "Car"));
                PlannedPiece other = Assert.Single(PlanRun.Of(Plan(without, seed), "Car"));
                Assert.NotEqual(other.Spot, car.Spot);
            }
        }

        // --- a required slot that fits at some spots only -----------------------------------------

        // The clear ground lies to one side of the house: a shed on the other side stands
        // on furrows, where the crate it needs finds no place.
        private ThemeDef OneSided(bool required)
        {
            _terrain = new RidgeTerrain(new FlatTerrain(), new Vector3D(14, 0, 0), 21, 3, 3.7);
            Shed(PlanContent.Slot("Crate", PlanContent.Scatter(1, 2), required: required));
            return Theme("House",
                PlanContent.Slot("Shed", PlanContent.Scatter(2, 4), 2, 2),
                PlanContent.Slot("Car", PlanContent.Scatter(0, 3), 2, 2));
        }

        [Fact]
        public void APieceGoesOnToItsNextSpotUntilItsRequiredSlotFits()
        {
            ThemeDef theme = OneSided(true);

            // Measured: all 100 sheds stand with their crate, and 97 of the 100 cars.
            int sheds = 0, cars = 0;
            for (int seed = 1; seed <= 50; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                for (int i = 0; i < plan.Pieces.Count; i++)
                {
                    PlannedPiece piece = plan.Pieces[i];
                    string parent = piece.Parent < 0 ? null : plan.Pieces[piece.Parent].Structure.Id;
                    switch (piece.Structure.Id)
                    {
                        case "Shed":
                            sheds++;
                            Assert.Equal("House", parent);
                            Assert.Equal("Crate", plan.Pieces[i + 1].Structure.Id);
                            Assert.Equal(i, plan.Pieces[i + 1].Parent);
                            break;
                        case "Crate":
                            Assert.Equal("Shed", parent);
                            break;
                        case "Car":
                            Assert.Equal("House", parent);
                            break;
                    }
                }

                Assert.All(plan.Dropped, dropped => Assert.NotEqual("Crate", dropped.Structure.Id));
                cars += PlanRun.Of(plan, "Car").Count;
            }

            Assert.True(sheds >= 95 && cars >= 90, sheds + " sheds, " + cars + " cars");
        }

        [Fact]
        public void WithoutTheRequirementManyShedsStandWithoutTheirCrate()
        {
            ThemeDef theme = OneSided(false);

            // Measured: 36 of the 100. With the requirement each of them is a spot taken back.
            int without = 0;
            for (int seed = 1; seed <= 50; seed++)
                without += Plan(theme, seed).Dropped.Count(dropped => dropped.Structure.Id == "Crate");

            Assert.True(without >= 30, without + " sheds without a crate");
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(64)]
        public void HoweverAJobIsSteppedItGivesTheSamePlan(int budget)
        {
            ThemeDef theme = OneSided(true);

            for (int seed = 1; seed <= 20; seed++)
            {
                PlanJob atOnce = Run(theme, seed);
                PlanJob stepped = PlanRun.ToEnd(Roll(theme, seed), _terrain, Site, budget);
                PlanRun.AssertSame(atOnce, stepped);
            }
        }
    }
}
