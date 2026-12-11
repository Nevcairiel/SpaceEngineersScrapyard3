using Scrapyard.Engine.Commands;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Commands
{
    public class AdminCommandTests
    {
        private static AdminCommand Parsed(string text)
        {
            AdminCommand command;
            string error;
            Assert.True(AdminCommands.TryParse(text, out command, out error), error);
            Assert.Null(error);
            return command;
        }

        private static string Error(string text)
        {
            AdminCommand command;
            string error;
            Assert.False(AdminCommands.TryParse(text, out command, out error));
            Assert.Null(command);
            Assert.NotNull(error);
            return error;
        }

        [Fact]
        public void AThemeByItsId()
        {
            AdminCommand command = Parsed("/sy theme Farm");

            Assert.Equal(CommandKind.Theme, command.Kind);
            Assert.Equal("Farm", command.Id);
            Assert.Null(command.Seed);
            Assert.Null(command.At);
        }

        [Fact]
        public void AThemeWithSeedAndPlace()
        {
            AdminCommand command = Parsed("/sy theme \"ScrapyardExample/Farm\" seed 110 at 1.5 -2 3e3");

            Assert.Equal(CommandKind.Theme, command.Kind);
            Assert.Equal("ScrapyardExample/Farm", command.Id);
            Assert.Equal(110, command.Seed);
            Assert.Equal(new Vector3D(1.5, -2, 3000), command.At);
        }

        [Fact]
        public void PlaceAndSeedInEitherOrder()
        {
            AdminCommand command = Parsed("/sy theme Farm at 1 2 3 seed -7");

            Assert.Equal(-7, command.Seed);
            Assert.Equal(new Vector3D(1, 2, 3), command.At);
        }

        [Fact]
        public void APlaceKeepsEveryDigit()
        {
            AdminCommand command = Parsed("/sy theme Farm at -45123.456789012345 14700.000000000002 -2160.9999999999995");

            Assert.Equal(new Vector3D(-45123.456789012345, 14700.000000000002, -2160.9999999999995), command.At);
        }

        [Fact]
        public void AStructureWithSpacesInItsId()
        {
            AdminCommand command = Parsed("/sy structure \"(NPC-SY) Hangar #01\"");

            Assert.Equal(CommandKind.Structure, command.Kind);
            Assert.Equal("(NPC-SY) Hangar #01", command.Id);
        }

        [Theory]
        [InlineData("/SY Help")]
        [InlineData("/sy")]
        [InlineData("  /sy   help  ")]
        public void Help(string text)
        {
            Assert.Equal(CommandKind.Help, Parsed(text).Kind);
        }

        [Fact]
        public void WordsInAnyCaseButTheIdAsTyped()
        {
            AdminCommand command = Parsed("/Sy THEME farm SEED 3 AT 0 0 0");

            Assert.Equal(CommandKind.Theme, command.Kind);
            Assert.Equal("farm", command.Id);
            Assert.Equal(3, command.Seed);
        }

        [Theory]
        [InlineData("hello")]
        [InlineData("/system x")]
        [InlineData("")]
        [InlineData("say /sy theme Farm")]
        [InlineData(null)]
        public void OtherTextIsNotTheEngines(string text)
        {
            AdminCommand command;
            string error;

            Assert.False(AdminCommands.TryParse(text, out command, out error));
            Assert.Null(command);
            Assert.Null(error);
        }

        [Fact]
        public void AMissingId()
        {
            Assert.Contains("needs the id", Error("/sy theme"));
            Assert.Contains("needs the id", Error("/sy structure"));
        }

        [Fact]
        public void AWordWhereTheIdShouldBe()
        {
            // An id that is one of the words has to be quoted.
            Assert.Contains("needs the id", Error("/sy theme seed 5"));
            Assert.Equal("seed", Parsed("/sy theme \"seed\" seed 5").Id);
        }

        [Fact]
        public void ASeedThatIsNoInteger()
        {
            Assert.Contains("'1.5'", Error("/sy theme Farm seed 1.5"));
            Assert.Contains("whole number", Error("/sy theme Farm seed x"));
            Assert.Contains("whole number", Error("/sy theme Farm seed"));
            Assert.Contains("whole number", Error("/sy theme Farm seed 99999999999"));
        }

        [Fact]
        public void APlaceWithTwoNumbers()
        {
            Assert.Contains("three numbers", Error("/sy theme Farm at 1 2"));
            Assert.Contains("three numbers", Error("/sy theme Farm at 1 2 seed 4"));
        }

        [Fact]
        public void ANumberWithAComma()
        {
            string error = Error("/sy theme Farm at 1,5 2 3");

            Assert.Contains("'1,5'", error);
            Assert.Contains("point", error);
        }

        [Theory]
        [InlineData("/sy theme Farm at NaN 0 0")]
        [InlineData("/sy theme Farm at 1e999 0 0")]
        [InlineData("/sy theme Farm at Infinity 0 0")]
        public void APlaceThatIsNoPlace(string text)
        {
            Assert.Contains("three numbers", Error(text));
        }

        [Fact]
        public void AnUnknownWord()
        {
            Assert.Contains("'spawn'", Error("/sy spawn Farm"));
            Assert.Contains("'here'", Error("/sy theme Farm here"));
            Assert.Contains("'now'", Error("/sy help now"));
        }

        [Fact]
        public void TheSameOptionTwice()
        {
            Assert.Contains("twice", Error("/sy theme Farm seed 1 seed 2"));
            Assert.Contains("twice", Error("/sy theme Farm at 1 2 3 at 1 2 3"));
        }

        [Fact]
        public void AnUnclosedQuote()
        {
            Assert.Contains("quote", Error("/sy structure \"(NPC-SY) Hangar #01"));
        }

        [Fact]
        public void AnEmptyId()
        {
            Assert.Contains("needs the id", Error("/sy theme \"\""));
        }

        [Fact]
        public void EveryErrorPointsToTheHelp()
        {
            Assert.EndsWith("/sy help shows how", Error("/sy theme"));
        }

        [Fact]
        public void TheHelpNamesBothCommands()
        {
            Assert.Contains("/sy theme <id>", AdminCommands.Help);
            Assert.Contains("/sy structure <id>", AdminCommands.Help);
            Assert.Equal(3, AdminCommands.Help.Split('\n').Length);
        }
    }
}
