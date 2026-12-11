using System.Collections.Generic;
using Scrapyard.Tests.Cases;

namespace Scrapyard.Tests
{
    /// <summary>The in-game tests, in the order they run.</summary>
    public static class GameTestList
    {
        public static IList<IGameTest> All()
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
            };
        }
    }
}
