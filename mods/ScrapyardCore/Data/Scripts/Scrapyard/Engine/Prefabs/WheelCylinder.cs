using System;
using VRageMath;

namespace Scrapyard.Engine.Prefabs
{
    // Geometry only. Placement uses cell dimensions. Terrain exclusion needs a
    // separate eligibility check and enough room for the whole tyre model.
    internal struct WheelCylinder
    {
        private readonly Vector3D _axle;
        private readonly double _radius, _halfWidth;

        internal WheelCylinder(MatrixD world, Vector3D localAxis, double radius, double halfWidth)
        {
            _axle = Vector3D.Normalize(Vector3D.TransformNormal(localAxis, world));
            _radius = radius;
            _halfWidth = halfWidth;
        }

        // Projection directions on an inclined deck can have non-unit length.
        internal double Extent(Vector3D axis) =>
            _halfWidth * Math.Abs(Vector3D.Dot(axis, _axle)) + _radius * Vector3D.Cross(axis, _axle).Length();

        internal static bool IncludePivot(BlockData block, bool large, BoundingBox cells, MatrixD matrix, ref BoundingBoxD bounds)
        {
            var size = block.Size;
            if (block.Type != "Wheel" || size.X <= 0 || size.Y <= 0 || size.Z <= 0 ||
                Base6Directions.GetAxis(block.Up) == Base6Directions.GetAxis(block.Forward))
                return false;

            double halfCell = (large ? GridBoxes.LargeCell : GridBoxes.SmallCell) * 0.5;
            var tyre = new WheelCylinder(matrix, (Vector3D)Base6Directions.GetIntVector(block.Up),
                Math.Min(size.X, size.Z) * halfCell, size.Y * halfCell);
            var centre = Vector3D.Transform((Vector3D)cells.Center, matrix);
            var half = new Vector3D(tyre.Extent(Vector3D.Right), tyre.Extent(Vector3D.Up), tyre.Extent(Vector3D.Backward));
            bounds.Include(centre - half);
            bounds.Include(centre + half);
            return true;
        }
    }
}
