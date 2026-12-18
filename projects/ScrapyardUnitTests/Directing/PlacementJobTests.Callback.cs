using System;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Spawning;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public partial class PlacementJobTests
    {
        // --- the spawn's callback ---------------------------------------------------------

        [Fact]
        public void DoneCalledInsideSpawnEndsTheJob()
        {
            Camp();
            _spawn = (plan, owner, done) =>
            {
                SpawnJob spawned = Spawn(plan, owner, done);
                EndSpawn();
                return spawned;
            };
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(PlacementState.Spawned, job.State);
            Assert.Same(_spawnJob, job.Job);
            Assert.False(job.Spawning);
            Assert.Empty(_reservations.All);
            Assert.Single(_log, line => line.EndsWith(": spawned as cluster 12", StringComparison.Ordinal));
        }

        [Fact]
        public void DoneCalledInsideASpawnThatGivesNoJobStillCounts()
        {
            Camp();
            _spawn = (plan, owner, done) =>
            {
                Spawn(plan, owner, done);
                EndSpawn();
                return null;
            };
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(PlacementState.Spawned, job.State);
            Assert.Same(_spawnJob, job.Job);
        }

        [Fact]
        public void DoneASecondTimeChangesNothing()
        {
            Camp();
            PlacementJob job = Job();
            ToSpawn(job);
            EndSpawn();
            int lines = _log.Count;

            _spawnJob.Cancel("later");
            _done(_spawnJob);
            _done(null);

            Assert.Equal(PlacementState.Spawned, job.State);
            Assert.Null(job.Failure);
            Assert.Equal(lines, _log.Count);
        }

        [Fact]
        public void ALateFirstDoneWithoutAJobUsesTheJobSpawnGave()
        {
            Camp();
            PlacementJob job = Job();
            ToSpawn(job);
            for (int i = 0; i < 100 && _spawnJob.State == SpawnState.Running; i++)
            {
                _factory.Step++;
                _spawnJob.Step(1000);
            }

            _done(null);

            Assert.Equal(PlacementState.Spawned, job.State);
            Assert.Same(_spawnJob, job.Job);
        }
    }
}
