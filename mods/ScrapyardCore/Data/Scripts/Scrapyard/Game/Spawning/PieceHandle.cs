using System;
using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Spawning;
using Scrapyard.Game.Prefabs;
using Scrapyard.Game.Tracking;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Game.Spawning
{
    /// <summary>
    /// One piece from its prefab to its grids in the world, in three stages: its builders
    /// are made on a worker, it waits for a free placeholder, and the game spawns it from
    /// that. A piece that lies loose on the terrain is then held in its place until the
    /// planet has a collision shape under it, and any piece without a static grid while
    /// its job says so (<see cref="KeepHeld"/>). Everything but the building is on the
    /// game thread.
    /// </summary>
    public sealed class PieceHandle : IPieceHandle
    {
        private enum Stage
        {
            Building,
            Waiting,
            Spawning,
            InWorld,
            Failed,
            /// <summary>Discarded: nothing more comes of it.</summary>
            Ended,
        }

        private readonly PrefabLoader _loader;
        private readonly PlaceholderPool _placeholders;
        private readonly PlannedPiece _piece;
        private readonly long _owner;
        private readonly PieceTag _tag;
        private readonly ClusterTracker _tracker;
        private readonly Action<string> _log;
        private readonly Action<PieceHandle> _reopen;
        private readonly List<IMyCubeGrid> _grids = new List<IMyCubeGrid>();
        private Stage _stage = Stage.Building;
        private BuiltPiece _built;
        private Exception _buildError;
        private string _placeholder;
        private string _failure;
        private bool _discarded;

        // For a piece in the world without a static grid: where each of its grids came into
        // it. Kept while it may be held, so that it is always put back there, not where it
        // has moved to since.
        private MatrixD[] _arrived;
        // A loose piece on the terrain whose ground is still looked for, and for how long.
        private bool _groundWait;
        private int _heldTicks;
        private bool _keepHeld;
        private List<IHitInfo> _hits;

        // The planet looks for dynamic grids every 10 ticks; measured, the ground was there
        // after 2 to 13. A piece still without it after this many is let go all the same.
        private const int MostHoldTicks = 60;

        // How far over and under the piece's bottom the ground is looked for, in metres.
        private const double GroundReach = 10;

        /// <param name="log">Gets the errors of the game's completions and of closing the piece's grids, each line whole.</param>
        /// <param name="reopen">Called when a piece the factory no longer looks at is to be held again.</param>
        public PieceHandle(PrefabLoader loader, PlaceholderPool placeholders, PlannedPiece piece, long owner, PieceTag tag, ClusterTracker tracker, Action<string> log,
            Action<PieceHandle> reopen)
        {
            _loader = loader;
            _placeholders = placeholders;
            _piece = piece;
            _owner = owner;
            _tag = tag;
            _tracker = tracker;
            _log = log;
            _reopen = reopen;
        }

        public PieceProgress Progress
        {
            get { return _stage == Stage.InWorld ? PieceProgress.InWorld : _stage == Stage.Failed ? PieceProgress.Failed : PieceProgress.Working; }
        }

        public string Failure
        {
            get { return _stage == Stage.Failed ? _failure : null; }
        }

        /// <summary>The key of the piece's structure, for the log.</summary>
        public string Structure
        {
            get { return _piece.Structure.Key; }
        }

        /// <summary>Its builders are made and it has no placeholder yet.</summary>
        public bool IsWaiting
        {
            get { return _stage == Stage.Waiting; }
        }

        /// <summary>It is not yet in the world, or held there: the factory still has to look at it.</summary>
        public bool IsOpen
        {
            get { return _stage == Stage.Building || _stage == Stage.Waiting || _stage == Stage.Spawning || Holding; }
        }

        /// <summary>
        /// Remembered in any stage; it holds once the piece is in the world. A piece told to
        /// stay after it was let go goes back to where it came. A piece with a static grid
        /// is never held.
        /// </summary>
        public bool KeepHeld
        {
            get { return _keepHeld; }
            set
            {
                bool was = Holding;
                _keepHeld = value;
                if (!was && Holding)
                    _reopen(this);
            }
        }

        private bool Holding
        {
            get { return _stage == Stage.InWorld && _arrived != null && (_groundWait || _keepHeld); }
        }

        /// <summary>
        /// Once per tick; does something only for a piece in the world that lies loose on
        /// the terrain. The planet makes its collision shape only around dynamic grids and
        /// looks for them every 10 ticks, so such a piece has no ground under it at first:
        /// it would fall into the terrain and be thrown out when the shape comes. Until
        /// rays under it meet the planet, each of its grids is put back where it came, at
        /// rest. The same is done for any piece without a static grid while
        /// <see cref="KeepHeld"/> is true, a pinned one too.
        /// </summary>
        public void Hold()
        {
            if (!Holding)
                return;

            // Its grids were closed by someone else: there is nothing to hold.
            if (!_grids.Exists(grid => !grid.MarkedForClose))
            {
                _arrived = null;
                return;
            }

            if (_groundWait)
            {
                _heldTicks++;
                if (GroundIsThere())
                {
                    _groundWait = false;
                }
                else if (_heldTicks > MostHoldTicks)
                {
                    Log("Scrapyard: warning: let go of '" + _piece.Structure.Prefab + "' after " + MostHoldTicks
                        + " ticks, though no ground was found under all of it. It may sink into the ground");
                    _groundWait = false;
                }
            }

            if (!_groundWait && !_keepHeld)
                return;

            for (int i = 0; i < _arrived.Length && i < _grids.Count; i++)
            {
                IMyCubeGrid grid = _grids[i];
                if (grid.MarkedForClose)
                    continue;

                MatrixD world = _arrived[i];
                grid.PositionComp.SetWorldMatrix(ref world);
                if (grid.Physics != null)
                {
                    grid.Physics.LinearVelocity = Vector3.Zero;
                    grid.Physics.AngularVelocity = Vector3.Zero;
                }
            }
        }

        // Under the pivot and under the four corners of the piece's box, at the height of the
        // box's bottom. Any voxel entity counts; other grids in a ray's way don't hide it.
        private bool GroundIsThere()
        {
            BoundingBox box = _piece.Structure.Piece.Box;
            MatrixD world = _piece.World;
            if (_hits == null)
                _hits = new List<IHitInfo>();
            for (int i = 0; i < 5; i++)
            {
                Vector3D local = i == 4 ? new Vector3D(0, box.Min.Y, 0) : new Vector3D((i & 1) == 0 ? box.Min.X : box.Max.X, box.Min.Y, (i & 2) == 0 ? box.Min.Z : box.Max.Z);
                Vector3D point = Vector3D.Transform(local, world);
                _hits.Clear();
                MyAPIGateway.Physics.CastRay(point + world.Up * GroundReach, point - world.Up * GroundReach, _hits);
                if (!_hits.Exists(hit => hit.HitEntity is MyVoxelBase))
                    return false;
            }

            return true;
        }

        /// <summary>Starts the first stage.</summary>
        public void Begin()
        {
            // With no placeholder at all the piece would wait for nothing.
            if (_placeholders.Missing == PlaceholderPool.Count)
            {
                Fail("the engine's placeholder prefabs are missing, so nothing can be spawned");
                return;
            }

            // The completion runs on the game thread. A session that ends waits for it first.
            MyAPIGateway.Parallel.Start(Build, Built);
        }

        // On a worker. Leaves _built or _failure for the completion.
        private void Build()
        {
            string prefab = _piece.Structure.Prefab;
            try
            {
                MyObjectBuilder_CubeGrid[] grids = _loader.Acquire(prefab);
                if (grids == null)
                {
                    _failure = "the game has no prefab '" + prefab + "', or it has no grids";
                    return;
                }

                try
                {
                    _built = PieceBuilder.Build(_piece.Structure, grids);
                }
                finally
                {
                    _loader.Release(prefab);
                }
            }
            catch (Exception e)
            {
                // Transport the exception to the game thread. Only the fixed
                // explanation may reach the job, chat or player history.
                _buildError = e;
                _failure = e is PrefabUnreadable
                    ? "the prefab could not be read. Check the server log."
                    : "building the prefab failed. Check the server log.";
                _built = null;
            }
        }

        // The completion of Build, on the game thread. What the game calls must not throw.
        private void Built()
        {
            try
            {
                var error = _buildError;
                _buildError = null;
                if (error != null)
                    Log("Scrapyard: error: making the grids of the prefab '" + _piece.Structure.Prefab + "' failed: " + error);
                if (_stage != Stage.Building)
                {
                    // Discarded meanwhile.
                    _built = null;
                    return;
                }

                if (_built == null)
                    Fail(_failure ?? "making its grids failed");
                else if (_built.Failure != null)
                    Fail(_built.Failure);
                else if (_built.Grids.Length == 0)
                    Fail("no grid of the prefab '" + _piece.Structure.Prefab + "' has a block left");
                else
                    _stage = Stage.Waiting;
            }
            catch (Exception e)
            {
                Broken("the completion of the building of a piece of " + Structure, e);
            }
        }

        /// <summary>
        /// For a waiting handle: takes a placeholder and makes the game spawn the piece
        /// from it. False: no placeholder is free, and it is to be asked again.
        /// </summary>
        public bool TrySpawn()
        {
            _placeholder = _placeholders.Take(_built.Grids);
            if (_placeholder == null)
                return false;

            // The game places the reference grid and the others by it. SetAuthorship stays off:
            // all NPCs of a world share one block budget, and wrecks charged to it would soon
            // leave none for the game's cargo ships and encounters. The owner is set without it.
            MatrixD world = _built.ReferenceToPiece * _piece.World;
            _stage = Stage.Spawning;
            try
            {
                MyAPIGateway.PrefabManager.SpawnPrefab(_grids, _placeholder, world.Translation, (Vector3)world.Forward, (Vector3)world.Up,
                    Vector3.Zero, Vector3.Zero, null, SpawningOptions.UseOnlyWorldMatrix, _owner, false, Arrived);
            }
            catch (Exception e)
            {
                // The stage says whether the callback has come all the same. Should it come
                // later, it closes what it brings.
                if (_stage == Stage.Spawning)
                {
                    _placeholders.Return(_placeholder);
                    Fail("the game could not spawn it. Check the server log.");
                }
                Log("Scrapyard: error: spawning a piece of " + Structure + " failed: " + e);
            }

            return true;
        }

        // The game's callback, on the game thread, in the tick the grids were added to the
        // world. An exception out of it ends the server, so it throws nothing.
        private void Arrived()
        {
            try
            {
                Arrive();
            }
            catch (Exception e)
            {
                // The placeholder is given back once, first thing in Arrive, and nothing
                // before that throws: what throws later finds it given back already, and a
                // throw in the giving back leaves it free all the same (PlaceholderPool.Return
                // frees it before anything else). Broke gives back only a waiting piece's.
                Broken("the arrival of a piece of " + Structure, e);
            }
        }

        private void Arrive()
        {
            if (_stage != Stage.Spawning)
            {
                Close();
                return;
            }

            _placeholders.Return(_placeholder);
            int expected = _built.Grids.Length;
            if (_discarded)
            {
                Close();
                _stage = Stage.Ended;
            }
            else if (_grids.Count < expected)
            {
                int created = _grids.Count;
                Close();
                Fail("the game created " + created + " of its " + expected + " grids");
            }
            else
            {
                // Before the game looks for parts that came loose, so that the tracker knows
                // the grids they come from. By the prefab's grid index.
                int count = _piece.Structure.Piece.Grids.Count;
                var grids = new IMyCubeGrid[count];
                var ownSplits = new bool[count];
                for (int i = 0; i < expected; i++)
                {
                    grids[_built.PrefabIndex[i]] = _grids[i];
                    ownSplits[_built.PrefabIndex[i]] = _built.LostBlocks[i];
                }

                _tracker.Arrived(_tag, _piece, grids, ownSplits);

                // Removed blocks may have held parts of a grid together: the game looks for
                // such parts and makes them grids of their own.
                for (int i = 0; i < expected; i++)
                {
                    if (_built.LostBlocks[i])
                        ((MyCubeGrid)_grids[i]).DetectDisconnectsAfterFrame();
                }

                _stage = Stage.InWorld;

                // A pinned piece lies on its parent, not on the terrain: it waits for no
                // ground, and is held only while its job says so.
                if (!_piece.Structure.Piece.HasStatic)
                {
                    _arrived = new MatrixD[_grids.Count];
                    for (int i = 0; i < _grids.Count; i++)
                        _arrived[i] = _grids[i].WorldMatrix;
                    _groundWait = _piece.Kind != PieceKind.Pinned;
                }
            }

            _built = null;
        }

        public void Discard()
        {
            _discarded = true;
            switch (_stage)
            {
                case Stage.Building:
                case Stage.Waiting:
                    _stage = Stage.Ended;
                    _built = null;
                    break;
                case Stage.InWorld:
                    Close();
                    _stage = Stage.Ended;
                    _arrived = null;
                    break;
                case Stage.Spawning:
                    GiveUpOnSpawn();
                    break;
            }
        }

        // Discarded while the game spawns it: the job was cancelled, or the callback did not
        // come in time. The placeholder is not taken back here: the game's worker may still
        // read it, and would find it empty or filled with another piece. The callback
        // returns it. A callback that never comes is not known to happen in a game that
        // goes on: when anything the game calls before it throws, the game ends.
        private void GiveUpOnSpawn()
        {
            Log("Scrapyard: warning: gave up on the spawn of '" + _piece.Structure.Prefab + "' from '" + _placeholder
                + "'. The placeholder stays taken until the game has created the grids; they are closed when they come");
        }

        /// <summary>
        /// Its update, or one of the game's completions it handles (the building of its
        /// grids, their arrival), threw: it fails with <paramref name="why"/>, so that its
        /// job sees it failed in its next step, and lets go of what it holds. It fails
        /// first, so that a second exception in letting go leaves it failed all the same.
        /// </summary>
        /// <remarks>
        /// A waiting piece may have taken its placeholder before the throw, and gives it
        /// back here. The update does not touch a piece the game is spawning; when its
        /// arrival throws, the arrival has given the placeholder back already. A piece
        /// in the world has its grids closed; when its job had already seen it there, the
        /// job keeps it as added, and the tracker hears of the close.
        /// </remarks>
        public void Broke(string why)
        {
            Stage stage = _stage;
            Fail(why);
            _arrived = null;
            if (stage == Stage.Waiting && _placeholder != null)
                _placeholders.Return(_placeholder);
            Close();
        }

        // A completion of the game's threw: the piece breaks as for an update that threw, so
        // that its job sees it failed and the grids it brought are closed, and then it is
        // logged: a log that throws changes nothing of that.
        private void Broken(string what, Exception e)
        {
            Exception again = null;
            try
            {
                Broke("piece creation failed. Check the server log.");
            }
            catch (Exception letGo)
            {
                again = letGo;
            }

            Log("Scrapyard: error: " + what + " failed: " + e);
            if (again != null)
                Log("Scrapyard: error: letting go of a piece of " + Structure + " failed: " + again);
        }

        // The game's completions must throw nothing, so a line the log can't take is lost.
        private void Log(string line)
        {
            Calls.Log(_log, line);
        }

        private void Fail(string why)
        {
            _stage = Stage.Failed;
            _failure = why;
            _built = null;
        }

        // Closes the grids the game created for the piece, not parts that came loose of
        // them later. That is enough as long as a discard comes in the update the grids
        // arrived in: the game looks for loose parts in that frame's after-simulation, after
        // the runner's step, and a step that has seen the piece in the world never discards
        // it. A cancel after that frame and before such a step would leave the parts. A grid
        // whose close throws is logged and keeps none of the others open.
        private void Close()
        {
            foreach (IMyCubeGrid grid in _grids)
            {
                try
                {
                    grid.Close();
                }
                catch (Exception e)
                {
                    Log("Scrapyard: error: closing a grid of a piece of " + Structure + " failed: " + e);
                }
            }

            _grids.Clear();
        }
    }
}
