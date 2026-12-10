using VRageMath;

namespace Scrapyard.Engine.Planning
{
    /// <summary>
    /// The ground the planner stands pieces on. In the game it is a planet; tests use planes
    /// and balls.
    /// </summary>
    public interface ITerrain
    {
        /// <summary>
        /// How far apart samples under a piece may lie on this terrain, in metres: the finer
        /// its relief, the smaller. See <see cref="GroundSamples.StepFor"/>.
        /// </summary>
        double SampleStep { get; }

        /// <summary>The unit vector against gravity at a point.</summary>
        Vector3D UpAt(Vector3D point);

        /// <summary>
        /// The surface straight below or above a point. Asking is what planning costs: one
        /// call is one sample of the planner's budget.
        /// </summary>
        Vector3D SurfaceAt(Vector3D point);
    }
}
