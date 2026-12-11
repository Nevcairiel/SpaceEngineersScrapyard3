using System.Collections.Generic;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Game.Prefabs;

namespace Scrapyard.Game.Spawning
{
    /// <summary>Creates pieces in the game, and gives the placeholders to those that wait for one. Game thread only.</summary>
    public sealed class PieceFactory : IPieceFactory
    {
        private readonly PrefabLoader _loader;
        private readonly PlaceholderPool _placeholders;

        // Those not yet handed to the game, in the order they were started.
        private readonly List<PieceHandle> _open = new List<PieceHandle>();

        public PieceFactory(PrefabLoader loader, PlaceholderPool placeholders)
        {
            _loader = loader;
            _placeholders = placeholders;
        }

        public IPieceHandle Start(PlannedPiece piece, long owner)
        {
            var handle = new PieceHandle(_loader, _placeholders, piece, owner);
            _open.Add(handle);
            handle.Begin();
            return handle;
        }

        /// <summary>Once per tick: lets the pieces whose builders are made take a placeholder, the earliest started first.</summary>
        public void Update()
        {
            bool free = true;
            for (int i = 0; i < _open.Count;)
            {
                PieceHandle handle = _open[i];
                if (free && handle.IsWaiting)
                    free = handle.TrySpawn();

                if (handle.IsBeforeSpawn)
                    i++;
                else
                    _open.RemoveAt(i);
            }
        }
    }
}
