using System;
using Scrapyard.Engine;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Planning
{
    public class RadiusBoundTests
    {
        // A static 10 × 10 m anchor reaches 7.07 m from its pivot, a static 4 × 6 m piece 3.61 m.
        private static readonly double Anchor = Math.Sqrt(50);
        private static readonly double Small = Math.Sqrt(13);

        // A scattered piece may lie this much over its gap.
        private const double Slack = RadiusBound.ScatterSlack;

        private readonly StructureDef _anchor = PlanBuilder.Box(10, 4, 10).Static().Build();
        private readonly StructureDef _small = PlanBuilder.Box(4, 2, 6).Static().Build();

        private static RolledPiece Piece(StructureDef structure, params RolledSlot[] slots)
        {
            var piece = new RolledPiece { Structure = structure };
            piece.Slots.AddRange(slots);
            return piece;
        }

        private static RolledSlot Slot(Placement placement, params RolledPiece[] pieces)
        {
            var slot = new RolledSlot { Slot = new SlotDef { Placement = placement } };
            slot.Pieces.AddRange(pieces);
            return slot;
        }

        private double Bound(RolledPiece anchor, params RolledSlot[] slots)
        {
            var rolled = new RolledCluster { Anchor = Slot(null, anchor) };
            rolled.Slots.AddRange(slots);
            return RadiusBound.Of(rolled);
        }

        [Fact]
        public void AnAnchorAloneReachesAsFarAsItsFootprint()
        {
            Assert.Equal(Anchor, Bound(Piece(_anchor)), 9);
        }

        [Fact]
        public void APivotOffCentreReachesFurther()
        {
            // The box from x = -8 to 2 and z = -5 to 5.
            StructureDef anchor = PlanBuilder.Box(10, 4, 10).Static().PivotAt(3, 0).Build();

            Assert.Equal(Math.Sqrt(64 + 25), Bound(Piece(anchor)), 9);
        }

        [Fact]
        public void AScatteredPieceLiesItsDistanceBeyondBothFootprints()
        {
            double bound = Bound(Piece(_anchor), Slot(PlanContent.Scatter(15, 30), Piece(_small)));

            // The pivot is the anchor's reach, the gap and its own reach away, and it reaches on from there.
            Assert.Equal(Anchor + 30 + Slack + 2 * Small, bound, 9);
        }

        [Fact]
        public void TheFarthestOfASlotsPiecesCounts()
        {
            StructureDef large = PlanBuilder.Box(8, 2, 6).Static().Build();

            double bound = Bound(Piece(_anchor), Slot(PlanContent.Scatter(15, 30), Piece(_small), Piece(large), Piece(_small)));

            Assert.Equal(Anchor + 30 + Slack + 2 * 5, bound, 9);
        }

        [Fact]
        public void APieceOfTheAnchorsOwnSlotCountsLikeOneOfTheThemes()
        {
            double own = Bound(Piece(_anchor, Slot(PlanContent.Scatter(15, 30), Piece(_small))));

            Assert.Equal(Anchor + 30 + Slack + 2 * Small, own, 9);
        }

        [Fact]
        public void APieceRolledWithAnOffsetOnTheGroundLiesThatFarOnTheMap()
        {
            // 12 m right and 9 m ahead are 15 m; the 5 m up don't count on the ground.
            double bound = Bound(Piece(_anchor), Slot(PlanContent.Pinned(12, 5, -9, true), Piece(_small)));

            Assert.Equal(15 + Small, bound, 9);
        }

        [Fact]
        public void AnOffsetWithinTheAnchorsReachDoesNotAddToIt()
        {
            double bound = Bound(Piece(_anchor), Slot(PlanContent.Pinned(1, 0, 1, true), Piece(_small)));

            Assert.Equal(Anchor, bound, 9);
        }

        [Fact]
        public void APlainPinnedPieceMayLieOnItsSide()
        {
            // A mast 2 × 8 × 2 m: its top corner is 8.12 m from its pivot, and turned over
            // that is how far it reaches on the map; the rectangle around what is seen of it
            // can reach the square root of 2 further. The offset counts in all three directions.
            StructureDef mast = PlanBuilder.Box(2, 8, 2).Build();

            double bound = Bound(Piece(_anchor), Slot(PlanContent.Pinned(3, 4, 0), Piece(mast)));

            Assert.Equal(5 + Math.Sqrt(2) * Math.Sqrt(1 + 64 + 1), bound, 9);
        }

        [Fact]
        public void APieceOnAPieceAddsUp()
        {
            StructureDef tiny = PlanBuilder.Box(2, 1, 2).Static().Build();
            RolledPiece child = Piece(_small, Slot(PlanContent.Scatter(1, 2), Piece(tiny)));

            double bound = Bound(Piece(_anchor), Slot(PlanContent.Scatter(5, 10), child));

            Assert.Equal(Anchor + 10 + Slack + Small + (Small + 2 + Slack + 2 * Math.Sqrt(2)), bound, 9);
        }

        [Fact]
        public void ALineReachesByItsLongestPieceForEveryPosition()
        {
            // First piece scattered 10 to 20 m out, then two more positions, one of them a
            // gap: each at most the longest piece's two reaches and the gap further.
            double bound = Bound(Piece(_anchor), Slot(PlanContent.Line(10, 20, 1, 2), Piece(_small), new RolledPiece(), Piece(_small)));

            Assert.Equal(Anchor + 20 + Slack + Small + 2 * (2 * Small + 2) + Small, bound, 9);
        }

        [Fact]
        public void AGapAtTheEndOfALineStillCounts()
        {
            double bound = Bound(Piece(_anchor), Slot(PlanContent.Line(10, 20, 1, 2), Piece(_small), new RolledPiece()));

            Assert.Equal(Anchor + 20 + Slack + Small + (2 * Small + 2) + Small, bound, 9);
        }

        [Fact]
        public void ALineWithAnOffsetStartsThere()
        {
            var line = new LinePlacement { Offset = new Vector3(30, 7, 40), Gap = new FloatRange(0, 0) };

            double bound = Bound(Piece(_anchor), Slot(line, Piece(_small), Piece(_small)));

            Assert.Equal(50 + 2 * Small + Small, bound, 9);
        }

        [Fact]
        public void AnAnchorLineRunsFromTheSiteAndTheThemesSlotsHangOnItsFirstPiece()
        {
            var rolled = new RolledCluster { Anchor = Slot(PlanContent.AnchorLine(0, 1), Piece(_small), Piece(_small), Piece(_small)) };
            Assert.Equal(2 * (2 * Small + 1) + Small, RadiusBound.Of(rolled), 9);

            rolled.Slots.Add(Slot(PlanContent.Scatter(40, 50), Piece(_small)));
            Assert.Equal(Small + 50 + Slack + 2 * Small, RadiusBound.Of(rolled), 9);
        }

        [Fact]
        public void WhatALinePieceCarriesIsCountedFromTheLastPosition()
        {
            RolledPiece carrying = Piece(_small, Slot(PlanContent.Scatter(5, 10), Piece(_small)));

            double bound = Bound(Piece(_anchor), Slot(PlanContent.Line(10, 20), carrying, Piece(_small)));

            Assert.Equal(Anchor + 20 + Slack + Small + 2 * Small + (Small + 10 + Slack + 2 * Small), bound, 9);
        }

        [Fact]
        public void APieceWithoutAStaticGridMayLeanOnASlope()
        {
            // 10 × 4 × 10 m, on up to 30° with 2 m of height variation and lifted 1 m: its top
            // can be 7 m above the ground at its pivot, and half of that it leans out. The
            // millimetre is the room for rounding it is given where it is stood.
            StructureDef vehicle = PlanBuilder.Box(10, 4, 10).Limits(30, 2).GroundOffset(1).Build();

            Assert.Equal(Anchor + 0.5 * 7 + MapRect.Tolerance, PieceStand.ReachOf(vehicle), 9);
            Assert.Equal(PieceStand.ReachOf(vehicle), Bound(Piece(vehicle)));
        }

        [Fact]
        public void AnOffsetBelowZeroAndASlopeLimitOverNinetyAddNothingToTheLean()
        {
            StructureDef vehicle = PlanBuilder.Box(10, 4, 10).Limits(120, 2).GroundOffset(-3).Build();

            Assert.Equal(Anchor + 6 + MapRect.Tolerance, PieceStand.ReachOf(vehicle), 9);
        }
    }
}
