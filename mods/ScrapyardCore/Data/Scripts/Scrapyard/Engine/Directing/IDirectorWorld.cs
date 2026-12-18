using System.Collections.Generic;
using Scrapyard.Engine.Planning;
using VRageMath;

namespace Scrapyard.Engine.Directing
{
    /// <summary>A connected human player as the director sees them.</summary>
    public struct PlayerState
    {
        /// <summary>The identity id the game gives the player in this world.</summary>
        public long Id;

        /// <summary>As the game shows it, for the status.</summary>
        public string Name;

        /// <summary>Has a body that is not dead.</summary>
        public bool Alive;

        /// <summary>The body's, also in a seat. Meaningless when not <see cref="Alive"/>.</summary>
        public Vector3D Position;

        public bool InSafeZone;

        /// <summary>The entity id of the planet whose gravity they are in. 0: none.</summary>
        public long Planet;
    }

    /// <summary>A planet as the director places clusters on it.</summary>
    public sealed class PlanetGround
    {
        /// <summary>The planet's entity id.</summary>
        public long Id;

        public Vector3D Centre;

        /// <summary>The planet's average radius, in metres.</summary>
        public double Radius;

        public PlanetInfo Info;
        // Match a retained preview to this terrain provider without keeping
        // a planet or its game objects alive after removal.
        private ITerrain _terrain;
        internal object TerrainToken { get; private set; }
        public ITerrain Terrain
        {
            get { return _terrain; }
            set
            {
                if (_terrain != value) TerrainToken = new object();
                _terrain = value;
            }
        }
    }

    /// <summary>What the director needs to know of the world: its players and its planets.</summary>
    public interface IDirectorWorld
    {
        /// <summary>Appends every connected human player.</summary>
        void Players(List<PlayerState> into);

        /// <summary>The planet of an entity id. Null: the world has no such planet.</summary>
        PlanetGround Planet(long id);
    }
}
