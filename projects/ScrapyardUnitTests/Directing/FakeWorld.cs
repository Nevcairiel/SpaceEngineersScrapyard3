using System;
using System.Collections.Generic;
using Scrapyard.Engine.Directing;

namespace Scrapyard.UnitTests.Directing
{
    /// <summary>
    /// The players and planets the test gives. Players are appended in the order of
    /// <see cref="States"/>; an exception to throw is thrown after they were appended, so a
    /// director that used what it got would be seen to.
    /// </summary>
    internal sealed class FakeWorld : IDirectorWorld
    {
        public readonly List<PlayerState> States = new List<PlayerState>();
        public readonly Dictionary<long, PlanetGround> Planets = new Dictionary<long, PlanetGround>();

        /// <summary>Every id Planet was asked for, in order.</summary>
        public readonly List<long> PlanetsAsked = new List<long>();

        public Exception PlayersThrow;
        public Exception PlanetThrows;

        /// <summary>Called when the players are asked for, after they were appended. Null: none.</summary>
        public Action OnPlayers;

        public void Players(List<PlayerState> into)
        {
            into.AddRange(States);
            if (OnPlayers != null)
                OnPlayers();
            if (PlayersThrow != null)
                throw PlayersThrow;
        }

        /// <summary>Called when a planet is asked for, before it is given. Null: none.</summary>
        public Action OnPlanet;

        public PlanetGround Planet(long id)
        {
            PlanetsAsked.Add(id);
            if (OnPlanet != null)
                OnPlanet();
            if (PlanetThrows != null)
                throw PlanetThrows;
            PlanetGround planet;
            return Planets.TryGetValue(id, out planet) ? planet : null;
        }
    }
}
