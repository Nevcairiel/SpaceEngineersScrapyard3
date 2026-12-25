using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Tests.Content;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.ContentChecks
{
    public class TourLayoutTests : PlanJobTestBase
    {
        public TourLayoutTests()
        {
            Content.Structure("Barn");
            Content.Structure("Silo");
            Content.Structure("Shed");
        }

        private static readonly ScatterPlacement Near = PlanContent.Scatter(10, 30);

        // What the engine plans at a spot, on level ground.
        private ClusterPlan PlanAt(ThemeDef theme, int seed, Vector2D spot)
        {
            RolledCluster rolled = Roll(theme, seed);
            PlanJob job = PlanRun.ToEnd(rolled, Terrain, new MapFrame(Terrain, Site).ToWorld(spot));
            return job.State == PlanState.Planned ? job.Plan : null;
        }

        private TourLayout Laid(Func<ThemeDef, int, Vector2D, ClusterPlan> plan = null, Func<ThemeDef, int, RolledCluster> roll = null)
        {
            var layout = new TourLayout(Content.Registry.Themes.Values.ToList(), roll ?? Roll, plan ?? PlanAt);
            int steps = 0;
            while (layout.Step())
                Assert.True(++steps < 100000, "the layout has no end");
            return layout;
        }

        // Three spots to a row, 500 m apart, and the next row 500 m further on.
        private static Vector2D[] FirstSpots(int themes)
        {
            return Enumerable.Range(0, themes * 3).Select(i => new Vector2D(i % 3 * 500, i / 3 * -500)).ToArray();
        }

        private static string[] Print(IEnumerable<TourCluster> clusters)
        {
            return clusters.Select(cluster => FormattableString.Invariant($"{cluster.Theme.Id}.{cluster.Number} {cluster.Spot.X} {cluster.Spot.Y}")).ToArray();
        }

        private static string[] Names(IEnumerable<KeyValuePair<ThemeDef, int>> missing)
        {
            return missing.Select(pair => pair.Key.Id + "." + pair.Value).ToArray();
        }

        private static bool Shows(TourCluster cluster, string id)
        {
            return cluster.Plan.Pieces.Any(piece => piece.Structure.Id == id);
        }

        [Fact]
        public void EveryThemeHasARowOfThree()
        {
            for (int i = 0; i < 17; i++)
                Content.Theme("T" + i, PlanContent.Slot("Barn"), PlanContent.Slot("Shed", Near));

            TourLayout layout = Laid();

            Assert.Empty(layout.Missing);
            Assert.Equal(51, layout.Placed.Count);
            Assert.Equal(new[] { "T0.1 0 0", "T0.2 500 0", "T0.3 1000 0", "T1.1 0 -500" }, Print(layout.Placed.Take(4)));
            Assert.Equal("T16.3 1000 -8000", Print(layout.Placed).Last());
            Assert.Equal(FirstSpots(17), layout.Placed.Select(cluster => cluster.Spot));
        }

        [Fact]
        public void LargeClustersKeepApart()
        {
            // Some 250 m to each side, so that one beside the next would touch it.
            for (int i = 0; i < 4; i++)
                Content.Theme("T" + i, PlanContent.Slot("Barn"), PlanContent.Slot("Shed", PlanContent.Scatter(240, 260)));

            TourLayout layout = Laid();

            Assert.Equal(12, layout.Placed.Count);
            Assert.NotEqual(FirstSpots(4), layout.Placed.Select(cluster => cluster.Spot));
            foreach (TourCluster one in layout.Placed)
            {
                foreach (TourCluster other in layout.Placed.Where(cluster => cluster != one))
                    Assert.True(Vector3D.Distance(one.Plan.Centre, other.Plan.Centre) >= PlanExtent.Of(one.Plan) + PlanExtent.Of(other.Plan) + 20);
            }
        }

        [Fact]
        public void ASpotThatIsRefusedMovesOnlyThatCluster()
        {
            for (int i = 0; i < 3; i++)
                Content.Theme("T" + i, PlanContent.Slot("Barn"));

            TourLayout layout = Laid((theme, seed, spot) => spot == new Vector2D(500, -500) ? null : PlanAt(theme, seed, spot));

            Vector2D[] first = FirstSpots(3);
            Assert.Equal(new[] { 4 }, Enumerable.Range(0, 9).Where(i => layout.Placed[i].Spot != first[i]));
            Assert.Equal(100, Vector2D.Distance(layout.Placed[4].Spot, first[4]), 6);
        }

        [Fact]
        public void AClusterTakesTheNearestSpotWhereNothingIsDropped()
        {
            Content.Theme("T", PlanContent.Slot("Barn"), PlanContent.Slot("Shed", Near));
            var asked = new List<double>();

            // Within 750 m of the middle of the row the shed finds no room.
            TourLayout layout = Laid((theme, seed, spot) =>
            {
                if (seed == 0)
                    asked.Add(spot.Length());
                ClusterPlan plan = PlanAt(theme, seed, spot);
                if (spot.Length() < 750)
                    plan.Dropped.Add(new DroppedPiece { Structure = plan.Pieces[1].Structure, Slot = plan.Pieces[1].Slot });
                return plan;
            });

            Assert.Equal(800, layout.Placed[0].Spot.Length(), 6);
            Assert.Empty(layout.Placed[0].Plan.Dropped);
            // From the inside out, and no spot is asked for beyond the one it takes.
            Assert.Equal(asked.OrderBy(far => Math.Round(far, 6)), asked);
            Assert.Single(asked, far => far > 750);
        }

        [Fact]
        public void ElseItTakesTheOneThatDropsLeast()
        {
            Content.Theme("T", PlanContent.Slot("Barn"));
            double farthest = 0;

            TourLayout layout = Laid((theme, seed, spot) =>
            {
                farthest = Math.Max(farthest, spot.Length());
                ClusterPlan plan = PlanAt(theme, seed, spot);
                for (int i = Math.Abs(spot.Length() - 300) < 1 ? 1 : 2; i > 0; i--)
                    plan.Dropped.Add(new DroppedPiece { Structure = plan.Pieces[0].Structure, Slot = plan.Pieces[0].Slot });
                return plan;
            });

            // The first of those that drop as little.
            Assert.Equal(new Vector2D(300, 0), layout.Placed[0].Spot);
            Assert.Single(layout.Placed[0].Plan.Dropped);
            // The last of the row looked 2 km around its own first spot.
            Assert.InRange(farthest, 2900, 3000.001);
        }

        [Fact]
        public void AThemeWithoutASpotIsNamedAndTheOthersGoOn()
        {
            Content.Theme("T0", PlanContent.Slot("Barn"));
            Content.Theme("T1", PlanContent.Slot("Silo"));
            Content.Theme("T2", PlanContent.Slot("Barn"));

            TourLayout layout = Laid((theme, seed, spot) => theme.Id == "T1" ? null : PlanAt(theme, seed, spot));

            Assert.Equal(new[] { "T1.1", "T1.2", "T1.3" }, Names(layout.Missing));
            Assert.Equal(new[] { "T0.1 0 0", "T0.2 500 0", "T0.3 1000 0", "T2.1 0 -1000", "T2.2 500 -1000", "T2.3 1000 -1000" }, Print(layout.Placed));
        }

        [Fact]
        public void AThemeThatIsNeverRolledIsNamedToo()
        {
            Content.Theme("T0", PlanContent.Slot("Barn"));
            Content.Theme("T1", PlanContent.Slot("Silo"));

            TourLayout layout = Laid(null, (theme, seed) => theme.Id == "T0" ? null : Roll(theme, seed));

            Assert.Equal(new[] { "T0.1", "T0.2", "T0.3" }, Names(layout.Missing));
            Assert.Equal(3, layout.Placed.Count);
        }

        [Fact]
        public void ThreeClustersShowTheRareSlotsToo()
        {
            // As an office has them: never all three with the first seeds.
            Content.Theme("T", PlanContent.Slot("Barn"), PlanContent.Slot("Shed", Near, chance: 0.07f), PlanContent.Slot("Silo", Near, chance: 0.15f),
                PlanContent.Slot("Barn", Near, chance: 0.23f));

            TourLayout layout = Laid();

            Assert.Equal(0, layout.Placed[0].Plan.Seed);
            Assert.Contains(layout.Placed, cluster => Shows(cluster, "Shed"));
            Assert.Contains(layout.Placed, cluster => Shows(cluster, "Silo"));
            Assert.Contains(layout.Placed, cluster => cluster.Plan.Pieces.Skip(1).Any(piece => piece.Structure.Id == "Barn"));
        }

        [Fact]
        public void ASlotThatFoundNoRoomIsShownByTheNext()
        {
            Content.Theme("T", PlanContent.Slot("Barn"), PlanContent.Slot("Shed", Near, chance: 0.05f));
            ThemeDef theme = Content.Registry.Themes.Values.Single();
            int[] with = Enumerable.Range(0, 500).Where(seed => Roll(theme, seed).Slots.Count > 0).ToArray();
            int first = 0;

            // The first cluster with a shed has no room for it, anywhere.
            TourLayout layout = Laid((it, seed, spot) =>
            {
                ClusterPlan plan = PlanAt(it, seed, spot);
                if (seed != with[0])
                    return plan;
                first++;
                plan.Dropped.Add(new DroppedPiece { Structure = plan.Pieces[1].Structure, Slot = plan.Pieces[1].Slot });
                plan.Pieces.RemoveAt(1);
                return plan;
            });

            Assert.True(first > 0);
            Assert.Contains(layout.Placed, cluster => cluster.Plan.Seed == with[1] && Shows(cluster, "Shed"));
        }

        [Fact]
        public void OtherwiseTheAnchorsDiffer()
        {
            Content.Pool("Any", 0, PlanContent.Entry("Barn", 0.9f), PlanContent.Entry("Silo", 0.05f), PlanContent.Entry("Shed", 0.05f));
            Content.Theme("T", PlanContent.Slot("Any"));
            Content.Theme("U", PlanContent.Slot("Any"));

            foreach (IGrouping<ThemeDef, TourCluster> three in Laid().Placed.GroupBy(cluster => cluster.Theme))
                Assert.Equal(new[] { "Barn", "Shed", "Silo" }, three.Select(cluster => cluster.Plan.Pieces[0].Structure.Id).OrderBy(id => id, StringComparer.Ordinal));
        }

        [Fact]
        public void EachThemeShowsItsOwnRareSlots()
        {
            for (int i = 0; i < 3; i++)
                Content.Theme("T" + i, PlanContent.Slot("Barn"), PlanContent.Slot("Shed", Near, chance: 0.05f));

            foreach (IGrouping<ThemeDef, TourCluster> three in Laid().Placed.GroupBy(cluster => cluster.Theme))
                Assert.Contains(three, cluster => Shows(cluster, "Shed"));
        }

        [Fact]
        public void TheSlotsOfTheAnchorCountToo()
        {
            Content.Structure("Hangar", null, PlanContent.Slot("Shed", Near, chance: 0.05f));
            Content.Theme("T", PlanContent.Slot("Hangar"));

            Assert.Contains(Laid().Placed, cluster => Shows(cluster, "Shed"));
        }

        [Fact]
        public void NoSeedStandsTwice()
        {
            Content.Theme("T", PlanContent.Slot("Barn"), PlanContent.Slot("Shed", Near, chance: 0));
            Content.Theme("U", PlanContent.Slot("Silo"));

            Assert.Equal(new[] { 0, 1, 2, 0, 1, 2 }, Laid().Placed.Select(cluster => cluster.Plan.Seed));
        }
    }
}
