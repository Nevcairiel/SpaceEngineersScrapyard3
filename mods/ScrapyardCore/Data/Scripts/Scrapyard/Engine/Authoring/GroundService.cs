using System;
using System.Collections.Generic;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Settings;
using Scrapyard.Engine.Reports;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    public enum GroundAction { Inspect, Refresh, Adjust, Copy, Cancel, Clear }
    public enum GroundStatus { Queued, Busy, Stale, Denied, Failed, Lost, Budget, Cancelled, Cleared, Ready }

    public struct GroundRequest
    {
        public GroundAction Action;
        public long Number, CancelNumber, Trial, Revision;
        public SelectionRay Ray;
        public float? Offset;
    }

    public enum GroundDecision { Preview, Review, Rejected, Verified }

    // Only a fresh calculation matching the original prediction can carry
    // Verified. Delivery must still check the displayed generation and pose.
    public sealed class GroundReply
    {
        public readonly long Number;
        public readonly GroundStatus Status;
        public readonly string Error;
        public long Trial { get; internal set; }
        public long Revision { get; internal set; }
        public float Effective { get; internal set; }
        public bool Reusable { get; internal set; }
        public long Planet { get; internal set; }
        public LivePiece Identity { get; internal set; }
        public StandingFit Fit { get; internal set; }
        public StandingTrace Trace { get; internal set; }
        public Standing Standing { get; internal set; }
        public Vector3D? Obstruction { get; internal set; }
        public WheelSurvey Wheels { get; internal set; }
        public float Offset { get; internal set; }
        public bool Reused { get; internal set; }
        public GroundDecision Decision { get; internal set; }
        public long ExpectedRevision { get; internal set; }
        public GroundAction Action { get; internal set; }
        internal Vector3I?[] MemberWheels;
        internal GroundAnchor Anchor;
        internal GroundMotion Motion;

        internal GroundReply(long number, GroundStatus status, string error = null)
        {
            Number = number;
            Status = status;
            Error = error;
        }
    }

    /// <summary>Simulation-thread scheduler shared by host and guest requests.</summary>
    public sealed partial class GroundService
    {
        public const int Capacity = 8, MaxCalls = 500, MaxReductions = 500;
        public const int Deadline = 600, Cutoff = Deadline - 30;

        // The watch belongs to the selected target. A publication replaces
        // all calculation inputs and outputs together, even on rejection.
        private sealed class Baseline
        {
            internal readonly long Trial, Revision;
            internal readonly float Offset, Effective;
            internal readonly GroundAnchor Anchor;
            internal readonly GroundMotion Motion;
            internal readonly StandingFit Fit;
            internal readonly Standing Result;
            internal readonly StandingTrace Trace;
            internal readonly Vector3D? Obstruction;

            internal Baseline(long trial, long revision, GroundTrial input, GroundJob job, GroundMotion motion)
            {
                Trial = trial;
                Revision = revision;
                Offset = input.Offset == 0 ? 0 : input.Offset;
                Effective = input.Effective == 0 ? 0 : input.Effective;
                Anchor = job.Anchor;
                Motion = motion;
                Fit = job.Fit;
                Result = job.Result;
                Trace = job.Trace;
                Obstruction = job.Obstruction;
            }

            internal GroundReply Reply(GroundRequest request, LivePiece identity, GroundJob job = null, WheelSurvey wheels = null)
            {
                return new GroundReply(request.Number, job == null ? GroundStatus.Stale : GroundStatus.Ready)
                {
                    Action = request.Action, ExpectedRevision = request.Revision,
                    Trial = Trial, Revision = Revision, Planet = Anchor.Planet, Identity = identity,
                    Anchor = Anchor, Motion = Motion,
                    Fit = Fit, Standing = Result, Trace = Trace, Obstruction = Obstruction,
                    Wheels = wheels, Offset = Offset, Effective = Effective,
                    Reused = job != null && job.Reused, Reusable = Fit != null
                };
            }
        }

        private sealed class Target
        {
            internal IParentWatch Watch;
            internal LivePiece Identity;
            internal Baseline Current;
            internal bool NeedsRefresh, Moved;
        }

        private sealed class Author
        {
            internal SelectionOwner Owner;
            internal long Last, NextPick;
            internal Target Kept;
            internal Work Pending;
        }

        private sealed class Work
        {
            internal Author Author;
            internal GroundRequest Request;
            internal long Due;
            internal Target Target;
            internal GroundJob Job;
            internal GroundMotion Start;
            internal bool RefreshOnly;
            internal int Limit;
            internal float Burial;
            internal bool Picking => Request.Action == GroundAction.Inspect;
        }

        private readonly SelectionService _selection;
        private readonly Func<Vector3D, PlanetGround> _planet;
        private readonly WorldSettings _settings;
        private readonly Func<SelectionOwner, bool> _connected;
        private readonly Dictionary<ulong, Author> _authors = new Dictionary<ulong, Author>();
        private readonly List<Author> _sweep = new List<Author>();
        private readonly List<Work> _queue = new List<Work>();
        private long _tick, _revision;
        private bool _snapshot, _closed, _updating, _pickBlocked, _offerPick;
        public int Waiting => _queue.Count;
        public int Calls { get; private set; }
        public int Reductions { get; private set; }
        public Action<ulong, GroundReply> Completed;
        public Action<ulong, long, long, SelectionLoss> Invalidated;
        public Action<Exception> Fault;
        internal Action<ulong, long> Revoked;

        public GroundService(SelectionService selection, Func<Vector3D, PlanetGround> planet, WorldSettings settings,
            Func<SelectionOwner, bool> connected = null)
        {
            _selection = selection;
            _planet = planet;
            _settings = settings;
            _connected = connected;
        }

        private int Limit => Math.Min(MaxCalls, _settings.SamplesPerTick);

        // Numbers fence reordered requests within a session. Busy advances only
        // this fence, never the active ticket or the retained revision.
        public GroundReply Submit(SelectionOwner owner, GroundRequest request)
        {
            long number = request.Number;
            if (_closed) return new GroundReply(number, GroundStatus.Denied);
            if (_updating && request.Action != GroundAction.Clear && request.Action != GroundAction.Cancel)
                return new GroundReply(number, GroundStatus.Busy);
            if (!_selection.Allowed(owner))
            {
                Author denied;
                if (owner != null && _authors.TryGetValue(owner.Id, out denied) && denied.Owner.Same(owner))
                    Revoke(owner.Id);
                return new GroundReply(number, GroundStatus.Denied);
            }
            Author author;
            if (_authors.TryGetValue(owner.Id, out author) && !author.Owner.Same(owner))
            {
                if (_selection.Allowed(author.Owner)) return new GroundReply(number, GroundStatus.Denied);
                Revoke(owner.Id);
                author = null;
            }
            if (author == null) _authors.Add(owner.Id, author = new Author { Owner = owner });
            var peer = owner.Session as ReportPeer;
            if (number <= author.Last || (peer != null && number <= peer.LastGround))
                return new GroundReply(number, GroundStatus.Stale);
            if (peer != null) peer.LastGround = number;
            author.Last = number;
            if (request.Action == GroundAction.Clear)
            {
                Cancel(author);
                Drop(author, SelectionLoss.Cleared);
                return new GroundReply(number, GroundStatus.Cleared);
            }
            if (request.Action == GroundAction.Cancel)
            {
                if (author.Pending == null || request.CancelNumber != author.Pending.Request.Number)
                    return new GroundReply(number, GroundStatus.Stale);
                Cancel(author);
                return new GroundReply(number, GroundStatus.Cancelled);
            }
            bool pick = request.Action == GroundAction.Inspect;
            if (author.Pending != null || _queue.Count >= Capacity || (pick && _tick < author.NextPick))
                return new GroundReply(number, GroundStatus.Busy);
            if (pick && _snapshot)
            {
                _pickBlocked = true;
                return new GroundReply(number, GroundStatus.Busy);
            }
            if ((!pick && request.Action != GroundAction.Refresh && request.Action != GroundAction.Adjust &&
                request.Action != GroundAction.Copy) || (!pick && !request.Offset.HasValue) ||
                (request.Offset.HasValue && (float.IsNaN(request.Offset.Value) || float.IsInfinity(request.Offset.Value))))
                return new GroundReply(number, GroundStatus.Failed, "Invalid Ground request.");

            var work = new Work { Author = author, Request = request, Due = _tick + Cutoff };
            if (pick)
            {
                if (author.Kept != null) author.Kept.NeedsRefresh = true;
                _snapshot = true;
                _pickBlocked = false;
                _offerPick = false;
                author.NextPick = _tick + MeasureServer.PickWindow;
                LiveGroup group;
                LivePiece piece;
                var error = _selection.Pick(owner, request.Ray, null, out group, out piece);
                if (error != null) return new GroundReply(number, GroundStatus.Failed, error.Detail);
                GroundTrial trial;
                string failure = GroundTrial.Create(piece, _selection.Content, _settings.StaticBurial, request.Offset, out trial);
                if (failure != null) return new GroundReply(number, GroundStatus.Failed, failure);
                work.Start = new GroundMotion(piece, group);
                if (!work.Start.Stationary) return new GroundReply(number, GroundStatus.Failed, "Wait for the grid to stop.");
                work.Target = new Target { Identity = piece.Identity(), Watch = _selection.World.Watch(group) };
                if (work.Target.Watch == null) return new GroundReply(number, GroundStatus.Lost, MeasureError.WatchFailed.Detail);
            }
            else
            {
                work.Target = author.Kept;
                if (work.Target == null || request.Trial != work.Target.Current.Trial)
                    return new GroundReply(number, GroundStatus.Stale);
                var current = work.Target.Current;
                if (Loss(work.Target) != SelectionLoss.None) return new GroundReply(number, GroundStatus.Lost);
                Observe(author);
                if (author.Kept != work.Target || author.Last != number)
                    return new GroundReply(number, GroundStatus.Lost);
                work.RefreshOnly = work.Target.Moved;
                work.Start = work.RefreshOnly ? current.Motion.Pending(_selection.World) : current.Motion;
                if (request.Revision != current.Revision)
                {
                    var stale = current.Reply(request, work.Target.Identity);
                    if (work.Target.NeedsRefresh || work.Target.Moved || !current.Anchor.OnPlanet(_planet(current.Anchor.Site)))
                    {
                        stale.Fit = null;
                        stale.Reusable = false;
                    }
                    return stale;
                }
                if (work.Start == null)
                    return new GroundReply(number, GroundStatus.Failed, "Wait for the grid to stop.");
                if ((work.Target.NeedsRefresh && request.Action != GroundAction.Refresh) ||
                    (request.Action == GroundAction.Copy && current.Fit == null))
                    return new GroundReply(number, GroundStatus.Failed, "Refresh or select again first.");
            }
            try
            {
                if (!_selection.Allowed(owner) || Loss(work.Target) != SelectionLoss.None)
                    return new GroundReply(number, GroundStatus.Lost);
                _queue.Add(work);
                author.Pending = work;
                return new GroundReply(number, GroundStatus.Queued);
            }
            finally
            {
                if (pick && author.Pending != work) work.Target.Watch.Stop();
            }
        }

        private SelectionLoss Loss(Target target)
        {
            if (target.Watch.Current) return _selection.MappingLoss(target.Identity);
            return target.Watch.Cause == SelectionLoss.None ? SelectionLoss.Changed : target.Watch.Cause;
        }

        private void Cancel(Author author)
        {
            var work = author.Pending;
            if (work == null) return;
            author.Pending = null;
            _queue.Remove(work);
            if (work.Picking) work.Target.Watch.Stop();
        }

        // An undeliverable publication has no usable client trial. Drop only
        // that revision, preserving the session's request fence and cooldown.
        internal void Discard(SelectionOwner owner, GroundReply reply)
        {
            Author author;
            if (!_authors.TryGetValue(owner.Id, out author) || !author.Owner.Same(owner)) return;
            var current = author.Kept?.Current;
            if (current != null && current.Trial == reply.Trial && current.Revision == reply.Revision)
                Drop(author, SelectionLoss.Cleared);
        }

        private void Drop(Author author, SelectionLoss cause)
        {
            var old = author.Kept;
            if (old == null) return;
            author.Kept = null;
            old.Watch.Stop();
            NotifyLoss(author, old, cause);
        }

        private void NotifyLoss(Author author, Target old, SelectionLoss cause)
        {
            if (_closed) return;
            try { Invalidated?.Invoke(author.Owner.Id, old.Current.Trial, old.Current.Revision, cause); }
            catch (Exception ex) { Fault?.Invoke(ex); }
        }

        public void Revoke(ulong id)
        {
            Author author;
            if (!_authors.TryGetValue(id, out author)) return;
            _authors.Remove(id);
            long pending = author.Pending?.Request.Number ?? 0;
            try { Cancel(author); }
            finally
            {
                try { Drop(author, _closed ? SelectionLoss.Unloaded : SelectionLoss.Access); }
                finally { if (!_closed && pending != 0) Revoked?.Invoke(id, pending); }
            }
        }

        public void Unload()
        {
            _closed = true;
            Completed = null;
            Invalidated = null;
            Revoked = null;
            foreach (var id in new List<ulong>(_authors.Keys))
            {
                try { Revoke(id); }
                catch (Exception ex) { Fault?.Invoke(ex); }
            }
            Fault = null;
        }
    }
}
