using System.Collections.Generic;
using Scrapyard.Tests.Cases;

namespace Scrapyard.Tests
{
    /// <summary>
    /// The in-game tests, in the order they run. A run is two sessions of the server: the
    /// first saves the world, the second is started on what was saved.
    /// </summary>
    public static class GameTestList
    {
        /// <summary>
        /// The cases of the first session. Those that prepare something for the second come
        /// at the end, and the last one saves the world: nothing after it would be in the save.
        /// </summary>
        public static IList<IGameTest> First()
        {
            return new List<IGameTest>
            {
                new CoreIsLinkedTest(),
                new PlanetSurfaceTest(),
                new ContentFilesTest(),
                new ExampleContentTest(),
                new OwnerFactionTest(),
                new PrefabDataTest(),
                new PrefabMeasuresTest(),
                new PrefabLoaderTest(),
                new PlaceholdersTest(),
                new PiecesStandTest(),
                new ClusterPlansTest(),
                new ClustersStandTest(),
                new LoosePiecesRestTest(),
                new CommandsTest(),
                new TrackingTest(),
                new ClaimTest(),
                new SplitTest(),
                new SessionHandoverSaveTest(),
            };
        }

        /// <summary>The cases of the second session, on the world the first one saved.</summary>
        public static IList<IGameTest> Second()
        {
            return new List<IGameTest>
            {
                new SessionHandoverLoadTest(),
            };
        }
    }
}
