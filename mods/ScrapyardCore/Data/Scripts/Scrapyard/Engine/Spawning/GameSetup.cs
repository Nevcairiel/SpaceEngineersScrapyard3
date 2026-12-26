using System.Collections.Generic;

namespace Scrapyard.Engine.Spawning
{
    /// <summary>The world settings the engine's grids depend on.</summary>
    public static class GameSetup
    {
        /// <summary>One line for each setting of the world that works against the engine. Empty: all is as it should be.</summary>
        public static List<string> Warnings(bool trashRemoval, bool unsupportedStations, bool resetOwnership, bool selectivePhysics)
        {
            var warnings = new List<string>();
            if (trashRemoval)
                warnings.Add("the world's trash removal is on (TrashRemovalEnabled). It may delete the grids the engine spawns; turn it off");
            if (unsupportedStations)
                warnings.Add("the world allows unsupported stations (StationVoxelSupport). A part cut off a building then stays hanging in the air instead of falling; turn it off");
            if (resetOwnership)
                warnings.Add("the world resets ownership in this load (ResetOwnership). Every grid that was in the save, also what the engine spawned earlier, loses its owner; the game turns the setting off again once the world is loaded");
            if (selectivePhysics)
                warnings.Add("the world updates physics selectively (EnableSelectivePhysicsUpdates). A dedicated server then does not simulate grids far from every player, so dynamic pieces spawned out there do not settle until someone comes near");
            return warnings;
        }
    }
}
