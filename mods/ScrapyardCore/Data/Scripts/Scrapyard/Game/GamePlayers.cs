using System.Collections.Generic;
using Sandbox.ModAPI;
using Scrapyard.Engine.Signals;
using VRage.Game.ModAPI;
using VRageMath;

namespace Scrapyard.Game
{
    /// <summary>Reads connected players on the game thread, independently of the director.</summary>
    public sealed class GamePlayers
    {
        private readonly List<IMyPlayer> _players = new List<IMyPlayer>();

        /// <summary>The body's position even in a seat or while controlling a remote grid.</summary>
        public static bool TryPosition(IMyPlayer player, out Vector3D position)
        {
            IMyCharacter character = player.Character;
            if (character != null && !character.IsDead && !character.MarkedForClose && !character.Closed)
            {
                position = character.PositionComp.GetPosition();
                return true;
            }
            position = Vector3D.Zero;
            return false;
        }

        /// <summary>Collect connected humans before discovery or delivery uses any of them.</summary>
        public void Roster(List<SignalPlayer> into)
        {
            try
            {
                MyAPIGateway.Players.GetPlayers(_players);
                foreach (IMyPlayer player in _players)
                {
                    Vector3D position;
                    if (!player.IsBot)
                        into.Add(new SignalPlayer(player.SteamUserId, TryPosition(player, out position) ? position : (Vector3D?)null));
                }
            }
            finally
            {
                _players.Clear();
            }
        }
    }
}
