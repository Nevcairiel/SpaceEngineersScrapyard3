using System;
using System.Collections.Generic;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Game.Prefabs;
using Scrapyard.Game.Tracking;
using VRage.Utils;

namespace Scrapyard.Game.Spawning
{
    /// <summary>Creates pieces in the game, gives the placeholders to those that wait for one, and holds the loose ones until they have ground or as their jobs say. Game thread only.</summary>
    public sealed class PieceFactory : IPieceFactory
    {
        private readonly PrefabLoader _loader;
        private readonly PlaceholderPool _placeholders;
        private readonly ClusterTracker _tracker;

        // Those not yet in the world or held there, in the order they were started. One that
        // was discarded while the game spawned it stays until its grids have come.
        private readonly List<PieceHandle> _open = new List<PieceHandle>();

        // The log the last update was given. The pieces write through it also in the game's
        // completions, which come between updates.
        private Action<string> _log = line => MyLog.Default.WriteLineAndConsole(line);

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
            var handle = new PieceHandle(_loader, _placeholders, piece, owner, tag, _tracker, Log, Reopen);
            handle.Begin();
            _open.Add(handle);
            return handle;
        }

        /// <summary>
        /// Once per tick: lets the pieces whose builders are made take a placeholder, the
        /// earliest started first, and holds those that are held. A piece whose update
        /// throws is logged through <paramref name="log"/>, ends as failed and is let go;
        /// the others are updated all the same. The pieces write the errors of the game's
        /// completions through the log of the last update too. A line the log can't take
        /// is lost; the pieces are updated and let go all the same.
        /// </summary>
        public void Update(Action<string> log)
        {
            _log = log;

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
                    // It is let go first, and logged after.
                    Exception again = null;
                    try
                    {
                        handle.Broke("failed unexpectedly: " + e.GetType().Name + ": " + e.Message);
                    }
                    catch (Exception letGo)
                    {
                        again = letGo;
                    }

                    open = false;
                    Log("Scrapyard: error: updating a piece of " + handle.Structure + " failed: " + e);
                    if (again != null)
                        Log("Scrapyard: error: letting go of a piece of " + handle.Structure + " failed: " + again);
                }

                if (open)
                    i++;
                else
                    _open.RemoveAt(i);
            }
        }

        // A piece let go and then told to stay: the jobs' steps tell it, never in an update.
        private void Reopen(PieceHandle handle)
        {
            if (!_open.Contains(handle))
                _open.Add(handle);
        }

        // What is logged is told after what it is about has been done, so a log that throws
        // can only lose its line.
        private void Log(string line)
        {
            try
            {
                _log(line);
            }
            catch (Exception)
            {
            }
        }
    }
}
