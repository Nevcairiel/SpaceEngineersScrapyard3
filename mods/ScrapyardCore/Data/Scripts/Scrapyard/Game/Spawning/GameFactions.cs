using Sandbox.ModAPI;
using Scrapyard.Engine.Spawning;
using VRage.Game.ModAPI;

namespace Scrapyard.Game.Spawning
{
    /// <summary>The factions of the running session.</summary>
    public sealed class GameFactions : IFactions
    {
        public long? FounderOf(string tag)
        {
            // The game compares tags without regard to case.
            IMyFaction faction = MyAPIGateway.Session.Factions.TryGetFactionByTag(tag);
            return faction == null ? (long?)null : faction.FounderId;
        }

        public bool IsPlayer(long identity)
        {
            return MyAPIGateway.Players.TryGetSteamId(identity) != 0;
        }
    }
}
