using System;
using Sandbox.Definitions;
using Sandbox.ModAPI;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Game;
using Scrapyard.Game.Prefabs;
using VRage.Game;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Proves the prefab loader in the game: a prefab's file stays loaded while anyone uses
    /// it and is unloaded with the last release, also when a worker and the game thread use
    /// it at once, and a file someone else loaded is left alone.
    /// </summary>
    public sealed class PrefabLoaderTest : IGameTest
    {
        private const string Fence = "(NPC-SY) Fence #01";
        private const string Other = "(NPC-SY) Fence #02";

        // Three prefabs in one file of the testing mod; the last has no grids.
        private const string FileA = "ScrapyardTests Loader A";
        private const string FileB = "ScrapyardTests Loader B";
        private const string FileEmpty = "ScrapyardTests Loader Empty";

        // The game thread's 100 uses, spread over ticks so that the worker runs beside them.
        private const int UsesPerTick = 10;
        private const int Ticks = 10;

        private PrefabLoader _loader;
        private MyPrefabDefinition _fence;

        // Written by the worker.
        private volatile bool _stop;
        private volatile bool _workerDone;
        private int _workerUses;
        private string _workerError;

        public string Name
        {
            get { return "prefab-loader-counts"; }
        }

        public int TimeoutTicks
        {
            get { return 600; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            try
            {
                bool done;
                context.Message = Step(context.Tick, out done);
                if (context.Message != null)
                {
                    _stop = true;
                    return GameTestStatus.Failed;
                }

                return done ? GameTestStatus.Passed : GameTestStatus.Running;
            }
            catch (Exception e)
            {
                _stop = true;
                context.Message = e.GetType().Name + ": " + e.Message;
                return GameTestStatus.Failed;
            }
        }

        // Returns what is wrong, or null.
        private string Step(int tick, out bool done)
        {
            done = false;
            if (tick == 0)
                return Counts() ?? OneFile() ?? StartWorker();

            if (tick <= Ticks)
            {
                for (int i = 0; i < UsesPerTick; i++)
                {
                    MyObjectBuilder_CubeGrid[] grids = _loader.Acquire(Fence);
                    if (grids == null || grids.Length == 0)
                        return "the game thread got no grids while a worker used the prefab too";
                    if (!_fence.Initialized || _fence.CubeGrids != grids)
                        return "the fence was unloaded or loaded again while the game thread used it";
                    _loader.Release(Fence);
                }

                return null;
            }

            _stop = true;
            if (!_workerDone)
                return null;

            if (_workerError != null)
                return "the worker failed after " + _workerUses + " uses: " + _workerError;
            if (_workerUses == 0)
                return "the worker never used the prefab";
            if (_fence.Initialized)
                return "the fence is still loaded after the worker and the game thread released it";

            done = true;
            return null;
        }

        private string Counts()
        {
            _loader = ScrapyardSession.Prefabs;
            if (_loader == null)
                return "the session has no prefab loader";

            _fence = MyDefinitionManager.Static.GetPrefabDefinition(Fence);
            if (_fence == null)
                return "the game has no prefab '" + Fence + "'";

            // An earlier case read every example prefab and left it loaded. Freed first, so
            // that it is the loader that makes the game load it.
            _fence.Unload();

            if (_loader.Acquire("no such prefab") != null)
                return "a prefab that doesn't exist gave grids";
            _loader.Release("no such prefab");

            MyObjectBuilder_CubeGrid[] first = _loader.Acquire(Fence);
            MyObjectBuilder_CubeGrid[] second = _loader.Acquire(Fence);
            if (first == null || first.Length != 1 || second != first)
                return "two uses did not give the same one grid";

            _loader.Release(Fence);
            if (!_fence.Initialized)
                return "the fence was unloaded while one use was left";
            _loader.Release(Fence);
            if (_fence.Initialized)
                return "the fence is still loaded after its last release";

            // A release too many, when nobody uses the prefab, changes nothing for the next user.
            _loader.Release(Fence);
            if (_loader.Acquire(Fence) == null || !_fence.Initialized)
                return "the fence is not loaded after a release too many and a new use";
            _loader.Release(Fence);
            if (_fence.Initialized)
                return "the fence is still loaded after a release too many, a use and its release";

            // A file that someone else loaded is theirs to unload.
            MyPrefabDefinition other = MyDefinitionManager.Static.GetPrefabDefinition(Other);
            if (other == null || other.CubeGrids == null)
                return "the game has no prefab '" + Other + "' with grids";
            if (_loader.Acquire(Other) != other.CubeGrids)
                return "a prefab that was loaded before gave other grids than it has";
            _loader.Release(Other);
            if (!other.Initialized)
                return "a prefab that was loaded before the loader used it was unloaded by it";

            return null;
        }

        // The game loads and unloads by file, so the loader counts by file.
        private string OneFile()
        {
            MyPrefabDefinition a = MyDefinitionManager.Static.GetPrefabDefinition(FileA);
            MyPrefabDefinition b = MyDefinitionManager.Static.GetPrefabDefinition(FileB);
            MyPrefabDefinition empty = MyDefinitionManager.Static.GetPrefabDefinition(FileEmpty);
            if (a == null || b == null || empty == null)
                return "the testing mod's three loader prefabs are not all there";
            if (a.Initialized || b.Initialized || empty.Initialized)
                return "a loader prefab of the testing mod is loaded before the test used it";

            MyObjectBuilder_CubeGrid[] gridsA = _loader.Acquire(FileA);
            if (gridsA == null || !a.Initialized || !b.Initialized)
                return "using one prefab did not load its file's prefabs";

            // The one without grids can't be told from an unloaded one without reading the
            // file again, which would give the one in use new builders.
            try
            {
                _loader.Acquire(FileEmpty);
                return "a prefab without grids was read while another of its file was in use";
            }
            catch (PrefabUnreadable)
            {
            }

            if (a.CubeGrids != gridsA)
                return "the prefab in use got new builders";

            if (_loader.Acquire(FileB) != b.CubeGrids)
                return "the second prefab of the file gave other grids than it has";
            _loader.Release(FileA);
            if (!a.Initialized || !b.Initialized)
                return "the file was unloaded while one of its prefabs was in use";
            _loader.Release(FileB);
            if (a.Initialized || b.Initialized)
                return "the file is still loaded after the last release of its prefabs";

            // Alone, the one without grids gives null and leaves nothing loaded.
            if (_loader.Acquire(FileEmpty) != null)
                return "a prefab without grids gave grids";
            if (a.Initialized || b.Initialized)
                return "reading a prefab without grids left its file loaded";

            // One prefab loaded by someone else makes the whole file theirs.
            if (a.CubeGrids == null)
                return "the first loader prefab has no grids";
            if (_loader.Acquire(FileB) == null)
                return "the second prefab gave no grids when the file was loaded before";
            _loader.Release(FileB);
            bool kept = a.Initialized && b.Initialized;
            if (kept && _loader.Acquire(FileEmpty) != null)
                return "a prefab without grids gave grids when the file was loaded before";
            kept &= a.Initialized && b.Initialized;
            a.Unload();
            b.Unload();
            if (!kept)
                return "a file that was loaded before the loader used it was unloaded by it";

            return null;
        }

        private string StartWorker()
        {
            MyAPIGateway.Parallel.Start(
                () =>
                {
                    try
                    {
                        do
                        {
                            MyObjectBuilder_CubeGrid[] grids = _loader.Acquire(Fence);
                            if (grids == null || grids.Length == 0)
                            {
                                _workerError = "it got no grids";
                                return;
                            }

                            if (!_fence.Initialized || _fence.CubeGrids != grids)
                            {
                                _workerError = "the fence was unloaded or loaded again while the worker used it";
                                return;
                            }

                            _workerUses++;
                            _loader.Release(Fence);
                        }
                        while (!_stop);
                    }
                    catch (Exception e)
                    {
                        _workerError = e.GetType().Name + ": " + e.Message;
                    }
                },
                () => _workerDone = true);
            return null;
        }
    }
}
