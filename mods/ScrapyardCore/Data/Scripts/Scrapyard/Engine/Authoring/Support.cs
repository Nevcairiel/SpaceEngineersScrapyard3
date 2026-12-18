using System;
using System.Collections.Generic;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    public interface ISupportRays
    {
        void Cast(Vector3D start, Vector3D end, List<SurfaceHit> hits);
        SupportArea Nearby(LiveGroup child, BoundingBoxD bounds, Vector3D down, SurfaceHit floor);
    }

    // Independent coverage check. Empty means the search excluded that kind.
    public sealed class SupportArea
    {
        public readonly HashSet<long> Grids = new HashSet<long>();
        public readonly HashSet<long> Terrain = new HashSet<long>();
        public bool ExtraGrids, TerrainClear;
    }

    public enum SupportKind { Uncertain, Floor, Terrain }
    public enum GridSupport { Unresolved, Absent, Unique, Multiple }

    public sealed partial class Support
    {
        public const int MaxColumns = 24, MaxCasts = 72;
        private const double Tie = 0.003, TerrainOffset = 0.05;
        // A settled inverted plate penetrated a deck by 26.4 mm after a drop.
        // Include 3 mm scatter on that side only. Air gaps still stop at 8 mm.
        private const double DeckOverlap = 0.030, TerrainOverlap = 0.026;
        public int Samples, Casts, Floor, Terrain, Misses;
        public long Body;
        public double? MinGap, MaxGap;
        public string Failure;
        public bool NoGravity;
        public SupportKind Kind { get; private set; }
        public GridSupport GridEvidence { get; private set; }
        public long? SupportingGrid { get; private set; }

        private readonly List<SurfaceHit> _hits = new List<SurfaceHit>();
        private readonly List<Vector3D> _patches = new List<Vector3D>();
        private readonly HashSet<long> _floors = new HashSet<long>();
        private SurfaceHit _floor;
        private Vector3D _down, _tilt;

        public static Support Read(LiveGroup group, Vector3D down, ISupportRays rays)
        {
            var result = new Support();
            if (!PiecePose.Unit(down))
            {
                result.NoGravity = true;
                result.Failure = MeasureDetail.NoGravity;
            }
            else result.Survey(group, down, rays);
            return result;
        }

        private void Aim(Vector3D down)
        {
            _down = down;
            var side = Vector3D.Normalize(Vector3D.Cross(down, Math.Abs(down.Y) < 0.9 ? Vector3D.Up : Vector3D.Right));
            // Rays parallel to a world axis can miss whole rows on the terrain.
            _tilt = Vector3D.Normalize(down + (side + Vector3D.Cross(down, side)) * 0.01234);
        }

        private void Survey(LiveGroup group, Vector3D down, ISupportRays rays)
        {
            Aim(down);
            var columns = new SupportColumns(group, down);
            if (columns.Failure != null) { Failure = columns.Failure; return; }
            Vector3D point;
            SupportColumns.Tyre wheel;
            while (Samples < MaxColumns && columns.Next(out point, out wheel)) Sample(group, point, rays, wheel);
            if (Floor > 0 && Terrain > 0) Failure = MeasureDetail.MixedSupport;
            if (Failure != null) return;
            if (Floor + Terrain == 0)
            {
                Failure = MeasureDetail.NoContact;
                return;
            }
            var area = rays.Nearby(group, columns.Bounds, down, _floor);
            if (area == null) { Failure = MeasureDetail.MissingSurfaces; return; }
            if (Terrain > 0)
            {
                if (area.Grids.Count != 0 || area.ExtraGrids)
                { Failure = MeasureDetail.NearbyGrid; return; }
                if (area.Terrain.Count != 1 || !area.Terrain.Contains(Body))
                { Failure = MeasureDetail.UnknownTerrain; return; }
                Kind = SupportKind.Terrain;
                GridEvidence = GridSupport.Absent;
                return;
            }
            if (area.Terrain.Count != 0 && (area.Terrain.Count != 1 || !area.TerrainClear))
            { Failure = MeasureDetail.NearbyTerrain; return; }
            foreach (long id in _floors)
                if (!area.Grids.Contains(id) && (id == _floor.Id || !area.ExtraGrids))
                { Failure = MeasureDetail.UnknownFloor; return; }
            Kind = SupportKind.Floor;
            if (_floors.Count > 1) GridEvidence = GridSupport.Multiple;
            else if (!_tied && !area.ExtraGrids && area.Grids.Count == 1)
            {
                GridEvidence = GridSupport.Unique;
                SupportingGrid = _floor.Id;
            }
        }

        private bool Cast(ISupportRays rays, Vector3D start, Vector3D end)
        {
            if (Casts >= MaxCasts) return false;
            Casts++;
            _hits.Clear();
            rays.Cast(start, end, _hits);
            if (_hits.Count > SelectionRay.MaxHits) return false;
            foreach (var hit in _hits)
                if (!SelectionRay.Valid(hit, start, end)) return false;
            return true;
        }

        private void Sample(LiveGroup group, Vector3D p, ISupportRays rays, SupportColumns.Tyre wheel, bool retry = true)
        {
            Samples++;
            if (!Cast(rays, p + _down * 2, p - _down * 4)) { Failure = MeasureDetail.UndersideCast; return; }
            SurfaceHit bottom = default(SurfaceHit);
            foreach (var hit in _hits)
            {
                if (hit.Kind != SurfaceKind.Grid || !group.Contains(hit.Id)) continue;
                if (!PiecePose.Unit(hit.Normal)) { Failure = MeasureDetail.UndersideSurface; return; }
                if (bottom.Id == 0 || hit.Fraction < bottom.Fraction) bottom = hit;
            }
            if (bottom.Id == 0) { Misses++; return; }

            if (_reading != null && !OwnsUnderside(group, wheel, bottom)) return;

            SurfaceHit hit1;
            if (!First(group, rays, bottom.Point, _tilt, bottom.Point, out hit1, wheel != null && (retry || _reading != null)))
            {
                if (_reading != null && Failure == null && !_tied && IsGap(hit1, bottom.Point))
                    CheckGap(group, rays, hit1, bottom.Point);
                if (retry && wheel != null && (Samples < MaxColumns || _reading != null) && Failure == null && hit1.Id != 0 &&
                    PiecePose.Unit(hit1.Normal) && Vector3D.Dot(hit1.Normal, -_down) > 0.2)
                    Tread(group, rays, wheel, bottom.Point, hit1.Normal);
                return;
            }
            double gap = Vector3D.Dot(bottom.Point - hit1.Point, hit1.Normal);

            // Check the patch with another approach, aimed through the same external
            // point. The nearer surface must agree, even for an isolated small foot.
            var reverse = Vector3D.Normalize(_down * 2 - _tilt);
            var through = hit1.Point - reverse * (Vector3D.Dot(hit1.Point - bottom.Point, _down) / Vector3D.Dot(reverse, _down));
            SurfaceHit hit2;
            if (!First(group, rays, through, reverse, bottom.Point, out hit2)) return;
            if (hit2.Id != hit1.Id || hit2.Kind != hit1.Kind ||
                (hit1.Point - hit2.Point).LengthSquared() > 0.000025) return;
            if (_reading != null)
            {
                if (Failure == null && !_tied)
                {
                    _reading.Hit = hit1;
                    _reading.Gap = null;
                }
                return;
            }
            if (hit1.Kind == SurfaceKind.Grid)
            {
                _floors.Add(hit1.Id);
                if (_floor.Id == 0 || hit1.Id < _floor.Id) _floor = hit1;
            }
            else
            {
                if (Body != 0 && Body != hit1.Id) { Failure = MeasureDetail.MultipleTerrain; return; }
                Body = hit1.Id;
            }
            foreach (var patch in _patches)
            {
                var delta = bottom.Point - patch;
                if ((delta - _down * Vector3D.Dot(delta, _down)).LengthSquared() < 0.01)
                {
                    if (Body != 0 && _floors.Count != 0) Failure = MeasureDetail.MixedSupport;
                    return;
                }
            }
            _patches.Add(bottom.Point);
            if (hit1.Kind == SurfaceKind.Grid) Floor++;
            else Terrain++;
            if (!MinGap.HasValue || gap < MinGap.Value) MinGap = gap;
            if (!MaxGap.HasValue || gap > MaxGap.Value) MaxGap = gap;
        }

        // A wheel on a slope touches away from the hub. Measure its radius
        // from the collision surface, then aim in the rolling plane. A wide
        // tyre can also have a recessed centre between the tread bands.
        private void Tread(LiveGroup group, ISupportRays rays, SupportColumns.Tyre wheel,
            Vector3D bottom, Vector3D normal)
        {
            var axis = Vector3D.Normalize(wheel.Axle);
            var radial = normal - axis * Vector3D.Dot(normal, axis);
            if (radial.LengthSquared() < 0.04)
            {
                if (_reading != null) _reading.Gap = null;
                return;
            }
            double radius = Vector3D.Cross(bottom - wheel.Hub, axis).Length();
            var aim = wheel.Hub - Vector3D.Normalize(radial) * radius;
            var shift = aim - bottom;
            int before = _patches.Count;
            if (Vector3D.Cross(shift, _down).LengthSquared() >= 0.0004)
                SampleTread(group, aim, rays, wheel);
            if (Failure == null && before == _patches.Count && wheel.Axle.Length() > 0.5 &&
                (_reading == null || !_reading.Hit.HasValue))
                SampleTread(group, aim - wheel.Axle * 0.19, rays, wheel);
        }

        private void SampleTread(LiveGroup group, Vector3D point, ISupportRays rays, SupportColumns.Tyre wheel)
        {
            if (_reading == null)
            {
                if (Samples < MaxColumns) Sample(group, point, rays, wheel, false);
                return;
            }

            // A gap under the hub can coexist with contact on a slope.
            // Every required probe must confirm clearance. A miss, a skipped
            // retry or a conflicting reading invalidates the running minimum.
            double? previous = _reading.Gap;
            _reading.Gap = null;
            if (Samples < MaxColumns) Sample(group, point, rays, wheel, false);
            if (_reading.Gap.HasValue && (!previous.HasValue || previous.Value < _reading.Gap.Value))
                _reading.Gap = previous;
        }

        private static double Clearance(SurfaceHit hit, Vector3D bottom)
        {
            return Vector3D.Dot(bottom - hit.Point, hit.Normal) - (hit.Kind == SurfaceKind.Terrain ? TerrainOffset : 0);
        }

        private bool Resting(SurfaceHit hit, Vector3D bottom)
        {
            if (hit.Id == 0 || !PiecePose.Unit(hit.Normal)) { Failure = MeasureDetail.InvalidSurface; return false; }
            if (Vector3D.Dot(hit.Normal, -_down) <= 0.2) return false;
            bool terrain = hit.Kind == SurfaceKind.Terrain;
            double residual = Clearance(hit, bottom);
            if (residual < -(terrain ? TerrainOverlap : DeckOverlap))
            { Failure = MeasureDetail.Overlap; return false; }
            return residual <= 0.008;
        }

        private bool First(LiveGroup group, ISupportRays rays, Vector3D p, Vector3D direction,
            Vector3D bottom, out SurfaceHit first, bool wheel = false)
        {
            first = default(SurfaceHit);
            // Leave the entire 150 mm overlap check inside the tilted segment.
            if (!Cast(rays, p - direction * (0.1501 / Vector3D.Dot(direction, _down)), p + direction))
            { Failure = MeasureDetail.InvalidCast; return false; }
            double best = double.MaxValue;
            foreach (var hit in _hits)
            {
                if (hit.Kind == SurfaceKind.Grid && group.Contains(hit.Id)) continue;
                double gap = Vector3D.Dot(hit.Point - p, direction);
                if (gap > (wheel ? 0.5 : 0.105)) continue;
                if (hit.Kind != SurfaceKind.Grid && hit.Kind != SurfaceKind.Terrain)
                {
                    if (gap >= -0.105 && gap <= 0.105) Failure = MeasureDetail.UnknownSurface;
                    continue;
                }
                if (gap < -DeckOverlap) { Failure = MeasureDetail.Overlap; return false; }
                if (gap < best || (gap == best && (hit.Id < first.Id || (hit.Id == first.Id &&
                    Vector3D.Dot(hit.Normal, _down) < Vector3D.Dot(first.Normal, _down)))))
                { best = gap; first = hit; }
            }
            if (best == double.MaxValue) { Misses++; return false; }
            // More distant hits may guide a tyre probe, never decide the mode.
            if (best > 0.105 && _reading == null) return false;
            bool resting = Resting(first, bottom);
            foreach (var hit in _hits)
            {
                if (hit.Kind == SurfaceKind.Grid && group.Contains(hit.Id)) continue;
                if (Math.Abs(Vector3D.Dot(hit.Point - p, direction) - best) > Tie) continue;
                if (hit.Kind != first.Kind || (first.Kind == SurfaceKind.Terrain && hit.Id != first.Id))
                { Failure = MeasureDetail.TiedSurfaces; return false; }
                if (first.Kind == SurfaceKind.Grid && hit.Id != first.Id) _tied = true;
                // At a seam even two faces of one grid can disagree about
                // the gap. Never use list order to turn clearance into contact.
                if (Resting(hit, bottom) != resting)
                { Failure = MeasureDetail.ConflictingSurfaces; return false; }
            }
            return resting && best <= 0.105;
        }

        private bool _tied;
    }
}
