using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Tests;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Planning
{
    public class PlanJobTests
    {
        private static readonly Vector3D Site = new Vector3D(0, 300, 0);

        private readonly PlanContent _content = new PlanContent();

        public PlanJobTests()
        {
            _content.Structure("House");
            _content.Structure("Crate", PlanBuilder.Box(4, 2, 4).Static().Limits(90, 0.5f));
            _content.Structure("Car", PlanBuilder.Box(4, 2, 6).Limits(25, 3));
            _content.Structure("Shed", PlanBuilder.Box(6, 3, 6).Static(), PlanContent.Slot("Crate", PlanContent.Scatter(1, 3), 2, 2));
        }

        private ThemeDef Alone()
        {
            return _content.Theme("Alone", PlanContent.Slot("House"));
        }

        // A house with sheds, each with its crates, and crates and cars further out.
        private ThemeDef Yard()
        {
            return _content.Theme("Yard", PlanContent.Slot("House"),
                PlanContent.Slot("Shed", PlanContent.Scatter(3, 8), 2, 2),
                PlanContent.Slot("Crate", PlanContent.Scatter(10, 25), 3, 3, spacing: 2),
                PlanContent.Slot("Car", PlanContent.Scatter(5, 30), 2, 2));
        }

        private RolledCluster Roll(ThemeDef theme, int seed)
        {
            return ClusterRoll.Roll(_content.Registry, theme, PlanContent.EarthLike, seed);
        }

        // Level ground with a clear patch at the site and furrows around it, where crates find no place.
        private static FakeTerrain Ridged(double clearRadius = 22)
        {
            return new RidgeTerrain(new FlatTerrain(), Vector3D.Zero, clearRadius, 3, 3.7);
        }

        // --- the anchor ---------------------------------------------------------------------

        [Fact]
        public void AnAnchorAloneIsPlannedAtTheSite()
        {
            var terrain = new FlatTerrain();

            PlanJob job = PlanRun.ToEnd(Roll(Alone(), 1), terrain, Site);

            Assert.Equal(PlanState.Planned, job.State);
            Assert.Null(job.Rejection);
            ClusterPlan plan = job.Plan;
            PlannedPiece anchor = Assert.Single(plan.Pieces);
            Assert.Equal(PieceKind.Anchor, anchor.Kind);
            Assert.Equal(-1, anchor.Parent);
            Assert.Equal(Vector2D.Zero, anchor.Spot);
            Assert.Equal(Site, plan.Site);
            Assert.Equal(Vector3D.Zero, plan.Centre);
            Assert.Equal(Vector3D.Up, plan.Up);
            Assert.Equal(Math.Sqrt(50), plan.Radius, 9);
            Assert.Equal(1, plan.Seed);
            Assert.Empty(plan.Dropped);
            Assert.Equal(terrain.Calls, job.Samples);
            Assert.Null(PlanChecker.Check(plan, terrain, 0.001));
        }

        [Fact]
        public void TheAnchorsHeadingComesOfTheSeed()
        {
            ThemeDef theme = Alone();
            var headings = new HashSet<double>();
            for (int seed = 1; seed <= 10; seed++)
            {
                PlanJob job = PlanRun.ToEnd(Roll(theme, seed), new FlatTerrain(), Site);
                PlanRun.AssertSame(job, PlanRun.ToEnd(Roll(theme, seed), new FlatTerrain(), Site));
                headings.Add(job.Plan.Pieces[0].Heading);

                // On level ground the first heading drawn is taken: one quick look and one full one.
                Assert.Equal(1 + 6 + 10, job.Samples);
            }

            Assert.Equal(10, headings.Count);
        }

        [Fact]
        public void AnAnchorThatStandsAtNoHeadingRejectsTheSite()
        {
            _content.Structure("Level", PlanBuilder.Box(10, 4, 10).Static().Limits(10, 1000));
            var terrain = new SlopeTerrain(20, new Vector3D(1, 0, 2));

            PlanJob job = PlanRun.ToEnd(Roll(_content.Theme("OnLevel", PlanContent.Slot("Level")), 1), terrain, Site);

            Assert.Equal(PlanState.Rejected, job.State);
            Assert.Null(job.Plan);
            Assert.Equal("the anchor T/Level can't stand here: slope 20.0° over MaxSlope 10°", job.Rejection);

            // The map frame, and eight quick looks of six samples.
            Assert.Equal(49, job.Samples);
            Assert.Equal(49, terrain.Calls);
        }

        [Fact]
        public void AReasonNamesThePoseOfThePieceItIsAbout()
        {
            // 10 m wide and 30 m long as it lies.
            StructureDef truck = _content.Posed("Truck", new PoseDef { Roll = 90, Weight = 1 });
            SlotDef first = PlanContent.Slot("Truck", PlanContent.Pinned(30, 0, 0, true), spacing: 500);
            ThemeDef theme = _content.Theme("Road", PlanContent.Slot("House"), first,
                PlanContent.Slot("Crate", PlanContent.Pinned(30, 0, 10, true)), PlanContent.Slot("Crate", PlanContent.Scatter(1, 2)));

            PlanJob job = PlanRun.ToEnd(Roll(theme, 1), new FlatTerrain(), Site);

            Assert.Equal(2, job.Plan.Dropped.Count);
            Assert.Equal("it overlaps T/Truck, pose 1", job.Plan.Dropped[0].Reason);
            Assert.Contains(" m from T/Truck, pose 1, closer than the spacing of 500 m", job.Plan.Dropped[1].Reason);

            truck.Poses[0].Structure.MaxSlope = 10;
            job = PlanRun.ToEnd(Roll(_content.Theme("Tipped", PlanContent.Slot("Truck")), 1), new SlopeTerrain(20, new Vector3D(1, 0, 2)), Site);

            Assert.Equal("the anchor T/Truck, pose 1 can't stand here: slope 20.0° over MaxSlope 10°", job.Rejection);
        }

        [Fact]
        public void TheAnchorTakesTheFirstHeadingAtWhichItStands()
        {
            // 40 × 10 m on a 5° slope, with 2 m of height variation allowed: it fits only
            // with its long side within 20° of level, which one heading in five is.
            _content.Structure("Hall", PlanBuilder.Box(40, 4, 10).Static().Limits(90, 2));
            ThemeDef theme = _content.Theme("Halls", PlanContent.Slot("Hall"));
            var downhill = new Vector3D(1, 0, 2);
            downhill.Normalize();

            int planned = 0, afterFailures = 0;
            for (int seed = 1; seed <= 200; seed++)
            {
                var terrain = new SlopeTerrain(5, downhill);
                PlanJob job = PlanRun.ToEnd(Roll(theme, seed), terrain, Site);
                if (job.State != PlanState.Planned)
                {
                    Assert.StartsWith("the anchor T/Hall can't stand here: height variation ", job.Rejection);
                    continue;
                }

                planned++;
                Assert.Null(PlanChecker.Check(job.Plan, terrain, 0.001));
                Vector3D longSide = job.Plan.Pieces[0].World.Right;
                Assert.True(Math.Abs(Vector3D.Dot(longSide, downhill)) < 0.5);

                // The frame, the look and the full sampling that passed, and what failed before them.
                int before = job.Samples - 1 - 6 - 28;
                Assert.True(before >= 0);
                if (before > 0)
                    afterFailures++;
            }

            // Eight tries at one in five: 86 in 100 find a heading.
            Assert.InRange(planned, 155, 190);
            Assert.True(afterFailures > 100);
        }

        // --- the order of pieces ------------------------------------------------------------

        [Fact]
        public void AStructuresOwnSlotsComeStraightAfterIt()
        {
            var terrain = new FlatTerrain();

            ClusterPlan plan = PlanRun.ToEnd(Roll(Yard(), 3), terrain, Site).Plan;

            Assert.Null(PlanChecker.Check(plan, terrain, 0.001));
            Assert.Equal(new[] { "House", "Shed", "Crate", "Crate", "Shed", "Crate", "Crate", "Crate", "Crate", "Crate", "Car", "Car" },
                plan.Pieces.Select(piece => piece.Structure.Id));
            Assert.Equal(new[] { -1, 0, 1, 1, 0, 4, 4, 0, 0, 0, 0, 0 }, plan.Pieces.Select(piece => piece.Parent));
        }

        [Fact]
        public void TheAnchorsOwnSlotsComeBeforeTheThemes()
        {
            _content.Structure("Farm", null, PlanContent.Slot("Car", PlanContent.Scatter(2, 4)));
            ThemeDef theme = _content.Theme("Farms", PlanContent.Slot("Farm"), PlanContent.Slot("Crate", PlanContent.Scatter(2, 4)));

            ClusterPlan plan = PlanRun.ToEnd(Roll(theme, 1), new FlatTerrain(), Site).Plan;

            Assert.Equal(new[] { "Farm", "Car", "Crate" }, plan.Pieces.Select(piece => piece.Structure.Id));
        }

        // --- the budget ----------------------------------------------------------------------

        public static IEnumerable<object[]> Grounds()
        {
            for (int seed = 1; seed <= 20; seed++)
            {
                yield return new object[] { seed, false, false };
                yield return new object[] { seed, true, false };
            }

            // And sites that are rejected along the way.
            for (int seed = 1; seed <= 5; seed++)
                yield return new object[] { seed, true, true };
        }

        [Theory]
        [MemberData(nameof(Grounds))]
        public void HoweverAJobIsSteppedItGivesTheSamePlan(int seed, bool ridged, bool rejected)
        {
            ThemeDef theme = Yard();
            if (rejected)
                theme.Slots.Add(PlanContent.Slot("Crate", PlanContent.Scatter(40, 50), required: true));
            Func<FakeTerrain> ground = () =>
            {
                FakeTerrain terrain = ridged ? Ridged() : new FlatTerrain();
                terrain.Asked = new List<Vector3D>();
                return terrain;
            };

            FakeTerrain whole = ground();
            PlanJob atOnce = new PlanJob(Roll(theme, seed), whole, Site);
            Assert.Equal(PlanState.Running, atOnce.State);
            Assert.NotEqual(PlanState.Running, atOnce.Step(int.MaxValue));
            Assert.NotEqual(PlanState.Running, atOnce.Step(int.MaxValue));
            Assert.Equal(rejected ? PlanState.Rejected : PlanState.Planned, atOnce.State);
            if (ridged && !rejected)
                Assert.NotEmpty(atOnce.Plan.Dropped);

            // The most a single spot costs here: a shed's 9 samples and the one under its
            // pivot; the first also the anchor's look and the frame.
            var varied = new Random(seed);
            var budgets = new Func<int>[] { () => 0, () => 1, () => 7, () => 64, () => varied.Next(0, 40) };
            for (int b = 0; b < budgets.Length; b++)
            {
                Func<int> budget = budgets[b];
                FakeTerrain terrain = ground();
                var job = new PlanJob(Roll(theme, seed), terrain, Site);
                int steps = 0;
                while (job.State == PlanState.Running)
                {
                    int before = job.Samples, allowed = budget();
                    job.Step(allowed);
                    steps++;
                    Assert.True(job.Samples - before <= Math.Max(allowed, 1) + 17);
                    Assert.Equal(terrain.Calls, job.Samples);
                }

                PlanRun.AssertSame(atOnce, job);
                Assert.Equal(whole.Asked, terrain.Asked);
                if (b < 2)
                    Assert.True(steps > 10);
            }
        }

        [Fact]
        public void AStepOfNoBudgetMovesOn()
        {
            var job = new PlanJob(Roll(Yard(), 1), new FlatTerrain(), Site);

            Assert.Equal(PlanState.Running, job.Step(0));
            int first = job.Samples;
            Assert.True(first > 0);
            job.Step(0);
            Assert.True(job.Samples > first);
        }

        [Fact]
        public void AFinishedJobStaysAsItIs()
        {
            var terrain = new FlatTerrain();
            PlanJob job = PlanRun.ToEnd(Roll(Yard(), 1), terrain, Site);
            ClusterPlan plan = job.Plan;
            int calls = terrain.Calls;

            Assert.Equal(PlanState.Planned, job.Step(100));
            Assert.Same(plan, job.Plan);
            Assert.Equal(calls, terrain.Calls);
        }

        [Fact]
        public void AJobThatBrokeOffWithAnErrorIsRejectedAndNotLeftRunning()
        {
            // A spacing that is no number can't come from loaded content; a range refuses it.
            ThemeDef theme = _content.Theme("Broken", PlanContent.Slot("House"), PlanContent.Slot("Crate", PlanContent.Scatter(2, 6), spacing: float.NaN));
            var job = new PlanJob(Roll(theme, 1), new FlatTerrain(), Site);

            Assert.Throws<ArgumentException>(() => job.Step(int.MaxValue));

            Assert.Equal(PlanState.Rejected, job.Step(int.MaxValue));
            Assert.Equal("planning broke off with an error", job.Rejection);
        }

        // --- repeating a plan ------------------------------------------------------------------

        [Fact]
        public void RollingTwiceFromOneSeedGivesTheSamePlan()
        {
            ThemeDef theme = Yard();

            PlanRun.AssertSame(PlanRun.ToEnd(Roll(theme, 5), Ridged(), Site), PlanRun.ToEnd(Roll(theme, 5), Ridged(), Site));
        }

        [Fact]
        public void ARolledClusterCanBePlannedAtOneSiteAfterAnother()
        {
            ThemeDef theme = Yard();
            var there = new Vector3D(400, 300, -250);
            RolledCluster rolled = Roll(theme, 5);
            string tree = PlanContent.Print(rolled);

            // At the first site pieces are dropped; the content stays as it was rolled.
            PlanJob first = PlanRun.ToEnd(rolled, Ridged(), Site);
            Assert.NotEmpty(first.Plan.Dropped);
            PlanJob second = PlanRun.ToEnd(rolled, new FlatTerrain(), there);

            Assert.Equal(tree, PlanContent.Print(rolled));
            Assert.Empty(second.Plan.Dropped);
            PlanRun.AssertSame(PlanRun.ToEnd(Roll(theme, 5), new FlatTerrain(), there), second);
        }

        [Fact]
        public void TwoJobsSteppedInTurnGiveWhatEachGivesAlone()
        {
            ThemeDef theme = Yard();
            var one = new PlanJob(Roll(theme, 1), Ridged(), Site);
            var other = new PlanJob(Roll(theme, 2), new FlatTerrain(), Site);

            while (one.State == PlanState.Running || other.State == PlanState.Running)
            {
                one.Step(5);
                other.Step(3);
            }

            PlanRun.AssertSame(PlanRun.ToEnd(Roll(theme, 1), Ridged(), Site), one);
            PlanRun.AssertSame(PlanRun.ToEnd(Roll(theme, 2), new FlatTerrain(), Site), other);
        }

        [Fact]
        public void PlanningAgainFromThePlansSiteGivesTheSamePlan()
        {
            ThemeDef theme = Yard();
            var terrain = new SphereTerrain(new Vector3D(0, -2000, 0), 2000);
            var site = new Vector3D(120.123456789, 300.5, -77.7);

            PlanJob job = PlanRun.ToEnd(Roll(theme, 4), terrain, site);

            Assert.Equal(site, job.Plan.Site);
            Assert.NotEqual(site, job.Plan.Centre);
            PlanRun.AssertSame(job, PlanRun.ToEnd(Roll(theme, 4), terrain, job.Plan.Site));
        }

        [Fact]
        public void ReasonsAreWrittenTheSameUnderAnyCulture()
        {
            ThemeDef theme = Yard();
            string expected = PlanRun.Print(PlanRun.ToEnd(Roll(theme, 5), Ridged(), Site));
            Assert.Contains("height variation 2.", expected);

            CultureInfo before = Thread.CurrentThread.CurrentCulture;
            Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
            try
            {
                Assert.Equal(expected, PlanRun.Print(PlanRun.ToEnd(Roll(theme, 5), Ridged(), Site)));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = before;
            }
        }

        [Fact]
        public void TheOrderOfDrawsIsAsRecorded()
        {
            // Written once from a run and read through by hand, as in ClusterRollTests: a
            // change here changes what every recorded seed gives.
            const string Recorded = @"
seed 1 radius 20.0881679
0 House Anchor of -1 at 0 0 heading 4.60915375
1 Crate Scatter of 0 at -11.5126842 -2.89624954 heading 2.86052699
2 Crate Scatter of 0 at 11.4991301 -5.27164398 heading 1.39670567
3 Car Scatter of 0 at -12.8413164 -9.99133837 heading 6.17995007
4 Crate Scatter of 0 at 11.176298 -14.0950849 heading 3.8120026
seed 2 radius 21.1731378
0 House Anchor of -1 at 0 0 heading 4.81291515
1 Crate Scatter of 0 at 2.8910798 -10.3976386 heading 2.83676531
2 Crate Scatter of 0 at 13.7053602 -6.55700157 heading 5.55289895
3 Car Scatter of 0 at 12.3368837 5.54371832 heading 6.38371147
4 Crate Scatter of 0 at -18.5565432 -4.43199713 heading 8.08842707
seed 3 radius 20.3751111
0 House Anchor of -1 at 0 0 heading 5.82729158
1 Crate Scatter of 0 at -9.52054453 7.38408758 heading 4.04674238
2 Crate Scatter of 0 at -4.51862562 11.921246 heading 1.57473995
3 Car Scatter of 0 at 8.57204984 -14.4132828 heading 7.39808791
4 Crate Scatter of 0 at -11.254364 12.4638584 heading 7.01763329
";

            ThemeDef theme = _content.Theme("Small", PlanContent.Slot("House"),
                PlanContent.Slot("Crate", PlanContent.Scatter(2, 6), 2, 2),
                PlanContent.Slot("Car", new ScatterPlacement { Distance = new Scrapyard.Engine.FloatRange(4, 9), Yaw = 90 }),
                PlanContent.Slot("Crate", new ScatterPlacement { Distance = new Scrapyard.Engine.FloatRange(8, 12), FaceParent = true }));
            string actual = string.Concat(Enumerable.Range(1, 3).Select(seed => PlanRun.Print(PlanRun.ToEnd(Roll(theme, seed), new FlatTerrain(), Site))));

            Assert.Equal(Recorded.Replace("\r", "").TrimStart('\n'), actual);
        }
    }
}
