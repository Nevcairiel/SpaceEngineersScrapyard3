using System;
using System.Collections.Generic;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    public interface ISupportRays
    {
        void Cast(Vector3D start, Vector3D end, List<SurfaceHit> hits);
    }

    public enum SupportKind { Uncertain, Floor, Terrain }

    /// <summary>One survey of the current child. Every column is distinct, including the wheels.</summary>
    public sealed class Support
    {
        // Measured terrain gaps up to 85 mm. The controlled deck differed from the
        // requested gap by about 2 mm. Keep a dead band on both sides of 100 mm.
        public const double Reach = 0.1, Noise = 0.003;
        private const int Minimum = 2;
        public int Samples, Floor, Terrain;
        public long Body;
        public double? MinGap, MaxGap;
        public string Failure;
        public bool NoGravity;
        public SupportKind Kind
        {
            get
            {
                if (Failure != null || Floor + Terrain < Minimum || (Floor != 0 && Terrain != 0)) return SupportKind.Uncertain;
                return Floor != 0 ? SupportKind.Floor : SupportKind.Terrain;
            }
        }

        private struct Column
        {
            public Vector3D Centre;
            public double Half, Depth;
        }

        private readonly List<SurfaceHit> _hits = new List<SurfaceHit>();
        private readonly List<Column> _columns = new List<Column>();

        public static Support Read(LiveGroup group, Vector3D down, ISupportRays rays)
        {
            var result = new Support();
            if (!PiecePose.Unit(down))
            {
                result.NoGravity = true;
                result.Failure = "No usable natural gravity.";
            }
            else result.Survey(group, down, rays);
            return result;
        }

        private void Survey(LiveGroup group, Vector3D down, ISupportRays rays)
        {
            var main = group.Grids[0];
            foreach (var grid in group.Grids)
                if (grid.Data.Blocks.Count > main.Data.Blocks.Count) main = grid;
            var basis = main.World;
            Vector3D right = Vector3D.Cross(basis.Forward, down);
            if (right.LengthSquared() < 0.01) right = Vector3D.Cross(basis.Up, down);
            right.Normalize();
            Vector3D along = Vector3D.Cross(down, right);
            var extent = BoundingBoxD.CreateInvalid();
            foreach (var grid in group.Grids)
            {
                foreach (var block in grid.Data.Blocks)
                {
                    var box = GridBoxes.OfBlock(grid.Data, block);
                    Vector3D p = Vector3D.Transform((Vector3D)box.Center, grid.World) - basis.Translation;
                    var centre = new Vector3D(Vector3D.Dot(p, right), 0, Vector3D.Dot(p, along));
                    Vector3D size = box.Size;
                    var half = new Vector3D(Half(size, grid.World, right), 0, Half(size, grid.World, along));
                    extent.Include(centre - half);
                    extent.Include(centre + half);
                }
            }

            var bins = new Column[16];
            int wheels = 0;
            foreach (var grid in group.Grids)
            {
                foreach (var block in grid.Data.Blocks)
                {
                    var box = GridBoxes.OfBlock(grid.Data, block);
                    Vector3D p = Vector3D.Transform((Vector3D)box.Center, grid.World);
                    Vector3D delta = p - basis.Translation;
                    double half = Half(box.Size, grid.World, down);
                    var column = new Column { Centre = p, Half = half, Depth = Vector3D.Dot(delta, down) + half };
                    if (grid.Wheels.Contains(block.Min))
                    {
                        if (++wheels > 8) { Failure = "More than eight wheels."; return; }
                        _columns.Add(column);
                    }
                    int index = Bin(Vector3D.Dot(delta, right), extent.Min.X, extent.Size.X)
                        + 4 * Bin(Vector3D.Dot(delta, along), extent.Min.Z, extent.Size.Z);
                    if (bins[index].Half == 0 || column.Depth > bins[index].Depth) bins[index] = column;
                }
            }
            foreach (var bin in bins) if (bin.Half > 0) _columns.Add(bin);
            SeparateColumns(down);
            foreach (var c in _columns) Sample(group, c, down, rays);
            if (Floor > 0 && Terrain > 0) Failure = "Both grid and terrain support.";
            else if (Failure == null && Floor + Terrain < Minimum) Failure = "Too few independent contacts.";
        }

        private static int Bin(double value, double min, double size)
        {
            return Math.Max(0, Math.Min(3, (int)(4 * (value - min) / size)));
        }

        private static double Half(Vector3D size, MatrixD world, Vector3D axis)
        {
            return 0.5 * (size.X * Math.Abs(Vector3D.Dot(world.Right, axis))
                + size.Y * Math.Abs(Vector3D.Dot(world.Up, axis)) + size.Z * Math.Abs(Vector3D.Dot(world.Backward, axis)));
        }

        // A low block may overlap two wheel columns which do not overlap one
        // another. Choose lowest first, keeping wheel priority on equal depths.
        private void SeparateColumns(Vector3D down)
        {
            for (int j = 0; j < _columns.Count; j++)
            {
                int lowest = j;
                for (int k = j + 1; k < _columns.Count; k++)
                    if (_columns[k].Depth > _columns[lowest].Depth) lowest = k;
                var column = _columns[lowest];
                _columns.RemoveAt(lowest);
                _columns.Insert(j, column);
                for (int k = _columns.Count - 1; k > j; k--)
                {
                    var delta = _columns[k].Centre - column.Centre;
                    var horizontal = delta - down * Vector3D.Dot(delta, down);
                    if (horizontal.LengthSquared() < 0.01) _columns.RemoveAt(k);
                }
            }
        }

        private bool Cast(ISupportRays rays, Vector3D start, Vector3D end)
        {
            _hits.Clear();
            rays.Cast(start, end, _hits);
            if (_hits.Count > SelectionRay.MaxHits) return false;
            foreach (var hit in _hits)
                if (!SelectionRay.Valid(hit, start, end)) return false;
            return true;
        }

        private void Sample(LiveGroup group, Column c, Vector3D down, ISupportRays rays)
        {
            Samples++;
            Vector3D low = c.Centre + down * (c.Half + 0.65);
            if (!Cast(rays, low, c.Centre - down * 0.1)) { Failure = "Invalid underside cast."; return; }
            SurfaceHit bottom = default(SurfaceHit);
            foreach (var hit in _hits)
                if (hit.Kind == SurfaceKind.Grid && group.Contains(hit.Id) && (bottom.Id == 0 || hit.Fraction < bottom.Fraction))
                    bottom = hit;
            if (bottom.Id == 0) { Failure = "A sample missed the underside of this build."; return; }

            // Start above the contact window so we can detect a deck overlapping
            // the underside. Seeing terrain through that deck cannot prove ground support.
            if (!Cast(rays, bottom.Point - down * 0.15, bottom.Point + down)) { Failure = "Invalid support cast."; return; }
            double best = double.MaxValue;
            SurfaceHit support = default(SurfaceHit);
            bool measuredGap = false;
            foreach (var hit in _hits)
            {
                if (hit.Kind == SurfaceKind.Grid && group.Contains(hit.Id)) continue;
                double gap = Vector3D.Dot(hit.Point - bottom.Point, down);
                if (gap > Reach + Noise) { measuredGap = true; continue; }
                if (gap < -Reach - Noise)
                {
                    if (hit.Kind != SurfaceKind.Grid && hit.Kind != SurfaceKind.Terrain) continue;
                    Failure = "A grid or terrain overlaps the underside beyond the contact limit.";
                    return;
                }
                if (gap >= best) continue;
                best = gap;
                support = hit;
            }
            if (best == double.MaxValue)
            {
                if (!measuredGap) Failure = "A sample found no surface within 1 m below this build.";
                return;
            }
            if (!MinGap.HasValue || best < MinGap.Value) MinGap = best;
            if (!MaxGap.HasValue || best > MaxGap.Value) MaxGap = best;
            if (Math.Abs(best) >= Reach - Noise) { Failure = "Contact at the measurement limit."; return; }
            foreach (var hit in _hits)
            {
                if (hit.Kind == SurfaceKind.Grid && group.Contains(hit.Id)) continue;
                if (Math.Abs(Vector3D.Dot(hit.Point - bottom.Point, down) - best) > Noise) continue;
                if (support.Kind != hit.Kind || (hit.Kind == SurfaceKind.Terrain && support.Id != hit.Id))
                {
                    Failure = "Tied support surfaces.";
                    return;
                }
            }
            if (support.Kind == SurfaceKind.Grid && support.Id != 0) Floor++;
            else if (support.Kind == SurfaceKind.Terrain && support.Id != 0)
            {
                if (Body != 0 && Body != support.Id) Failure = "Different terrain bodies.";
                Body = support.Id;
                Terrain++;
            }
            else Failure = "Unknown support surface.";
        }
    }
}
