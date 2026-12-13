using System.Collections.Generic;
using Sandbox.ModAPI;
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

        /// <summary>Appends the positions that can discover clusters.</summary>
        public void Positions(List<Vector3D> into)
        {
            try
            {
                MyAPIGateway.Players.GetPlayers(_players);
                foreach (IMyPlayer player in _players)
                {
                    Vector3D position;
                    if (!player.IsBot && TryPosition(player, out position) && position.IsValid())
                        into.Add(position);
                }
            }
            finally
            {
                _players.Clear();
            }
        }
    }
}
