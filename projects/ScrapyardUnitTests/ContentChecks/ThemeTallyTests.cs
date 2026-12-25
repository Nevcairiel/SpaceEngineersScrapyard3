using System.Linq;
using Scrapyard.Engine;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Tests.Content;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.ContentChecks
{
    public class ThemeTallyTests : PlanJobTestBase
    {
        public ThemeTallyTests()
        {
            Content.Structure("Post", PlanBuilder.Box(1, 3, 1).Static());
            Content.Structure("Panel", PlanBuilder.Box(5, 2, 0.5f).Static());
        }

        // Each slot as "name: rolled r, stood s, dropped d".
        private static string[] Told(ThemeTally tally)
        {
            return tally.Slots.Select(slot => slot.Name + ": rolled " + slot.Rolled + ", stood " + slot.Stood + ", dropped " + slot.Dropped).ToArray();
        }

        private ThemeTally Of(ThemeDef theme, int seed = 0)
        {
            var tally = new ThemeTally(theme);
            tally.Rolled(Roll(theme, seed));
            tally.Planned(Run(theme, seed).Plan);
            return tally;
        }

        // Moves pieces of a plan from those that stand to those that don't.
        private static void Drop(ClusterPlan plan, params int[] pieces)
        {
            foreach (int i in pieces.OrderByDescending(i => i))
            {
                PlannedPiece piece = plan.Pieces[i];
                plan.Pieces.RemoveAt(i);
                plan.Dropped.Add(new DroppedPiece { Structure = piece.Structure, Slot = piece.Slot, Parent = piece.Parent, Reason = "no room" });
            }
        }

        [Fact]
        public void TwoSlotsOfOnePoolStayApart()
        {
            ThemeTally tally = Of(Theme("Post", PlanContent.Slot("Panel", PlanContent.Scatter(10, 20), 2, 2), PlanContent.Slot("Panel", PlanContent.Scatter(30, 40))));

            Assert.Equal(new[] { "slot 1 Panel: rolled 2, stood 2, dropped 0", "slot 2 Panel: rolled 1, stood 1, dropped 0" }, Told(tally));
            Assert.Equal(1, tally.Rolls);
            Assert.Equal(1, tally.Sites);
        }

        [Fact]
        public void ASlotThatIsNeverUsedIsThere()
        {
            ThemeTally tally = Of(Theme("Post", PlanContent.Slot("Panel", PlanContent.Scatter(10, 20), chance: 0)));

            Assert.Equal(new[] { "slot 1 Panel: rolled 0, stood 0, dropped 0" }, Told(tally));
        }

        [Fact]
        public void TheSameSlotOfSeveralStructuresIsOne()
        {
            Content.Structure("Car", PlanBuilder.Box(2, 2, 4).Static());
            for (int i = 0; i < 4; i++)
                Content.Structure("Rail" + i, null, Row("Panel", Around(90), 3), PlanContent.Slot("Car", PlanContent.Scatter(40, 50)));
            Content.Pool("Rails", 0, Enumerable.Range(0, 4).Select(i => PlanContent.Entry("Rail" + i)).ToArray());
            ThemeDef theme = Theme("Rails", PlanContent.Slot("Post", PlanContent.Scatter(60, 80)));
            var tally = new ThemeTally(theme);
            for (int seed = 0; seed < 20; seed++)
            {
                tally.Rolled(Roll(theme, seed));
                tally.Planned(Run(theme, seed).Plan);
            }

            Assert.Equal(20, Enumerable.Range(0, 20).Select(seed => Roll(theme, seed).Anchor.Pieces[0].Slots.Count(slot => slot.Slot.Ref == PlanContent.Key("Panel"))).Sum());
            Assert.True(Enumerable.Range(0, 20).Select(seed => Roll(theme, seed).Anchor.Pieces[0].Structure.Id).Distinct().Count() > 1);
            Assert.Equal(new[] { "slot 1 Post: rolled 20, stood 20, dropped 0", "slot 1 Panel: rolled 60, stood 60, dropped 0", "slot 2 Car: rolled 20, stood 20, dropped 0" }, Told(tally));
        }

        [Fact]
        public void AGapInALineCountsAsNothing()
        {
            Content.Pool("Fence", 1, PlanContent.Entry("Panel"));
            ThemeDef theme = Theme("Post", Row("Fence", Around(90), 6));
            RolledCluster rolled = Roll(theme, 3);
            int pieces = rolled.Slots[0].Pieces.Count(piece => piece.Structure != null);

            Assert.InRange(pieces, 1, 5);
            Assert.Equal(new[] { "slot 1 Fence: rolled " + pieces + ", stood " + pieces + ", dropped 0" }, Told(Of(theme, 3)));
        }

        [Fact]
        public void ALineThatIsNotStartedDropsEveryPiece()
        {
            // Level at the site only: a crate finds no ground anywhere beyond.
            Terrain = new RidgeTerrain(new FlatTerrain(), Vector3D.Zero, 3, 3, 3.7);
            Content.Structure("Crate", PlanBuilder.Box(4, 2, 4).Static().Limits(90, 0.5f));
            Content.Pool("Crates", 1, PlanContent.Entry("Crate"));
            ThemeDef theme = Theme("Post", Row("Crates", Around(90), 6));
            int pieces = Roll(theme, 3).Slots[0].Pieces.Count(piece => piece.Structure != null);

            Assert.InRange(pieces, 2, 5);
            Assert.Equal(new[] { "slot 1 Crates: rolled " + pieces + ", stood 0, dropped " + pieces }, Told(Of(theme, 3)));
        }

        [Fact]
        public void TheLineOfAnAnchorCountsWithoutItsFirst()
        {
            ThemeDef theme = Content.Theme("Poles", PlanContent.Slot("Post", PlanContent.AnchorLine(5, 6), 4, 4));
            ClusterPlan plan = Run(theme, 0).Plan;
            Drop(plan, 2, 3);
            var tally = new ThemeTally(theme);
            tally.Rolled(Roll(theme, 0));
            tally.Planned(plan);

            Assert.Equal(new[] { "anchor Post: rolled 3, stood 1, dropped 2" }, Told(tally));
        }

        [Fact]
        public void APieceUnderADroppedOneIsCountedWhereItWasRolled()
        {
            Content.Structure("Yard", null, PlanContent.Slot("Post", PlanContent.Scatter(10, 20)));
            ThemeDef theme = Theme("Post", PlanContent.Slot("Yard", PlanContent.Scatter(40, 50)));
            ClusterPlan plan = Run(theme, 0).Plan;
            Drop(plan, 2);
            var tally = new ThemeTally(theme);
            tally.Rolled(Roll(theme, 0));
            tally.Planned(plan);

            Assert.Equal(new[] { "slot 1 Yard: rolled 1, stood 1, dropped 0", "slot 1 Post: rolled 1, stood 0, dropped 1" }, Told(tally));
        }

        [Fact]
        public void EntriesInASlotHaveNoName()
        {
            SlotDef slot = PlanContent.Slot("Panel", PlanContent.Scatter(10, 20));
            slot.Ref = "T/slot 1 of Post/entries";

            Assert.Equal("slot 1 entries", new ThemeTally(Theme("Post", slot)).Slots[0].Name);
        }

        [Fact]
        public void AnAnchorThatIsNoLineHasNoEntry()
        {
            Assert.Empty(Of(Theme("Post")).Slots);
        }

        [Fact]
        public void CountsTheJobsWithoutASite()
        {
            var tally = new ThemeTally(Theme("Post"));
            tally.NoSite();
            tally.NoSite();

            Assert.Equal(2, tally.Missed);
            Assert.Equal(0, tally.Sites);
        }
    }
}
