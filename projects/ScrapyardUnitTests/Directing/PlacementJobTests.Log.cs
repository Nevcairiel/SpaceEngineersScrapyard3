using System;
using System.Linq;
using System.Reflection;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public partial class PlacementJobTests
    {
        // --- the log -----------------------------------------------------------------------

        [Fact]
        public void TheLogHasTheThemeTheSpawnAndTheEnd()
        {
            Camp();
            PlacementJob job = Job(seed: 9);

            ToSpawn(job);
            EndSpawn();

            Assert.Equal(new[]
            {
                "Scrapyard: director: job 3 for player 7: the theme 'T/Camp' with seed 9",
                "Scrapyard: director: job 3 for player 7: spawning the theme 'T/Camp' with seed 9 at " + G17(_spawned[0].Site),
                "Scrapyard: director: job 3 for player 7: spawned as cluster 12",
            }, _log);
        }

        [Fact]
        public void AFailureIsLoggedWithItsReason()
        {
            Camp(owner: "GONE");
            PlacementJob job = Job();

            job.Step(10000);

            Assert.Equal(new[]
            {
                "Scrapyard: director: job 3 for player 7: the theme 'T/Camp' with seed 5",
                "Scrapyard: director: job 3 for player 7: failed: the faction 'GONE' that would own it does not exist in this world",
            }, _log);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        public void AJobThatSpawnsAtALaterCandidateLogsTheEarlierRejectionsBeforeItSpawns(int rejections)
        {
            Camp();
            int asked = 0;
            Check("players", c => c.Plan == null && ++asked <= rejections ? "too close" : null);
            Check("grids");
            PlacementJob job = Job(seed: 9);

            ToSpawn(job);

            Assert.Equal(rejections + 1, job.Candidates);
            Assert.Equal(new[]
            {
                "Scrapyard: director: job 3 for player 7: the theme 'T/Camp' with seed 9",
                "Scrapyard: director: job 3 for player 7: earlier rejections: players " + rejections + ", grids 0, the ground 0",
                "Scrapyard: director: job 3 for player 7: spawning the theme 'T/Camp' with seed 9 at " + G17(_spawned[0].Site),
            }, _log);
        }

        // The debug switch the session gives every job: the field is the core's own.
        private static PlacementParts TraceOff(PlacementParts parts)
        {
            typeof(PlacementParts).GetField("Trace", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(parts, (Func<bool>)(() => false));
            return parts;
        }

        [Theory]
        [InlineData(0)]
        [InlineData(2)]
        public void WithTheTraceOffAJobThatSpawnsWritesNoLine(int rejections)
        {
            // Also not the earlier rejections of a job that spawns at a later candidate.
            Camp();
            int asked = 0;
            Check("players", c => c.Plan == null && ++asked <= rejections ? "too close" : null);
            Check("grids");
            var job = new PlacementJob(3, Player, 5, From, Heading, Planet(), TraceOff(Parts()));

            ToSpawn(job);
            EndSpawn();

            Assert.Equal(rejections + 1, job.Candidates);
            Assert.Equal(PlacementState.Spawned, job.State);
            Assert.Empty(_log);
        }

        [Fact]
        public void WithTheTraceOffAJobThatFailsWritesNoLine()
        {
            Camp(owner: "GONE");
            var job = new PlacementJob(3, Player, 5, From, Heading, Planet(), TraceOff(Parts()));

            job.Step(10000);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Empty(_log);
        }

        [Fact]
        public void WithTheTraceOffAJobThatFailsUnexpectedlyStillWritesItsErrorLine()
        {
            Camp();
            Check("grids", c => { throw new InvalidOperationException("the check throws"); });
            var job = new PlacementJob(3, Player, 5, From, Heading, Planet(), TraceOff(Parts()));

            job.Step(10000);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Single(_log);
            Assert.StartsWith("Scrapyard: error: director: job 3 for player 7 failed unexpectedly: ", _log[0], StringComparison.Ordinal);
            Assert.Contains("the check throws", _log[0]);
        }

        [Fact]
        public void AnUnexpectedFailureIsReportedWithoutTheExceptionsText()
        {
            // Exception details stay on the server: the reports show a fixed sentence.
            Camp();
            Check("grids", c => { throw new InvalidOperationException("the check throws"); });
            PlacementJob job = Job();

            job.Step(10000);

            Assert.Equal("failed unexpectedly: InvalidOperationException: the check throws", job.Failure);
            Assert.Equal("Spawn failed. Check the server log.", job.ReportFailure);
        }

        [Fact]
        public void AnOrdinaryFailureIsReportedAsItIs()
        {
            Camp(owner: "GONE");
            PlacementJob job = Job();

            job.Step(10000);

            Assert.Equal("the faction 'GONE' that would own it does not exist in this world", job.Failure);
            Assert.Equal(job.Failure, job.ReportFailure);
        }

        [Fact]
        public void ALogThatThrowsLosesItsLinesAndNothingElse()
        {
            Camp();
            _logTo = line => { throw new InvalidOperationException("the log throws"); };
            PlacementJob job = Job();

            ToSpawn(job);
            EndSpawn();

            Assert.Equal(PlacementState.Spawned, job.State);
        }

        [Fact]
        public void NoLogLosesItsLinesAndNothingElse()
        {
            Camp();
            PlacementParts parts = Parts();
            parts.Log = null;
            var job = new PlacementJob(3, Player, 5, From, Heading, Planet(), parts);

            ToSpawn(job);
            EndSpawn();

            Assert.Equal(PlacementState.Spawned, job.State);
        }

        [Fact]
        public void ALogThatThrowsOnAFailingPathChangesNothingElse()
        {
            Camp(owner: "GONE");
            _logTo = line => { throw new InvalidOperationException("the log throws"); };
            PlacementJob job = Job();

            job.Step(10000);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("the faction 'GONE' that would own it does not exist in this world", job.Failure);
            Assert.Empty(_reservations.All);
        }

        [Fact]
        public void ALogThatThrowsOnTheUnexpectedPathChangesNothingElse()
        {
            Camp();
            Check("grids", c =>
            {
                if (c.Plan != null)
                    throw new InvalidOperationException("the check throws");
                return null;
            });
            _logTo = line => { throw new InvalidOperationException("the log throws"); };
            PlacementJob job = Job();

            ToSpawn(job);

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("failed unexpectedly: InvalidOperationException: the check throws", job.Failure);
            Assert.Empty(_reservations.All);
            Assert.Empty(_spawned);
        }

        [Fact]
        public void TheSpawningLineGivesTheSiteNotTheCentre()
        {
            Camp();
            int seed = 0;
            for (int s = 1; s <= 40 && seed == 0; s++)
            {
                _spawned.Clear();
                PlacementJob probe = Job(seed: s);
                ToSpawn(probe);
                if (_spawned[0].Site != _spawned[0].Centre)
                    seed = s;
            }

            Assert.NotEqual(0, seed);
            _log.Clear();
            _spawned.Clear();
            PlacementJob job = Job(seed: seed);
            ToSpawn(job);

            ClusterPlan plan = _spawned.Single();
            Assert.NotEqual(G17(plan.Site), G17(plan.Centre));
            Assert.Contains(_log, line => line.EndsWith(" at " + G17(plan.Site), StringComparison.Ordinal));
        }

        // --- a reason is one line ----------------------------------------------------------------

        [Fact]
        public void AReasonWithLineBreaksIsOneLine()
        {
            Camp();
            PlacementJob job = Job();

            job.Cancel("one\r\ntwo\nthree\rfour");

            Assert.Equal("one two three four", job.Failure);
            Assert.Equal(Failed + "one two three four", _log.Single());
        }

        [Fact]
        public void ACheckReasonAndAnExceptionMessageWithLineBreaksAreOneLine()
        {
            Camp();
            Check("grids", c => c.Plan != null ? "a grid\ncame" : null);
            PlacementJob job = Job();
            ToSpawn(job);
            Assert.Equal("the site was no longer free before the spawn: grids: a grid came", job.Failure);

            _checks.Clear();
            Check("grids", c => { throw new InvalidOperationException("line one\r\nline two"); });
            job = Job(id: 3);
            job.Step(10000);
            Assert.Equal("failed unexpectedly: InvalidOperationException: line one line two", job.Failure);

            // The error line keeps the exception's whole text.
            Assert.Contains(_log, line => line.StartsWith("Scrapyard: error:", StringComparison.Ordinal) && line.Contains("line one\r\nline two"));
        }
    }
}
