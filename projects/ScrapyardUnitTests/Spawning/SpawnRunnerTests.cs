using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Loot;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Settings;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game.Spawning;
using Scrapyard.Game.Tracking;
using Scrapyard.UnitTests.Directing;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Spawning
{
    /// <summary>
    /// The runner outside the game: its plans with a factory that has nothing to spawn, and
    /// its spawn jobs with pieces of <see cref="FakePieceFactory"/> and a tracker on an empty
    /// table, which is made without the game.
    /// </summary>
    public class SpawnRunnerTests
    {
        private static readonly Vector3D Site = new Vector3D(0, 300, 0);

        private readonly PlanContent _content = new PlanContent();
        private readonly List<string> _log = new List<string>();
        private readonly SpawnRunner _runner;
        private readonly FakePieceFactory _starts = new FakePieceFactory();
        private readonly ClusterTracker _tracker = new ClusterTracker(new ClusterTable(), id => false);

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

        // A runner whose jobs start their pieces through _starts, with this many blocks a tick.
        private SpawnRunner Jobs(int blocksPerTick = 10, LootQueue loot = null)
        {
            var factory = new PieceFactory(null, null, _tracker);
            return new SpawnRunner(factory, _starts, _tracker, _log.Add, loot, new WorldSettings { BlocksPerTick = blocksPerTick });
        }

        // A plan of pieces named "name0", "name1", ... with these blocks, all pinned on the first.
        private static ClusterPlan Plan(string name, params int[] blocks)
        {
            var plan = new ClusterPlan();
            for (int i = 0; i < blocks.Length; i++)
                plan.Pieces.Add(new PlannedPiece { Structure = new StructureDef { Mod = "A", Id = name + i, Piece = new PieceMeasure { Blocks = blocks[i] } }, Parent = i == 0 ? -1 : 0 });
            return plan;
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
            Plan(JunkTheme.Junk(_content, carts: 600), junkGround);
            Plan(_content.Theme("Camp", PlanContent.Slot("Hut")), campGround);

            _runner.Update();

            Assert.InRange(junkGround.Calls, 1, 100);
            Assert.Equal(0, campGround.Calls);
            Assert.Equal(2, _log.Count);
        }

        // --- the clearing of trees ------------------------------------------------------------

        // A plan of one piece with a box, so that the runner clears its place. Outside the
        // game that fails: there is no planet to ask.
        private static ClusterPlan PlanWithABox()
        {
            ClusterPlan plan = Plan("Boxed", 1);
            plan.Pieces[0].Structure.Piece = PlanBuilder.Box(10, 4, 10).Build().Piece;
            plan.Pieces[0].World = MatrixD.CreateTranslation(Site);
            return plan;
        }

        [Fact]
        public void ClearingThatThrowsCostsTheClusterNothingElse()
        {
            SpawnRunner runner = Jobs();
            var done = new List<string>();
            runner.Spawn(PlanWithABox(), 5, job => done.Add(job.Cluster + " " + job.State));
            runner.Spawn(Plan("P", 1), 5, job => done.Add(job.Cluster + " " + job.State));

            for (int step = 1; step <= 3; step++)
            {
                _starts.Step = step;
                runner.Update();
            }

            Assert.Equal(new[] { "1 Done", "2 Done" }, done);
            // One line, and none for the cluster without a box.
            Assert.StartsWith("Scrapyard: error: clearing trees for cluster 1 failed and is given up: ", Assert.Single(_log));
        }

        [Fact]
        public void NoTreeIsClearedWhenTheSettingIsOff()
        {
            var factory = new PieceFactory(null, null, _tracker);
            var runner = new SpawnRunner(factory, _starts, _tracker, _log.Add, settings: new WorldSettings { ClearTrees = false });
            runner.Spawn(PlanWithABox(), 5, null);
            runner.Update();

            // Had the runner tried, the line of the test above would be here.
            Assert.Empty(_log);
        }

        // --- the spawn jobs -----------------------------------------------------------------

        [Fact]
        public void TheJobsShareOneTicksBlocks()
        {
            SpawnRunner runner = Jobs();
            var done = new List<long>();
            runner.Spawn(Plan("P", 8), 5, job => done.Add(job.Cluster));
            runner.Spawn(Plan("P", 8), 5, job => done.Add(job.Cluster));
            SpawnJob third = runner.Spawn(Plan("P", 8), 5, job => done.Add(job.Cluster));

            _starts.Step = 1;
            runner.Update();
            // 8 is under 10: the second starts too; 16 is not: the third waits.
            Assert.Equal(new[] { "P0@1", "P0@1" }, _starts.Started);
            Assert.Equal(PieceOutcome.Waiting, third.Outcomes[0]);

            // The next tick has its own blocks.
            _starts.Step = 2;
            runner.Update();
            Assert.Equal(new long[] { 1, 2 }, done);
            Assert.Equal(new[] { "P0@1", "P0@1", "P0@2" }, _starts.Started);
        }

        [Fact]
        public void AStepThatThrowsCancelsItsJobAndTheJobsAfterItGoOn()
        {
            SpawnRunner runner = Jobs();
            _starts.KeepHeldThrows("Bad0");
            var done = new List<string>();
            SpawnJob bad = runner.Spawn(Plan("Bad", 1), 5, job => done.Add(job.Cluster + " " + job.State));
            runner.Spawn(Plan("Good", 1), 5, job => done.Add(job.Cluster + " " + job.State));

            _starts.Step = 1;
            runner.Update();

            Assert.Equal(SpawnState.Failed, bad.State);
            Assert.Equal(new[] { "1 Failed" }, done);
            Assert.Equal(new[] { "Bad0@1", "Good0@1" }, _starts.Started);
            Assert.StartsWith("Scrapyard: error: a step of cluster 1, the structure 'A/Bad0' with seed 0 failed: ", _log[0]);
            Assert.Contains(_log, line => line.StartsWith("Scrapyard: cluster 1, the structure 'A/Bad0' with seed 0: not spawned: ") && line.Contains("a step failed. Check the server log."));

            _starts.Step = 2;
            runner.Update();
            Assert.Equal(new[] { "1 Failed", "2 Done" }, done);
        }

        [Fact]
        public void TheLootQueueHasTheJobBeforeItsCallbackIsCalled()
        {
            var loot = new LootQueue(new ContentRegistry(new ContentLog()), _tracker.Table, null, new LootSettings(), null);
            SpawnRunner runner = Jobs(loot: loot);
            var pending = new List<bool>();
            runner.Spawn(Plan("P", 1), 5, job => pending.Add(loot.IsPending(job.Cluster)));

            _starts.Step = 1;
            runner.Update();
            _starts.Step = 2;
            runner.Update();

            Assert.Equal(new[] { true }, pending);
        }

        [Fact]
        public void ACallbackThatThrowsIsLoggedAndTheOthersAreCalled()
        {
            SpawnRunner runner = Jobs();
            var done = new List<long>();
            runner.Spawn(Plan("P", 1), 5, job => { throw new InvalidOperationException("the first callback throws"); });
            runner.Spawn(Plan("P", 1), 5, job => done.Add(job.Cluster));

            _starts.Step = 1;
            runner.Update();
            _starts.Step = 2;
            runner.Update();

            Assert.Equal(new long[] { 2 }, done);
            string line = Assert.Single(_log);
            Assert.StartsWith("Scrapyard: error: the callback of cluster 1, the structure 'A/P0' with seed 0 failed: ", line);
            Assert.Contains("the first callback throws", line);
        }

        [Fact]
        public void ACallbackThatUnloadsTheRunnerKeepsTheJobsThatEndedWithItFromBeingCalledBack()
        {
            SpawnRunner runner = null;
            runner = Jobs();
            var done = new List<long>();
            runner.Spawn(Plan("P", 1), 5, job => { done.Add(job.Cluster); runner.Unload(); });
            runner.Spawn(Plan("P", 1), 5, job => done.Add(job.Cluster));

            _starts.Step = 1;
            runner.Update();
            _starts.Step = 2;
            runner.Update();
            runner.Update();

            Assert.Equal(new long[] { 1 }, done);
        }

        [Fact]
        public void AnUnloadCancelsEveryJobAndPlanAndCallsNoneBack()
        {
            SpawnRunner runner = Jobs(blocksPerTick: 1);
            var terrain = new FlatTerrain();
            var answers = new List<string>();
            runner.PlanAndSpawn(ClusterRoll.Roll(_content.Registry, _content.Theme("Camp", PlanContent.Slot("Hut")), PlanContent.EarthLike, 1),
                terrain, Site, 42, (plan, job, why) => answers.Add("plan"));
            SpawnJob started = runner.Spawn(Plan("P", 1), 5, job => answers.Add("started"));
            SpawnJob waiting = runner.Spawn(Plan("Q", 1), 5, job => answers.Add("waiting"));
            _tracker.Table.Open(started.Cluster, Plan("P", 1));
            _tracker.Table.Open(waiting.Cluster, Plan("Q", 1));

            _starts.Step = 1;
            runner.Update(int.MaxValue);
            runner.Unload();
            _starts.Step = 2;
            runner.Update();

            Assert.Equal(SpawnState.Failed, started.State);
            Assert.Equal(SpawnState.Failed, waiting.State);
            Assert.Equal(new[] { "P0@1" }, _starts.Started);
            Assert.Equal(new[] { "P0@1" }, _starts.Discarded);
            Assert.Equal(0, terrain.Calls);
            Assert.Empty(answers);
            // The tracker heard of both ends: neither anchor was seen, so both clusters are thrown away.
            Assert.Empty(_tracker.Table.Live);
            Assert.DoesNotContain(_log, line => line.Contains("error"));
        }

        [Fact]
        public void AnUnloadWhoseCancelOfAJobThrowsLogsItAndCancelsTheJobsAfterIt()
        {
            SpawnRunner runner = Jobs();
            _starts.DiscardThrows("Bad0");
            SpawnJob bad = runner.Spawn(Plan("Bad", 1), 5, null);
            SpawnJob good = runner.Spawn(Plan("Good", 1), 5, null);
            _tracker.Table.Open(bad.Cluster, Plan("Bad", 1));

            _starts.Step = 1;
            runner.Update();
            runner.Unload();

            Assert.Equal(SpawnState.Failed, good.State);
            Assert.Equal(new[] { "Bad0@1", "Good0@1" }, _starts.Discarded);
            string line = Assert.Single(_log);
            Assert.StartsWith("Scrapyard: error: cancelling cluster 1, the structure 'A/Bad0' with seed 0 at the unload failed: ", line);
            // Its end was told all the same.
            Assert.Empty(_tracker.Table.Live);
        }

        [Fact]
        public void AnUnloadByWhoeverHearsOfAJobsEndKeepsThatJobFromBeingCalledBack()
        {
            // The unload comes from inside the update's stepping, before the callbacks.
            SpawnRunner runner = Jobs();
            var done = new List<long>();
            runner.Spawn(Plan("P", 1), 5, job => done.Add(job.Cluster));
            _tracker.Table.Open(1, Plan("P", 1));
            _tracker.Table.ClusterEnded = record => runner.Unload();

            for (int step = 1; step <= 3; step++)
            {
                _starts.Step = step;
                runner.Update();
            }

            Assert.Empty(_tracker.Table.Live);
            Assert.Empty(done);
            Assert.Empty(_log);
        }

        [Fact]
        public void AnEndOfAJobThatThrowsIsLoggedAndTheUpdateGoesOn()
        {
            var loot = new LootQueue(new ContentRegistry(new ContentLog()), _tracker.Table, null, new LootSettings(), null);
            SpawnRunner runner = Jobs(loot: loot);
            var done = new List<long>();
            runner.Spawn(Plan("P", 1, 1), 5, job => done.Add(job.Cluster));
            runner.Spawn(Plan("Q", 1, 1), 5, job => done.Add(job.Cluster));
            _starts.Fails("P1", "it would not come");
            _starts.After("Q0", 2);

            // The first cluster ends with its job, and whoever hears of that end throws.
            _tracker.Table.Open(1, Plan("P", 1, 1));
            _tracker.Table.ClusterEnded = record => { throw new InvalidOperationException("the end throws"); };

            for (int step = 1; step <= 4; step++)
            {
                _starts.Step = step;
                runner.Update();
            }

            // The second job was stepped after the first ended in step 3.
            Assert.Equal(new[] { "P0@1", "Q0@1", "P1@2", "Q1@3" }, _starts.Started);
            Assert.Equal(new long[] { 1, 2 }, done);
            Assert.True(loot.IsPending(1));
            Assert.Equal(2, _log.Count);
            Assert.StartsWith("Scrapyard: error: ending cluster 1, the structure 'A/P0' with seed 0 failed: ", _log[0]);
            Assert.Contains("the end throws", _log[0]);
            Assert.StartsWith("Scrapyard: cluster 1, the structure 'A/P0' with seed 0: not spawned: ", _log[1]);
            Assert.Contains("it would not come", _log[1]);
        }
    }
}
