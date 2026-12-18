using System;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.UnitTests.Planning;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public partial class PlacementJobTests
    {
        // --- what throws ---------------------------------------------------------------------

        private void AssertFailedUnexpectedly(PlacementJob job, string message)
        {
            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("failed unexpectedly: InvalidOperationException: " + message, job.Failure);
            Assert.False(job.Spawning);
            Assert.Empty(_reservations.All);
            Assert.Equal(1, Errors());
            Assert.Contains(_log, line => line.StartsWith("Scrapyard: error:", StringComparison.Ordinal) && line.Contains(message));
            Assert.Equal(0, job.Step(10000));
        }

        [Fact]
        public void ACheckThatThrows()
        {
            Camp();
            Check("grids", c => { throw new InvalidOperationException("the check throws"); });
            PlacementJob job = Job();

            Assert.Equal(1, job.Step(10000));

            AssertFailedUnexpectedly(job, "the check throws");
        }

        [Fact]
        public void ACheckThatThrowsWithThePlan()
        {
            Camp();
            Check("grids", c =>
            {
                if (c.Plan != null)
                    throw new InvalidOperationException("the check throws");
                return null;
            });
            PlacementJob job = Job();

            ToSpawn(job);

            AssertFailedUnexpectedly(job, "the check throws");
            Assert.Empty(_spawned);
        }

        [Fact]
        public void ATerrainThatThrowsAtTheGroundPoint()
        {
            Camp();
            _terrain = new TrickTerrain(new SphereTerrain(Centre, Radius)) { ThrowsAt = 1 };
            PlacementJob job = Job();

            job.Step(10000);

            AssertFailedUnexpectedly(job, "the terrain throws");
        }

        [Fact]
        public void ATerrainThatThrowsWhileItPlans()
        {
            Camp();
            _terrain = new TrickTerrain(new SphereTerrain(Centre, Radius)) { ThrowsAt = 3 };
            PlacementJob job = Job();

            job.Step(10000);

            AssertFailedUnexpectedly(job, "the terrain throws");
        }

        [Fact]
        public void FactionsThatThrow()
        {
            Camp();
            _factions.Throws = new InvalidOperationException("the factions throw");
            PlacementJob job = Job();

            job.Step(10000);

            AssertFailedUnexpectedly(job, "the factions throw");
        }

        [Fact]
        public void AThemePickThatThrows()
        {
            PlacementParts parts = Parts();
            parts.Content = null;
            var job = new PlacementJob(3, Player, 5, From, Heading, Planet(), parts);

            job.Step(10000);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.StartsWith("failed unexpectedly: NullReferenceException: ", job.Failure);
            Assert.Equal(1, Errors());
        }

        [Fact]
        public void ASpawnThatThrows()
        {
            Camp();
            _spawn = (plan, owner, done) => { throw new InvalidOperationException("the spawn throws"); };
            PlacementJob job = Job();

            ToSpawn(job);

            AssertFailedUnexpectedly(job, "the spawn throws");
        }

        [Fact]
        public void NoErrorLineInAnOrdinaryFailure()
        {
            Camp();
            Check("players", c => "no");
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void APlanJobThatThrowsKeepsTheSamplesOfTheSpotsItFinished()
        {
            ThemeDef village = Village();
            FakeCheck check = Check("players");
            _terrain = new TrickTerrain(new SphereTerrain(Centre, Radius)) { ThrowsAt = 209 };
            PlacementJob job = Job();

            int work = job.Step(500);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal(1, Errors());

            // The same plan, outside the job, a spot at a time: the plan's call 208 is the one
            // that throws (the job's call 1 was the ground point), so the spots that ended
            // within its first 207 calls are counted, as samples and as work.
            var plan = new PlanJob(ClusterRoll.Roll(_content.Registry, village, PlanContent.EarthLike, 5), new SphereTerrain(Centre, Radius), check.Asked[0].Centre);
            int finished = 0, finishedCost = 0;
            while (plan.Step(1) == PlanState.Running && plan.Samples <= 207)
            {
                finished = plan.Samples;
                finishedCost = plan.Cost;
            }

            Assert.True(finished > 100);
            Assert.Equal(1 + finished, job.Samples);
            Assert.Equal(1 + finishedCost, work);
        }

        // --- what throws after the end -----------------------------------------------------------

        [Fact]
        public void ASpawnThatCallsBackAndThenThrowsKeepsSpawned()
        {
            Camp();
            _spawn = (plan, owner, done) =>
            {
                Spawn(plan, owner, done);
                EndSpawn();
                throw new InvalidOperationException("the spawn throws late");
            };
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(PlacementState.Spawned, job.State);
            Assert.Null(job.Failure);
            Assert.Empty(_reservations.All);
            Assert.Equal(1, Errors());
            Assert.Single(_log, line => line.StartsWith("Scrapyard: error: director: job 3 for player 7: something threw after the job had ended as Spawned, and that outcome stands: ",
                StringComparison.Ordinal) && line.Contains("the spawn throws late"));
            Assert.DoesNotContain(_log, line => line.Contains("failed unexpectedly"));
        }

        [Fact]
        public void ALateDoneAfterASpawnThatThrewChangesNothing()
        {
            Camp();
            _spawn = (plan, owner, done) =>
            {
                Spawn(plan, owner, done);
                throw new InvalidOperationException("the spawn throws");
            };
            PlacementJob job = Job();
            ToSpawn(job);
            int lines = _log.Count;

            EndSpawn();

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("failed unexpectedly: InvalidOperationException: the spawn throws", job.Failure);
            Assert.Equal(lines, _log.Count);
            Assert.Empty(_reservations.All);
        }

        // --- an exception whose text throws ------------------------------------------------------

        private sealed class BadTextException : Exception
        {
            public override string Message
            {
                get { throw new InvalidOperationException("no message"); }
            }

            public override string ToString()
            {
                throw new InvalidOperationException("no text");
            }
        }

        [Fact]
        public void AnExceptionWhoseTextThrowsDoesNotLeaveStep()
        {
            Camp();
            Check("grids", c => { throw new BadTextException(); });
            PlacementJob job = Job();

            Assert.Equal(1, job.Step(10000));

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("failed unexpectedly: BadTextException", job.Failure);
            Assert.Empty(_reservations.All);
            Assert.Single(_log, line => line == "Scrapyard: error: director: job 3 for player 7 failed unexpectedly: BadTextException (its text could not be read)");
        }

        // --- an error line that calls back -------------------------------------------------------

        [Fact]
        public void AnErrorLogThatCancelsFindsTheJobFailedAlready()
        {
            Camp();
            Check("grids", c => { throw new InvalidOperationException("the check throws"); });
            PlacementJob job = null;
            _logTo = line =>
            {
                _log.Add(line);
                if (line.StartsWith("Scrapyard: error:", StringComparison.Ordinal))
                    job.Cancel("off");
            };
            job = Job();

            job.Step(10000);

            Assert.Equal("failed unexpectedly: InvalidOperationException: the check throws", job.Failure);
            Assert.Single(_log, line => line.StartsWith(Failed, StringComparison.Ordinal));
            Assert.Equal(1, Errors());

            // The job's end first, then the error line.
            Assert.StartsWith(Failed, _log[_log.Count - 2]);
            Assert.StartsWith("Scrapyard: error:", _log[_log.Count - 1]);
        }

        [Fact]
        public void AnErrorLogThatCallsTheSpawnsCallbackBackChangesNothing()
        {
            Camp();
            _spawn = (plan, owner, done) =>
            {
                Spawn(plan, owner, done);
                for (int i = 0; i < 100 && _spawnJob.State == SpawnState.Running; i++)
                {
                    _factory.Step++;
                    _spawnJob.Step(1000);
                }

                throw new InvalidOperationException("the spawn throws");
            };
            _logTo = line =>
            {
                _log.Add(line);
                if (line.StartsWith("Scrapyard: error:", StringComparison.Ordinal))
                    _done(_spawnJob);
            };
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(PieceOutcome.Added, _spawnJob.Outcomes[0]);
            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("failed unexpectedly: InvalidOperationException: the spawn throws", job.Failure);
            Assert.Single(_log, line => line.StartsWith(Failed, StringComparison.Ordinal));
            Assert.DoesNotContain(_log, line => line.Contains(": spawned as cluster"));
        }

        // --- an exception whose text calls back --------------------------------------------------

        /// <summary>An exception whose message or text calls the test back.</summary>
        private sealed class CallingException : Exception
        {
            public Action OnMessage;
            public Action OnText;

            public override string Message
            {
                get
                {
                    if (OnMessage != null)
                        OnMessage();
                    return "it calls back";
                }
            }

            public override string ToString()
            {
                if (OnText != null)
                    OnText();
                return "CallingException: it calls back";
            }
        }

        [Fact]
        public void AnExceptionWhoseMessageCancelsKeepsTheUnexpectedFailure()
        {
            Camp();
            PlacementJob job = null;
            Check("grids", c => { throw new CallingException { OnMessage = () => job.Cancel("off") }; });
            job = Job();

            job.Step(10000);

            Assert.Equal("failed unexpectedly: CallingException: it calls back", job.Failure);
            Assert.Single(_log, line => line.StartsWith(Failed, StringComparison.Ordinal));
            Assert.Single(_log, line => line == "Scrapyard: error: director: job 3 for player 7 failed unexpectedly: CallingException: it calls back");
            Assert.Empty(_reservations.All);
        }

        [Fact]
        public void AnExceptionWhoseTextCallsTheSpawnsCallbackKeepsTheUnexpectedFailure()
        {
            Camp();
            _spawn = (plan, owner, done) =>
            {
                Spawn(plan, owner, done);
                for (int i = 0; i < 100 && _spawnJob.State == SpawnState.Running; i++)
                {
                    _factory.Step++;
                    _spawnJob.Step(1000);
                }

                throw new CallingException { OnText = () => _done(_spawnJob) };
            };
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(PieceOutcome.Added, _spawnJob.Outcomes[0]);
            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("failed unexpectedly: CallingException: it calls back", job.Failure);
            Assert.DoesNotContain(_log, line => line.Contains(": spawned as cluster"));
            Assert.DoesNotContain(_log, line => line.Contains("after the job had ended"));
            Assert.Single(_log, line => line.StartsWith(Failed, StringComparison.Ordinal));
        }

        [Fact]
        public void AnExceptionWhoseMessageCallsTheSpawnsCallbackKeepsTheUnexpectedFailure()
        {
            Camp();
            _spawn = (plan, owner, done) =>
            {
                Spawn(plan, owner, done);
                for (int i = 0; i < 100 && _spawnJob.State == SpawnState.Running; i++)
                {
                    _factory.Step++;
                    _spawnJob.Step(1000);
                }

                throw new CallingException { OnMessage = () => _done(_spawnJob) };
            };
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(PieceOutcome.Added, _spawnJob.Outcomes[0]);
            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("failed unexpectedly: CallingException: it calls back", job.Failure);
            Assert.DoesNotContain(_log, line => line.Contains(": spawned as cluster"));
            Assert.DoesNotContain(_log, line => line.Contains("after the job had ended"));
            Assert.Single(_log, line => line.StartsWith(Failed, StringComparison.Ordinal));
        }
    }
}
