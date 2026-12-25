using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Tests.Content;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    // How the content check reads the end of a job that spawns nothing.
    public partial class PlacementJobTests
    {
        private PlacementJob Ended(ThemeDef theme = null)
        {
            if (theme == null)
                Camp();
            _spawn = (plan, owner, done) =>
            {
                _spawned.Add(plan);
                return null;
            };
            PlacementJob job = Job();
            for (int i = 0; i < 100000 && job.State == PlacementState.Running; i++)
                job.Step(10000);
            return job;
        }

        private static void Is(PlacementJob job, bool withPlan, bool withoutSite)
        {
            Assert.Equal(PlacementState.Failed, job.State);
            Assert.Equal(withPlan, JobEnd.WithPlan(job));
            Assert.Equal(withoutSite, JobEnd.WithoutSite(job));
        }

        [Fact]
        public void AJobThatHandedOverItsPlanHadOne()
        {
            Is(Ended(), true, false);
            Assert.Single(_spawned);
        }

        [Fact]
        public void AJobWhoseCandidatesAreAllRefusedHadNoSite()
        {
            Check("players", candidate => "too near");

            Is(Ended(), false, true);
        }

        [Fact]
        public void AJobWhosePlanIsRefusedHadNoSite()
        {
            // As a tall tower that stands higher than its circle is wide.
            _content.Structure("Tower", PlanBuilder.Box(10, 60, 10).Static().Limits(20, 0.5f));
            ThemeDef theme = _content.Theme("Towers", PlanContent.Slot("Tower"));
            theme.Owner = "SPRT";
            Check("players", candidate => candidate.Radius > 20 ? "too near" : null);

            PlacementJob job = Ended(theme);

            Assert.StartsWith("the site was no longer free", job.Failure);
            Is(job, false, true);
        }

        [Fact]
        public void AJobThatFailedForAnotherReasonIsNeither()
        {
            _factions.Founders.Clear();
            Is(Ended(), false, false);
        }

        [Fact]
        public void AJobThatThrewIsNeither()
        {
            // An exception can hold any words.
            Check("players", candidate => throw new System.InvalidOperationException("no site in the list"));
            Is(Ended(), false, false);
        }

        [Fact]
        public void AJobThatStillRunsIsNeither()
        {
            Camp();
            PlacementJob job = Job();
            Assert.False(JobEnd.WithPlan(job));
            Assert.False(JobEnd.WithoutSite(job));
        }
    }
}
