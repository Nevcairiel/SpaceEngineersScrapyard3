using System.Collections.Generic;
using System.Globalization;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;

namespace Scrapyard.Engine.Commands
{
    /// <summary>What a spawn command answers once its cluster is placed or refused.</summary>
    public static class SpawnReply
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        /// <summary>
        /// "not placed: why" when there is no plan. Otherwise what was planned, and then what
        /// was spawned: all pieces, or how many of them with the first failure. A spawn that
        /// added a piece names its cluster, whose id is the job's; one that added none names
        /// no cluster, since no record stands then.
        /// </summary>
        /// <param name="job">The plan's job; not read when there is no plan.</param>
        public static List<string> Lines(ClusterPlan plan, SpawnJob job, string rejection)
        {
            if (plan == null)
                return new List<string> { "not placed: " + rejection };

            var lines = new List<string> { "planned " + Pieces(plan.Pieces.Count) + (plan.Dropped.Count > 0 ? ", " + plan.Dropped.Count + " left out" : "") };

            int added = 0;
            foreach (PieceOutcome outcome in job.Outcomes)
            {
                if (outcome == PieceOutcome.Added)
                    added++;
            }

            string cluster = added > 0 ? " as cluster " + job.Cluster.ToString(Invariant) : "";
            lines.Add(added == plan.Pieces.Count
                ? "spawned " + Pieces(added) + cluster
                : "spawned " + added + " of " + Pieces(plan.Pieces.Count) + cluster + (job.Failures.Count > 0 ? ": " + job.Failures[0] : ""));
            return lines;
        }

        private static string Pieces(int count)
        {
            return count + (count == 1 ? " piece" : " pieces");
        }
    }
}
