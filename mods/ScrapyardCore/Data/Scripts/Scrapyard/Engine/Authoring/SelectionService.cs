using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Tracking;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    public enum PinMode { Auto, Fixed, Ground }

    // Player and session are opaque identity tokens, compared by reference. The game
    // adapter supplies the local player or authenticates a guest on every request.
    public sealed class SelectionOwner
    {
        public readonly ulong Id;
        public readonly object Player, Session;
        public SelectionOwner(ulong id, object player, object session)
        {
            Id = id;
            Player = player;
            Session = session;
        }

        public bool Same(SelectionOwner other)
        {
            return other != null && Id == other.Id && Player == other.Player && Session == other.Session;
        }
    }

    public enum SelectionLoss { None, Closed, Split, Merged, Membership, Access, TrackingEnded, Changed, Cleared, Replaced, Unloaded }
    public enum SelectionOutcome { Failed, Cleared, Selected, MeasuredOnly, Exportable }

    public interface IParentWatch
    {
        bool Current { get; }
        SelectionLoss Cause { get; }
        void Stop();
    }

    public interface ISelectionWorld : ISupportRays
    {
        bool Allowed(SelectionOwner owner);
        string Pick(SelectionOwner owner, Vector3D start, Vector3D end, out LiveGroup group);
        IParentWatch Watch(LiveGroup group);
        string Refresh(IParentWatch watch, long hit, out LiveGroup group);
        Vector3D Down(Vector3D point);
        GroundMap Map(Vector3D parent, Vector3D child, long supportBody);
    }

    public sealed class SelectionResult
    {
        public readonly long Generation;
        public readonly LivePiece Parent, Child;
        public readonly MeasuredPin Pin;
        public readonly Measurement Values;
        public SelectionOutcome Outcome => Failure != null ? SelectionOutcome.Failed
            : Parent == null ? SelectionOutcome.Cleared
            : Child == null ? SelectionOutcome.Selected
            : Pin == null ? SelectionOutcome.MeasuredOnly : SelectionOutcome.Exportable;
        public readonly string Failure, Reason;
        public readonly Support Survey;

        internal SelectionResult(string failure = null, long generation = 0, LivePiece parent = null,
            LivePiece child = null, MeasuredPin pin = null, string reason = null, Support survey = null, Measurement values = null)
        {
            Failure = failure;
            Generation = generation;
            Parent = parent;
            Child = child;
            Pin = pin;
            Values = values;
            Reason = reason;
            Survey = survey;
        }
    }

    /// <summary>Simulation-thread operations shared by a local host and remote admins.</summary>
    public sealed class SelectionService
    {
        private sealed class Parent
        {
            public SelectionOwner Owner;
            public LivePiece Identity;
            public IParentWatch Watch;
            public long Generation;
        }

        private readonly ISelectionWorld _world;
        private readonly ContentRegistry _content;
        private readonly ClusterTable _table;
        private readonly Dictionary<ulong, Parent> _parents = new Dictionary<ulong, Parent>();
        private long _generation;
        private bool _closed;
        public int Count => _parents.Count;
        public Action<ulong, long, SelectionLoss> Invalidated;

        public SelectionService(ISelectionWorld world, ContentRegistry content, ClusterTable table)
        {
            _world = world;
            _content = content;
            _table = table;
        }

        private bool Allowed(SelectionOwner owner)
        {
            return !_closed && _table != null && _content != null && owner != null && owner.Id != 0
                && owner.Player != null && owner.Session != null && _world.Allowed(owner);
        }

        private string Access(SelectionOwner owner, out Parent parent)
        {
            parent = null;
            bool allowed = Allowed(owner);
            Parent saved;
            if (owner != null && _parents.TryGetValue(owner.Id, out saved))
            {
                if (!Allowed(saved.Owner)) Drop(saved, SelectionLoss.Access);
                else if (!saved.Watch.Current) Drop(saved, saved.Watch.Cause);
                else if (saved.Owner.Same(owner)) parent = saved;
                else return "This session is no longer current.";
            }
            return allowed ? null : "Measurement needs a current admin session and tracking.";
        }

        private void Drop(Parent saved, SelectionLoss cause)
        {
            Parent current;
            if (!_parents.TryGetValue(saved.Owner.Id, out current) || current != saved) return;
            _parents.Remove(saved.Owner.Id);
            saved.Watch.Stop();
            Invalidated?.Invoke(saved.Owner.Id, saved.Generation, cause);
        }

        public void Sweep()
        {
            if (_parents.Count == 0) return;
            Exception first = null;
            foreach (var saved in new List<Parent>(_parents.Values))
            {
                try
                {
                    if (!Allowed(saved.Owner)) Drop(saved, _closed ? SelectionLoss.Unloaded : SelectionLoss.Access);
                    else if (!saved.Watch.Current) Drop(saved, saved.Watch.Cause);
                    else
                    {
                        var loss = saved.Identity.MappingLoss(_table);
                        if (loss != SelectionLoss.None) Drop(saved, loss);
                    }
                }
                catch (Exception ex) { if (first == null) first = ex; }
            }
            if (first != null) throw first;
        }

        public void Unload()
        {
            _closed = true;
            try { Sweep(); }
            finally { Invalidated = null; }
        }

        // A confirmed denial is authoritative immediately, even if promotion follows before Sweep.
        internal void Revoke(ulong id)
        {
            Parent saved;
            if (_parents.TryGetValue(id, out saved)) Drop(saved, SelectionLoss.Access);
        }

        internal long CurrentGeneration(SelectionOwner owner)
        {
            Parent saved;
            return Access(owner, out saved) == null && saved != null ? saved.Generation : 0;
        }

        public SelectionResult Clear(SelectionOwner owner)
        {
            Parent saved;
            string error = Access(owner, out saved);
            if (error == null && saved != null) Drop(saved, SelectionLoss.Cleared);
            return new SelectionResult(error);
        }

        private string Pick(SelectionOwner owner, SelectionRay ray, string use, out LiveGroup group, out LivePiece piece, bool suggestParent = false)
        {
            piece = null;
            group = null;
            Vector3D end;
            if (!ray.End(out end)) return "Invalid camera ray.";
            return _world.Pick(owner, ray.Origin, end, out group) ?? LivePiece.Resolve(group, use, _content, _table, out piece, suggestParent);
        }

        public SelectionResult From(SelectionOwner owner, SelectionRay ray, string use = null)
        {
            Parent old;
            string error = Access(owner, out old);
            if (error != null) return new SelectionResult(error);
            LiveGroup group;
            LivePiece piece;
            error = Pick(owner, ray, use, out group, out piece, suggestParent: true);
            if (error != null) return new SelectionResult(error, old?.Generation ?? 0);
            var watch = _world.Watch(group);
            if (watch == null) return new SelectionResult("Could not watch the selected group.", old?.Generation ?? 0);
            bool installed = false;
            try
            {
                if (!Allowed(owner)) return new SelectionResult("The selection or access changed.");
                if (!watch.Current) return new SelectionResult("The selection changed. Try again.", old?.Generation ?? 0);
                var next = new Parent { Owner = owner, Identity = piece.Identity(), Watch = watch, Generation = ++_generation };
                _parents[owner.Id] = next;
                installed = true;
                if (old != null)
                {
                    old.Watch.Stop();
                    Invalidated?.Invoke(old.Owner.Id, old.Generation, SelectionLoss.Replaced);
                }
                return new SelectionResult(null, next.Generation, piece);
            }
            finally { if (!installed) watch.Stop(); }
        }

        public SelectionResult Measure(SelectionOwner owner, SelectionRay ray, PinMode mode = PinMode.Auto, string use = null)
        {
            Parent saved;
            string error = Access(owner, out saved);
            if (error != null) return new SelectionResult(error);
            if (saved == null) return new SelectionResult("Select the parent again with /sy measure from.");
            if (mode != PinMode.Auto && mode != PinMode.Fixed && mode != PinMode.Ground)
                return new SelectionResult("Choose one placement mode.", saved.Generation);
            var id = saved.Identity;
            LiveGroup group;
            LivePiece parent = null, child;
            error = _world.Refresh(saved.Watch, id.Hit, out group);
            if (error == null)
            {
                // From describes the original pick. Re-read all geometry and membership,
                // without making the picked block a dependency of the whole grid.
                if (group.Hit != id.Hit) error = "The selected grid changed.";
                else
                {
                    group.Cell = id.Cell;
                    group.Block = id.Block;
                    error = LivePiece.Resolve(group, id.Source == FrameSource.LiveOverride ? id.Key : null, _content, _table, out parent, suggestParent: true);
                }
            }
            if (error != null || !id.SameMapping(parent))
            {
                bool lostTracking = parent != null && id.OwnerKey != null && parent.OwnerKey == null;
                Drop(saved, lostTracking ? SelectionLoss.TrackingEnded : SelectionLoss.Changed);
                return new SelectionResult(lostTracking
                    ? "Tracking ended. Select the parent again. Its live frame may differ from the definition."
                    : (error ?? "The parent changed.") + " Select the parent again.");
            }
            error = Pick(owner, ray, use, out group, out child);
            if (error != null) return new SelectionResult(error, saved.Generation);
            for (int j = 0; j < parent.Count; j++)
                if (group.Contains(parent.Member(j))) return new SelectionResult("Choose a child outside the parent's mechanical group.", saved.Generation);

            Support survey = null;
            string reason;
            if (child.Pose.RequiresGround)
            {
                if (mode == PinMode.Fixed) return new SelectionResult("Static pieces require ground placement.", saved.Generation);
                mode = PinMode.Ground;
                reason = "Static pieces require ground placement.";
            }
            else if (mode == PinMode.Auto)
            {
                Vector3D sample;
                error = child.SupportPoint(group, _content, out sample);
                if (error != null) return new SelectionResult(error, saved.Generation);
                survey = Support.Read(group, _world.Down(sample), _world);
                if (survey.Kind == SupportKind.Uncertain)
                {
                    string detail = survey.NoGravity ? " Use /sy measure fixed." :
                        "\nContacts on grids " + survey.Floor + ", on terrain " + survey.Terrain + " (" + survey.Samples + " samples)." +
                        "\nOn a deck use /sy measure fixed. On terrain use /sy measure ground.";
                    return new SelectionResult("Could not choose placement. " + survey.Failure + detail, saved.Generation, survey: survey);
                }
                mode = survey.Kind == SupportKind.Floor ? PinMode.Fixed : PinMode.Ground;
                reason = mode == PinMode.Fixed ? "Supported by a grid." : "Supported by terrain.";
            }
            else reason = "Explicit placement mode.";

            Measurement values;
            if (mode == PinMode.Fixed)
            {
                parent.IgnoreGroundLift();
                child.IgnoreGroundLift();
                values = new Measurement(PiecePose.Relative(parent.World, child.World));
            }
            else
            {
                var from = GroundMap.CurrentPose(parent.Pose, parent.World);
                var to = GroundMap.CurrentPose(child.Pose, child.World);
                var map = _world.Map(from.Translation, to.Translation, survey == null ? 0 : survey.Body);
                error = Measurement.Ground(from, to, map, out values);
                if (error != null && survey != null)
                    error = "Terrain support found. " + error + "\nUse /sy measure fixed to keep this pose.";
            }
            if (!Allowed(owner) || !saved.Watch.Current)
            {
                Drop(saved, saved.Watch.Current ? SelectionLoss.Access : saved.Watch.Cause);
                return new SelectionResult("The selection or access changed.");
            }
            if (error != null) return new SelectionResult(error, saved.Generation, survey: survey);

            // A part is already included when its owner spawns. Never manufacture
            // a pasteable pin or a slot for either side of such a measurement.
            MeasuredPin pin = parent.IsPart || child.IsPart ? null : values.Export();
            if (pin != null && pin.Failure != null)
                return new SelectionResult(pin.Failure, saved.Generation, survey: survey);
            return new SelectionResult(null, saved.Generation, parent, child, pin, reason, survey, values);
        }
    }
}
