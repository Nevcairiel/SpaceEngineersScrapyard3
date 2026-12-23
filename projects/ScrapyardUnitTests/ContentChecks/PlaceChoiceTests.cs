using Scrapyard.Engine.Planning;
using Scrapyard.Tests.Content;
using Xunit;

namespace Scrapyard.UnitTests.ContentChecks
{
    public class PlaceChoiceTests
    {
        private static ClusterPlan Plan(int dropped = 0)
        {
            var plan = new ClusterPlan();
            for (int i = 0; i < dropped; i++)
                plan.Dropped.Add(new DroppedPiece());
            return plan;
        }

        // The answers of the places in turn: r rejects it, w takes all of it, p drops a piece.
        // In capitals: another job of the group has the place.
        private static PlaceChoice Asked(string places, bool steepest = false)
        {
            var choice = new PlaceChoice(steepest);
            for (int place = 0; place < places.Length && !choice.IsMade; place++)
            {
                char answer = char.ToLowerInvariant(places[place]);
                if (answer == 'r')
                    choice.Rejected("reason " + place);
                else
                    choice.Planned(place, Plan(answer == 'p' ? 1 : 0), 0, char.IsUpper(places[place]));
            }

            return choice;
        }

        [Theory]
        [InlineData("w", 0)]
        [InlineData("rrw", 2)]
        [InlineData("rpw", 2)]
        [InlineData("Ww", 1)]
        [InlineData("Pw", 1)]
        [InlineData("rpp", 1)]
        [InlineData("Ppr", 1)]
        [InlineData("ww", 0)]
        public void TakesTheFirstFreePlaceThatTakesMost(string places, int chosen)
        {
            PlaceChoice choice = Asked(places);

            Assert.False(choice.Waits);
            Assert.NotNull(choice.Plan);
            Assert.Equal(chosen, choice.Place);
        }

        [Theory]
        [InlineData("W")]
        [InlineData("rWr")]
        [InlineData("pW")]
        [InlineData("Wp")]
        [InlineData("rP")]
        public void WaitsForATakenPlaceThatDoesBetter(string places)
        {
            Assert.True(Asked(places).Waits);
            Assert.True(Asked(places, true).Waits);
        }

        [Fact]
        public void WaitsForNothingWhereNoPlaceTakesIt()
        {
            PlaceChoice choice = Asked("rRr");

            Assert.False(choice.Waits);
            Assert.Null(choice.Plan);
            Assert.Equal("reason 2", choice.Rejection);
        }

        [Fact]
        public void AsksNoFurtherThanItMust()
        {
            Assert.True(Asked("w").IsMade);
            Assert.False(Asked("rpW").IsMade);
            Assert.False(Asked("w", true).IsMade);
        }

        [Fact]
        public void TheSteepestIsTheSteepestFreePlaceThatTakesAllOfIt()
        {
            var choice = new PlaceChoice(true);
            choice.Planned(4, Plan(), 3, false);
            ClusterPlan steepest = Plan();
            choice.Planned(5, steepest, 8, false);
            choice.Planned(6, Plan(), 8, false);
            choice.Planned(7, Plan(), 5, false);
            choice.Planned(8, Plan(), 11, true);
            choice.Planned(9, Plan(1), 12, false);

            Assert.False(choice.Waits);
            Assert.Equal(5, choice.Place);
            Assert.Same(steepest, choice.Plan);
            Assert.Equal(8, choice.Slope);
        }
    }
}
