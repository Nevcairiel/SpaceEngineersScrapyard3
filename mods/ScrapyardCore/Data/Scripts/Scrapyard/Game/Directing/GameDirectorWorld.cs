using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Directing;
using Scrapyard.Game.Planning;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace Scrapyard.Game.Directing
{
    /// <summary>
    /// The game's players and planets as the director sees them. Game thread only.
    /// <para>
    /// The planets are kept from the start: it listens to the entities that come and go, then
    /// takes the planets already there. A planet is kept once, with one
    /// <see cref="PlanetGround"/> and one <see cref="PlanetTerrain"/>, and let go when the
    /// same object leaves the world, or at once when it is seen marked for close. A planet
    /// without a generator or a gravity component, or one the terrain refuses, is not kept,
    /// and one line says so, once per planet.
    /// </para>
    /// <para>
    /// A player's planet is, of the kept planets whose gravity reaches the player (the edge
    /// counts), the one nearest by the distance to its centre less its average radius; of two
    /// as near, the one with the smaller entity id. The ground differs from the average radius
    /// by more than a kilometre on some planets, so it is an approximation: a moon inside a
    /// planet's gravity is the player's planet near the moon.
    /// </para>
    /// </summary>
    public sealed class GameDirectorWorld : IDirectorWorld
    {
        private const string LogPrefix = "Scrapyard: director: ";

        private sealed class Kept
        {
            public MyPlanet Planet;
            public MyGravityProviderComponent Gravity;
            public PlanetGround Ground;
        }

        private readonly Action<string> _log;
        private readonly Dictionary<long, Kept> _planets = new Dictionary<long, Kept>();
        private readonly HashSet<long> _refused = new HashSet<long>();

        // Cleared for each call: nothing is kept from one call to the next.
        private readonly List<IMyPlayer> _players = new List<IMyPlayer>();
        private readonly List<MySafeZone> _zones = new List<MySafeZone>();
        private readonly List<long> _closing = new List<long>();

        // Only that Unload takes the handlers out once. The handlers do not ask it: after
        // Unload they are not called, which the in-game case sees by a planet added then.
        private bool _listening;

        /// <summary>
        /// Takes the world's planets and follows them from now on. <paramref name="log"/> gets
        /// the lines of planets refused, whole and with the "Scrapyard: " prefix; null: they
        /// are lost. When this throws, it has stopped listening.
        /// </summary>
        public GameDirectorWorld(Action<string> log)
        {
            _log = log;

            // Set first: should the second subscription throw, Unload takes off the first
            // (taking off a handler that is not on changes nothing).
            _listening = true;
            try
            {
                MyAPIGateway.Entities.OnEntityAdd += Added;
                MyAPIGateway.Entities.OnEntityRemove += Removed;
                var planets = new HashSet<IMyEntity>();
                MyAPIGateway.Entities.GetEntities(planets, entity => entity is MyPlanet);

                // Each planet in a guard of its own, as in the handlers: one that throws is not
                // kept, and the others are.
                foreach (IMyEntity planet in planets)
                {
                    try
                    {
                        Keep((MyPlanet)planet);
                    }
                    catch (Exception e)
                    {
                        Log("Scrapyard: error: director: taking the planet " + planet.EntityId.ToString(CultureInfo.InvariantCulture) + " failed: " + e);
                    }
                }
            }
            catch (Exception)
            {
                Unload();
                throw;
            }
        }

        /// <summary>The planets kept now.</summary>
        public int PlanetCount
        {
            get { return _planets.Count; }
        }

        /// <summary>
        /// Appends every connected player who is no bot. Without a character, or with one that
        /// is dead or closing, a player is not alive, on no planet and in no zone. Else the
        /// position is the character's, also in a seat or while they control a grid
        /// elsewhere.
        /// </summary>
        public void Players(List<PlayerState> into) => ReadPlayers(into, true);

        public void ReadPlayers(List<PlayerState> into, bool prune)
        {
            _players.Clear();
            try
            {
                MyAPIGateway.Players.GetPlayers(_players);
                foreach (IMyPlayer player in _players)
                {
                    if (player.IsBot)
                        continue;

                    var state = new PlayerState { Id = player.IdentityId, Name = player.DisplayName };
                    Vector3D position;
                    if (GamePlayers.TryPosition(player, out position))
                    {
                        state.Alive = true;
                        state.Position = position;
                        state.Planet = PlanetAt(position, prune);
                        state.InSafeZone = SafeZonesCheck.InEnabledZone(position, _zones);
                    }

                    into.Add(state);
                }
            }
            finally
            {
                _players.Clear();
            }
        }

        /// <summary>The kept planet of the entity id; null for any other id, and for a planet that is closing.</summary>
        public PlanetGround Planet(long id) => ReadPlanet(id, true);

        public PlanetGround ReadPlanet(long id, bool prune)
        {
            Kept kept;
            if (!_planets.TryGetValue(id, out kept))
                return null;
            if (kept.Planet.MarkedForClose)
            {
                if (prune) _planets.Remove(id);
                return null;
            }

            return kept.Ground;
        }

        /// <summary>Stops listening: a planet that comes or goes afterwards changes nothing. Those kept stay.</summary>
        public void Unload()
        {
            if (!_listening)
                return;

            _listening = false;
            MyAPIGateway.Entities.OnEntityAdd -= Added;
            MyAPIGateway.Entities.OnEntityRemove -= Removed;
        }

        /// <summary>
        /// The entity id of the player's planet at a point, as <see cref="Players"/> gives it
        /// (see the class): of the kept planets whose gravity reaches the point, the one
        /// nearest by its average ground. 0: none.
        /// </summary>
        public long PlanetAt(Vector3D position) => PlanetAt(position, true);

        // Authoring cannot choose between overlapping gravity providers by distance.
        internal PlanetGround OnlyPlanet(Vector3D position)
        {
            PlanetGround found = null;
            foreach (var kept in _planets.Values)
            {
                if (!kept.Gravity.IsPositionInRange(position)) continue;
                if (found != null || kept.Planet.MarkedForClose) return null;
                found = kept.Ground;
            }
            return found;
        }

        private long PlanetAt(Vector3D position, bool prune)
        {
            long best = 0;
            double nearest = double.MaxValue;
            _closing.Clear();
            foreach (KeyValuePair<long, Kept> pair in _planets)
            {
                Kept kept = pair.Value;
                if (kept.Planet.MarkedForClose)
                {
                    _closing.Add(pair.Key);
                    continue;
                }

                if (!kept.Gravity.IsPositionInRange(position))
                    continue;

                double height = Vector3D.Distance(position, kept.Ground.Centre) - kept.Ground.Radius;
                if (height < nearest || height == nearest && pair.Key < best)
                {
                    nearest = height;
                    best = pair.Key;
                }
            }

            foreach (long id in _closing)
                if (prune) _planets.Remove(id);
            _closing.Clear();
            return best;
        }

        // Keeps a planet once; one that can't be used is logged once.
        private void Keep(MyPlanet planet)
        {
            long id = planet.EntityId;
            Kept kept;
            if (planet.MarkedForClose || _planets.TryGetValue(id, out kept) && kept.Planet == planet)
                return;

            string why;
            var gravity = planet.Components.Get<MyGravityProviderComponent>();
            PlanetTerrain terrain = null;
            if (planet.Generator == null)
            {
                why = "it has no generator";
            }
            else if (gravity == null)
            {
                why = "it has no gravity component";
            }
            else
            {
                try
                {
                    terrain = new PlanetTerrain(planet);
                    why = null;
                }
                catch (ArgumentException e)
                {
                    why = e.Message;
                }
            }

            if (why != null)
            {
                if (_refused.Add(id))
                    Log(LogPrefix + "the planet " + id.ToString(CultureInfo.InvariantCulture) + " ('" + planet.StorageName + "') is not used: " + why);
                return;
            }

            _planets[id] = new Kept
            {
                Planet = planet,
                Gravity = gravity,
                Ground = new PlanetGround
                {
                    Id = id,
                    Centre = planet.PositionComp.GetPosition(),
                    Radius = planet.AverageRadius,
                    Info = terrain.Info,
                    Terrain = terrain,
                },
            };
        }

        // Raised by the game for every entity added; only planets are looked at.
        private void Added(IMyEntity entity)
        {
            try
            {
                var planet = entity as MyPlanet;
                if (planet != null)
                    Keep(planet);
            }
            catch (Exception e)
            {
                Log("Scrapyard: error: director: taking a planet that came failed: " + e);
            }
        }

        // Raised at the end of the update in which an entity was closed. Only the object kept goes.
        private void Removed(IMyEntity entity)
        {
            try
            {
                Kept kept;
                var planet = entity as MyPlanet;
                if (planet != null && _planets.TryGetValue(planet.EntityId, out kept) && kept.Planet == planet)
                    _planets.Remove(planet.EntityId);
            }
            catch (Exception e)
            {
                Log("Scrapyard: error: director: letting go of a planet that left failed: " + e);
            }
        }

        // A log that is missing or throws loses the line and nothing else.
        private void Log(string line)
        {
            try
            {
                if (_log != null)
                    _log(line);
            }
            catch (Exception)
            {
            }
        }
    }
}
