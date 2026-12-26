using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Tests;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Planning
{
    public class PlanJobLineTests : PlanJobTestBase
    {


        public PlanJobLineTests()
        {
            // A panel is 5 m wide and half a metre thick: a line to its right is a fence.
            Content.Structure("Post", PlanBuilder.Box(1, 3, 1).Static());
            Content.Structure("Panel", PlanBuilder.Box(5, 2, 0.5f).Static().Limits(90, 1));
            Content.Structure("Long", PlanBuilder.Box(8, 2, 0.5f).Static().Limits(90, 1));
            Content.Structure("Crate", PlanBuilder.Box(4, 2, 4).Static().Limits(90, 0.5f));
            Content.Structure("Car", PlanBuilder.Box(4, 2, 6).Limits(25, 3));
            Content.Structure("Hall", PlanBuilder.Box(20, 8, 30).Static());
        }

        private static string[] Ids(ClusterPlan plan)
        {
            return plan.Pieces.Select(piece => piece.Structure.Id).ToArray();
        }

        // The way a line runs on the map.
        private static Vector2D Way(PlannedPiece first)
        {
            return Headings.Direction(first.Heading + Headings.FromDegrees(((LinePlacement)first.Slot.Placement).Direction));
        }

        // The open ground between two pieces of a line, measured along it.
        private static double Between(PlannedPiece earlier, PlannedPiece later, Vector2D way)
        {
            return Vector2D.Dot(later.Spot - earlier.Spot, way) - later.Footprint.Extent(later.Spot, -way) - earlier.Footprint.Extent(earlier.Spot, way);
        }

        private static void Near(Vector2D expected, Vector2D actual)
        {
            Assert.True(Vector2D.Distance(expected, actual) <= 1e-9, expected + " expected, " + actual + " found");
        }

        // --- where the pieces of a line stand ----------------------------------------------------

        [Fact]
        public void EqualPanelsWithoutAGapStandInARowToTheFirstOnesRight()
        {
            ThemeDef theme = Theme("Post", Row("Panel", Around(90), spacing: 2));

            for (int seed = 1; seed <= 5; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);

                Assert.Equal(new[] { "Post", "Panel", "Panel", "Panel", "Panel", "Panel" }, Ids(plan));
                PlannedPiece first = plan.Pieces[1];
                Vector2D right = Headings.Direction(first.Heading + Math.PI / 2);
                for (int i = 1; i <= 5; i++)
                {
                    PlannedPiece panel = plan.Pieces[i];
                    Assert.Equal(1, panel.Line);
                    Assert.Equal(0, panel.Parent);
                    Assert.False(panel.LineByOffset);
                    Assert.Equal(i == 1 ? PieceKind.LineFirst : PieceKind.LineNext, panel.Kind);
                    Assert.Equal(first.Heading, panel.Heading);
                    Near(first.Spot + right * (5 * (i - 1)), panel.Spot);

                    // Neighbours touch, though the slot's spacing is 2.
                    if (i > 1)
                        Assert.Equal(0, MapRect.Gap(panel.Footprint, plan.Pieces[i - 1].Footprint), 9);
                }
            }
        }

        [Fact]
        public void TheGapsBetweenNeighboursAreRolledFromTheLinesGap()
        {
            ThemeDef theme = Theme("Post", Row("Panel", Around(90, 1, 2)));

            double least = double.MaxValue, most = 0;
            for (int seed = 1; seed <= 20; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                Assert.Equal(6, plan.Pieces.Count);
                for (int i = 2; i <= 5; i++)
                {
                    double gap = MapRect.Gap(plan.Pieces[i].Footprint, plan.Pieces[i - 1].Footprint);
                    least = Math.Min(least, gap);
                    most = Math.Max(most, gap);
                }
            }

            Assert.InRange(least, 1, 1.1);
            Assert.InRange(most, 1.9, 2);
        }

        [Fact]
        public void BetweenPanelsOfTwoLengthsTheGapIsBetweenTheirEndsNotTheirPivots()
        {
            Content.Pool("Panels", 0, PlanContent.Entry("Panel"), PlanContent.Entry("Long"));
            ThemeDef theme = Theme("Post", Row("Panels", Around(90, 1, 2)));

            var pairs = new HashSet<string>();
            for (int seed = 1; seed <= 20; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                Assert.Equal(6, plan.Pieces.Count);
                for (int i = 2; i <= 5; i++)
                {
                    Assert.InRange(MapRect.Gap(plan.Pieces[i].Footprint, plan.Pieces[i - 1].Footprint), 1 - 1e-9, 2 + 1e-9);
                    pairs.Add(plan.Pieces[i - 1].Structure.Id + " " + plan.Pieces[i].Structure.Id);
                }
            }

            Assert.Equal(4, pairs.Count);
        }

        [Fact]
        public void WithThePivotOffTheMiddleThePanelsStillTouch()
        {
            Content.Structure("Hinged", PlanBuilder.Box(5, 2, 0.5f).Static().PivotAt(2, 0.2f));
            Content.Pool("Panels", 0, PlanContent.Entry("Panel"), PlanContent.Entry("Hinged"));
            ThemeDef theme = Theme("Post", Row("Panels", Around(90)));

            int hinged = 0;
            for (int seed = 1; seed <= 20; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                Assert.Equal(6, plan.Pieces.Count);
                Vector2D way = Way(plan.Pieces[1]);
                for (int i = 2; i <= 5; i++)
                    Assert.Equal(0, Between(plan.Pieces[i - 1], plan.Pieces[i], way), 9);
                hinged += PlanRun.Of(plan, "Hinged").Count;
            }

            Assert.InRange(hinged, 30, 70);
        }

        [Fact]
        public void ADirectionOfZeroRunsForward()
        {
            ThemeDef theme = Theme("Post", Row("Panel", Around(0)));

            ClusterPlan plan = Plan(theme, 1);

            // Half a metre thick, one behind the other.
            PlannedPiece first = plan.Pieces[1];
            for (int i = 1; i <= 5; i++)
                Near(first.Spot + Headings.Direction(first.Heading) * (0.5 * (i - 1)), plan.Pieces[i].Spot);
        }

        [Fact]
        public void AlongASlantedLineTheGapsAreMeasuredAlongIt()
        {
            ThemeDef theme = Theme("Post", Row("Panel", Around(30, 1, 2)));

            int whole = 0;
            for (int seed = 1; seed <= 10; seed++)
            {
                // Now and then the line runs over the post and loses a panel there.
                ClusterPlan plan = Plan(theme, seed);
                if (plan.Pieces.Count < 6)
                    continue;

                whole++;
                Vector2D way = Way(plan.Pieces[1]);
                Near(Headings.Direction(plan.Pieces[1].Heading + Math.PI / 6), way);
                for (int i = 2; i <= 5; i++)
                {
                    Assert.InRange(Between(plan.Pieces[i - 1], plan.Pieces[i], way), 1 - 1e-9, 2 + 1e-9);
                    Assert.Equal(0, Vector2D.Dot(plan.Pieces[i].Spot - plan.Pieces[1].Spot, new Vector2D(-way.Y, way.X)), 9);
                }
            }

            Assert.InRange(whole, 8, 10);
        }

        [Fact]
        public void OnASlopeEveryPanelStandsUprightAtItsOwnHeight()
        {
            Terrain = new SlopeTerrain(6, new Vector3D(1, 0, 0.4));
            ThemeDef theme = Theme("Post", Row("Panel", Around(90)));

            for (int seed = 1; seed <= 5; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                Assert.Equal(6, plan.Pieces.Count);
                var heights = new HashSet<double>();
                for (int i = 1; i <= 5; i++)
                {
                    Assert.True(Vector3D.Distance(Vector3D.Up, plan.Pieces[i].World.Up) < 1e-9);
                    heights.Add(Math.Round(plan.Pieces[i].World.Translation.Y, 3));
                }

                Assert.Equal(5, heights.Count);
            }
        }

        // --- holes ---------------------------------------------------------------------------------

        // The plan on level ground, and the same again with a block of ground raised under one of its pieces.
        private ClusterPlan WithABumpUnder(ThemeDef theme, int seed, int piece, out ClusterPlan level)
        {
            level = Plan(theme, seed);
            var frame = new MapFrame(Terrain, Site);
            Terrain = new BumpTerrain(new FlatTerrain(), frame.ToWorld(level.Pieces[piece].Footprint.Centre), 1, 3);
            return Plan(theme, seed);
        }

        [Fact]
        public void APanelThatFindsNoGroundLeavesAHoleAndTheLineGoesOn()
        {
            ThemeDef theme = Theme("Post", Row("Panel", Around(90, 1, 2)));

            ClusterPlan level;
            ClusterPlan plan = WithABumpUnder(theme, 1, 3, out level);

            Assert.Equal(5, plan.Pieces.Count);
            DroppedPiece dropped = Assert.Single(plan.Dropped);
            Assert.Equal("Panel", dropped.Structure.Id);
            Assert.Equal(0, dropped.Parent);
            Assert.StartsWith("height variation ", dropped.Reason);

            // The others stand where they stood: the hole is one panel and two gaps long.
            Near(level.Pieces[1].Spot, plan.Pieces[1].Spot);
            Near(level.Pieces[2].Spot, plan.Pieces[2].Spot);
            Near(level.Pieces[4].Spot, plan.Pieces[3].Spot);
            Near(level.Pieces[5].Spot, plan.Pieces[4].Spot);
            Assert.InRange(MapRect.Gap(plan.Pieces[2].Footprint, plan.Pieces[3].Footprint), 7, 9);
        }

        [Fact]
        public void AFailingLaterPieceOfARequiredLineDoesNotRejectTheSite()
        {
            ThemeDef theme = Theme("Post", Row("Panel", Around(90), required: true));

            ClusterPlan level;
            ClusterPlan plan = WithABumpUnder(theme, 1, 3, out level);

            Assert.Equal(5, plan.Pieces.Count);
        }

        [Fact]
        public void ARolledGapIsAsLongAsThePanelBeforeItAndItsOwnGap()
        {
            Content.Pool("Maybe", 1, PlanContent.Entry("Panel"));
            ThemeDef theme = Theme("Post", Row("Maybe", Around(90, 1, 1)));

            int found = 0;
            for (int seed = 1; seed <= 40; seed++)
            {
                RolledSlot rolled = Roll(theme, seed).Slots[0];
                if (rolled.Pieces[1].Structure != null || rolled.Pieces[2].Structure == null)
                    continue;

                found++;
                ClusterPlan plan = Plan(theme, seed);

                // Panel, nothing, panel: a hole of the first panel's 5 m and two gaps of 1 m.
                Assert.Equal(7, MapRect.Gap(plan.Pieces[1].Footprint, plan.Pieces[2].Footprint), 9);
                Assert.Empty(plan.Dropped);
            }

            Assert.True(found >= 3, found + " seeds with a gap at the second place");
        }

        [Fact]
        public void ALoosePieceThatWouldLieIntoItsNeighbourLeavesAHole()
        {
            // Cars nose to tail over furrows: each lies on its own ground, tilted its own way.
            Terrain = new RidgeTerrain(new FlatTerrain(), Vector3D.Zero, 3, 1.2, 7);
            Content.Structure("Wreck", PlanBuilder.Box(2, 3, 5).Limits(30, 3));
            ThemeDef theme = Theme("Post", Row("Wreck", Around(0), 8));

            int wrecks = 0, holes = 0;
            for (int seed = 1; seed <= 50; seed++)
            {
                // The checker finds no two pieces of a line in each other.
                ClusterPlan plan = Plan(theme, seed);
                wrecks += PlanRun.Of(plan, "Wreck").Count;
                holes += plan.Dropped.Count(dropped => dropped.Reason == "it overlaps T/Wreck");
            }

            // Measured: 250 placed and 148 left out.
            Assert.True(wrecks >= 200 && holes >= 100, wrecks + " wrecks, " + holes + " left out for lying into the one before");
        }

        // --- no first piece, no line -----------------------------------------------------------------

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void WithoutGroundForItsFirstPieceThereIsNoLine(bool required)
        {
            // Level for 3 m around the site, furrowed beyond. A thin panel can lie along a
            // furrow; a crate can't.
            Terrain = new RidgeTerrain(new FlatTerrain(), Vector3D.Zero, 3, 3, 3.7);
            ThemeDef theme = Theme("Post", Row("Crate", Around(90), required: required));

            PlanJob job = Run(theme, 1);

            if (required)
            {
                Assert.Equal(PlanState.Rejected, job.State);
                Assert.StartsWith("the required slot T/Crate could not be placed: height variation ", job.Rejection);
                return;
            }

            Assert.Equal(PlanState.Planned, job.State);
            Assert.Null(PlanChecker.Check(job.Plan, Terrain, 0.001));
            Assert.Single(job.Plan.Pieces);
            Assert.Equal(5, job.Plan.Dropped.Count);
            Assert.StartsWith("height variation ", job.Plan.Dropped[0].Reason);
            for (int i = 1; i < 5; i++)
                Assert.Equal(PlanJob.LineNotStarted, job.Plan.Dropped[i].Reason);
        }

        [Fact]
        public void TheFirstPieceTriesEightSpots()
        {
            Terrain = new RidgeTerrain(new FlatTerrain(), Vector3D.Zero, 3, 3, 3.7);
            ThemeDef theme = Theme("Post", Row("Crate", Around(90)));

            PlanJob alone = Run(Theme("Post"), 1);
            PlanJob job = Run(theme, 1);

            // A crate's nine samples and the one under its pivot, eight times; nothing for the others.
            Assert.Equal(alone.Samples + 8 * 10, job.Samples);
        }

        [Fact]
        public void ALineWhoseSpacingIsOverItsDistanceIsNotPlacedAtAll()
        {
            var line = new LinePlacement { Distance = new FloatRange(1, 2), Direction = 90 };
            ThemeDef theme = Theme("Hall", Row("Panel", line, spacing: 3));

            ClusterPlan plan = Plan(theme, 1);

            Assert.Single(plan.Pieces);
            Assert.Equal("the spacing of 3 m to its parent is over its largest Distance of 2 m", plan.Dropped[0].Reason);
        }

        // --- a line at an offset without its first piece -----------------------------------------------

        // The theme's plan on level ground, and on ground too uneven under these pieces of it. Neither is checked.
        private PlanJob WithBumpsUnder(ThemeDef theme, int seed, out ClusterPlan level, params int[] pieces)
        {
            Terrain = new FlatTerrain();
            level = Run(theme, seed).Plan;
            var frame = new MapFrame(Terrain, Site);
            foreach (int piece in pieces)
                Terrain = new BumpTerrain(Terrain, frame.ToWorld(level.Pieces[piece].Footprint.Centre), 1, 3);
            return Run(theme, seed);
        }

        private ClusterPlan Checked(PlanJob job)
        {
            Assert.Equal(PlanState.Planned, job.State);
            Assert.Null(PlanChecker.Check(job.Plan, Terrain, 0.001));
            return job.Plan;
        }

        [Theory]
        [InlineData(90f, false, 0, 0)]
        [InlineData(null, false, 1, 3)]
        [InlineData(null, true, 1, 3)]
        [InlineData(30f, true, 0, 2)]
        public void WithoutGroundForItsFirstPieceALineAtAnOffsetGoesOn(float? yaw, bool facing, double gapMin, double gapMax)
        {
            LinePlacement line = From(10, 4, yaw, 90, gapMin, gapMax);
            line.FaceParent = facing;
            ThemeDef theme = Theme("Post", Row("Panel", line));

            for (int seed = 1; seed <= 5; seed++)
            {
                ClusterPlan level, plan = Checked(WithBumpsUnder(theme, seed, out level, 1));

                Assert.Equal(6, level.Pieces.Count);
                Assert.Equal(5, plan.Pieces.Count);
                Assert.StartsWith("height variation ", Assert.Single(plan.Dropped).Reason);
                for (int i = 1; i <= 4; i++)
                {
                    PlannedPiece piece = plan.Pieces[i];
                    Near(level.Pieces[i + 1].Spot, piece.Spot);
                    Assert.Equal(level.Pieces[i + 1].Heading, piece.Heading);
                    Assert.Equal(PieceKind.LineNext, piece.Kind);
                    Assert.Equal(1, piece.Line);
                    Assert.True(piece.LineByOffset);
                }
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ALineAtAnOffsetOfWhichNothingStandsIsNotThere(bool required)
        {
            // The first panel has no ground, and the other two would stand in the hall.
            ThemeDef theme = Theme("Hall", Row("Panel", From(16, 0, 0, 270), 3, required: required));

            ClusterPlan level;
            PlanJob job = WithBumpsUnder(theme, 1, out level, 1);

            Assert.Equal(new[] { "Hall", "Panel" }, Ids(level));
            if (required)
            {
                Assert.Equal(PlanState.Rejected, job.State);
                Assert.StartsWith("the required slot T/Panel could not be placed: height variation ", job.Rejection);
                return;
            }

            ClusterPlan plan = Checked(job);
            Assert.Single(plan.Pieces);
            Assert.Equal(3, plan.Dropped.Count);
            Assert.StartsWith("height variation ", plan.Dropped[0].Reason);
            Assert.Equal("it overlaps T/Hall", plan.Dropped[1].Reason);
            Assert.Equal("it overlaps T/Hall", plan.Dropped[2].Reason);
        }

        [Fact]
        public void ARequiredLineAtAnOffsetIsContentWithOneLaterPiece()
        {
            ThemeDef theme = Theme("Post", Row("Panel", From(10, 0, 90, 90), required: true));

            ClusterPlan level, plan = Checked(WithBumpsUnder(theme, 1, out level, 1, 2, 3, 5));

            Assert.Equal(new[] { "Post", "Panel" }, Ids(plan));
            Near(level.Pieces[4].Spot, plan.Pieces[1].Spot);
            Assert.Equal(4, plan.Dropped.Count);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void UnderAPieceARequiredLineWithoutAnyGroundTakesThatPieceBack(bool required)
        {
            // The yard stands on the furrows and its crates don't.
            Content.Structure("Yard", PlanBuilder.Box(2, 2, 2).Static().Limits(90, 5), Row("Crate", From(6, 0, 0, 90), 3, required: required));
            ThemeDef theme = Theme("Post", PlanContent.Slot("Yard", PlanContent.Scatter(20, 30)));
            Terrain = new RidgeTerrain(new FlatTerrain(), Vector3D.Zero, 3, 3, 3.7);

            ClusterPlan plan = Plan(theme, 1);

            Assert.Equal(required ? new[] { "Post" } : new[] { "Post", "Yard" }, Ids(plan));
            Assert.Equal(required ? 1 : 3, plan.Dropped.Count);
            if (required)
                Assert.StartsWith("the required slot T/Crate could not be placed: height variation ", plan.Dropped[0].Reason);
        }

        [Fact]
        public void ALineAtAnOffsetWithoutItsFirstPieceStaysOutOfItsParent()
        {
            // As when the first panel stands: see PointedIntoItsParentItLosesThePanelsThatWouldOverlapIt.
            ThemeDef theme = Content.Theme("Through", PlanContent.Slot("Hall", spacing: 3), Row("Panel", From(16, 0, 0, 270), 8, 3));

            ClusterPlan level, plan = Checked(WithBumpsUnder(theme, 1, out level, 1));

            Assert.Equal(new[] { "Hall", "Panel", "Panel" }, Ids(plan));
            Near(level.Pieces[2].Spot, plan.Pieces[1].Spot);
            Near(level.Pieces[3].Spot, plan.Pieces[2].Spot);
            Assert.Equal(5, plan.Dropped.Count(dropped => dropped.Reason == "it overlaps T/Hall"));
        }

        [Fact]
        public void LinesOnTheLaterPiecesStandTooWhenTheFirstPieceDoesNot()
        {
            Content.Structure("Fork", PlanBuilder.Box(5, 2, 0.5f).Static().Limits(90, 1), Row("Crate", From(0, 6, 0, 180), 2));
            ThemeDef theme = Theme("Post", Row("Fork", From(10, 0, 0, 90), 3));

            // The first fork has no ground, and neither has the first crate of the second.
            ClusterPlan level, plan = Checked(WithBumpsUnder(theme, 1, out level, 1, 6));

            Assert.Equal("Post Fork Fork Fork Crate Crate Crate Crate Crate Crate", string.Join(" ", Ids(level)));
            Assert.Equal("Post Fork Fork Crate Crate Crate", string.Join(" ", Ids(plan)));
            Assert.Equal("-1 0 0 1 2 2", string.Join(" ", plan.Pieces.Select(piece => piece.Parent)));
            Assert.Equal("-1 1 1 3 4 4", string.Join(" ", plan.Pieces.Select(piece => piece.Line)));
            Assert.Equal("Anchor LineNext LineNext LineNext LineFirst LineNext", string.Join(" ", plan.Pieces.Select(piece => piece.Kind)));
            Near(level.Pieces[7].Spot, plan.Pieces[3].Spot);
            Assert.Equal(new[] { 0, 1 }, plan.Dropped.Select(dropped => dropped.Parent));
        }

        [Fact]
        public void ALineOfOnePieceWithoutGroundIsNotThere()
        {
            Content.Pool("Maybe", 1, PlanContent.Entry("Panel"));
            ThemeDef single = Theme("Post", Row("Panel", From(10, 0, 90, 90), 1));
            ThemeDef maybe = Theme("Post", Row("Maybe", From(10, 0, 90, 90), 3));

            ClusterPlan level, plan = Checked(WithBumpsUnder(single, 1, out level, 1));
            Assert.Single(plan.Pieces);
            Assert.Single(plan.Dropped);

            // The same where "nothing" was rolled for all the others.
            int found = 0;
            for (int seed = 1; seed <= 40; seed++)
            {
                if (Roll(maybe, seed).Slots[0].Pieces.Skip(1).Any(piece => piece.Structure != null))
                    continue;

                found++;
                plan = Checked(WithBumpsUnder(maybe, seed, out level, 1));
                Assert.Single(plan.Pieces);
                Assert.Single(plan.Dropped);
            }

            Assert.True(found >= 4, found + " lines of one piece and gaps");
        }

        [Fact]
        public void TheCheckerHoldsALineWithoutItsFirstPieceToItsOffset()
        {
            // The plan is made with one slot and held against what the slot says afterwards.
            LinePlacement line = From(10, 0, 0, 90);
            ThemeDef theme = Theme("Post", Row("Panel", line, 2));
            ClusterPlan level, plan = Checked(WithBumpsUnder(theme, 1, out level, 1));

            line.Offset = new Vector3(10, 0, 1);
            Assert.EndsWith("its pivot is not on the line from its line's offset", PlanChecker.Check(plan, Terrain, 0.001));
            line.Offset = new Vector3(16, 0, 0);
            Assert.EndsWith("its pivot is not ahead of its line's offset", PlanChecker.Check(plan, Terrain, 0.001));
            line.Offset = new Vector3(10, 0, 0);
            line.Yaw = 10;
            Assert.EndsWith("Heading is not its parent's turned by its Yaw", PlanChecker.Check(plan, Terrain, 0.001));
            line.Yaw = null;
            line.FaceParent = true;
            Assert.EndsWith("it does not face its parent", PlanChecker.Check(plan, Terrain, 0.001));
            line.FaceParent = false;
            Assert.Null(PlanChecker.Check(plan, Terrain, 0.001));

            plan.Dropped.Clear();
            Assert.EndsWith("it is the first of its line that stands, though no piece of the line was dropped", PlanChecker.Check(plan, Terrain, 0.001));
        }

        [Fact]
        public void TheCheckerSeesALineThatIsSplit()
        {
            ThemeDef theme = Theme("Post", Row("Panel", From(10, 0, 90, 90), 4));
            ClusterPlan level, plan = Checked(WithBumpsUnder(theme, 1, out level, 1));

            plan.Pieces[2].Line = 2;
            plan.Pieces[3].Line = 2;
            Assert.EndsWith("it begins a line of its own, though piece 1 stands in the same line before it", PlanChecker.Check(plan, Terrain, 0.001));

            // Also beside a first piece that stands.
            level.Dropped.Add(plan.Dropped[0]);
            level.Pieces[2].Line = level.Pieces[3].Line = level.Pieces[4].Line = 2;
            Assert.EndsWith("it begins a line of its own, though piece 1 stands in the same line before it", PlanChecker.Check(level, new FlatTerrain(), 0.001));
        }

        [Fact]
        public void TheCheckerSeesALineInARingWithoutItsFirstPiece()
        {
            ClusterPlan plan = Plan(Theme("Post", Row("Panel", Around(90), 2)), 1);
            plan.Pieces[1].Kind = PieceKind.LineNext;

            Assert.Contains("Kind is LineNext", PlanChecker.Check(plan, Terrain, 0.001));
        }

        // --- a line and its parent -------------------------------------------------------------------

        [Fact]
        public void ALineStartedAtAnOffsetMayRunAlongItsParentCloserThanTheSpacing()
        {
            // 1 m beside the hall's right wall, from near its front to near its back.
            ThemeDef theme = Content.Theme("Walled", PlanContent.Slot("Hall", spacing: 3), Row("Panel", From(11.25f, -12, 90, 90), spacing: 3));

            for (int seed = 1; seed <= 3; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);

                Assert.Equal(6, plan.Pieces.Count);
                PlannedPiece hall = plan.Pieces[0];
                for (int i = 1; i <= 5; i++)
                {
                    Assert.True(plan.Pieces[i].LineByOffset);
                    Assert.Equal(1, MapRect.Gap(plan.Pieces[i].Footprint, hall.Footprint), 9);
                    Near(hall.Spot + Headings.Turn(new Vector2D(11.25, -12 + 5 * (i - 1)), hall.Heading), plan.Pieces[i].Spot);
                }
            }
        }

        [Fact]
        public void PointedIntoItsParentItLosesThePanelsThatWouldOverlapIt()
        {
            // From 3.5 m beside the hall straight through it: the hall is 20 m wide.
            ThemeDef theme = Content.Theme("Through", PlanContent.Slot("Hall", spacing: 3), Row("Panel", From(16, 0, 0, 270), 8, 3));

            ClusterPlan plan = Plan(theme, 1);

            Assert.Equal(new[] { "Hall", "Panel", "Panel", "Panel" }, Ids(plan));
            Assert.Equal(5, plan.Dropped.Count);
            Assert.All(plan.Dropped, dropped => Assert.Equal("it overlaps T/Hall", dropped.Reason));

            // Beyond the hall the line goes on 1.5 m from it, closer than the spacing.
            Assert.Equal(1.5, MapRect.Gap(plan.Pieces[2].Footprint, plan.Pieces[0].Footprint), 9);
        }

        [Fact]
        public void ALineStartedAtADistanceKeepsItsSpacingFromItsParentAllAlong()
        {
            // The first panel looks at the hall from 3 to 4 m, and the line runs on straight at it and through.
            var line = new LinePlacement { Distance = new FloatRange(3, 4), FaceParent = true, Direction = 0, Gap = new FloatRange(4, 4) };
            ThemeDef theme = Content.Theme("Towards", PlanContent.Slot("Hall", spacing: 3), Row("Panel", line, 14, 3));

            int close = 0, over = 0, beyond = 0;
            for (int seed = 1; seed <= 20; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                Assert.Equal(PieceKind.LineFirst, plan.Pieces[1].Kind);
                for (int i = 2; i < plan.Pieces.Count; i++)
                {
                    Assert.True(MapRect.Gap(plan.Pieces[i].Footprint, plan.Pieces[0].Footprint) >= 3 - MapRect.Tolerance);
                    beyond++;
                }

                close += plan.Dropped.Count(dropped => dropped.Reason.Contains("closer than the spacing of 3 m"));
                over += plan.Dropped.Count(dropped => dropped.Reason == "it overlaps T/Hall");
            }

            Assert.True(close >= 10 && over >= 100 && beyond >= 50, close + " too close, " + over + " over the hall, " + beyond + " beyond it");
        }

        [Fact]
        public void AFirstPieceAtAnOffsetFacesItsParentWhenAsked()
        {
            var line = new LinePlacement { Offset = new Vector3(15, 0, -20), FaceParent = true, Direction = 90 };
            ThemeDef theme = Theme("Hall", Row("Panel", line, 2));

            ClusterPlan plan = Plan(theme, 1);

            PlannedPiece first = plan.Pieces[1];
            Near(Vector2D.Normalize(plan.Pieces[0].Spot - first.Spot), Headings.Direction(first.Heading));
        }

        [Theory]
        [InlineData(90)]
        [InlineData(180)]
        [InlineData(-45)]
        public void AFirstPieceAtAnOffsetFacingItsParentIsTurnedByItsYawFromThere(float yaw)
        {
            var line = new LinePlacement { Offset = new Vector3(15, 0, -20), FaceParent = true, Yaw = yaw, Direction = 0 };
            ThemeDef theme = Theme("Hall", Row("Panel", line, 2));

            ClusterPlan plan = Plan(theme, 1);

            PlannedPiece first = plan.Pieces[1];
            double facing = Headings.Of(plan.Pieces[0].Spot - first.Spot);
            Near(Headings.Direction(facing + Headings.FromDegrees(yaw)), Headings.Direction(first.Heading));
        }

        [Theory]
        [InlineData(null)]
        [InlineData(90f)]
        public void AFirstPieceOnItsParentsPivotLooksAsItsParentDoesTurnedByItsYaw(float? yaw)
        {
            // There is no way to face from there.
            var line = new LinePlacement { Offset = new Vector3(0, 0, 0), FaceParent = true, Yaw = yaw, Direction = 0 };
            ThemeDef theme = Theme("Post", Row("Panel", line, 1));

            ClusterPlan plan = Plan(theme, 1);

            Near(Headings.Direction(plan.Pieces[0].Heading + Headings.FromDegrees(yaw ?? 0)), Headings.Direction(plan.Pieces[1].Heading));

            // The checker holds it to that: with another yaw on the slot the plan is wrong.
            line.Yaw = (yaw ?? 0) + 10;
            Assert.EndsWith("it does not face its parent, turned by its Yaw", PlanChecker.Check(plan, Terrain, 0.001));
        }

        [Fact]
        public void TheCheckerSeesAFirstPieceThatDoesNotFaceAsItsSlotSays()
        {
            // The plan is made with one slot and held against what the slot says afterwards.
            var line = new LinePlacement { Offset = new Vector3(15, 0, -20), FaceParent = true, Yaw = 90, Direction = 0 };
            ThemeDef theme = Theme("Hall", Row("Panel", line, 1));
            ClusterPlan plan = Plan(theme, 1);

            line.Yaw = 80;
            Assert.EndsWith("it does not face its parent, turned by its Yaw", PlanChecker.Check(plan, Terrain, 0.001));

            line.Yaw = null;
            Assert.EndsWith("it does not face its parent", PlanChecker.Check(plan, Terrain, 0.001));

            line.FaceParent = false;
            line.Yaw = 90;
            Assert.EndsWith("Heading is not its parent's turned by its Yaw", PlanChecker.Check(plan, Terrain, 0.001));

            line.FaceParent = true;
            Assert.Null(PlanChecker.Check(plan, Terrain, 0.001));
        }

        [Fact]
        public void AFirstPieceInARingFacingItsParentIsTurnedByItsYawFromThere()
        {
            // A quarter to the right of looking at the post: the post is on its left.
            var line = new LinePlacement { Distance = new FloatRange(10, 20), FaceParent = true, Yaw = 90, Direction = 0 };
            ThemeDef theme = Theme("Post", Row("Panel", line, 3));

            for (int seed = 1; seed <= 20; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                PlannedPiece first = plan.Pieces[1];
                Vector2D toPost = Vector2D.Normalize(plan.Pieces[0].Spot - first.Spot);
                Vector2D forward = Headings.Direction(first.Heading);
                Assert.InRange(Vector2D.Dot(forward, toPost), -0.05, 0.05);
                Vector2D left = -Headings.Direction(first.Heading + Math.PI / 2);
                Assert.True(Vector2D.Dot(left, toPost) > 0.99);
            }
        }

        [Fact]
        public void AFirstPieceAtAnOffsetWithoutAYawLooksAnyWay()
        {
            var line = new LinePlacement { Offset = new Vector3(15, 0, -20), Direction = 90 };
            ThemeDef theme = Theme("Hall", Row("Panel", line, 2));

            var turns = new HashSet<double>();
            for (int seed = 1; seed <= 5; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                turns.Add(Math.Round(plan.Pieces[1].Heading - plan.Pieces[0].Heading, 6));
            }

            Assert.Equal(5, turns.Count);
        }

        // --- a line and the other pieces ------------------------------------------------------------

        [Fact]
        public void ALinePieceKeepsTheLargerSpacingFromAPieceScatteredEarlier()
        {
            ThemeDef theme = Theme("Post",
                PlanContent.Slot("Crate", PlanContent.Scatter(8, 20), 6, 6, spacing: 4),
                Row("Panel", Around(90), 8));

            double nearest = double.MaxValue;
            int dropped = 0;
            for (int seed = 1; seed <= 100; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                foreach (PlannedPiece panel in PlanRun.Of(plan, "Panel"))
                {
                    foreach (PlannedPiece crate in PlanRun.Of(plan, "Crate"))
                        nearest = Math.Min(nearest, MapRect.Gap(panel.Footprint, crate.Footprint));
                }

                dropped += plan.Dropped.Count(piece => piece.Structure.Id == "Panel" && piece.Reason.Contains("closer than the spacing of 4 m"));
            }

            Assert.True(nearest >= 4 - MapRect.Tolerance && nearest < 4.5 && dropped >= 60, "nearest " + nearest + ", " + dropped + " panels dropped for the spacing");
        }

        [Fact]
        public void ALaterScatteredPieceKeepsTheLinesSpacingFromEveryPieceOfIt()
        {
            ThemeDef theme = Theme("Post",
                Row("Panel", Around(90), 5, 3),
                PlanContent.Slot("Crate", PlanContent.Scatter(8, 20), 6, 6));

            double nearest = double.MaxValue;
            var nearestTo = new HashSet<int>();
            for (int seed = 1; seed <= 100; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                List<PlannedPiece> panels = PlanRun.Of(plan, "Panel");
                foreach (PlannedPiece crate in PlanRun.Of(plan, "Crate"))
                {
                    for (int i = 0; i < panels.Count; i++)
                    {
                        double gap = MapRect.Gap(panels[i].Footprint, crate.Footprint);
                        nearest = Math.Min(nearest, gap);
                        if (gap < 3.5)
                            nearestTo.Add(i);
                    }
                }
            }

            Assert.True(nearest >= 3 - MapRect.Tolerance && nearest < 3.2 && nearestTo.Count == 5, "nearest " + nearest + ", close to " + nearestTo.Count + " of the panels");
        }

        // --- an anchor that starts a line ------------------------------------------------------------

        [Fact]
        public void AnAnchorsLineStartsAtTheSite()
        {
            ThemeDef theme = Content.Theme("Fence", PlanContent.Slot("Panel", new LinePlacement { Direction = 90 }, 6, 6),
                PlanContent.Slot("Crate", PlanContent.Scatter(2, 6), 2, 2));

            for (int seed = 1; seed <= 5; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);

                Assert.Equal(new[] { "Panel", "Panel", "Panel", "Panel", "Panel", "Panel", "Crate", "Crate" }, Ids(plan));
                Assert.Equal(PieceKind.Anchor, plan.Pieces[0].Kind);
                Assert.Equal(Vector2D.Zero, plan.Pieces[0].Spot);
                Assert.Equal(0, plan.Pieces[0].Line);
                for (int i = 1; i <= 5; i++)
                {
                    Assert.Equal(PieceKind.LineNext, plan.Pieces[i].Kind);
                    Assert.Equal(0, plan.Pieces[i].Line);
                    Assert.Equal(0, plan.Pieces[i].Parent);
                    Assert.Equal(5.0 * i, plan.Pieces[i].Spot.Length(), 9);
                }

                // The far end is 27.5 m along and a quarter of a metre aside.
                Assert.InRange(plan.Radius, 27.5, 40);
                Assert.True(plan.Radius <= plan.RadiusBound);
            }
        }

        [Fact]
        public void TheAnchorsOwnSlotsComeAfterItsLineAndBeforeTheOtherPiecesSlots()
        {
            Content.Structure("Lamp", PlanBuilder.Box(0.4f, 3, 0.4f).Static());
            Content.Structure("Bay", PlanBuilder.Box(5, 2, 0.5f).Static(), PlanContent.Slot("Lamp", PlanContent.Pinned(0, 0, 2, true)));
            ThemeDef theme = Content.Theme("Bays", PlanContent.Slot("Bay", new LinePlacement { Direction = 90 }, 3, 3));

            ClusterPlan plan = Plan(theme, 1);

            Assert.Equal(new[] { "Bay", "Bay", "Bay", "Lamp", "Lamp", "Lamp" }, Ids(plan));
            Assert.Equal(new[] { -1, 0, 0, 0, 1, 2 }, plan.Pieces.Select(piece => piece.Parent));
        }

        // --- the own slots of a line's pieces --------------------------------------------------------

        // A bay is a panel with a stake pinned to the ground at one end: at the far end,
        // where the next panel begins, or at the near end, where the one before ends.
        private ThemeDef Bays(bool farEnd, bool stakeRequired, bool lineRequired = false)
        {
            string stake = "Stake" + Themes, bay = "Bay" + Themes;
            Content.Structure(stake, PlanBuilder.Box(0.4f, 2, 0.4f).Static());
            Content.Structure(bay, PlanBuilder.Box(5, 2, 0.5f).Static(),
                PlanContent.Slot(stake, PlanContent.Pinned(farEnd ? 2.5f : -2.5f, 0, 0, true), required: stakeRequired));
            return Theme("Post", Row(bay, Around(90), required: lineRequired), PlanContent.Slot("Crate", PlanContent.Scatter(1, 3)));
        }

        // The ids without the number a test's own structures carry.
        private static string[] Kinds(ClusterPlan plan)
        {
            return plan.Pieces.Select(piece => piece.Structure.Id.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9')).ToArray();
        }

        [Fact]
        public void TheOwnSlotsOfALinesPiecesComeAfterItsLastPieceInTheLinesOrder()
        {
            Content.Structure("Lamp", PlanBuilder.Box(0.4f, 3, 0.4f).Static());
            Content.Structure("Lit", PlanBuilder.Box(5, 2, 0.5f).Static(), PlanContent.Slot("Lamp", PlanContent.Pinned(0, 0, 2, true)));
            ThemeDef theme = Theme("Post", Row("Lit", Around(90)));

            ClusterPlan plan = Plan(theme, 1);

            Assert.Equal(new[] { "Post", "Lit", "Lit", "Lit", "Lit", "Lit", "Lamp", "Lamp", "Lamp", "Lamp", "Lamp" }, Ids(plan));
            Assert.Equal(new[] { -1, 0, 0, 0, 0, 0, 1, 2, 3, 4, 5 }, plan.Pieces.Select(piece => piece.Parent));
        }

        [Fact]
        public void AStakeWhereTheNextPanelBeginsIsDroppedAndThePanelsAllStand()
        {
            ClusterPlan plan = Plan(Bays(true, false), 1);

            Assert.Equal(new[] { "Post", "Bay", "Bay", "Bay", "Bay", "Bay", "Stake", "Crate" }, Kinds(plan));
            Assert.Equal(5, plan.Pieces[6].Parent);
            Assert.Equal(4, plan.Dropped.Count);
            Assert.Equal(new[] { 1, 2, 3, 4 }, plan.Dropped.Select(dropped => dropped.Parent));
            Assert.All(plan.Dropped, dropped => Assert.StartsWith("it overlaps T/Bay", dropped.Reason));
        }

        [Fact]
        public void APanelWhoseRequiredStakeFindsNoPlaceIsTakenOutAlone()
        {
            // The stake at the near end stands in the panel before, if that is still there:
            // the second goes, so the third keeps its stake, and the fourth goes again.
            ClusterPlan all = Plan(Bays(false, false), 1);
            ClusterPlan plan = Plan(Bays(false, true), 1);

            Assert.Equal(new[] { "Post", "Bay", "Bay", "Bay", "Stake", "Stake", "Stake", "Crate" }, Kinds(plan));
            Assert.Equal(new[] { -1, 0, 0, 0, 1, 2, 3, 0 }, plan.Pieces.Select(piece => piece.Parent));
            Assert.Equal(new[] { -1, 1, 1, 1, -1, -1, -1, -1 }, plan.Pieces.Select(piece => piece.Line));
            Near(all.Pieces[1].Spot, plan.Pieces[1].Spot);
            Near(all.Pieces[3].Spot, plan.Pieces[2].Spot);
            Near(all.Pieces[5].Spot, plan.Pieces[3].Spot);

            Assert.Equal(2, plan.Dropped.Count);
            Assert.All(plan.Dropped, dropped =>
            {
                Assert.StartsWith("Bay", dropped.Structure.Id);
                Assert.Equal(0, dropped.Parent);
                Assert.StartsWith("the required slot T/Stake", dropped.Reason);
                Assert.Contains(" could not be placed: it overlaps T/Bay", dropped.Reason);
            });
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void WhenTheFirstPiecesRequiredSlotFailsTheLineGoesWithIt(bool lineRequired)
        {
            PlanJob job = Run(Bays(true, true, lineRequired), 1);

            if (lineRequired)
            {
                Assert.Equal(PlanState.Rejected, job.State);
                Assert.StartsWith("the required slot T/Bay", job.Rejection);
                Assert.Contains(" could not be placed: the required slot T/Stake", job.Rejection);
                Assert.Contains(" could not be placed: it overlaps T/Bay", job.Rejection);
                return;
            }

            Assert.Equal(PlanState.Planned, job.State);
            Assert.Null(PlanChecker.Check(job.Plan, Terrain, 0.001));
            Assert.Equal(new[] { "Post", "Crate" }, Ids(job.Plan));
            Assert.Equal(5, job.Plan.Dropped.Count);
            Assert.StartsWith("the required slot T/Stake", job.Plan.Dropped[0].Reason);
            for (int i = 1; i < 5; i++)
                Assert.Equal(PlanJob.LineNotStarted, job.Plan.Dropped[i].Reason);
        }

        [Fact]
        public void ALineThatLosesItsFirstPieceLeavesOneEntryForEveryPieceRolled()
        {
            // The first bay looks at the hall and its stake would stand in there. The line
            // runs on through the hall, so that others are dropped before the stake fails.
            Content.Structure("Stake", PlanBuilder.Box(0.4f, 2, 0.4f).Static());
            Content.Structure("Bay", PlanBuilder.Box(5, 2, 0.5f).Static(), PlanContent.Slot("Stake", PlanContent.Pinned(0, 0, -12, true), required: true));
            var line = new LinePlacement { Distance = new FloatRange(3, 4), FaceParent = true, Direction = 0, Gap = new FloatRange(4, 4) };
            ThemeDef theme = Theme("Hall", Row("Bay", line, 8));

            int before = 0;
            for (int seed = 1; seed <= 10; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);

                Assert.Single(plan.Pieces);
                Assert.Equal(8, plan.Dropped.Count);
                Assert.StartsWith("the required slot T/Stake", plan.Dropped[0].Reason);
                before += plan.Dropped.Skip(1).Count(dropped => dropped.Reason == PlanJob.LineNotStarted);
            }

            Assert.Equal(70, before);
        }

        [Fact]
        public void AFirstPieceThatLosesItsRequiredSlotLeavesTheOthersOfALineAtAnOffset()
        {
            // Through the hall: the first bay's stake would stand in it, five bays would, and the
            // stake of the seventh would stand in the eighth, which is all that is left.
            Content.Structure("Stake", PlanBuilder.Box(0.4f, 2, 0.4f).Static());
            Content.Structure("Bay", PlanBuilder.Box(5, 2, 0.5f).Static(), PlanContent.Slot("Stake", PlanContent.Pinned(-6.5f, 0, 0, true), required: true));
            ThemeDef theme = Theme("Hall", Row("Bay", From(16, 0, 0, 270), 8, required: true));

            ClusterPlan plan = Plan(theme, 1);

            Assert.Equal(new[] { "Hall", "Bay", "Stake" }, Ids(plan));
            Assert.Equal(1, plan.Pieces[1].Line);
            Assert.Equal(1, plan.Pieces[2].Parent);
            Near(plan.Pieces[0].Spot + Headings.Turn(new Vector2D(-19, 0), plan.Pieces[0].Heading), plan.Pieces[1].Spot);
            Assert.Equal(5, plan.Dropped.Count(dropped => dropped.Reason == "it overlaps T/Hall"));
            Assert.Equal(2, plan.Dropped.Count(dropped => dropped.Reason.StartsWith("the required slot T/Stake")));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void WhenEveryPieceLosesItsRequiredSlotALineAtAnOffsetIsNotThere(bool required)
        {
            // Every bay's stake would stand in the post, or in the bay before it.
            Content.Structure("Stake", PlanBuilder.Box(0.4f, 2, 0.4f).Static());
            Content.Structure("Bay", PlanBuilder.Box(5, 2, 0.5f).Static(), PlanContent.Slot("Stake", PlanContent.Pinned(-5, 0, 0, true), required: true));
            ThemeDef theme = Theme("Post", Row("Bay", From(5, 0, 0, 90), 1, required: required));

            PlanJob job = Run(theme, 1);

            if (required)
            {
                Assert.Equal(PlanState.Rejected, job.State);
                Assert.Equal("the required slot T/Bay could not be placed: the required slot T/Stake could not be placed: it overlaps T/Post", job.Rejection);
                return;
            }

            Assert.Single(Checked(job).Pieces);
            Assert.Single(job.Plan.Dropped);
        }

        [Fact]
        public void TheNextPieceTakesOverTheLineWhenItsFirstIsTakenOut()
        {
            // The bays run along the back of the hall and past it. Each needs a stake in front
            // of it, which for the first two would stand in the hall, and has a line of its own behind.
            Content.Structure("Stake", PlanBuilder.Box(0.4f, 2, 0.4f).Static());
            Content.Structure("Peg", PlanBuilder.Box(1, 1, 1).Static());
            Content.Structure("Bay", PlanBuilder.Box(5, 2, 0.5f).Static(),
                PlanContent.Slot("Stake", PlanContent.Pinned(0, 0, -3, true), required: true),
                Row("Peg", From(0, 3, 0, 180), 2));
            ThemeDef theme = Theme("Hall", Row("Bay", From(3, 17, 0, 90)));

            ClusterPlan plan = Plan(theme, 1);

            Assert.Equal("Hall Bay Bay Bay Stake Peg Peg Stake Peg Peg Stake Peg Peg", string.Join(" ", Ids(plan)));
            Assert.Equal("-1 0 0 0 1 1 1 2 2 2 3 3 3", string.Join(" ", plan.Pieces.Select(piece => piece.Parent)));
            Assert.Equal("-1 1 1 1 -1 5 5 -1 8 8 -1 11 11", string.Join(" ", plan.Pieces.Select(piece => piece.Line)));
            Near(plan.Pieces[0].Spot + Headings.Turn(new Vector2D(13, 17), plan.Pieces[0].Heading), plan.Pieces[1].Spot);
            Assert.Equal(2, plan.Dropped.Count);
            Assert.All(plan.Dropped, dropped => Assert.EndsWith("could not be placed: it overlaps T/Hall", dropped.Reason));
        }

        [Fact]
        public void TakingAPieceOutSetsEveryIndexBehindItRight()
        {
            // An anchor's line of four bays. Each carries a stake at its near end, which
            // it needs, a shelf with things on and under it, and a short line of pegs
            // behind it; lamps are pinned to the anchor afterwards. The second and the
            // fourth bay lose their stake to the bay before and are taken out from
            // between pieces that have others under them.
            Content.Structure("Tiny", PlanBuilder.Box(0.3f, 0.3f, 0.3f));
            Content.Structure("Ghost", PlanBuilder.Box(0.4f, 1, 0.4f).Static());
            Content.Structure("Peg", PlanBuilder.Box(1, 1, 1).Static());
            Content.Structure("Lamp", PlanBuilder.Box(0.5f, 0.5f, 0.5f));
            Content.Structure("Stake", PlanBuilder.Box(0.4f, 2, 0.4f).Static(), PlanContent.Slot("Tiny", PlanContent.Pinned(0, 2, 0)));
            Content.Structure("Shelf", PlanBuilder.Box(1, 1, 0.4f),
                PlanContent.Slot("Tiny", PlanContent.Pinned(0, 1, 0)),
                PlanContent.Slot("Ghost", PlanContent.Pinned(0, 0, 0, true)));
            Content.Structure("Bay", PlanBuilder.Box(5, 2, 0.5f).Static(),
                PlanContent.Slot("Stake", PlanContent.Pinned(-2.5f, 0, 0, true), required: true),
                PlanContent.Slot("Shelf", PlanContent.Pinned(0, 2.5f, 0)),
                PlanContent.Slot("Peg", From(0, 10, 0, 90), 2, 2));
            ThemeDef theme = Content.Theme("Directed", PlanContent.Slot("Bay", new LinePlacement { Direction = 90 }, 4, 4),
                PlanContent.Slot("Lamp", PlanContent.Pinned(0.1f, 2.6f, 0)),
                PlanContent.Slot("Lamp", PlanContent.Pinned(0, 6, 0)));

            ClusterPlan plan = Plan(theme, 1);

            // The first bay is the anchor, with its stake, shelf and pegs; the third bay is
            // piece 1 now, and what stands under it names it so; the lamp comes last.
            Assert.Equal("Bay Bay Stake Tiny Shelf Tiny Peg Peg Stake Tiny Shelf Tiny Peg Peg Lamp", string.Join(" ", Ids(plan)));
            Assert.Equal("-1 0 0 2 0 4 0 0 1 8 1 10 1 1 0", string.Join(" ", plan.Pieces.Select(piece => piece.Parent)));
            Assert.Equal("0 0 -1 -1 -1 -1 6 6 -1 -1 -1 -1 12 12 -1", string.Join(" ", plan.Pieces.Select(piece => piece.Line)));
            Assert.Equal(
                "Ghost of 4: it overlaps T/Bay | Bay of 0: the required slot T/Stake could not be placed: it overlaps T/Bay"
                + " | Ghost of 10: it overlaps T/Bay | Bay of 0: the required slot T/Stake could not be placed: it overlaps T/Bay"
                + " | Lamp of 0: it overlaps T/Shelf",
                string.Join(" | ", plan.Dropped.Select(dropped => dropped.Structure.Id + " of " + dropped.Parent + ": " + dropped.Reason)));
        }

        [Fact]
        public void ABoxOnALinesFirstPieceAtAnOffsetMayReachOverTheLinesParent()
        {
            // The first panel stands 0.25 m beside the hall, and the box on it reaches 0.5 m over the hall.
            Content.Structure("Box", PlanBuilder.Box(1.5f, 1, 1.5f));
            Content.Structure("Topped", PlanBuilder.Box(5, 2, 0.5f).Static(), PlanContent.Slot("Box", new PinnedPlacement { Offset = new Vector3(0, 2, 0) }));
            ThemeDef beside = Theme("Hall", Row("Topped", From(10.5f, 0, 90, 90), 1));
            ThemeDef around = Theme("Hall", Row("Topped", new LinePlacement { Distance = new FloatRange(0.25, 0.25), Yaw = 90, Direction = 90 }, 1));

            Assert.Equal(new[] { "Hall", "Topped", "Box" }, Ids(Plan(beside, 1)));

            // On a first piece found at a distance it may not.
            int dropped = 0;
            for (int seed = 1; seed <= 20; seed++)
                dropped += Plan(around, seed).Dropped.Count(piece => piece.Reason == "it overlaps T/Hall");
            Assert.True(dropped >= 8, dropped + " boxes dropped");
        }

        // --- offsets, gaps and dynamic pieces in a line ---------------------------------------------

        [Theory]
        [InlineData(0, true)]
        [InlineData(10, false)]
        public void AFirstPieceAtAnOffsetWithoutAStaticGridIsHeldAgainstTheOthersAsItLies(double slope, bool placed)
        {
            // A mast 20 m high between four walls, each 1 m from it when it stands level.
            // On the slope it leans 3.5 m downhill, whichever way that is from the hall.
            if (slope > 0)
                Terrain = new SlopeTerrain(slope, new Vector3D(1, 0, 0.4));
            Content.Structure("Mast", PlanBuilder.Box(2, 20, 2).Limits(25, 3));
            Content.Structure("Wall", PlanBuilder.Box(2, 1, 8).Static());
            Content.Structure("End", PlanBuilder.Box(2, 1, 2).Static());
            ThemeDef theme = Theme("Hall",
                PlanContent.Slot("Wall", PlanContent.Pinned(27, 0, 0, true)), PlanContent.Slot("Wall", PlanContent.Pinned(33, 0, 0, true)),
                PlanContent.Slot("End", PlanContent.Pinned(30, 0, -3, true)), PlanContent.Slot("End", PlanContent.Pinned(30, 0, 3, true)),
                Row("Mast", From(30, 0, 0, 0), 1));

            ClusterPlan plan = Plan(theme, 1);

            Assert.Equal(placed ? 6 : 5, plan.Pieces.Count);
            if (!placed)
                Assert.StartsWith("it overlaps ", Assert.Single(plan.Dropped).Reason);
        }

        [Fact]
        public void WhatIsPinnedToALaterPieceOfALineAtAnOffsetMayNotReachOverTheLinesParent()
        {
            // Three panels along the hall's right side, half a metre from it, each with a
            // box pinned 1 m behind it, which is over the hall's ground. The first panel
            // stands where its author put it, like a piece pinned to ground, and what is
            // pinned to it may overlap the hall as it may itself. The others are placed by
            // the line.
            Content.Structure("Box", PlanBuilder.Box(1, 1, 1));
            Content.Structure("Tagged", PlanBuilder.Box(5, 2, 0.5f).Static(), PlanContent.Slot("Box", PlanContent.Pinned(0, 0, 1)));
            ThemeDef theme = Theme("Hall", Row("Tagged", From(10.5f, -10, 90, 90), 3));

            ClusterPlan plan = Plan(theme, 1);

            Assert.Equal(new[] { "Hall", "Tagged", "Tagged", "Tagged", "Box" }, Ids(plan));
            Assert.Equal(1, plan.Pieces[4].Parent);
            Assert.Equal(2, plan.Dropped.Count);
            Assert.All(plan.Dropped, dropped => Assert.Equal("it overlaps T/Hall", dropped.Reason));
        }

        [Fact]
        public void TheHeightOfAnOffsetIsNotUsed()
        {
            var line = new LinePlacement { Offset = new Vector3(15, 7, -20), Yaw = 0, Direction = 0 };
            ThemeDef theme = Theme("Hall", Row("Panel", line, 1));

            ClusterPlan plan = Plan(theme, 1);

            PlannedPiece hall = plan.Pieces[0];
            Near(hall.Spot + Headings.Turn(new Vector2D(15, -20), hall.Heading), plan.Pieces[1].Spot);
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(1.5)]
        public void AGapInALineIsAsLongAsTheLastPieceRolledBeforeIt(double gap)
        {
            // Panels of 5 m and of 8 m and "nothing" from one pool, on open level ground,
            // where every piece rolled finds its place. Where each stands is counted out
            // here from what was rolled.
            Content.Pool("Mixed", 2, PlanContent.Entry("Panel"), PlanContent.Entry("Long"));
            ThemeDef theme = Theme("Post", Row("Mixed", Around(90, gap, gap), 8));

            int holes = 0;
            for (int seed = 1; seed <= 40; seed++)
            {
                RolledCluster rolled = Roll(theme, seed);
                PlanJob job = PlanRun.ToEnd(rolled, Terrain, Site);
                Assert.Equal(PlanState.Planned, job.State);
                Assert.Null(PlanChecker.Check(job.Plan, Terrain, 0.001));
                Assert.Empty(job.Plan.Dropped);

                List<PlannedPiece> placed = job.Plan.Pieces.FindAll(piece => piece.Line == 1);
                PlannedPiece first = placed[0];
                Vector2D way = Way(first);
                double end = 0, length = 0;
                int next = 0;
                foreach (RolledPiece piece in rolled.Slots[0].Pieces)
                {
                    if (piece.Structure == null)
                    {
                        end += gap + length;
                        holes++;
                        continue;
                    }

                    length = piece.Structure.Id == "Panel" ? 5 : 8;
                    double start = next == 0 ? -length / 2 : end + gap;
                    Assert.Same(piece.Structure, placed[next].Structure);
                    Assert.Equal(start + length / 2, Vector2D.Dot(placed[next].Spot - first.Spot, way), 9);
                    end = start + length;
                    next++;
                }

                Assert.Equal(placed.Count, next);
            }

            Assert.InRange(holes, 60, 200);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(10)]
        public void ARowOfLoosePiecesThatTouchStaysWholeOnASlope(double slope)
        {
            // Wrecks 8 m high, end to end. On a slope each leans downhill, and seen from
            // above the upper one reaches over the lower; they lie on one plane and don't
            // touch, so none is left out.
            if (slope > 0)
                Terrain = new SlopeTerrain(slope, new Vector3D(1, 0, 0.4));
            Content.Structure("Wreck", PlanBuilder.Box(3, 8, 2).Limits(25, 3));
            ThemeDef theme = Content.Theme("Wrecks", PlanContent.Slot("Wreck", PlanContent.AnchorLine(), 10, 10));

            for (int seed = 1; seed <= 20; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                Assert.Equal(10, plan.Pieces.Count);
                Assert.Empty(plan.Dropped);
            }
        }
    }
}
