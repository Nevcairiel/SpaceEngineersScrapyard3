using System.Collections.Generic;
using Scrapyard.Tests.Cases;
using Scrapyard.Tests.Content;

namespace Scrapyard.Tests
{
    /// <summary>
    /// The in-game tests, in the order they run. A run is two sessions of the server: the
    /// first saves the world, the second is started on what was saved. A third is started
    /// only on demand.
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
                new SignalSessionTest(),
                new SettingsTest(false),
                new ReportTest(),
                new PlanetSurfaceTest(),
                new ContentFilesTest(),
                new ExampleContentTest(),
                new OwnerFactionTest(),
                new PrefabDataTest(),
                new PrefabMeasuresTest(),
                new PrefabLoaderTest(),
                new PlaceholdersTest(),
                new DirectorMeasuredTest(),
                new PiecesStandTest(),
                new PosesStandTest(),
                new ClusterPlansTest(),
                new GroundPreviewTest(),
                new PinExportTest(),
                new LiveSelectionTest(),
                new FarmSupportTest(),
                new ClustersStandTest(),
                new LoosePiecesRestTest(),
                new HoldLetsGoTest(),
                new HeldParentTest(),
                new TreesClearedTest(),
                new CommandsTest(),
                new SignalExchangeTest(),
                new TrackingTest(),
                new ClaimTest(),
                new ClaimTest(true),
                new SplitTest(),
                new SplitTest(true),
                new SplitThreeTest(),
                new RunnerBlockBudgetTest(),
                new DirectorTest(),
                new ProcessingClearsTest(),
                new LootWorldTest(),
                new LootDatapadsTest(),
                new LootFilledTest(),
                new LootInterruptedTest(),
                new LootNotAfterLoadFirstTest(),
                new TableSavedFirstTest(),
                new PositionsPreciseTest(),
                new SessionHandoverSaveTest(),
                new HalfClusterSavedFirstTest(),
            };
        }

        /// <summary>
        /// The cases of the second session, on the world the first one saved. The cluster
        /// saved half placed is looked at before table-saved: it is checked as the load left
        /// it, and its ticks put the clock well past the load before table-saved asks when
        /// the record without a world ended. Nothing takes a cluster id before table-saved
        /// checks the next id as the load left it, so the spawn in this session comes after it.
        /// The last case saves: until it, nothing in this session does.
        /// </summary>
        public static IList<IGameTest> Second()
        {
            return new List<IGameTest>
            {
                new SessionHandoverLoadTest(),
                new HalfClusterSavedSecondTest(),
                new PositionsReloadedTest(),
                new TableSavedSecondTest(),
                new LootNotAfterLoadSecondTest(),
                new SettingsTest(true),
                new SecondSessionSpawnTest(),
                new SaveAsTest(),
            };
        }

        /// <summary>
        /// The cases of the session that <c>Run-Tests.ps1 -DamagedTable</c> starts after a
        /// whole run, on a world whose saved cluster table it has cut.
        /// </summary>
        public static IList<IGameTest> Damaged()
        {
            return new List<IGameTest>
            {
                new DamagedTableTest(),
            };
        }

        /// <summary>
        /// The cases that check a content mod in place of the tests, for
        /// <c>Check-Content.ps1</c>. They pass when they ran through: what they found over a
        /// limit is in their files, and the script judges it.
        /// </summary>
        public static IList<IGameTest> Content(ContentRequest request)
        {
            var cases = new List<IGameTest> { new ContentLoadsCheck(request) };
            if (request.Steps.Contains(ContentRequest.Measure))
                cases.Add(new ContentMeasuresCheck(request));
            if (request.Steps.Contains(ContentRequest.Places))
                cases.Add(new ContentPlacesCheck(request));
            if (request.Steps.Contains(ContentRequest.Pieces))
                cases.Add(new ContentPiecesCheck(request));
            if (request.Steps.Contains(ContentRequest.Themes))
                cases.Add(new ContentThemesCheck(request));
            if (request.Steps.Contains(ContentRequest.Clusters))
                cases.Add(new ContentClustersCheck(request));
            // The last: it saves the world, and the pieces of the others are gone by then.
            if (request.Steps.Contains(ContentRequest.Rows))
                cases.Add(new ContentRowsCase(request));
            if (request.Steps.Contains(ContentRequest.Tour))
                cases.Add(new ContentTourCase(request));
            return cases;
        }
    }
}
