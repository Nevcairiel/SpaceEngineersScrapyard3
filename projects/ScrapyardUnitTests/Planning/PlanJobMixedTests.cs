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
    /// <summary>
    /// Plans with every kind of piece together, over many seeds and grounds; the example
    /// content; and the plans recorded as text, which hold the order of the random draws.
    /// </summary>
    public class PlanJobMixedTests : PlanJobTestBase
    {
        public PlanJobMixedTests()
        {
            // A panel is 5 m wide and half a metre thick: a line to its right is a fence.
            Content.Structure("Post", PlanBuilder.Box(1, 3, 1).Static());
            Content.Structure("Panel", PlanBuilder.Box(5, 2, 0.5f).Static().Limits(90, 1));
            Content.Structure("Long", PlanBuilder.Box(8, 2, 0.5f).Static().Limits(90, 1));
            Content.Structure("Crate", PlanBuilder.Box(4, 2, 4).Static().Limits(90, 0.5f));
            Content.Structure("Car", PlanBuilder.Box(4, 2, 6).Limits(25, 3));
            Content.Structure("Hall", PlanBuilder.Box(20, 8, 30).Static());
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

            Content.Structure("Stake", PlanBuilder.Box(0.4f, 2, 0.4f).Static());
            Content.Structure("Box", PlanBuilder.Box(1, 1, 1));
            Content.Structure("Bay", bay,
                PlanContent.Slot("Stake", PlanContent.Pinned(-2.5f, 0, 0, true), required: true),
                PlanContent.Slot("Box", new PinnedPlacement { Offset = new Vector3(0, 2, 0) }, chance: 0.5f));
            Content.Pool("Fence", 0.3f, PlanContent.Entry("Bay"), PlanContent.Entry("Long"), PlanContent.Entry("Panel"));
            Content.Structure("Shed", shed,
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
                Terrain = new RidgeTerrain(new FlatTerrain(), Vector3D.Zero, 32, 3, 3.7);
            ThemeDef theme = Mixed();

            var kinds = new Dictionary<PieceKind, int>();
            int dropped = 0, takenOut = 0, withoutFirst = 0;

            // Lines without their first piece are rare, and are looked for with the furrows only.
            int times = ridged ? 2 : 1;
            for (int seed = 1; seed <= 200 * times; seed++)
            {
                ClusterPlan plan = Plan(theme, seed);
                EveryBayHasItsStake(plan);
                withoutFirst += plan.Pieces.Where((piece, i) => piece.Line == i && piece.Kind == PieceKind.LineNext).Count();
                Count(kinds, plan);
                dropped += plan.Dropped.Count;
                takenOut += plan.Dropped.Count(piece => piece.Reason.StartsWith("the required slot T/Stake"));
            }

            string found = string.Join(", ", kinds.OrderBy(kind => kind.Key).Select(kind => kind.Key + " " + kind.Value)) + ", dropped " + dropped + ", taken out " + takenOut + ", without the first " + withoutFirst;

            // Measured: 2141 later line pieces on level ground and 2672 with the furrows, 259 and
            // 439 bays taken out for their stake, and with the furrows 82 lines without their first piece.
            Assert.True(kinds[PieceKind.LineNext] > 1200 * times && kinds[PieceKind.LineFirst] > 700 * times && kinds[PieceKind.Pinned] > 250 * times
                && kinds[PieceKind.PinnedToGround] > 500 * times && takenOut > 200 * times && (!ridged || withoutFirst >= 50), found);
        }

        [Theory]
        [InlineData(2000, 0, 0, 0)]
        [InlineData(9500, 0, 0, 0)]
        [InlineData(60000, 1031072, 131072, 1631072)]
        public void OnAPlanetEveryRuleIsKept(double radius, double x, double y, double z)
        {
            // The planet and the site moved away from the origin by (x, y, z): there a
            // position narrowed to single precision is off by more than the checker allows.
            var away = new Vector3D(x, y, z);
            Terrain = new SphereTerrain(new Vector3D(100, -radius, 50) + away, radius) { SampleStep = GroundSamples.StepFor(radius) };
            ThemeDef theme = Mixed(true);

            var kinds = new Dictionary<PieceKind, int>();
            for (int seed = 1; seed <= 100; seed++)
            {
                PlanJob job = PlanRun.ToEnd(Roll(theme, seed), Terrain, Site + away);
                Assert.Equal(PlanState.Planned, job.State);
                Assert.Null(PlanChecker.Check(job.Plan, Terrain, 0.001));
                ClusterPlan plan = job.Plan;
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
        public void EveryExampleStructureHasTheMeasureTheGameRecorded()
        {
            // A line of the recorded file read the wrong way would leave a structure with
            // the stand-in's box, and the plans above would be planned with that.
            var unmeasured = new List<string>();
            ContentRegistry registry = ExampleContent.Load(true, unmeasured);

            Assert.Empty(unmeasured);
            string file = Path.Combine(RepositoryPaths.Root, "mods", "ScrapyardTests", "Expected", "PrefabMeasures.txt");
            Assert.Equal(File.ReadAllLines(file).Count(line => line.StartsWith("Structure ")), registry.Structures.Count);
        }

        [Fact]
        public void TheOrderOfDrawsIsTheOneRecorded()
        {
            ContentRegistry registry = ExampleContent.Load(false);
            ThemeDef theme = registry.Themes["ScrapyardExample/Farm"];

            string plans = "";
            for (int seed = 1; seed <= 3; seed++)
            {
                var terrain = new FlatTerrain();
                PlanJob job = PlanRun.ToEnd(ClusterRoll.Roll(registry, theme, PlanContent.EarthLike, seed), terrain, Site);
                Assert.Equal(PlanState.Planned, job.State);
                Assert.Null(PlanChecker.Check(job.Plan, terrain, 0.001));
                plans += PlanRun.Print(job);
            }

            PlanRun.AssertRecorded("FarmPlans.txt", plans);
        }

        [Fact]
        public void TheDrawsOfALineAreInTheOrderRecorded()
        {
            // Everything a line draws, with something drawn after it: a line around the
            // post with a range of gaps and places rolled empty, one at an offset that
            // looks any way, and crates scattered last.
            Content.Pool("Maybe", 0.5f, PlanContent.Entry("Panel"), PlanContent.Entry("Long"));
            ThemeDef theme = Theme("Post",
                Row("Maybe", Around(60, 1, 3), 6),
                Row("Maybe", From(6, -6, null, 90, 0.5, 2), 5),
                PlanContent.Slot("Crate", PlanContent.Scatter(3, 25), 3, 3));

            string plans = "";
            for (int seed = 1; seed <= 3; seed++)
                plans += PlanRun.Print(Run(theme, seed));

            PlanRun.AssertRecorded("LinePlans.txt", plans);
        }
    }
}
