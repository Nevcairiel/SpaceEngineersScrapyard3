using System;
using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Game;
using Scrapyard.Game.Planning;
using VRage.ModAPI;
using VRageMath;

namespace Scrapyard.Tests.Content
{
    /// <summary>What the steps that place and spawn structures start from: the structures to check and the planet.</summary>
    public sealed class CheckWorld
    {
        private readonly MyPlanet _planet;

        private CheckWorld(MyPlanet planet, List<StructureDef> structures)
        {
            _planet = planet;
            Terrain = new PlanetTerrain(planet);
            Structures = structures;
        }

        public PlanetTerrain Terrain { get; private set; }

        /// <summary>Those the request asks for, in the order of their ids.</summary>
        public List<StructureDef> Structures { get; private set; }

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

            var structures = new List<StructureDef>();
            foreach (StructureDef structure in registry.Structures.Values)
            {
                if (structure.Mod == request.Mod && request.Wants(structure.Id))
                    structures.Add(structure);
            }

            if (structures.Count == 0)
            {
                problem = "the mod '" + request.Mod + "' has no structure to check";
                return null;
            }

            structures.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));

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
            return new CheckWorld(planet, structures);
        }

        /// <summary>A point above or under the ground of a place.</summary>
        public Vector3D Site(CheckPlace place)
        {
            return _planet.WorldMatrix.Translation + place.Direction * _planet.AverageRadius;
        }
    }
}
