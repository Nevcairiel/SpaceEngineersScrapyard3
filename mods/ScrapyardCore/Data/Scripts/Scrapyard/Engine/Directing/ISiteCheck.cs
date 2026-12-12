using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using VRageMath;

namespace Scrapyard.Engine.Directing
{
    /// <summary>A place a cluster may come to, as a circle on the ground.</summary>
    public sealed class SiteCandidate
    {
        /// <summary>The placement job that asks. Its own reservation does not refuse it.</summary>
        public long Job;

        /// <summary>The identity id of the player who triggered it.</summary>
        public long Player;

        public PlanetGround Planet;
        public ThemeDef Theme;
        public Vector3D Centre;

        /// <summary>The circle's radius, in metres: the rolled radius bound, or the plan's extent once it is planned.</summary>
        public double Radius;

        /// <summary>Null until the site is planned.</summary>
        public ClusterPlan Plan;
    }

    /// <summary>
    /// One reason a cluster can't be at a place. Asked for each candidate, and again with the
    /// plan before the spawn.
    /// </summary>
    public interface ISiteCheck
    {
        /// <summary>One word for the log and the status, such as players, clusters, grids or safezones.</summary>
        string Name { get; }

        /// <summary>Null: nothing against it. Else why, in words for the log.</summary>
        string Refuse(SiteCandidate candidate);
    }
}
