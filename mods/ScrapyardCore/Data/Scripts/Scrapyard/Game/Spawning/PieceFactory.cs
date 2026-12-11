using System;
using System.Collections.Generic;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Game.Prefabs;
using Scrapyard.Game.Tracking;

namespace Scrapyard.Game.Spawning
{
    /// <summary>Creates pieces in the game, gives the placeholders to those that wait for one, and holds the loose ones until they have ground. Game thread only.</summary>
    public sealed class PieceFactory : IPieceFactory
    {
        private readonly PrefabLoader _loader;
        private readonly PlaceholderPool _placeholders;
        private readonly ClusterTracker _tracker;

        // Those not yet in the world or held there, in the order they were started. One that
        // was discarded while the game spawned it stays until its grids have come.
        private readonly List<PieceHandle> _open = new List<PieceHandle>();

        /// <summary>The tracker is told of every piece's grids when they arrive.</summary>
        public PieceFactory(PrefabLoader loader, PlaceholderPool placeholders, ClusterTracker tracker)
        {
            _loader = loader;
            _placeholders = placeholders;
            _tracker = tracker;
        }

        public IPieceHandle Start(PlannedPiece piece, long owner, PieceTag tag)
        {
            // Taken in only once it has begun: one whose start throws is never the job's, and
            // the exception goes on to the job's step.
            var handle = new PieceHandle(_loader, _placeholders, piece, owner, tag, _tracker);
            handle.Begin();
            _open.Add(handle);
            return handle;
        }

        /// <summary>
        /// Once per tick: lets the pieces whose builders are made take a placeholder, the
        /// earliest started first, and holds those that are held. A piece whose update
        /// throws is logged through <paramref name="log"/>, ends as failed and is let go;
        /// the others are updated all the same.
        /// </summary>
        public void Update(Action<string> log)
        {
            bool free = true;
            for (int i = 0; i < _open.Count;)
            {
                PieceHandle handle = _open[i];
                bool open;
                try
                {
                    if (free && handle.IsWaiting)
                        free = handle.TrySpawn();
                    handle.Hold();
                    open = handle.IsOpen;
                }
                catch (Exception e)
                {
                    // Met first again in every tick, it would keep every job from its step.
                    log("Scrapyard: error: updating a piece of " + handle.Structure + " failed: " + e);
                    try
                    {
                        handle.Broke("failed unexpectedly: " + e.GetType().Name + ": " + e.Message);
                    }
                    catch (Exception again)
                    {
                        log("Scrapyard: error: letting go of a piece of " + handle.Structure + " failed: " + again);
                    }

                    open = false;
                }

                if (open)
                    i++;
                else
                    _open.RemoveAt(i);
            }
        }
    }
}
