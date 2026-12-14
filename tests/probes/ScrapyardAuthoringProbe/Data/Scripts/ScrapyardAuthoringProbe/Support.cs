using System;
using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRageMath;

namespace Scrapyard.AuthoringProbe
{
    public sealed partial class Probe
    {
        private struct Contact
        {
            public Vector3D Surface;
            public string Kind;
            public double Gap;
            public bool Wheel;
        }

        private struct Candidate
        {
            public Vector3D Centre;
            public double HalfHeight;
            public double Height;
            public bool Wheel;
        }

        // A diagnostic snapshot. Work only on request, never inside Draw.
        // Use the largest grid's axes regardless of which subgrid was clicked.
        private sealed class Survey
        {
            public IMyCubeGrid Main;
            public readonly List<IMyCubeGrid> Parts = new List<IMyCubeGrid>();
            public Vector3D Min, Max;
            public readonly List<Contact> Points = new List<Contact>();
            public int Terrain, Floor, Unknown, Wheels, Skipped, Attempts, FloorAboveTerrain;
            public bool HasStatic;
            public string Reason;
            private readonly List<IHitInfo> _hits = new List<IHitInfo>();
            private const int MaxBlocks = 8192;
            private const double Reach = 0.10;

            public string Mode
            {
                get
                {
                    if (Reason != null) return "uncertain";
                    if (HasStatic) return "ground";
                    if (Unknown > 0 || (Terrain > 0 && Floor > 0) || Terrain + Floor < 2)
                        return "uncertain";
                    return Terrain > 0 ? "ground" : "fixed";
                }
            }

            public string Summary()
            {
                if (HasStatic && Reason == null)
                    return "ground | grids " + Parts.Count + "\nStatic grid requires ground placement.";
                return Mode + " | grids " + Parts.Count + ", wheels " + Wheels + "\n"
                    + (Reason ?? ("terrain " + Terrain + ", grid " + Floor + ", other " + Unknown + ", samples " + Attempts));
            }

            public void Read(IMyCubeGrid target)
            {
                MyAPIGateway.GridGroups.GetGroup(target, GridLinkTypeEnum.Mechanical, Parts);
                if (!Parts.Contains(target) || Parts.Count > 64)
                {
                    Reason = "Missing group or more than 64 grids.";
                    return;
                }
                Main = target;
                double biggest = -1;
                foreach (var grid in Parts)
                {
                    HasStatic |= grid.IsStatic;
                    double size = ((Vector3D)grid.Max - (Vector3D)grid.Min + Vector3D.One).LengthSquared() * grid.GridSize * grid.GridSize;
                    if (size > biggest || (size == biggest && grid.EntityId < Main.EntityId))
                    {
                        Main = grid;
                        biggest = size;
                    }
                }
                var inverse = Main.WorldMatrixNormalizedInv;
                Min = new Vector3D(double.MaxValue);
                Max = new Vector3D(double.MinValue);
                foreach (var grid in Parts)
                {
                    var box = new BoundingBoxD(((Vector3D)grid.Min - new Vector3D(0.5)) * grid.GridSize,
                        ((Vector3D)grid.Max + new Vector3D(0.5)) * grid.GridSize);
                    MatrixD relative = grid.WorldMatrix * inverse;
                    for (int i = 0; i < 8; i++)
                    {
                        var p = Vector3D.Transform(box.GetCorner(i), relative);
                        Min = Vector3D.Min(Min, p);
                        Max = Vector3D.Max(Max, p);
                    }
                }
                float interference;
                Vector3D gravity = MyAPIGateway.Physics.CalculateNaturalGravityAt(Main.WorldMatrix.Translation, out interference);
                if (!(gravity.LengthSquared() > 0.01))
                {
                    Reason = "No usable natural gravity.";
                    return;
                }
                // Fixed pins cannot place a static child. Keep its box and skip support rays.
                if (HasStatic) return;
                var down = Vector3D.Normalize(gravity);
                var right = Vector3D.Cross(Main.WorldMatrix.Forward, down);
                if (right.LengthSquared() < 0.01)
                    right = Vector3D.Cross(Main.WorldMatrix.Up, down);
                right.Normalize();
                var along = Vector3D.Cross(down, right);
                var span = Max - Min;
                var centre = Vector3D.Transform((Min + Max) * 0.5, Main.WorldMatrix);
                var rightSpan = Projected(span, Main.WorldMatrix, right);
                var alongSpan = Projected(span, Main.WorldMatrix, along);
                var cells = new Candidate[16];
                var wheels = new List<Candidate>();
                var blocks = new List<IMySlimBlock>();
                int remaining = MaxBlocks;
                foreach (var grid in Parts)
                {
                    blocks.Clear();
                    grid.GetBlocks(blocks, b => blocks.Count <= remaining);
                    if (blocks.Count > remaining)
                    {
                        Reason = "More than 8192 blocks. Bounds only.";
                        return;
                    }
                    remaining -= blocks.Count;
                    MatrixD m = grid.WorldMatrix;
                    foreach (var block in blocks)
                    {
                        var p = Vector3D.Transform(((Vector3D)block.Min + block.Max) * (grid.GridSize * 0.5), m);
                        var size = ((Vector3D)block.Max - (Vector3D)block.Min + Vector3D.One) * grid.GridSize;
                        var half = 0.5 * Projected(size, m, down);
                        var c = new Candidate { Centre = p, HalfHeight = half, Height = Vector3D.Dot(p - centre, down) + half,
                            Wheel = block.FatBlock is IMyWheel };
                        if (c.Wheel)
                        {
                            Wheels++;
                            if (wheels.Count < 8)
                                wheels.Add(c);
                        }
                        int index = Bin(p - centre, right, rightSpan) + 4 * Bin(p - centre, along, alongSpan);
                        if (cells[index].HalfHeight == 0 || cells[index].Height < c.Height)
                            cells[index] = c;
                    }
                }
                if (Wheels > 8)
                    Reason = "More than eight wheels. Partial samples.";
                var tested = new List<Vector3D>();
                foreach (var c in wheels)
                    Check(c, down, tested);
                foreach (var c in cells)
                    if (c.HalfHeight > 0)
                        Check(c, down, tested);
            }

