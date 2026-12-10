using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Scrapyard.Engine;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Tests;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Planning
{
    public class PlanJobLineTests
    {
        private static readonly Vector3D Site = new Vector3D(0, 300, 0);

        private readonly PlanContent _content = new PlanContent();
        private FakeTerrain _terrain = new FlatTerrain();
        private int _themes;

        public PlanJobLineTests()
        {
            // A panel is 5 m wide and half a metre thick: a line to its right is a fence.
            _content.Structure("Post", PlanBuilder.Box(1, 3, 1).Static());
            _content.Structure("Panel", PlanBuilder.Box(5, 2, 0.5f).Static().Limits(90, 1));
            _content.Structure("Long", PlanBuilder.Box(8, 2, 0.5f).Static().Limits(90, 1));
            _content.Structure("Crate", PlanBuilder.Box(4, 2, 4).Static().Limits(90, 0.5f));
            _content.Structure("Car", PlanBuilder.Box(4, 2, 6).Limits(25, 3));
            _content.Structure("Hall", PlanBuilder.Box(20, 8, 30).Static());
        }

        // A line whose first piece is scattered 10 to 12 m from its parent.
        private static LinePlacement Around(float direction, double gapMin = 0, double gapMax = 0)
        {
            return new LinePlacement { Distance = new FloatRange(10, 12), Direction = direction, Gap = new FloatRange(gapMin, gapMax) };
        }

        private static LinePlacement From(float x, float z, float? yaw, float direction, double gapMin = 0, double gapMax = 0)
        {
            return new LinePlacement { Offset = new Vector3(x, 0, z), Yaw = yaw, Direction = direction, Gap = new FloatRange(gapMin, gapMax) };
        }

        private static SlotDef Row(string id, LinePlacement line, int count = 5, float spacing = 0, bool required = false)
        {
            return PlanContent.Slot(id, line, count, count, spacing: spacing, required: required);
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
            _content.Pool("Panels", 0, PlanContent.Entry("Panel"), PlanContent.Entry("Long"));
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
            _content.Structure("Hinged", PlanBuilder.Box(5, 2, 0.5f).Static().PivotAt(2, 0.2f));
            _content.Pool("Panels", 0, PlanContent.Entry("Panel"), PlanContent.Entry("Hinged"));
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
            _terrain = new SlopeTerrain(6, new Vector3D(1, 0, 0.4));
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
            var frame = new MapFrame(_terrain, Site);
            _terrain = new BumpTerrain(new FlatTerrain(), frame.ToWorld(level.Pieces[piece].Footprint.Centre), 1, 3);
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
            _content.Pool("Maybe", 1, PlanContent.Entry("Panel"));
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
            _terrain = new RidgeTerrain(new FlatTerrain(), Vector3D.Zero, 3, 1.2, 7);
            _content.Structure("Wreck", PlanBuilder.Box(2, 3, 5).Limits(30, 3));
            ThemeDef theme = Theme("Post", Row("Wreck", Around(0), 8));

            int wrecks = 0, holes = 0;
            for (int seed = 1; seed <= 50; seed++)
            {
                // The checker finds no two pieces of a line in each other.
                ClusterPlan plan = Plan(theme, seed);
                wrecks += PlanRun.Of(plan, "Wreck").Count;
                holes += plan.Dropped.Count(dropped => dropped.Reason == "it overlaps Wreck");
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
            _terrain = new RidgeTerrain(new FlatTerrain(), Vector3D.Zero, 3, 3, 3.7);
            ThemeDef theme = Theme("Post", Row("Crate", Around(90), required: required));

            PlanJob job = Run(theme, 1);

            if (required)
            {
                Assert.Equal(PlanState.Rejected, job.State);
                Assert.StartsWith("the required slot T/Crate could not be placed: height variation ", job.Rejection);
                return;
            }

            Assert.Equal(PlanState.Planned, job.State);
            Assert.Null(PlanChecker.Check(job.Plan, _terrain, 0.001));
            Assert.Single(job.Plan.Pieces);
            Assert.Equal(5, job.Plan.Dropped.Count);
            Assert.StartsWith("height variation ", job.Plan.Dropped[0].Reason);
            for (int i = 1; i < 5; i++)
                Assert.Equal(PlanJob.LineNotStarted, job.Plan.Dropped[i].Reason);
        }

        [Fact]
        public void TheFirstPieceTriesEightSpots()
        {
            _terrain = new RidgeTerrain(new FlatTerrain(), Vector3D.Zero, 3, 3, 3.7);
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

        // --- a line and its parent -------------------------------------------------------------------

        [Fact]
        public void ALineStartedAtAnOffsetMayRunAlongItsParentCloserThanTheSpacing()
        {
            // 1 m beside the hall's right wall, from near its front to near its back.
            ThemeDef theme = _content.Theme("Walled", PlanContent.Slot("Hall", spacing: 3), Row("Panel", From(11.25f, -12, 90, 90), spacing: 3));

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
            ThemeDef theme = _content.Theme("Through", PlanContent.Slot("Hall", spacing: 3), Row("Panel", From(16, 0, 0, 270), 8, 3));

            ClusterPlan plan = Plan(theme, 1);

            Assert.Equal(new[] { "Hall", "Panel", "Panel", "Panel" }, Ids(plan));
            Assert.Equal(5, plan.Dropped.Count);
            Assert.All(plan.Dropped, dropped => Assert.Equal("it overlaps Hall", dropped.Reason));

            // Beyond the hall the line goes on 1.5 m from it, closer than the spacing.
            Assert.Equal(1.5, MapRect.Gap(plan.Pieces[2].Footprint, plan.Pieces[0].Footprint), 9);
        }

        [Fact]
        public void ALineStartedAtADistanceKeepsItsSpacingFromItsParentAllAlong()
        {
            // The first panel looks at the hall from 3 to 4 m, and the line runs on straight at it and through.
            var line = new LinePlacement { Distance = new FloatRange(3, 4), FaceParent = true, Direction = 0, Gap = new FloatRange(4, 4) };
            ThemeDef theme = _content.Theme("Towards", PlanContent.Slot("Hall", spacing: 3), Row("Panel", line, 14, 3));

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
                over += plan.Dropped.Count(dropped => dropped.Reason == "it overlaps Hall");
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
            Assert.EndsWith("it does not face its parent, turned by its Yaw", PlanChecker.Check(plan, _terrain, 0.001));
        }

        [Fact]
        public void TheCheckerSeesAFirstPieceThatDoesNotFaceAsItsSlotSays()
        {
            // The plan is made with one slot and held against what the slot says afterwards.
            var line = new LinePlacement { Offset = new Vector3(15, 0, -20), FaceParent = true, Yaw = 90, Direction = 0 };
            ThemeDef theme = Theme("Hall", Row("Panel", line, 1));
            ClusterPlan plan = Plan(theme, 1);

            line.Yaw = 80;
            Assert.EndsWith("it does not face its parent, turned by its Yaw", PlanChecker.Check(plan, _terrain, 0.001));

            line.Yaw = null;
            Assert.EndsWith("it does not face its parent", PlanChecker.Check(plan, _terrain, 0.001));

            line.FaceParent = false;
            line.Yaw = 90;
            Assert.EndsWith("Heading is not its parent's turned by its Yaw", PlanChecker.Check(plan, _terrain, 0.001));

            line.FaceParent = true;
            Assert.Null(PlanChecker.Check(plan, _terrain, 0.001));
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
            ThemeDef theme = _content.Theme("Fence", PlanContent.Slot("Panel", new LinePlacement { Direction = 90 }, 6, 6),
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
            _content.Structure("Lamp", PlanBuilder.Box(0.4f, 3, 0.4f).Static());
            _content.Structure("Bay", PlanBuilder.Box(5, 2, 0.5f).Static(), PlanContent.Slot("Lamp", PlanContent.Pinned(0, 0, 2, true)));
            ThemeDef theme = _content.Theme("Bays", PlanContent.Slot("Bay", new LinePlacement { Direction = 90 }, 3, 3));

            ClusterPlan plan = Plan(theme, 1);

            Assert.Equal(new[] { "Bay", "Bay", "Bay", "Lamp", "Lamp", "Lamp" }, Ids(plan));
            Assert.Equal(new[] { -1, 0, 0, 0, 1, 2 }, plan.Pieces.Select(piece => piece.Parent));
        }

        // --- the own slots of a line's pieces --------------------------------------------------------

        // A bay is a panel with a stake pinned to the ground at one end: at the far end,
        // where the next panel begins, or at the near end, where the one before ends.
        private ThemeDef Bays(bool farEnd, bool stakeRequired, bool lineRequired = false)
        {
            string stake = "Stake" + _themes, bay = "Bay" + _themes;
            _content.Structure(stake, PlanBuilder.Box(0.4f, 2, 0.4f).Static());
            _content.Structure(bay, PlanBuilder.Box(5, 2, 0.5f).Static(),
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
            _content.Structure("Lamp", PlanBuilder.Box(0.4f, 3, 0.4f).Static());
            _content.Structure("Lit", PlanBuilder.Box(5, 2, 0.5f).Static(), PlanContent.Slot("Lamp", PlanContent.Pinned(0, 0, 2, true)));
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
            Assert.All(plan.Dropped, dropped => Assert.StartsWith("it overlaps Bay", dropped.Reason));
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
                Assert.Contains(" could not be placed: it overlaps Bay", dropped.Reason);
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
                Assert.Contains(" could not be placed: it overlaps Bay", job.Rejection);
                return;
            }

            Assert.Equal(PlanState.Planned, job.State);
            Assert.Null(PlanChecker.Check(job.Plan, _terrain, 0.001));
            Assert.Equal(new[] { "Post", "Crate" }, Ids(job.Plan));
            Assert.Equal(5, job.Plan.Dropped.Count);
            Assert.StartsWith("the required slot T/Stake", job.Plan.Dropped[0].Reason);
            for (int i = 1; i < 5; i++)
                Assert.Equal(PlanJob.LineNotStarted, job.Plan.Dropped[i].Reason);
        }

        [Fact]
        public void ALineThatLosesItsFirstPieceLeavesOneEntryForEveryPieceRolled()
        {
            // Through the hall, so that panels are dropped before the first one's stake, which would stand in the hall, fails.
            string stake = "Stake" + _themes, bay = "Bay" + _themes;
            _content.Structure(stake, PlanBuilder.Box(0.4f, 2, 0.4f).Static());
            _content.Structure(bay, PlanBuilder.Box(5, 2, 0.5f).Static(), PlanContent.Slot(stake, PlanContent.Pinned(-6.5f, 0, 0, true), required: true));
            ThemeDef theme = Theme("Hall", Row(bay, From(16, 0, 0, 270), 8));

            ClusterPlan plan = Plan(theme, 1);

            Assert.Single(plan.Pieces);
            Assert.Equal(8, plan.Dropped.Count);
            Assert.StartsWith("the required slot T/Stake", plan.Dropped[0].Reason);
        }

        [Fact]
        public void TakingAPieceOutSetsEveryIndexBehindItRight()
        {
            // An anchor's line of four bays. Each carries a stake at its near end, which
            // it needs, a shelf with things on and under it, and a short line of pegs
            // behind it; lamps are pinned to the anchor afterwards. The second and the
            // fourth bay lose their stake to the bay before and are taken out from
            // between pieces that have others under them.
            _content.Structure("Tiny", PlanBuilder.Box(0.3f, 0.3f, 0.3f));
            _content.Structure("Ghost", PlanBuilder.Box(0.4f, 1, 0.4f).Static());
            _content.Structure("Peg", PlanBuilder.Box(1, 1, 1).Static());
            _content.Structure("Lamp", PlanBuilder.Box(0.5f, 0.5f, 0.5f));
            _content.Structure("Stake", PlanBuilder.Box(0.4f, 2, 0.4f).Static(), PlanContent.Slot("Tiny", PlanContent.Pinned(0, 2, 0)));
            _content.Structure("Shelf", PlanBuilder.Box(1, 1, 0.4f),
                PlanContent.Slot("Tiny", PlanContent.Pinned(0, 1, 0)),
                PlanContent.Slot("Ghost", PlanContent.Pinned(0, 0, 0, true)));
            _content.Structure("Bay", PlanBuilder.Box(5, 2, 0.5f).Static(),
                PlanContent.Slot("Stake", PlanContent.Pinned(-2.5f, 0, 0, true), required: true),
                PlanContent.Slot("Shelf", PlanContent.Pinned(0, 2.5f, 0)),
                PlanContent.Slot("Peg", From(0, 10, 0, 90), 2, 2));
            ThemeDef theme = _content.Theme("Directed", PlanContent.Slot("Bay", new LinePlacement { Direction = 90 }, 4, 4),
                PlanContent.Slot("Lamp", PlanContent.Pinned(0.1f, 2.6f, 0)),
                PlanContent.Slot("Lamp", PlanContent.Pinned(0, 6, 0)));

            ClusterPlan plan = Plan(theme, 1);

            // The first bay is the anchor, with its stake, shelf and pegs; the third bay is
            // piece 1 now, and what stands under it names it so; the lamp comes last.
            Assert.Equal("Bay Bay Stake Tiny Shelf Tiny Peg Peg Stake Tiny Shelf Tiny Peg Peg Lamp", string.Join(" ", Ids(plan)));
            Assert.Equal("-1 0 0 2 0 4 0 0 1 8 1 10 1 1 0", string.Join(" ", plan.Pieces.Select(piece => piece.Parent)));
            Assert.Equal("0 0 -1 -1 -1 -1 6 6 -1 -1 -1 -1 12 12 -1", string.Join(" ", plan.Pieces.Select(piece => piece.Line)));
            Assert.Equal(
                "Ghost of 4: it overlaps Bay | Bay of 0: the required slot T/Stake could not be placed: it overlaps Bay"
                + " | Ghost of 10: it overlaps Bay | Bay of 0: the required slot T/Stake could not be placed: it overlaps Bay"
                + " | Lamp of 0: it overlaps Shelf",
                string.Join(" | ", plan.Dropped.Select(dropped => dropped.Structure.Id + " of " + dropped.Parent + ": " + dropped.Reason)));
        }

        [Fact]
        public void ABoxOnALinesFirstPieceAtAnOffsetMayReachOverTheLinesParent()
        {
            // The first panel stands 0.25 m beside the hall, and the box on it reaches 0.5 m over the hall.
            _content.Structure("Box", PlanBuilder.Box(1.5f, 1, 1.5f));
            _content.Structure("Topped", PlanBuilder.Box(5, 2, 0.5f).Static(), PlanContent.Slot("Box", new PinnedPlacement { Offset = new Vector3(0, 2, 0) }));
            ThemeDef beside = Theme("Hall", Row("Topped", From(10.5f, 0, 90, 90), 1));
            ThemeDef around = Theme("Hall", Row("Topped", new LinePlacement { Distance = new FloatRange(0.25, 0.25), Yaw = 90, Direction = 90 }, 1));

            Assert.Equal(new[] { "Hall", "Topped", "Box" }, Ids(Plan(beside, 1)));

            // On a first piece found at a distance it may not.
            int dropped = 0;
            for (int seed = 1; seed <= 20; seed++)
                dropped += Plan(around, seed).Dropped.Count(piece => piece.Reason == "it overlaps Hall");
            Assert.True(dropped >= 8, dropped + " boxes dropped");
        }

        // --- every kind together ----------------------------------------------------------------------

        // A yard with everything: pieces pinned in and on others and to the ground beside
        // them, scattered ones, and lines by distance and by offset whose pieces carry more.
        private ThemeDef Mixed(bool offCentre = false)
        {
            PlanBuilder shed = PlanBuilder.Box(6, 3, 6).Static().Limits(25, 3);
            PlanBuilder bay = PlanBuilder.Box(5, 2, 0.5f).Static().Limits(90, 1);
            if (offCentre)
            {
                shed.PivotAt(1, -2);
                bay.PivotAt(2, 0.2f);
            }

            _content.Structure("Stake", PlanBuilder.Box(0.4f, 2, 0.4f).Static());
            _content.Structure("Box", PlanBuilder.Box(1, 1, 1));
            _content.Structure("Bay", bay,
                PlanContent.Slot("Stake", PlanContent.Pinned(-2.5f, 0, 0, true), required: true),
                PlanContent.Slot("Box", new PinnedPlacement { Offset = new Vector3(0, 2, 0) }, chance: 0.5f));
            _content.Pool("Fence", 0.3f, PlanContent.Entry("Bay"), PlanContent.Entry("Long"), PlanContent.Entry("Panel"));
            _content.Structure("Shed", shed,
                Row("Fence", From(4, 0, 90, 90, 0, 1), 4, 1),
                PlanContent.Slot("Crate", PlanContent.Scatter(1, 3)));
            return Theme("Hall",
                Row("Fence", From(11.25f, -12, 90, 90), 5),
                PlanContent.Slot("Shed", PlanContent.Scatter(4, 12), 2, 2),
                Row("Fence", new LinePlacement { Distance = new FloatRange(5, 25), Direction = 60, Gap = new FloatRange(0, 2) }, 6, 2),
                PlanContent.Slot("Crate", PlanContent.Scatter(5, 30), 3, 3, spacing: 2),
                PlanContent.Slot("Car", PlanContent.Scatter(5, 30), 2, 2));
        }

        private static void EveryBayHasItsStake(ClusterPlan plan)
        {
            for (int i = 0; i < plan.Pieces.Count; i++)
            {
                if (plan.Pieces[i].Structure.Id == "Bay")
                    Assert.Contains(plan.Pieces, piece => piece.Parent == i && piece.Structure.Id == "Stake");
            }
        }

        private static void Count(Dictionary<PieceKind, int> kinds, ClusterPlan plan)
        {
            foreach (PlannedPiece piece in plan.Pieces)
            {
                int count;
                kinds.TryGetValue(piece.Kind, out count);
                kinds[piece.Kind] = count + 1;
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void OverManySeedsEveryRuleIsKept(bool ridged)
        {
            if (ridged)
                _terrain = new RidgeTerrain(new FlatTerrain(), Vector3D.Zero, 32, 3, 3.7);
            ThemeDef theme = Mixed();

            var kinds = new Dictionary<PieceKind, int>();
            int dropped = 0, takenOut = 0;
            for (int seed = 1; seed <= 200; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                EveryBayHasItsStake(plan);
                Count(kinds, plan);
                dropped += plan.Dropped.Count;
                takenOut += plan.Dropped.Count(piece => piece.Reason.StartsWith("the required slot T/Stake"));
            }

            string found = string.Join(", ", kinds.OrderBy(kind => kind.Key).Select(kind => kind.Key + " " + kind.Value)) + ", dropped " + dropped + ", taken out " + takenOut;

            // Measured: 2141 later line pieces on level ground and 1292 with the furrows,
            // and 259 and 226 bays taken out for their stake.
            Assert.True(kinds[PieceKind.LineNext] > 1200 && kinds[PieceKind.LineFirst] > 700 && kinds[PieceKind.Pinned] > 250
                && kinds[PieceKind.PinnedToGround] > 500 && takenOut > 200, found);
        }

        [Theory]
        [InlineData(2000)]
        [InlineData(9500)]
        public void OnAPlanetEveryRuleIsKept(double radius)
        {
            _terrain = new SphereTerrain(new Vector3D(100, -radius, 50), radius) { SampleStep = GroundSamples.StepFor(radius) };
            ThemeDef theme = Mixed(true);

            var kinds = new Dictionary<PieceKind, int>();
            for (int seed = 1; seed <= 100; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                EveryBayHasItsStake(plan);
                Count(kinds, plan);
            }

            string found = string.Join(", ", kinds.OrderBy(kind => kind.Key).Select(kind => kind.Key + " " + kind.Value));

            // Measured: 399 lines with 1230 later pieces.
            Assert.True(kinds[PieceKind.LineNext] > 1100 && kinds[PieceKind.LineFirst] > 350, found);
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
                RolledCluster rolled = Roll(theme, seed);

                PlanJob atOnce = PlanRun.ToEnd(rolled, whole, Site);
                PlanJob stepped = PlanRun.ToEnd(rolled, parts, Site, budget);

                PlanRun.AssertSame(atOnce, stepped);
                Assert.Equal(whole.Asked, parts.Asked);
                Assert.Equal(atOnce.Samples, whole.Calls);
            }
        }

        // --- the example content ---------------------------------------------------------------------

        [Theory]
        [InlineData("ScrapyardExample/Farm", 0)]
        [InlineData("ScrapyardExample/Farm", 1.5)]
        [InlineData("ScrapyardExample/Works", 0)]
        [InlineData("ScrapyardExample/Works", 1.5)]
        [InlineData("ScrapyardExampleAddOn/Paddock", 0)]
        [InlineData("ScrapyardExampleAddOn/Paddock", 1.5)]
        public void TheExampleThemesArePlanned(string key, double slope)
        {
            ContentRegistry registry = ExampleContent.Load(true);
            ThemeDef theme = registry.Themes[key];
            FakeTerrain terrain = slope > 0 ? (FakeTerrain)new SlopeTerrain(slope, new Vector3D(1, 0, 0.4)) : new FlatTerrain();

            int planned = 0, pieces = 0, dropped = 0;
            for (int seed = 1; seed <= 100; seed++)
            {
                PlanJob job = PlanRun.ToEnd(ClusterRoll.Roll(registry, theme, PlanContent.EarthLike, seed), terrain, Site);
                if (job.State != PlanState.Planned)
                    continue;

                Assert.Null(PlanChecker.Check(job.Plan, terrain, 0.001));
                planned++;
                pieces += job.Plan.Pieces.Count;
                dropped += job.Plan.Dropped.Count;
            }

            // Measured: all 100 of every theme, on both grounds.
            Assert.True(planned >= 95 && pieces > 300, planned + " planned, " + pieces + " pieces, " + dropped + " dropped");
        }

        [Fact]
        public void TheOrderOfDrawsIsTheOneRecorded()
        {
            ContentRegistry registry = ExampleContent.Load(false);
            ThemeDef theme = registry.Themes["ScrapyardExample/Farm"];

            string plans = "";
            for (int seed = 1; seed <= 3; seed++)
                plans += PlanRun.Print(PlanRun.ToEnd(ClusterRoll.Roll(registry, theme, PlanContent.EarthLike, seed), new FlatTerrain(), Site));

            AssertRecorded("FarmPlans.txt", plans);
        }

        [Fact]
        public void TheDrawsOfALineAreInTheOrderRecorded()
        {
            // Everything a line draws, with something drawn after it: a line around the
            // post with a range of gaps and places rolled empty, one at an offset that
            // looks any way, and crates scattered last.
            _content.Pool("Maybe", 0.5f, PlanContent.Entry("Panel"), PlanContent.Entry("Long"));
            ThemeDef theme = Theme("Post",
                Row("Maybe", Around(60, 1, 3), 6),
                Row("Maybe", From(6, -6, null, 90, 0.5, 2), 5),
                PlanContent.Slot("Crate", PlanContent.Scatter(3, 25), 3, 3));

            string plans = "";
            for (int seed = 1; seed <= 3; seed++)
                plans += PlanRun.Print(Run(theme, seed));

            AssertRecorded("LinePlans.txt", plans);
        }

        private static void AssertRecorded(string name, string plans)
        {
            string file = Path.Combine(RepositoryPaths.Root, "projects", "ScrapyardUnitTests", "Planning", "Recorded", name);
            Assert.Equal(File.ReadAllText(file).Replace("\r\n", "\n"), plans);
        }
    }
}
