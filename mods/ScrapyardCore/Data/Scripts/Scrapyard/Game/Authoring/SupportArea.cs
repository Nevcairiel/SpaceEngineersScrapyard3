using System;
using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Prefabs;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Voxels;
using VRageMath;

namespace Scrapyard.Game.Authoring
{
    internal sealed partial class SelectionWorld
    {
        public SupportArea Nearby(LiveGroup child, BoundingBoxD bounds, Vector3D down, SurfaceHit floor)
        {
            // Include protruding models and a rim of voxel data beyond the child.
            double margin = GridBoxes.SmallCell;
            foreach (var member in child.Grids)
                if (member.Data.Large) margin = GridBoxes.LargeCell;
            double radius = bounds.HalfExtents.Length();
            var ball = new BoundingSphereD(bounds.Center, radius + margin + GridBoxes.LargeCell + 0.1);
            if (!(ball.Radius <= 64)) return null;
            var box = BoundingBoxD.CreateFromSphere(ball);
            var nearby = MyAPIGateway.Entities.GetTopMostEntitiesInBox(ref box);
            if (nearby == null || nearby.Count > 128) return null;
            var result = new SupportArea();
            var visited = new HashSet<long>();
            MyVoxelBase terrain = null;
            IMyCubeGrid deck = null;
            MyOrientedBoundingBoxD[] members = null;
            int queries = 0, remaining = LivePiece.MaxBlocks;
            foreach (var e in nearby)
            {
                if (e == null || e.Closed || e.MarkedForClose) return null;
                var voxel = e as MyVoxelBase;
                if (voxel != null)
                {
                    var root = voxel.RootVoxel;
                    if (root == null || root.Closed || root.MarkedForClose) return null;
                    if (!visited.Add(root.EntityId)) continue;
                    if (visited.Count > 4 || root.Storage == null || root.Storage.Closed || root.Storage.MarkedForClose) return null;
                    if (root.DoOverlapSphereTest((float)(radius + margin + 2.5), ball.Center))
                    {
                        terrain = root;
                        result.Terrain.Add(root.EntityId);
                    }
                }
                var grid = e as IMyCubeGrid;
                if (grid == null || child.Contains(grid.EntityId) || grid.Physics == null || !grid.Physics.Enabled) continue;
                if (grid.EntityId == floor.Id)
                {
                    result.Grids.Add(grid.EntityId);
                    deck = grid;
                    continue;
                }
                // Allow protruding models in the broad search. A cell near
                // the search sphere may still be clear of every child member.
                double pad = margin + grid.GridSize + 0.1;
                var region = new BoundingBoxD(bounds.Min - new Vector3D(pad), bounds.Max + new Vector3D(pad));
                if (!region.Intersects(grid.WorldAABB)) continue;
                if (++queries > 16 || radius + pad > 16 || remaining == 0) { result.ExtraGrids = true; continue; }
                var search = new BoundingSphereD(bounds.Center, radius + pad);
                var cells = grid.GetBlocksInsideSphere(ref search);
                if (cells == null || cells.Count > remaining / child.Grids.Count) { result.ExtraGrids = true; continue; }
                remaining -= cells.Count * child.Grids.Count;
                if (cells.Count == 0) continue;
                if (members == null)
                {
                    members = new MyOrientedBoundingBoxD[child.Grids.Count];
                    for (int i = 0; i < members.Length; i++)
                    {
                        var member = child.Grids[i];
                        var local = member.SupportBounds().Value;
                        var clearance = new Vector3D(0.1);
                        members[i] = new MyOrientedBoundingBoxD(new BoundingBoxD(local.Min - clearance,
                            local.Max + clearance), member.World);
                    }
                }
                foreach (var block in cells)
                {
                    if (!MayTouch(members, block, grid)) continue;
                    result.Grids.Add(grid.EntityId);
                    break;
                }
            }
            if (deck != null && result.Terrain.Count == 1 && terrain is MyPlanet)
                result.TerrainClear = TerrainClear(child, deck, floor, down, terrain);
            return result;
        }

        private static bool MayTouch(MyOrientedBoundingBoxD[] members, IMySlimBlock block, IMyCubeGrid grid)
        {
            double size = grid.GridSize;
            var half = new Vector3D(0.5 * size);
            var box = new BoundingBoxD((Vector3D)block.Min * size - half, (Vector3D)block.Max * size + half);
            if (block.FatBlock != null) IncludeModel(ref box, block.FatBlock);
            var occupied = new MyOrientedBoundingBoxD(box, grid.WorldMatrix);
            foreach (var member in members)
                if (member.Intersects(ref occupied)) return true;
            return false;
        }

