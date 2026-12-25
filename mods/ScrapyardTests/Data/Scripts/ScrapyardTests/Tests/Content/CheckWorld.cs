using System;
using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Game;
using Scrapyard.Game.Planning;
using VRage.ModAPI;
using VRageMath;

namespace Scrapyard.Tests.Content
{
    /// <summary>What the steps that place and spawn structures start from: the structures and themes to check, and the planet.</summary>
    public sealed class CheckWorld
    {
        private readonly MyPlanet _planet;

        private CheckWorld(MyPlanet planet, CheckChoice choice)
        {
            _planet = planet;
            Terrain = new PlanetTerrain(planet);
            Ground = new PlanetGround
            {
                Id = planet.EntityId,
                Centre = planet.PositionComp.GetPosition(),
                Radius = planet.AverageRadius,
                Info = Terrain.Info,
                Terrain = Terrain,
            };
            Structures = choice.Structures;
            Themes = choice.Themes;
        }

        public PlanetTerrain Terrain { get; private set; }

        /// <summary>The planet as a placement job is given it.</summary>
        public PlanetGround Ground { get; private set; }

        /// <summary>Those the request asks for, in the order of their ids. Can be empty.</summary>
        public List<StructureDef> Structures { get; private set; }

        /// <summary>Those the request asks for, in the order of the registry. Can be empty.</summary>
        public List<ThemeDef> Themes { get; private set; }

        /// <summary>Null when there is nothing to check, with the reason.</summary>
        public static CheckWorld Open(ContentRequest request, out string problem)
        {
            ContentRegistry registry = ScrapyardSession.Content;
            if (registry == null)
            {
                problem = "the session has no content";
                return null;
            }

            // An error can leave out any part of a structure, and the time would be spent on the rest.
            if (registry.Log.ErrorCount > 0)
            {
                problem = "the content has errors";
                return null;
            }

            CheckChoice choice = CheckChoice.Of(registry, request, out problem);
            if (choice == null)
                return null;

            MyPlanet planet = null;
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities, entity => entity is MyPlanet);
            foreach (IMyEntity entity in entities)
                planet = (MyPlanet)entity;
            if (planet == null)
            {
                problem = "no planet in the test world";
                return null;
            }

            problem = null;
            return new CheckWorld(planet, choice);
        }

        /// <summary>A point above or under the ground of a place.</summary>
        public Vector3D Site(CheckPlace place)
        {
            return _planet.WorldMatrix.Translation + place.Direction * _planet.AverageRadius;
        }
    }
}
