using System;
using Scrapyard.Engine.Directing;

namespace Scrapyard.Tests.Content
{
    /// <summary>How a job that spawns nothing has ended. It fails in every case, so its words tell which.</summary>
    public static class JobEnd
    {
        /// <summary>It had a plan and handed it over.</summary>
        public static bool WithPlan(PlacementJob job)
        {
            return Failed(job, "the spawn was not started");
        }

        /// <summary>
        /// It found no site: every candidate was refused, or the plan was. A tall piece can
        /// reach nearer to the player than the level circle its site was asked for with.
        /// Whatever else ends a job is no matter of the ground.
        /// </summary>
        public static bool WithoutSite(PlacementJob job)
        {
            return Failed(job, "no site in ") || Failed(job, "the site was no longer free");
        }

        private static bool Failed(PlacementJob job, string how)
        {
            return job.State == PlacementState.Failed && !job.PrivateFailure && job.Failure.StartsWith(how, StringComparison.Ordinal);
        }
    }
}
