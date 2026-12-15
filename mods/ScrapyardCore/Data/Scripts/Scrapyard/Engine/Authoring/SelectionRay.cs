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
        public Vector3D Point;
        public double Fraction;
    }

    public struct SelectionRay
    {
        public const int MaxHits = 256;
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
            end = Origin + Vector3D.Normalize(Direction) * 150;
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
        public static string First(List<SurfaceHit> hits, Vector3D start, Vector3D end, out int index)
        {
            index = -1;
            if (hits.Count > MaxHits) return "Too many camera hits.";
            for (int j = 0; j < hits.Count; j++)
            {
                var hit = hits[j];
                if (!Valid(hit, start, end)) return "Could not identify the first object in view. Try a different angle.";
                if (hit.Kind == SurfaceKind.Self) continue;
                if (index < 0 || hit.Fraction < hits[index].Fraction) index = j;
            }
            if (index < 0) return "No target within 150 m.";
            var first = hits[index];
            if (first.Kind != SurfaceKind.Grid || first.Id == 0) return "Another object blocks the target.";
            foreach (var hit in hits)
                if (hit.Kind != SurfaceKind.Self && (hit.Id != first.Id || hit.Kind != first.Kind)
                    && (hit.Fraction - first.Fraction) * 150 <= Support.Noise)
                    return "Two surfaces meet under the crosshair. Aim farther from the edge.";
            return null;
        }
    }
}
