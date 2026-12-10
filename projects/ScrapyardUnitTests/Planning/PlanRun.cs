using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Scrapyard.Engine.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Planning
{
    /// <summary>Runs plan jobs for tests, and prints and compares their plans.</summary>
    public static class PlanRun
    {
        /// <summary>Steps a job to its end with one budget for every step.</summary>
        public static PlanJob ToEnd(RolledCluster rolled, ITerrain terrain, Vector3D site, int budget = int.MaxValue)
        {
            var job = new PlanJob(rolled, terrain, site);
            while (job.Step(budget) == PlanState.Running)
            {
            }

            // The checker takes the bound from the plan, so here it is held against the roll.
            if (job.State == PlanState.Planned)
                Assert.Equal(rolled.RadiusBound, job.Plan.RadiusBound);
            return job;
        }

        /// <summary>
        /// A plan as text: every piece with its parent, spot and heading, then what was
        /// dropped. Numbers have 9 significant digits: the last bit of a sine is not the
        /// same on every processor.
        /// </summary>
        public static string Print(PlanJob job)
        {
            if (job.State == PlanState.Rejected)
                return "rejected: " + job.Rejection + "\n";

            var text = new StringBuilder();
            ClusterPlan plan = job.Plan;
            text.Append("seed ").Append(plan.Seed).Append(" radius ").Append(Number(plan.Radius)).Append('\n');
            for (int i = 0; i < plan.Pieces.Count; i++)
            {
                PlannedPiece piece = plan.Pieces[i];
                text.Append(i).Append(' ').Append(piece.Structure.Id).Append(' ').Append(piece.Kind).Append(" of ").Append(piece.Parent)
                    .Append(" at ").Append(Number(piece.Spot.X)).Append(' ').Append(Number(piece.Spot.Y))
                    .Append(" heading ").Append(Number(piece.Heading));
                if (piece.Line >= 0)
                    text.Append(" line ").Append(piece.Line);
                text.Append('\n');
            }

            foreach (DroppedPiece dropped in plan.Dropped)
                text.Append("dropped ").Append(dropped.Structure.Id).Append(" of ").Append(dropped.Parent).Append(": ").Append(dropped.Reason).Append('\n');
            return text.ToString();
        }

        /// <summary>Whether two jobs ended the same, to the last bit of every place.</summary>
        public static void AssertSame(PlanJob expected, PlanJob actual)
        {
            Assert.Equal(expected.State, actual.State);
            Assert.Equal(expected.Rejection, actual.Rejection);
            Assert.Equal(expected.Samples, actual.Samples);
            if (expected.State != PlanState.Planned)
                return;

            ClusterPlan a = expected.Plan, b = actual.Plan;
            Assert.Equal(a.Radius, b.Radius);
            Assert.Equal(a.Centre, b.Centre);
            Assert.Equal(a.Pieces.Count, b.Pieces.Count);
            for (int i = 0; i < a.Pieces.Count; i++)
            {
                Assert.Same(a.Pieces[i].Structure, b.Pieces[i].Structure);
                Assert.Same(a.Pieces[i].Slot, b.Pieces[i].Slot);
                Assert.Equal(a.Pieces[i].Parent, b.Pieces[i].Parent);
                Assert.Equal(a.Pieces[i].Kind, b.Pieces[i].Kind);
                Assert.Equal(a.Pieces[i].Line, b.Pieces[i].Line);
                Assert.Equal(a.Pieces[i].LineByOffset, b.Pieces[i].LineByOffset);
                Assert.Equal(a.Pieces[i].Spot, b.Pieces[i].Spot);
                Assert.Equal(a.Pieces[i].Heading, b.Pieces[i].Heading);
                Assert.Equal(a.Pieces[i].Bottom, b.Pieces[i].Bottom);
                Assert.Equal(a.Pieces[i].Footprint.Centre, b.Pieces[i].Footprint.Centre);
                Assert.Equal(a.Pieces[i].Footprint.Half, b.Pieces[i].Footprint.Half);
                Assert.Equal(a.Pieces[i].Footprint.Heading, b.Pieces[i].Footprint.Heading);
                Assert.True(a.Pieces[i].World == b.Pieces[i].World);
            }

            Assert.Equal(a.Dropped.Count, b.Dropped.Count);
            for (int i = 0; i < a.Dropped.Count; i++)
            {
                Assert.Same(a.Dropped[i].Structure, b.Dropped[i].Structure);
                Assert.Equal(a.Dropped[i].Parent, b.Dropped[i].Parent);
                Assert.Equal(a.Dropped[i].Reason, b.Dropped[i].Reason);
            }
        }

        /// <summary>
        /// Holds plans as text against the ones recorded in Planning/Recorded. When they
        /// differ, what was planned is written beside the test assembly, to be looked at
        /// and, if the change is meant, copied over the recorded text.
        /// </summary>
        public static void AssertRecorded(string name, string plans)
        {
            string file = Path.Combine(RepositoryPaths.Root, "projects", "ScrapyardUnitTests", "Planning", "Recorded", name);
            string[] expected = File.ReadAllText(file).Replace("\r\n", "\n").Split('\n');
            string[] actual = plans.Split('\n');
            int line = 0;
            while (line < expected.Length && line < actual.Length && expected[line] == actual[line])
                line++;
            if (line == expected.Length && line == actual.Length)
                return;

            string actualPath = Path.Combine(AppContext.BaseDirectory, Path.GetFileNameWithoutExtension(name) + ".Actual.txt");
            File.WriteAllText(actualPath, plans);
            Assert.Fail("The plans are not what Planning/Recorded/" + name + " says. First difference at line " + (line + 1) + ":\n  expected: "
                + (line < expected.Length ? expected[line] : "(end)") + "\n  actual:   " + (line < actual.Length ? actual[line] : "(end)")
                + "\nThe whole actual text is in " + actualPath + ". A plan only changes when a rule or the order of the random draws does: copy it over the recorded text only when that was meant.");
        }

        /// <summary>The planned pieces of a structure.</summary>
        public static List<PlannedPiece> Of(ClusterPlan plan, string id)
        {
            return plan.Pieces.FindAll(piece => piece.Structure.Id == id);
        }

        private static string Number(double value)
        {
            return value.ToString("G9", CultureInfo.InvariantCulture);
        }
    }
}
