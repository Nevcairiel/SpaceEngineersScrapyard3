using System;
using System.Collections.Generic;
using Scrapyard.Engine.Planning;

namespace Scrapyard.Engine.Spawning
{
    public enum SpawnState
    {
        Running,
        Done,
        Failed,
    }

    public enum PieceOutcome
    {
        /// <summary>Not started yet.</summary>
        Waiting,
        /// <summary>Started and not yet in the world.</summary>
        Started,
        /// <summary>In the world.</summary>
        Added,
        /// <summary>Started and not created; <see cref="SpawnJob.Failures"/> says why.</summary>
        Failed,
        /// <summary>Never started: what it hangs on is not in the world, or the job was cancelled.</summary>
        Skipped,
    }

    /// <summary>
    /// Brings a plan's pieces into the world over as many ticks as it takes: the anchor
    /// first and alone, then the others in the plan's order, each once its parent stands,
    /// and no more blocks in a tick than the budget. A piece that fails is left out with
    /// what hangs on it. The job fails when its anchor fails or when it is cancelled.
    /// <para>
    /// A piece is kept held where it came while a piece pinned on it, directly or through
    /// other pinned pieces, is still to come: its weight would otherwise land on a parent
    /// that may already have moved.
    /// </para>
    /// </summary>
    public sealed class SpawnJob
    {
        private readonly ClusterPlan _plan;
        private readonly long _owner;
        private readonly IPieceFactory _factory;
        private readonly IPieceHandle[] _handles;
        private readonly PieceOutcome[] _outcomes;
        /// <summary>The steps a started piece was found still working.</summary>
        private readonly int[] _worked;
        private readonly int _timeout;
        private readonly string[] _why;
        private readonly List<string> _failures = new List<string>();

        public SpawnJob(ClusterPlan plan, long owner, IPieceFactory factory, long cluster, int pieceTimeoutTicks = SpawnSettings.PieceTimeoutTicks)
        {
            _timeout = pieceTimeoutTicks;
            _plan = plan;
            Cluster = cluster;
            _owner = owner;
            _factory = factory;
            int count = plan.Pieces.Count;
            _handles = new IPieceHandle[count];
            _outcomes = new PieceOutcome[count];
            _worked = new int[count];
            _why = new string[count];
            State = count == 0 ? SpawnState.Done : SpawnState.Running;
        }

        public SpawnState State { get; private set; }

        /// <summary>The id of the cluster the job brings into the world. Its pieces are started with it.</summary>
        public long Cluster { get; private set; }

        /// <summary>One for each of the plan's pieces.</summary>
        public IList<PieceOutcome> Outcomes
        {
            get { return _outcomes; }
        }

        /// <summary>
        /// "A/Shed: why" for each failed piece, by its structure's key, in the plan's order;
        /// then the reason of a job cancelled with one. A job cancelled without a reason and
        /// with nothing working has none.
        /// </summary>
        public IList<string> Failures
        {
            get { return _failures; }
        }

        /// <summary>The blocks of the pieces the last step started: saturated at int.MaxValue for budget accounting.</summary>
        public int StartedBlocks { get; private set; }

        /// <summary>
        /// One tick's work: looks at every started piece, then starts waiting ones while the
        /// blocks started in this step are under the budget. So the first piece of a step is
        /// started whatever its size, and with no budget none is.
        /// <para>
        /// Then it sets <see cref="IPieceHandle.KeepHeld"/> on every piece that is Started or
        /// Added: true while a piece pinned on it, directly or through other pinned pieces,
        /// is Waiting or Started. It is set from the step that starts the piece, as the
        /// factory may see it arrive and find its ground before the next step. A handle that
        /// throws there keeps no other from being told; the step's work is done, and then the
        /// first exception leaves.
        /// </para>
        /// </summary>
        public SpawnState Step(int blockBudget)
        {
            StartedBlocks = 0;
            if (State != SpawnState.Running)
                return State;

            for (int i = 0; i < _outcomes.Length; i++)
            {
                if (_outcomes[i] == PieceOutcome.Started)
                    Look(i);
            }

            if (_outcomes[0] == PieceOutcome.Failed)
                return State = SpawnState.Failed;

            bool open = false;
            for (int i = 0; i < _outcomes.Length; i++)
            {
                if (_outcomes[i] == PieceOutcome.Waiting && StartedBlocks < blockBudget && CanStart(i))
                {
                    _handles[i] = _factory.Start(_plan.Pieces[i], _owner, new PieceTag { Cluster = Cluster, Piece = i });
                    _outcomes[i] = PieceOutcome.Started;
                    StartedBlocks = (int)Math.Min(int.MaxValue, (long)StartedBlocks + _plan.Pieces[i].Structure.Piece.Blocks);
                }

                open |= _outcomes[i] == PieceOutcome.Waiting || _outcomes[i] == PieceOutcome.Started;
            }

            State = open ? SpawnState.Running : SpawnState.Done;
            TellHeld();
            return State;
        }

