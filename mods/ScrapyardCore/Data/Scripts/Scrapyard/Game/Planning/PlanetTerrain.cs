using System;
using Sandbox.Game.Entities;
using Scrapyard.Engine.Planning;
using VRageMath;

namespace Scrapyard.Game.Planning
{
    /// <summary>A planet as the ground the planner stands pieces on.</summary>
    /// <remarks>
    /// The surface is the planet's height map, read along the line to its centre. It is a
    /// function of the map alone: voxels dug or added are not seen, and neither is the
    /// detail the game adds on steep ground. Up is away from the centre, which is against
    /// gravity where no other planet's reaches.
    /// </remarks>
    public sealed class PlanetTerrain : ITerrain
    {
        private readonly MyPlanet _planet;
        private readonly Vector3D _centre;

        public PlanetTerrain(MyPlanet planet)
        {
            // A planet that failed to load answers every surface query with its centre.
            if (planet.Generator == null)
                throw new ArgumentException("The planet has no generator.");
            if (planet.MinimumRadius == 0)
                throw new ArgumentException("The planet has no radius.");

            _planet = planet;
            // The point the surface query projects towards.
            _centre = planet.WorldMatrix.Translation;
            Info = new PlanetInfo { Generator = planet.Generator.Id.SubtypeName, HasAtmosphere = planet.HasAtmosphere };
            SampleStep = GroundSamples.StepFor(planet.AverageRadius);
        }

        public PlanetInfo Info { get; private set; }

        public double SampleStep { get; private set; }

        public Vector3D UpAt(Vector3D point)
        {
            return Vector3D.Normalize(point - _centre);
        }

        public Vector3D SurfaceAt(Vector3D point)
        {
            return _planet.GetClosestSurfacePointGlobal(ref point);
        }
    }
}
