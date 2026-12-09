using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Proves that terrain height and gravity can be read on a planet with no player near, as
    /// on an empty dedicated server. The planner and the spawn checks depend on it.
    /// </summary>
    public sealed class PlanetSurfaceTest : IGameTest
    {
        private const double RadiusToleranceMetres = 1.0;
        private const double MaxGravityAngleDegrees = 5.0;

        public string Name
        {
            get { return "planet-surface-query"; }
        }

        public int TimeoutTicks
        {
            get { return 600; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            MyPlanet planet = FindPlanet();
            if (planet == null)
                return Fail(context, "no planet in the test world");

            Vector3D centre = planet.PositionComp.WorldAABB.Center;
            double lowest = double.MaxValue;
            double highest = double.MinValue;

            // Eight directions, one into each octant, asked from far above the surface.
            for (int i = 0; i < 8; i++)
            {
                Vector3D direction = Vector3D.Normalize(new Vector3D(
                    (i & 1) == 0 ? 1 : -1,
                    (i & 2) == 0 ? 1 : -1,
                    (i & 4) == 0 ? 1 : -1));
                Vector3D above = centre + direction * planet.AverageRadius * 2;

                Vector3D surface = planet.GetClosestSurfacePointGlobal(ref above);
                double height = Vector3D.Distance(surface, centre);
                if (height < planet.MinimumRadius - RadiusToleranceMetres || height > planet.MaximumRadius + RadiusToleranceMetres)
                {
                    return Fail(context, "surface point " + i + " is " + Text(height) + " m from the centre, outside "
                        + Text(planet.MinimumRadius) + " to " + Text(planet.MaximumRadius));
                }

                lowest = Math.Min(lowest, height);
                highest = Math.Max(highest, height);

                float interference;
                Vector3D gravity = MyAPIGateway.Physics.CalculateNaturalGravityAt(surface, out interference);
                if (gravity.LengthSquared() < 1e-6)
                    return Fail(context, "no gravity at surface point " + i);

                double angle = MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(
                    Vector3D.Dot(Vector3D.Normalize(gravity), Vector3D.Normalize(centre - surface)), -1.0, 1.0)));
                if (angle > MaxGravityAngleDegrees)
                    return Fail(context, "gravity at surface point " + i + " points " + Text(angle) + " degrees away from the centre");
            }

            // A plain sphere would give eight equal heights; real terrain doesn't.
            if (highest - lowest < RadiusToleranceMetres)
                return Fail(context, "all eight surface points are " + Text(lowest) + " m from the centre; that is not terrain");

            return GameTestStatus.Passed;
        }

        private static MyPlanet FindPlanet()
        {
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities, entity => entity is MyPlanet);
            foreach (IMyEntity entity in entities)
                return (MyPlanet)entity;
            return null;
        }

        private static GameTestStatus Fail(GameTestContext context, string message)
        {
            context.Message = message;
            return GameTestStatus.Failed;
        }

        private static string Text(double value)
        {
            return value.ToString("0.0", CultureInfo.InvariantCulture);
        }
    }
}
