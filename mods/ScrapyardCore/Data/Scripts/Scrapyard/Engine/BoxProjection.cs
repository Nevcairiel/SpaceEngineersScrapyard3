using VRageMath;

namespace Scrapyard.Engine
{
    /// <summary>
    /// Project local boxes onto one world axis. Use the same origin and axis
    /// for different grids to compare intervals. A unit axis gives metres.
    /// </summary>
    public struct BoxProjection
    {
        private readonly Vector3D _axis;
        private readonly double _offset;

        public BoxProjection(MatrixD localToWorld, Vector3D origin, Vector3D axis)
        {
            // Transform the direction once per grid, keeping large positions out of the dot products.
            _axis = Vector3D.TransformNormal(axis, MatrixD.Transpose(localToWorld.GetOrientation()));
            _offset = Vector3D.Dot(localToWorld.Translation - origin, axis);
        }

        // Each coordinate independently selects the corner furthest along the axis.
        private double Extreme(Vector3D negative, Vector3D positive)
        {
            return _offset + Vector3D.Dot(_axis, new Vector3D(
                _axis.X < 0 ? negative.X : positive.X,
                _axis.Y < 0 ? negative.Y : positive.Y,
                _axis.Z < 0 ? negative.Z : positive.Z));
        }

        public double Minimum(Vector3D min, Vector3D max) => Extreme(max, min);
        public double Maximum(Vector3D min, Vector3D max) => Extreme(min, max);
    }
}