        private static bool TerrainClear(LiveGroup child, IMyCubeGrid deck,
            SurfaceHit hit, Vector3D down, MyVoxelBase terrain)
        {
            // Clearance below the whole build is sufficient even on half blocks,
            // ramps and damaged floors. Include all actual corners on tilted decks.
            var up = -down;
            double low = SupportEnvelope.Lowest(child, hit.Point, up);
            if (double.IsNaN(low) || double.IsInfinity(low)) return false;
            var plane = hit.Point + up * low;
            var bounds = SupportEnvelope.Project(child, Vector3D.Zero, Vector3D.UnitX, Vector3D.UnitY, Vector3D.UnitZ);
            var voxel = (IMyVoxelBase)terrain;
            var origin = voxel.PositionLeftBottomCorner;
            var min = Vector3I.Floor(bounds.Min - origin - Vector3D.One);
            var max = Vector3I.Ceiling(bounds.Max - origin + Vector3D.One);
            var size = max - min + Vector3I.One;
            var full = voxel.Storage.Size;
            if (min.X < 0 || min.Y < 0 || min.Z < 0 || max.X >= full.X || max.Y >= full.Y || max.Z >= full.Z ||
                (long)size.X * size.Y * size.Z > 16384) return false;
            var data = new MyStorageData(MyStorageDataTypeFlags.Content);
            data.Resize(min, max);
            voxel.Storage.ReadRange(data, MyStorageDataTypeFlags.Content, 0, min, max);
            var start = origin + (Vector3D)min;
            if (ClearAbove(data, size, start - plane, up)) return true;
            // Only a continuous, intact layer can substitute for whole-build clearance.
            Vector3D face, normal;
            return Layer(child, deck, hit, down, low, out face, out normal) &&
                ClearAbove(data, size, start - face, normal);
        }

        internal static bool Layer(LiveGroup child, IMyCubeGrid deck, SurfaceHit hit, Vector3D down,
            double low, out Vector3D plane, out Vector3D up)
        {
            plane = up = Vector3D.Zero;
            if (Vector3D.Dot(hit.Normal, -down) < 0.96) return false;
            // Keep the original broad-box gate. A tilted deck can still separate the
            // build from uphill terrain even when every occupied box clears the hit.
            if (low >= 0 && SupportEnvelope.Project(child, hit.Point, Vector3D.Zero, -down, Vector3D.Zero).Min.Y >= 0)
                return false;
            var cell = deck.WorldToGridInteger(hit.Point - hit.Normal * 0.04);
            var centre = deck.GridIntegerToWorld(cell);
            var matrix = deck.WorldMatrix;
            var normal = Base6Directions.GetIntVector(Base6Directions.GetClosestDirection((Vector3)Vector3D.TransformNormal(hit.Normal, MatrixD.Transpose(matrix))));
            var x = normal.X == 0 ? Vector3I.Right : Vector3I.Up;
            Vector3I z;
            Vector3I.Cross(ref x, ref normal, out z);
            up = Vector3D.TransformNormal((Vector3D)normal, matrix);
            var right = Vector3D.TransformNormal((Vector3D)x, matrix);
            var forward = Vector3D.TransformNormal((Vector3D)z, matrix);
            double size = deck.GridSize;
            plane = centre + up * (0.5 * size);
            if (Vector3D.Dot(hit.Normal, up) < 0.999 || Math.Abs(Vector3D.Dot(hit.Point - plane, up)) > 0.02) return false;
            // Project along gravity onto the deck. Keep the true height in Y.
            var scale = up / Vector3D.Dot(down, up);
            var footprint = SupportEnvelope.Project(child, plane, right - scale * Vector3D.Dot(down, right),
                up, forward - scale * Vector3D.Dot(down, forward));
            if (footprint.Min.Y < -size) return false;
            int left = (int)Math.Floor((footprint.Min.X - 0.08) / size + 0.5);
            int last = (int)Math.Floor((footprint.Max.X + 0.08) / size + 0.5);
            int back = (int)Math.Floor((footprint.Min.Z - 0.08) / size + 0.5);
            int front = (int)Math.Floor((footprint.Max.Z + 0.08) / size + 0.5);
            if ((last - left + 1L) * (front - back + 1L) > 1024) return false;
            for (int i = left; i <= last; i++)
                for (int j = back; j <= front; j++)
                {
                    var block = deck.GetCubeBlock(cell + x * i + z * j);
                    if (block == null || block.HasDeformation || !block.IsFullIntegrity) return false;
                    if (!SolidCube(block)) return false;
                }
            return true;
        }

        // A point test cannot exclude an intrusion between samples. Trilinear
        // content and height are both weighted averages of the eight corners.
        // Bound the highest possible solid point in each cube by the convex hull
        // of (density, height), including all crossings of density 127.
        private static bool ClearAbove(MyStorageData data, Vector3I size, Vector3D start, Vector3D up)
        {
            var height = new double[8];
            var content = new int[8];
            for (int x = 0; x < size.X - 1; x++)
                for (int y = 0; y < size.Y - 1; y++)
                    for (int z = 0; z < size.Z - 1; z++)
                    {
                        for (int i = 0; i < 8; i++)
                        {
                            int a = x + (i & 1), b = y + ((i >> 1) & 1), c = z + (i >> 2);
                            content[i] = data.Content(a, b, c) - 127;
                            height[i] = Vector3D.Dot(start + new Vector3D(a, b, c), up) + 0.1;
                            if (content[i] >= 0 && height[i] >= 0) return false;
                        }
                        for (int i = 0; i < 8; i++)
                            if (content[i] > 0)
                                for (int j = 0; j < 8; j++)
                                    if (content[j] < 0 && height[j] >= 0 &&
                                        height[j] * content[i] >= height[i] * content[j]) return false;
                    }
            return true;
        }
    }
}
