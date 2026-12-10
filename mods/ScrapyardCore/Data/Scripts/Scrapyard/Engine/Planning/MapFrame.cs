using System;
using VRageMath;

namespace Scrapyard.Engine.Planning
{
    /// <summary>
    /// The flat map of one cluster, laid on the ground at its site: where pieces lie in
    /// relation to each other is worked out on it, and a map point is taken to the world
    /// from here. Nothing is ever turned back from the world into the map.
    /// </summary>
    /// <remarks>
    /// The planet's curve is ignored within a cluster, for relative positions only. Each
    /// piece still stands on the terrain under its own footprint, with its own up.
    /// </remarks>
    public sealed class MapFrame
    {
        /// <summary>The terrain's surface at the site.</summary>
        public readonly Vector3D Origin;

        public readonly Vector3D Up;
        public readonly Vector3D Right;
        public readonly Vector3D Forward;

        /// <summary>Takes one sample, at the site.</summary>
        public MapFrame(ITerrain terrain, Vector3D site)
        {
            Origin = terrain.SurfaceAt(site);
            Up = terrain.UpAt(Origin);
            Forward = Vector3D.Normalize(Vector3D.CalculatePerpendicularVector(Up));
            Right = Vector3D.Cross(Forward, Up);
        }

        /// <summary>A map point in the world, on the level plane through the origin.</summary>
        public Vector3D ToWorld(Vector2D map)
        {
            return Origin + map.X * Right - map.Y * Forward;
        }

        /// <summary>The level world direction a heading looks along.</summary>
        public Vector3D DirectionToWorld(double heading)
        {
            return Math.Sin(heading) * Right + Math.Cos(heading) * Forward;
        }
    }
}
