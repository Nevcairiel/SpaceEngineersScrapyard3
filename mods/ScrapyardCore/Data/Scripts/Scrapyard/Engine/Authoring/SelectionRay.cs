using System;
using System.Collections.Generic;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    public enum SurfaceKind { Unknown, Grid, Terrain, Self, Other }

    public struct SurfaceHit
    {
        public SurfaceKind Kind;
        public long Id;
        public Vector3D Point, Normal;
        public double Fraction;
    }

    public struct SelectionRay
    {
        public const int MaxHits = 256;

        // How far a selection reaches from the camera, in metres.
        private const double Reach = 150;

        public readonly Vector3D Origin, Direction;

        public SelectionRay(Vector3D origin, Vector3D direction)
        {
            Origin = origin;
            Direction = direction;
        }

        public bool End(out Vector3D end)
        {
            end = Vector3D.Zero;
            if (!(Origin.LengthSquared() < 1e16 && Math.Abs(Direction.LengthSquared() - 1) < 0.0001)) return false;
            end = Origin + Vector3D.Normalize(Direction) * Reach;
            return end.LengthSquared() < 1e16;
        }

        public static bool Valid(SurfaceHit hit, Vector3D start, Vector3D end)
        {
            return hit.Fraction >= 0 && hit.Fraction <= 1 && hit.Kind != SurfaceKind.Unknown &&
                (hit.Point - (start + (end - start) * hit.Fraction)).LengthSquared() <= 0.0004;
        }

        // A wheel may reach beyond its occupied cells. Include a further cell of
        // clearance around the model rather than rejecting unrelated hits on this grid.
        public static bool Competes(BoundingBoxD bounds, Vector3D point, double extra)
        {
            return !(bounds.Distance(point) > extra + 0.02);
        }

        // A non-grid in front blocks the view. Never skip past it looking for a grid.
        public static MeasureError First(List<SurfaceHit> hits, Vector3D start, Vector3D end, out int index)
        {
            index = -1;
            if (hits.Count > MaxHits) return MeasureError.TooManyHits;
            for (int j = 0; j < hits.Count; j++)
            {
                var hit = hits[j];
                if (!Valid(hit, start, end)) return MeasureError.InvalidHit;
                if (hit.Kind == SurfaceKind.Self) continue;
                if (index < 0 || hit.Fraction < hits[index].Fraction) index = j;
            }
            if (index < 0) return MeasureError.NoTarget;
            var first = hits[index];
            if (first.Kind != SurfaceKind.Grid || first.Id == 0) return MeasureError.Obstructed;
            foreach (var hit in hits)
                if (hit.Kind != SurfaceKind.Self && (hit.Id != first.Id || hit.Kind != first.Kind)
                    && (hit.Fraction - first.Fraction) * Reach <= 0.003)
                    return MeasureError.EdgeHit;
            return null;
        }
    }
}
