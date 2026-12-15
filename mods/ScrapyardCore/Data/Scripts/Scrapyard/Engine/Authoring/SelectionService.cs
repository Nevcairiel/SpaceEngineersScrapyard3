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

    public interface IParentWatch
    {
        bool Current { get; }
        void Stop();
    }

    public interface ISelectionWorld : ISupportRays
    {
        bool Allowed(SelectionOwner owner);
        string Pick(SelectionOwner owner, Vector3D start, Vector3D end, out LiveGroup group);
        IParentWatch Watch(LiveGroup group);
        string Refresh(IParentWatch watch, long hit, Vector3I cell, out LiveGroup group);
        Vector3D Down(Vector3D point);
        GroundMap Map(Vector3D parent, Vector3D child, long supportBody);
    }

    public sealed class SelectionResult
    {
        public readonly long Generation;
        public readonly LivePiece Parent, Child;
        public readonly MeasuredPin Pin;
        public readonly string Failure, Reason;
        public readonly Support Survey;

        internal SelectionResult(string failure = null, long generation = 0, LivePiece parent = null,
            LivePiece child = null, MeasuredPin pin = null, string reason = null, Support survey = null)
        {
            Failure = failure;
            Generation = generation;
            Parent = parent;
            Child = child;
            Pin = pin;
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
        public Action<ulong, long> Invalidated;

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
                if (!Allowed(saved.Owner) || !saved.Watch.Current) Drop(saved);
                else if (saved.Owner.Same(owner)) parent = saved;
                else return "This session is no longer current.";
            }
            return allowed ? null : "Measurement needs a current admin session and tracking.";
        }

        private void Drop(Parent saved)
        {
            Parent current;
            if (!_parents.TryGetValue(saved.Owner.Id, out current) || current != saved) return;
            _parents.Remove(saved.Owner.Id);
            saved.Watch.Stop();
            Invalidated?.Invoke(saved.Owner.Id, saved.Generation);
        }

        public void Sweep()
        {
            if (_parents.Count == 0) return;
            foreach (var saved in new List<Parent>(_parents.Values))
                if (!Allowed(saved.Owner) || !saved.Watch.Current) Drop(saved);
        }

        public void Unload()
        {
            _closed = true;
            Sweep();
            Invalidated = null;
        }

        public SelectionResult Clear(SelectionOwner owner)
        {
            Parent saved;
            string error = Access(owner, out saved);
            if (error == null && saved != null) Drop(saved);
            return new SelectionResult(error);
        }

        private string Pick(SelectionOwner owner, SelectionRay ray, string use, out LiveGroup group, out LivePiece piece)
        {
            piece = null;
            group = null;
            Vector3D end;
            if (!ray.End(out end)) return "Invalid camera ray.";
            return _world.Pick(owner, ray.Origin, end, out group) ?? LivePiece.Resolve(group, use, _content, _table, out piece);
        }

        public SelectionResult From(SelectionOwner owner, SelectionRay ray, string use = null)
        {
            Parent old;
            string error = Access(owner, out old);
            if (error != null) return new SelectionResult(error);
            LiveGroup group;
            LivePiece piece;
            error = Pick(owner, ray, use, out group, out piece);
            if (error != null) return new SelectionResult(error);
            var watch = _world.Watch(group);
            if (watch == null) return new SelectionResult("Could not watch the selected group.");
            bool installed = false;
            try
            {
                if (!Allowed(owner) || !watch.Current) return new SelectionResult("The selection changed. Try again.");
                var next = new Parent { Owner = owner, Identity = piece.Identity(), Watch = watch, Generation = ++_generation };
                _parents[owner.Id] = next;
                installed = true;
                if (old != null)
                {
                    old.Watch.Stop();
                    Invalidated?.Invoke(old.Owner.Id, old.Generation);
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
                return new SelectionResult("Choose one placement mode.");
            var id = saved.Identity;
            LiveGroup group;
            LivePiece parent = null, child;
            error = _world.Refresh(saved.Watch, id.Hit, id.Cell, out group)
                ?? LivePiece.Resolve(group, id.Source == FrameSource.LiveOverride ? id.Key : null, _content, _table, out parent);
            if (error != null || !id.SameMapping(parent))
            {
                Drop(saved);
                return new SelectionResult((error ?? "The parent changed.") + " Select the parent again.");
            }
            error = Pick(owner, ray, use, out group, out child);
            if (error != null) return new SelectionResult(error);
            for (int j = 0; j < parent.Count; j++)
                if (group.Contains(parent.Member(j))) return new SelectionResult("Choose a child outside the parent's mechanical group.");

            Support survey = null;
            string reason;
            if (child.Pose.RequiresGround)
            {
                if (mode == PinMode.Fixed) return new SelectionResult("Static pieces require ground placement.");
                mode = PinMode.Ground;
                reason = "Static pieces require ground placement.";
            }
            else if (mode == PinMode.Auto)
            {
                survey = Support.Read(group, _world.Down(child.World.Translation), _world);
                if (survey.Kind == SupportKind.Uncertain)
                    return new SelectionResult(survey.Failure + " Choose /sy measure ground or /sy measure fixed.", survey: survey);
                mode = survey.Kind == SupportKind.Floor ? PinMode.Fixed : PinMode.Ground;
                reason = mode == PinMode.Fixed ? "Supported by a grid." : "Supported by terrain.";
            }
            else reason = "Explicit placement mode.";

            var pin = mode == PinMode.Fixed ? MeasuredPin.Fixed(parent.Pose, child.Pose)
                : MeasuredPin.Ground(parent.Pose, child.Pose, _world.Map(parent.World.Translation, child.World.Translation, survey == null ? 0 : survey.Body));
            if (!Allowed(owner) || !saved.Watch.Current)
            {
                Drop(saved);
                return new SelectionResult("The selection or access changed.");
            }
            if (pin.Failure != null) return new SelectionResult(pin.Failure, survey: survey);
            return new SelectionResult(null, saved.Generation, parent, child, pin, reason, survey);
        }
    }
}
