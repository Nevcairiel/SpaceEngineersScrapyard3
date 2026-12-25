using System.Collections.Generic;
using System.Globalization;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Reports;
using Scrapyard.Engine.Spawning;
using VRageMath;

namespace Scrapyard.Engine.Commands
{
    /// <summary>What a spawn command answers once its cluster is placed or refused.</summary>
    public static class SpawnReply
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        /// <summary>
        /// The first row, given before anything is planned: what is to be spawned, with the
        /// seed and the place that bring the same again.
        /// </summary>
        /// <param name="pose">The pose drawn for a structure asked for, as <see cref="StructureDef.PoseText"/>. For a theme "".</param>
        public static string Start(Definition what, string pose, int seed, Vector3D site)
        {
            // 17 digits: with fewer a number does not always come back as it was.
            return what.Id + pose + " (" + what.Mod + "), seed " + seed.ToString(Invariant) + ", at " + site.X.ToString("G17", Invariant) + " "
                + site.Y.ToString("G17", Invariant) + " " + site.Z.ToString("G17", Invariant);
        }

        /// <summary>
        /// "not placed: why" when there is no plan. Otherwise what was planned, and then what
        /// was spawned: all pieces, or how many of them with the first failure. A spawn that
        /// added a piece names its cluster, whose id is the job's; one that added none names
        /// no cluster, since no record stands then.
        /// </summary>
        /// <param name="job">The plan's job; not read when there is no plan.</param>
        public static List<string> Lines(ClusterPlan plan, SpawnJob job, string rejection)
        {
            ReplySeverity severity;
            return Lines(plan, job, rejection, out severity);
        }

        public static List<string> Lines(ClusterPlan plan, SpawnJob job, string rejection, out ReplySeverity severity)
        {
            severity = ReplySeverity.Error;
            if (plan == null)
                return new List<string> { "not placed: " + ReportText.Safe(rejection) };

            int added = 0;
            foreach (PieceOutcome outcome in job.Outcomes)
            {
                if (outcome == PieceOutcome.Added)
                    added++;
            }

            int planned = plan.Pieces.Count;
            if (added > 0)
                severity = added < planned || plan.Dropped.Count > 0 ? ReplySeverity.Warning : ReplySeverity.Normal;
            string count = added == planned ? Pieces(added) : added + " of " + Pieces(planned);
            var lines = new List<string>();
            lines.Add(added == 0 ? "Spawned " + count : "Cluster #" + job.Cluster.ToString(Invariant) + " spawned (" + count + ")");
            if (plan.Dropped.Count > 0)
                lines.Add(plan.Dropped.Count + " left out");
            if (added < planned && job.Failures.Count > 0)
                lines.Add(ReportText.Safe(job.Failures[0]));
            return lines;
        }

        private static string Pieces(int count)
        {
            return count + (count == 1 ? " piece" : " pieces");
        }
    }
}