            private static double Projected(Vector3D size, MatrixD m, Vector3D axis)
            {
                return size.X * Math.Abs(Vector3D.Dot(m.Right, axis))
                    + size.Y * Math.Abs(Vector3D.Dot(m.Up, axis))
                    + size.Z * Math.Abs(Vector3D.Dot(m.Backward, axis));
            }

            private static int Bin(Vector3D delta, Vector3D axis, double span)
            {
                return Math.Max(0, Math.Min(3, (int)(4 * (0.5 + Vector3D.Dot(delta, axis) / span))));
            }

            private void Check(Candidate c, Vector3D down, List<Vector3D> tested)
            {
                foreach (var point in tested)
                {
                    var d = point - c.Centre;
                    if ((d - down * Vector3D.Dot(d, down)).LengthSquared() < 0.01)
                        return;
                }
                tested.Add(c.Centre);
                Attempts++;
                var low = c.Centre + down * (c.HalfHeight + 0.65);
                _hits.Clear();
                MyAPIGateway.Physics.CastRay(low, c.Centre - down * 0.1, _hits);
                IHitInfo bottom = null;
                foreach (var hit in _hits)
                    if (Own(hit) && (bottom == null || hit.Fraction < bottom.Fraction))
                        bottom = hit;
                if (bottom == null)
                    return;

                _hits.Clear();
                var origin = c.Centre - down * (c.HalfHeight + 0.15);
                MyAPIGateway.Physics.CastRay(origin, bottom.Position + down * 0.6, _hits);
                IHitInfo nearest = null;
                IHitInfo terrain = null;
                foreach (var hit in _hits)
                {
                    if (Own(hit))
                    {
                        Skipped++;
                        continue;
                    }
                    if (hit.HitEntity is MyVoxelBase && (terrain == null || hit.Fraction < terrain.Fraction))
                        terrain = hit;
                    if (nearest == null || hit.Fraction < nearest.Fraction)
                        nearest = hit;
                }
                var sample = new Contact { Surface = bottom.Position, Kind = "clear", Wheel = c.Wheel };
                if (nearest != null)
                {
                    sample.Gap = Vector3D.Dot(nearest.Position - bottom.Position, down);
                    sample.Surface = nearest.Position;
                    var entity = nearest.HitEntity;
                    if (Math.Abs(sample.Gap) > Reach)
                        sample.Kind = "gap";
                    else if (entity is MyVoxelBase)
                    {
                        Terrain++;
                        sample.Kind = "terrain";
                    }
                    else if (entity != null && entity.GetTopMostParent() is IMyCubeGrid)
                    {
                        Floor++;
                        if (terrain != null && terrain.Fraction > nearest.Fraction)
                            FloorAboveTerrain++;
                        sample.Kind = "grid";
                    }
                    else
                    {
                        Unknown++;
                        sample.Kind = "other";
                    }
                }
                Points.Add(sample);
            }

            private bool Own(IHitInfo hit)
            {
                var grid = hit.HitEntity == null ? null : hit.HitEntity.GetTopMostParent() as IMyCubeGrid;
                return grid != null && Parts.Contains(grid);
            }
        }
    }
}
