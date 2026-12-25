using System.Linq;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Tests.Content;
using Scrapyard.UnitTests.Planning;
using Xunit;

namespace Scrapyard.UnitTests.ContentChecks
{
    public class CheckChoiceTests
    {
        private readonly PlanContent _content = new PlanContent();

        public CheckChoiceTests()
        {
            _content.Structure("Truck");
            _content.Structure("Barn");
            _content.Theme("Yard", PlanContent.Slot("Truck"));
            _content.Theme("Farm", PlanContent.Slot("Barn"));
            StructureDef other = _content.Structure("Other");
            _content.Registry.Structures.Remove(other.Key);
            other.Mod = "U";
            _content.Registry.Structures.Add(other.Key, other);
        }

        private CheckChoice Choose(string only, out string problem, string mod = PlanContent.Mod)
        {
            return CheckChoice.Of(_content.Registry, ContentRequest.Parse("Mod=" + mod + "\nOnly=" + only), out problem);
        }

        private string Chosen(string only)
        {
            string problem;
            CheckChoice choice = Choose(only, out problem);
            Assert.Null(problem);
            return string.Join(" ", choice.Structures.Select(structure => structure.Id)) + "; " + string.Join(" ", choice.Themes.Select(theme => theme.Id));
        }

        [Fact]
        public void WithoutOnlyItIsAllOfTheMod()
        {
            Assert.Equal("Barn Truck; Yard Farm", Chosen(""));
        }

        [Fact]
        public void TakesStructuresAndThemesByTheirIds()
        {
            Assert.Equal("Truck; ", Chosen("Truck"));
            Assert.Equal("; Farm", Chosen("Farm"));
            Assert.Equal("Barn; Yard", Chosen("Barn,Yard"));
        }

        [Theory]
        [InlineData("Fram", "the mod 'T' has no structure or theme 'Fram'")]
        [InlineData("Truck,Fram", "the mod 'T' has no structure or theme 'Fram'")]
        [InlineData("farm,Barn,Fram", "the mod 'T' has no structure or theme 'Fram', 'farm'")]
        [InlineData("Other", "the mod 'T' has no structure or theme 'Other'")]
        public void RefusesAnIdThatIsNeither(string only, string why)
        {
            string problem;
            Assert.Null(Choose(only, out problem));
            Assert.Equal(why, problem);
        }

        [Fact]
        public void RefusesAModWithNothingToCheck()
        {
            string problem;
            Assert.Null(Choose("", out problem, "Empty"));
            Assert.Equal("the mod 'Empty' has no structure or theme to check", problem);
        }
    }
}
