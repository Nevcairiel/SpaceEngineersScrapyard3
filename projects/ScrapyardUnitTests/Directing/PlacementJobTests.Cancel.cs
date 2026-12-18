using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public partial class PlacementJobTests
    {
        // --- Cancel ------------------------------------------------------------------------

        [Fact]
        public void CancelWhileItPlans()
        {
            Camp();
            PlacementJob job = Job();
            job.Step(1);
            Assert.NotEmpty(_reservations.All);
            int lines = _log.Count;

            job.Cancel("the director was switched off");

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("the director was switched off", job.Failure);
            Assert.Empty(_reservations.All);
            Assert.Equal(lines + 1, _log.Count);
            Assert.Equal("Scrapyard: director: job 3 for player 7: failed: the director was switched off", _log.Last());
            Assert.Equal(0, job.Step(10000));
            Assert.Empty(_spawned);
        }

        [Fact]
        public void CancelWhileItPicksCandidates()
        {
            Camp();
            Check("players", c => "no");
            PlacementJob job = Job();
            job.Step(10000);

            job.Cancel("stop");

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("stop", job.Failure);
            Assert.Single(_log, line => line.StartsWith(Failed, StringComparison.Ordinal));
        }

        [Fact]
        public void CancelBeforeTheFirstStep()
        {
            Camp();
            PlacementJob job = Job();

            job.Cancel("stop");

            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("stop", job.Failure);
            Assert.Null(job.Theme);
            Assert.Equal(new[] { "Scrapyard: director: job 3 for player 7: failed: stop" }, _log);
            Assert.Equal(0, job.Step(10000));
            Assert.Equal(0, _terrain.Calls);
        }

        [Fact]
        public void CancelWhileItSpawnsDoesNothing()
        {
            Camp();
            PlacementJob job = Job();
            ToSpawn(job);
            int lines = _log.Count;

            job.Cancel("stop");

            Assert.Equal(PlacementState.Running, job.State);
            Assert.True(job.Spawning);
            Assert.NotEmpty(_reservations.All);
            Assert.Equal(lines, _log.Count);

            EndSpawn();
            Assert.Equal(PlacementState.Spawned, job.State);
        }

        [Fact]
        public void CancelAfterTheEndDoesNothing()
        {
            Camp();
            PlacementJob job = Job();
            ToSpawn(job);
            EndSpawn();
            int lines = _log.Count;

            job.Cancel("stop");

            Assert.Equal(PlacementState.Spawned, job.State);
            Assert.Null(job.Failure);
            Assert.Equal(lines, _log.Count);
        }

        [Fact]
        public void CancelWithoutAReason()
        {
            Camp();
            PlacementJob job = Job();

            job.Cancel(null);

            Assert.Equal("it was cancelled", job.Failure);
        }

        // --- cancelled from within what the job calls ------------------------------------

        private void AssertCancelledFromWithin(PlacementJob job)
        {
            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal("off", job.Failure);
            Assert.Empty(_reservations.All);
            Assert.Empty(_spawned);
            Assert.Single(_log, line => line.StartsWith(Failed, StringComparison.Ordinal));
            Assert.Equal(0, Errors());
            Assert.Equal(0, job.Step(10000));
            Assert.Empty(_reservations.All);
        }

        [Fact]
        public void ACheckThatCancelsAtACandidate()
        {
            Camp();
            PlacementJob job = null;
            Check("players", c =>
            {
                job.Cancel("off");
                return null;
            });
            FakeCheck after = Check("grids");
            job = Job();

            ToSpawn(job);

            AssertCancelledFromWithin(job);
            Assert.Empty(after.Asked);
            Assert.Equal(1, job.Candidates);
        }

        [Fact]
        public void ACheckThatCancelsAtTheReCheck()
        {
            Camp();
            PlacementJob job = null;
            Check("players", c =>
            {
                if (c.Plan != null)
                    job.Cancel("off");
                return null;
            });
            job = Job();

            ToSpawn(job);

            AssertCancelledFromWithin(job);
        }

        [Fact]
        public void ALogThatCancelsAtTheThemeLine()
        {
            Camp();
            PlacementJob job = null;
            _logTo = line =>
            {
                _log.Add(line);
                if (line.Contains(": the theme '"))
                    job.Cancel("off");
            };
            job = Job();

            ToSpawn(job);

            AssertCancelledFromWithin(job);
            Assert.Equal(0, _terrain.Calls);
        }

        [Fact]
        public void ALogThatCancelsAtTheSpawningLineFindsAJobThatSpawns()
        {
            Camp();
            PlacementJob job = null;
            _logTo = line =>
            {
                _log.Add(line);
                if (line.Contains(": spawning the theme '"))
                    job.Cancel("off");
            };
            job = Job();

            ToSpawn(job);

            Assert.True(job.Spawning);
            Assert.Single(_spawned);
            EndSpawn();
            Assert.Equal(PlacementState.Spawned, job.State);
        }

        [Fact]
        public void ATerrainThatCancels()
        {
            Camp();
            PlacementJob job = null;
            var terrain = new TrickTerrain(new SphereTerrain(Centre, Radius));
            terrain.NoNumber = call =>
            {
                if (call == 1)
                    job.Cancel("off");
                return false;
            };
            _terrain = terrain;
            FakeCheck check = Check("players");
            job = Job();

            ToSpawn(job);

            AssertCancelledFromWithin(job);
            Assert.Empty(check.Asked);
        }

        [Fact]
        public void ACancelFromWithinThePlannerStopsAfterThatSpot()
        {
            ThemeDef village = Village();
            FakeCheck check = Check("players");
            PlacementJob job = null;
            var terrain = new TrickTerrain(new SphereTerrain(Centre, Radius));
            terrain.NoNumber = call =>
            {
                if (call == 2)
                    job.Cancel("off");
                return false;
            };
            _terrain = terrain;
            job = Job();

            job.Step(10000);

            // The first spot of the plan, taken alone; the plan has many more.
            var plan = new PlanJob(ClusterRoll.Roll(_content.Registry, village, PlanContent.EarthLike, 5), new SphereTerrain(Centre, Radius), check.Asked[0].Centre);
            plan.Step(1);
            int first = plan.Samples;
            for (int i = 0; i < 10; i++)
                Assert.Equal(PlanState.Running, plan.Step(1));
            Assert.Equal(1 + first, terrain.Calls);
            Assert.Equal("off", job.Failure);
            Assert.Equal(0, Errors());
        }

        // The ground point of the village's first candidate with seed 5.
        private static Vector3D VillageSite()
        {
            var tests = new PlacementJobTests();
            tests.Village();
            FakeCheck check = tests.Check("players");
            tests.Job().Step(1);
            return check.Asked[0].Centre;
        }

        [Fact]
        public void ATerrainThatThrowsAfterACancelWithinThePlannerIsNotAskedAgain()
        {
            ThemeDef village = Village();
            FakeCheck check = Check("players");
            PlacementJob job = null;
            var plan = new PlanJob(ClusterRoll.Roll(_content.Registry, village, PlanContent.EarthLike, 5), new SphereTerrain(Centre, Radius), VillageSite());
            plan.Step(1);
            var terrain = new TrickTerrain(new SphereTerrain(Centre, Radius)) { ThrowsAt = 2 + plan.Samples };
            terrain.NoNumber = call =>
            {
                if (call == 2)
                    job.Cancel("off");
                return false;
            };
            _terrain = terrain;
            job = Job();

            job.Step(10000);

            Assert.Equal("off", job.Failure);
            Assert.Equal(0, Errors());
            Assert.Single(_log, line => line.StartsWith(Failed, StringComparison.Ordinal));
        }

        /// <summary>A check whose name is asked for calls the test back.</summary>
        private sealed class NamingCheck : ISiteCheck
        {
            public Action Named;

            public string Name
            {
                get
                {
                    if (Named != null)
                        Named();
                    return "named";
                }
            }

            public string Refuse(SiteCandidate candidate)
            {
                return null;
            }
        }

        [Fact]
        public void ANameThatCancelsWhileTheSummaryIsWrittenKeepsTheCancel()
        {
            Camp();
            _settings.MaxCandidatesPerJob = 0;
            PlacementJob job = null;
            _checks.Add(new NamingCheck { Named = () => job.Cancel("off") });
            job = Job();

            job.Step(10000);

            Assert.Equal("off", job.Failure);
            Assert.Single(_log, line => line.StartsWith(Failed, StringComparison.Ordinal));
        }

        [Fact]
        public void FactionsThatCancel()
        {
            Camp();
            PlacementJob job = null;
            _factions.Asked = () => job.Cancel("off");
            job = Job();

            job.Step(10000);

            Assert.Equal("off", job.Failure);
            Assert.Single(_log, line => line.StartsWith(Failed, StringComparison.Ordinal));
            Assert.Equal(0, _terrain.Calls);
            Assert.Empty(_reservations.All);
        }

        // --- a step from within a step -----------------------------------------------------------

        [Fact]
        public void AStepFromWithinAStepDoesNothing()
        {
            Camp();
            PlacementJob job = null;
            var inner = new List<string>();
            _logTo = line =>
            {
                _log.Add(line);
                if (line.Contains(": the theme '"))
                    inner.Add("theme " + job.Step(10000));
                if (line.Contains(": spawning the theme '"))
                    inner.Add("spawning " + job.Step(10000));
            };
            job = Job();

            ToSpawn(job);

            Assert.Equal(new[] { "theme 0", "spawning 0" }, inner);
            Assert.Single(_spawned);
            Assert.Equal(1, job.Candidates);
            Assert.True(job.Spawning);
        }
    }
}
