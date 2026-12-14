using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Game.Spawning;
using Scrapyard.UnitTests.Directing;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Spawning
{
    /// <summary>
    /// The runner's plans, as far as they run outside the game: a factory with nothing to
    /// spawn, and no tracker, which only a plan that ends planned would reach. Its spawn
    /// jobs can't be had here: making one asks the tracker for an id, and the tracker
    /// can't be made without the game.
    /// </summary>
    public class SpawnRunnerTests
    {
        private static readonly Vector3D Site = new Vector3D(0, 300, 0);

        private readonly PlanContent _content = new PlanContent();
        private readonly List<string> _log = new List<string>();
        private readonly SpawnRunner _runner;

        public SpawnRunnerTests()
        {
            _content.Structure("Hut", PlanBuilder.Box(10, 4, 10).Static().Limits(20, 0.5f));
            var factory = new PieceFactory(null, null, null);
            _runner = new SpawnRunner(factory, factory, null, line => _log.Add(line));
        }

        private void Plan(ThemeDef theme, FakeTerrain terrain)
        {
            _runner.PlanAndSpawn(ClusterRoll.Roll(_content.Registry, theme, PlanContent.EarthLike, 1), terrain, Site, 42, (plan, job, why) => { });
        }

        [Fact]
        public void DirectorWorkComesOutOfTheConfiguredSampleBudget()
        {
            var factory = new PieceFactory(null, null, null);
            var runner = new SpawnRunner(factory, factory, null, _log.Add, settings:
                new Scrapyard.Engine.Settings.WorldSettings { SamplesPerTick = 3 });
            var terrain = new FlatTerrain();
            var theme = _content.Theme("Camp", PlanContent.Slot("Hut"));
            runner.PlanAndSpawn(ClusterRoll.Roll(_content.Registry, theme, PlanContent.EarthLike, 1),
                terrain, Site, 42, (plan, job, why) => { });
            runner.Update(3);
            Assert.Equal(0, terrain.Calls);
            runner.Update(2);
            Assert.True(terrain.Calls > 0);
        }

        [Fact]
        public void APlanWhoseSpotsTakeNoSampleUsesUpTheTicksSamplesAllTheSame()
        {
            // The junk's 600 carts after the first take no sample: its first step reaches
            // the budget with the hut's samples alone.
            var junkGround = new FlatTerrain();
            var campGround = new FlatTerrain();
            Plan(PlacementJobTests.Junk(_content, carts: 600), junkGround);
            Plan(_content.Theme("Camp", PlanContent.Slot("Hut")), campGround);

            _runner.Update();

            Assert.InRange(junkGround.Calls, 1, 100);
            Assert.Equal(0, campGround.Calls);
            Assert.Equal(2, _log.Count);
        }
    }
}
