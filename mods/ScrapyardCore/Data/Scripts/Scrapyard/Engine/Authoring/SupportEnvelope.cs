using System;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    // Extents for excluding competing terrain only. Neither the exported
    // pivot nor a contact reading depends on this approximation.
    public static class SupportEnvelope
    {
        public static BoundingBoxD Project(LiveGroup child, Vector3D origin, Vector3D x, Vector3D y, Vector3D z)
        {
            var result = BoundingBoxD.CreateInvalid();
            foreach (var grid in child.Grids)
            {
                var box = grid.Models ?? BoundingBoxD.CreateInvalid();
                bool any = grid.Models.HasValue;
                foreach (var block in grid.Data.Blocks)
                {
                    var cells = GridBoxes.OfBlock(grid.Data, block);
                    BoundingBoxD model;
                    if (!grid.RoundWheels.TryGetValue(block.Min, out model))
                    {
                        box.Include(cells.Min);
                        box.Include(cells.Max);
                        any = true;
                        continue;
                    }
                    var local = (Vector3D)cells.Center;
                    var hub = Vector3D.Transform(local, grid.World) - origin;
                    var centre = Coordinates(hub, x, y, z);
                    var axis = (Vector3D)Base6Directions.GetIntVector(block.Up);
                    var axle = Vector3D.Normalize(Vector3D.TransformNormal(axis, grid.World));
                    var reach = Vector3D.Max((Vector3D)cells.HalfExtents, Vector3D.Max(local - model.Min, model.Max - local));
                    var radial = reach - axis * Vector3D.Dot(axis, reach);
                    double radius = radial.Max(), width = Math.Abs(Vector3D.Dot(axis, reach));
                    var half = new Vector3D(Extent(x, axle, radius, width), Extent(y, axle, radius, width),
                        Extent(z, axle, radius, width));
                    result.Include(centre - half);
                    result.Include(centre + half);
                }
                if (any)
                    for (int i = 0; i < 8; i++)
                        result.Include(Coordinates(Vector3D.Transform(box.GetCorner(i), grid.World) - origin, x, y, z));
            }
            return result;
        }

        private static Vector3D Coordinates(Vector3D v, Vector3D x, Vector3D y, Vector3D z) =>
            new Vector3D(Vector3D.Dot(v, x), Vector3D.Dot(v, y), Vector3D.Dot(v, z));

        // A cylinder contributes the projection of its axle and of its
        // circular end. The footprint axes on an inclined deck need not be unit vectors.
        private static double Extent(Vector3D axis, Vector3D axle, double radius, double halfWidth) =>
            halfWidth * Math.Abs(Vector3D.Dot(axis, axle)) + radius * Vector3D.Cross(axis, axle).Length();
    }
}