        /// <summary>
        /// Ends a running job: every piece the job has not yet seen in the world is discarded
        /// and fails, also one that arrived since the last step. Nothing more is started, and
        /// the job is Failed. What a step has seen in the world stays there, and is let go
        /// (<see cref="IPieceHandle.KeepHeld"/> false).
        /// </summary>
        public void Cancel()
        {
            Cancel(null);
        }

        /// <summary>
        /// As <see cref="Cancel()"/>, for a reason: the pieces it discards fail with
        /// <paramref name="why"/>, and it is added once more to <see cref="Failures"/> as a
        /// line about the job, after those of the pieces. Null: as <see cref="Cancel()"/>.
        /// <para>
        /// A handle that throws, as it is asked or discarded, keeps no other piece from being
        /// discarded: its piece fails with "; discarding it failed unexpectedly: …" after its
        /// reason, the job is cancelled as a whole, and then the first exception leaves.
        /// </para>
        /// </summary>
        public void Cancel(string why)
        {
            if (State != SpawnState.Running)
                return;

            try
            {
                Calls.Each(_outcomes.Length, i =>
                {
                    if (_outcomes[i] == PieceOutcome.Started)
                        Discard(i, why ?? "the job was cancelled");
                    else if (_outcomes[i] == PieceOutcome.Waiting)
                        _outcomes[i] = PieceOutcome.Skipped;
                    else if (_outcomes[i] == PieceOutcome.Added)
                        _handles[i].KeepHeld = false;
                });
            }
            finally
            {
                // Nothing fails after this, so the line is not lost to a later rebuild of the list.
                if (why != null)
                    _failures.Add(why);
                State = SpawnState.Failed;
            }
        }

        // A started piece fails, with the words of its handle when it has failed meanwhile.
        // When the handle throws, it fails all the same, and its failure says so.
        private void Discard(int index, string why)
        {
            string failure = why;
            try
            {
                IPieceHandle handle = _handles[index];
                if (handle.Progress == PieceProgress.Failed)
                    failure = handle.Failure;
                handle.Discard();
            }
            catch (Exception e)
            {
                Fail(index, failure + "; discarding it failed unexpectedly: " + e.GetType().Name + ": " + e.Message);
                throw;
            }

            Fail(index, failure);
        }

        private void Look(int index)
        {
            IPieceHandle handle = _handles[index];
            switch (handle.Progress)
            {
                case PieceProgress.InWorld:
                    _outcomes[index] = PieceOutcome.Added;
                    break;
                case PieceProgress.Failed:
                    Fail(index, handle.Failure);
                    break;
                default:
                    if (++_worked[index] > _timeout)
                    {
                        handle.Discard();
                        Fail(index, "it was not created in time");
                    }

                    break;
            }
        }

        /// <summary>Tells every Started or Added piece whether a pinned piece is still to come on it.</summary>
        private void TellHeld()
        {
            // A parent is always earlier in the plan than what hangs on it, so a pass from the
            // end has seen everything pinned on a piece, through others, before the piece.
            bool[] held = new bool[_outcomes.Length];
            for (int i = _outcomes.Length - 1; i > 0; i--)
            {
                PlannedPiece piece = _plan.Pieces[i];
                bool coming = _outcomes[i] == PieceOutcome.Waiting || _outcomes[i] == PieceOutcome.Started;
                if (piece.Kind == PieceKind.Pinned && piece.Parent >= 0 && (coming || held[i]))
                    held[piece.Parent] = true;
            }

            Calls.Each(_outcomes.Length, i =>
            {
                if (_outcomes[i] == PieceOutcome.Started || _outcomes[i] == PieceOutcome.Added)
                    _handles[i].KeepHeld = held[i];
            });
        }

        /// <summary>The anchor at once; any other piece when the anchor and its parent are in the world.</summary>
        private bool CanStart(int index)
        {
            if (index == 0)
                return true;

            int parent = _plan.Pieces[index].Parent;
            return _outcomes[0] == PieceOutcome.Added && (parent < 0 || _outcomes[parent] == PieceOutcome.Added);
        }

        private void Fail(int index, string why)
        {
            _outcomes[index] = PieceOutcome.Failed;
            _why[index] = why ?? "it failed";
            _failures.Clear();
            for (int i = 0; i < _why.Length; i++)
            {
                if (_outcomes[i] == PieceOutcome.Failed)
                    _failures.Add(_plan.Pieces[i].Structure.Key + ": " + _why[i]);
            }

            // A parent is always earlier in the plan than what hangs on it, so one pass
            // reaches everything that hangs on this piece through others. A failed anchor
            // takes every piece with it, whatever its parent says.
            for (int i = index + 1; i < _outcomes.Length; i++)
            {
                int parent = _plan.Pieces[i].Parent;
                bool lost = index == 0 || (parent >= 0 && (_outcomes[parent] == PieceOutcome.Failed || _outcomes[parent] == PieceOutcome.Skipped));
                if (lost && _outcomes[i] == PieceOutcome.Waiting)
                    _outcomes[i] = PieceOutcome.Skipped;
            }
        }
    }
}
