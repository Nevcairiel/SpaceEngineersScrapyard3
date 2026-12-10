using Scrapyard.Engine;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Tests;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Planning
{
    /// <summary>
    /// What the tests of plan jobs share: content to build structures and themes in, a
    /// terrain, and a job run to its end on it.
    /// </summary>
    public abstract class PlanJobTestBase
    {
        protected static readonly Vector3D Site = new Vector3D(0, 300, 0);

        protected readonly PlanContent Content = new PlanContent();
        protected FakeTerrain Terrain = new FlatTerrain();

        /// <summary>How many themes were made, for names that are not taken yet.</summary>
        protected int Themes;

        /// <summary>A theme of an anchor and slots around it.</summary>
        protected ThemeDef Theme(string anchor, params SlotDef[] slots)
        {
            return Content.Theme("Theme" + Themes++, PlanContent.Slot(anchor), slots);
        }

        protected RolledCluster Roll(ThemeDef theme, int seed)
        {
            return ClusterRoll.Roll(Content.Registry, theme, PlanContent.EarthLike, seed);
        }

        protected PlanJob Run(ThemeDef theme, int seed)
        {
            return PlanRun.ToEnd(Roll(theme, seed), Terrain, Site);
        }

        /// <summary>The plan, which must be one the checker finds nothing wrong with.</summary>
        protected ClusterPlan Plan(ThemeDef theme, int seed, double tolerance = 0.001)
        {
            PlanJob job = Run(theme, seed);
            Assert.Equal(PlanState.Planned, job.State);
            Assert.Null(PlanChecker.Check(job.Plan, Terrain, tolerance));
            return job.Plan;
        }

        /// <summary>A line whose first piece is scattered 10 to 12 m from its parent.</summary>
        protected static LinePlacement Around(float direction, double gapMin = 0, double gapMax = 0)
        {
            return new LinePlacement { Distance = new FloatRange(10, 12), Direction = direction, Gap = new FloatRange(gapMin, gapMax) };
        }

        /// <summary>A line whose first piece stands at an offset from its parent.</summary>
        protected static LinePlacement From(float x, float z, float? yaw, float direction, double gapMin = 0, double gapMax = 0)
        {
            return new LinePlacement { Offset = new Vector3(x, 0, z), Yaw = yaw, Direction = direction, Gap = new FloatRange(gapMin, gapMax) };
        }

        /// <summary>A slot for a line of exactly so many pieces.</summary>
        protected static SlotDef Row(string id, LinePlacement line, int count = 5, float spacing = 0, bool required = false)
        {
            return PlanContent.Slot(id, line, count, count, spacing: spacing, required: required);
        }
    }
}
