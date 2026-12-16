using System;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    // Extents for excluding competing terrain only. Neither the exported
    // pivot nor a contact reading depends on this approximation.
    public static class SupportEnvelope
    {
        // A combined grid box can reach below every block in it. Test
        // individual cell and model boxes before choosing the clearance plane.
        public static double Lowest(LiveGroup child, Vector3D origin, Vector3D up)
        {
            double low = double.PositiveInfinity;
            foreach (var grid in child.Grids)
            {
                var height = new BoxProjection(grid.World, origin, up);
                foreach (var block in grid.Data.Blocks)
                {
                    var cells = GridBoxes.OfBlock(grid.Data, block);
                    BoundingBoxD model;
                    if (grid.RoundWheels.TryGetValue(block.Min, out model))
                    {
                        var tyre = new Tyre(grid.World, origin, block, cells, model);
                        low = Math.Min(low, Vector3D.Dot(tyre.Hub, up) - tyre.Extent(up));
                    }
                    else low = Math.Min(low, height.Minimum(cells.Min, cells.Max));
                }
                foreach (var model in grid.Models)
                    low = Math.Min(low, height.Minimum(model.Min, model.Max));
            }
            return low;
        }

        // Keep the entire search volume for voxel reads and the solid layer proof.
        public static BoundingBoxD Project(LiveGroup child, Vector3D origin, Vector3D x, Vector3D y, Vector3D z)
        {
            var result = BoundingBoxD.CreateInvalid();
            foreach (var grid in child.Grids)
            {
                var box = BoundingBoxD.CreateInvalid();
                foreach (var modelBox in grid.Models) box.Include(modelBox);
                bool any = grid.Models.Count != 0;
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
                    var tyre = new Tyre(grid.World, origin, block, cells, model);
                    var centre = Coordinates(tyre.Hub, x, y, z);
                    var half = new Vector3D(tyre.Extent(x), tyre.Extent(y), tyre.Extent(z));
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

        private struct Tyre
        {
            public readonly Vector3D Hub;
            private readonly Vector3D _axle;
            private readonly double _radius, _halfWidth;

            public Tyre(MatrixD world, Vector3D origin, BlockData block, BoundingBox cells, BoundingBoxD model)
            {
                var local = (Vector3D)cells.Center;
                Hub = Vector3D.Transform(local, world) - origin;
                var axis = (Vector3D)Base6Directions.GetIntVector(block.Up);
                _axle = Vector3D.Normalize(Vector3D.TransformNormal(axis, world));
                var reach = Vector3D.Max((Vector3D)cells.HalfExtents, Vector3D.Max(local - model.Min, model.Max - local));
                _halfWidth = Math.Abs(Vector3D.Dot(axis, reach));
                _radius = (reach - axis * Vector3D.Dot(axis, reach)).Max();
            }

            // The footprint axes on an inclined deck need not be unit vectors.
            public double Extent(Vector3D axis) =>
                _halfWidth * Math.Abs(Vector3D.Dot(axis, _axle)) + _radius * Vector3D.Cross(axis, _axle).Length();
        }
    }
}
