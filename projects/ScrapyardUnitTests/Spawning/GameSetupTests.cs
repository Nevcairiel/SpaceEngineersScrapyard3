using System.Collections.Generic;
using Scrapyard.Engine.Spawning;
using Xunit;

namespace Scrapyard.UnitTests.Spawning
{
    public class GameSetupTests
    {
        [Fact]
        public void AWorldSetUpRightHasNoWarning()
        {
            Assert.Empty(GameSetup.Warnings(false, false, false, false));
        }

        [Fact]
        public void EverySettingHasAWarningOfItsOwnThatNamesIt()
        {
            Assert.Contains("TrashRemovalEnabled", Assert.Single(GameSetup.Warnings(true, false, false, false)));
            Assert.Contains("StationVoxelSupport", Assert.Single(GameSetup.Warnings(false, true, false, false)));
            Assert.Contains("ResetOwnership", Assert.Single(GameSetup.Warnings(false, false, true, false)));
            Assert.Contains("EnableSelectivePhysicsUpdates", Assert.Single(GameSetup.Warnings(false, false, false, true)));
        }

        [Fact]
        public void AllFourAtOnce()
        {
            List<string> warnings = GameSetup.Warnings(true, true, true, true);

            Assert.Equal(4, warnings.Count);
            Assert.Equal(4, new HashSet<string>(warnings).Count);
        }
    }
}
