using System;
using Scrapyard.Engine.Planning;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    // One immutable view per accepted change, including a return to the same
    // value. Input and future clipboard delivery can retain this exact view.
    public sealed class GroundPrediction
    {
        public readonly long Trial, Revision, Generation;
        public readonly float Effective, Offset;
        public readonly Standing Standing;
        public readonly Vector3D? Obstruction;
        public GroundWarning Warning => GroundOffset.Warning(Standing, Offset);

        internal GroundPrediction(long trial, long revision, long generation, float effective,
            float offset, Standing standing, Vector3D? obstruction)
        {
            Trial = trial;
            Revision = revision;
            Generation = generation;
            Effective = effective;
            Offset = offset;
            Standing = standing;
            Obstruction = obstruction;
        }
    }

    // One per client session. The caller sends only returned requests. The
    // same state machine runs on a local host and on a guest.
    public sealed class GroundDraft
    {
        private readonly GroundBinding _binding;
        private readonly Func<bool> _canDeliver;
        private readonly Action<string> _write;
        private GroundAnchor _anchor;
        private GroundMotion _motion;
        private readonly IGroundReader _reader;
        public GroundReply Snapshot { get; private set; }
        private LivePiece _identity;
        private GroundPrediction _displayed;
        private StandingFit _fit;

        public GroundDraft(IGroundReader reader, Func<bool> canDeliver, Action<string> write)
        {
            _reader = reader;
            _binding = new GroundBinding(reader);
            _canDeliver = canDeliver;
            _write = write;
        }

        public bool Visible => _binding.Bound && !_binding.Temporary && View != null;
        public bool Review { get; private set; }
        public GroundDecision Decision { get; private set; }
        internal bool SurveyAvailable => Snapshot?.Status == GroundStatus.Ready && Snapshot.Wheels != null;
        internal GroundEnvelope Envelope => Visible && !NeedsRefresh && Snapshot?.Status == GroundStatus.Ready &&
            _binding.Envelope?.Complete == true ? _binding.Envelope : null;
        internal int VisibleMarkers => SurveyAvailable ? _binding.VisibleMask : 0;
        public WheelReading Marker(int index) => SurveyAvailable ? _binding.Marker(index) : null;

        // An adjustment can arrive before the previous result was drawn.
        // Carry the gate to the new view, including recovery from rejection.
        private bool ReviewAdjustment => Review || Decision == GroundDecision.Rejected;

        public void Presented(GroundPrediction shown)
        {
            if (Visible && shown == View) Review = false;
        }

        // Called every simulation update, even while the tool is hidden.
        public void Observe() => Observe(null);

        public void Observe(MotionTrace trace)
        {
            if (!_binding.Bound) return;
            try
            {
                if (_binding.Check(trace)) return;
            }
            catch { Moved(); throw; }
            Moved();
        }

        public void ObservationGap()
        {
            if (View != null) Moved();
        }

        private void Moved()
        {
            _binding.Stop();
            if (_sent?.Action == GroundAction.Inspect)
            {
                _fit = null;
                NeedsRefresh = View != null;
            }
            else RequireRefresh();
        }

        // The server numbers publications monotonically in this session.
        // A loss can arrive before even the first Inspect reply for a trial.
        private long _lostTrial, _lostRevision;

        public void Lost(long trial, long revision, SelectionLoss cause)
        {
            if (cause == SelectionLoss.Replaced || trial <= 0 || revision < trial) return;
            if (revision > _lostRevision)
            {
                _lostTrial = trial;
                _lostRevision = revision;
            }
            if (View == null || View.Trial != trial || revision < View.Revision) return;
            if (cause == SelectionLoss.Moved)
            {
                if (_sent?.Action != GroundAction.Refresh || revision > View.Revision) Moved();
            }
            else if (_sent?.Action == GroundAction.Inspect)
            {
                _binding.Stop();
                View = null;
                Snapshot = null;
                _fit = null;
            }
            else Lose();
        }

        private long _number, _generation, _sentGeneration;
        private GroundRequest? _sent;
        private int _age;
        private bool _wheel;
        private float? _trailing;
        private bool _sampled, _afterReply;
        private readonly int[] _batch = new int[GroundOffset.MaxSteps];
        internal bool WheelPending => Pending && _wheel;
        internal bool CopyPending => _sent?.Action == GroundAction.Copy;
        internal bool WheelRejected { get; private set; }
        private int _steps;

        public GroundPrediction View { get; private set; }
        public bool Local => _fit != null && !NeedsRefresh;
        public bool NeedsRefresh { get; private set; }
        public bool Pending => _sent.HasValue || _trailing.HasValue;

        // Read on demand, as grids come and go with the player's distance.
        internal bool GridMissing
        {
            get
            {
                if (!NeedsRefresh || _identity == null) return false;
                for (int i = 0; i < _identity.Count; i++)
                    if (!_reader.Exists(_identity.Member(i))) return true;
                return false;
            }
        }
        public float? Requested => _trailing ?? _sent?.Offset;
        public bool Current(GroundPrediction shown) => shown != null && View == shown && !NeedsRefresh && !Pending;

        private GroundRequest? Begin(GroundRequest request)
        {
            if (request.Action == GroundAction.Refresh && !_binding.WaitForRefresh(_identity, _motion))
                return null;
            request.Number = ++_number;
            if (request.Action != GroundAction.Inspect)
            {
                request.Trial = View.Trial;
                request.Revision = View.Revision;
            }
            _displayed = request.Action == GroundAction.Copy ? View : null;
            _sent = request;
            _sentGeneration = _generation;
            _age = 0;
            return request;
        }

        public GroundRequest? Inspect(SelectionRay ray, float? offset = null)
        {
            if (Pending || (offset.HasValue && GroundOffset.Number(offset.Value) == null)) return null;
            ResetWheel();
            return Begin(new GroundRequest { Action = GroundAction.Inspect, Ray = ray, Offset = offset });
        }

        public GroundRequest? Check()
        {
            Observe();
            if (View == null || Pending || (Review && !NeedsRefresh)) return null;
            ResetWheel();
            return Begin(new GroundRequest { Action = NeedsRefresh ? GroundAction.Refresh : GroundAction.Copy,
                Offset = View.Offset });
        }

        public GroundRequest Clear()
        {
            Lose();
            return new GroundRequest { Action = GroundAction.Clear, Number = ++_number };
        }

        public void Lose()
        {
            _sent = null;
            ResetWheel();
            _binding.Stop();
            _identity = null;
            _anchor = null;
            _motion = null;
            Snapshot = null;
            _displayed = null;
            Review = false;
            Decision = GroundDecision.Preview;
            View = null;
            _fit = null;
            NeedsRefresh = false;
            _generation++;
        }

        public GroundRequest? Cancel()
        {
            var sent = _sent;
            if (!sent.HasValue)
            {
                ResetWheel();
                return null;
            }
            // Delivery might have been lost after the server advanced.
            RequireRefresh();
            return new GroundRequest { Action = GroundAction.Cancel, Number = ++_number,
                CancelNumber = sent.Value.Number };
        }

        public void RequireRefresh()
        {
            _sent = null;
            if (_binding.Temporary) _binding.Stop();
            ResetWheel();
            _fit = null;
            NeedsRefresh = View != null;
            _generation++;
        }

        // A server-only delivery omits the fit even on a host. Never infer
        // permission to evaluate locally from a server cache hit.
        public bool Receive(GroundReply reply, bool deliverFit)
        {
            if (!_sent.HasValue || reply == null || reply.Number != _sent.Value.Number ||
                _sentGeneration != _generation || reply.Status == GroundStatus.Queued) return false;
            var sent = _sent.Value;
            // Consume the ticket before calling a guard or a clipboard sink.
            // A reentrant delivery cannot apply the same response twice.
            _sent = null;
            var displayed = _displayed;
            _displayed = null;
            if (!_canDeliver()) { Moved(); return false; }
            if (_sent.HasValue || _sentGeneration != _generation || _number != sent.Number) return false;
            if (sent.Action != GroundAction.Inspect) Observe();
            if (_sentGeneration != _generation) return false;
            bool inspect = sent.Action == GroundAction.Inspect;
            bool stale = reply.Status == GroundStatus.Stale;
            if (reply.Status != GroundStatus.Ready && !stale)
            {
                if (reply.Status == GroundStatus.Denied || (reply.Status == GroundStatus.Lost && !inspect)) Lose();
                else if (inspect || reply.Status != GroundStatus.Busy) RequireRefresh();
                else ResetWheel();
                return false;
            }
            if (stale && (inspect || reply.Trial == 0 || reply.Trial != sent.Trial))
            {
                Lose();
                return false;
            }
            if (reply.Action != sent.Action || reply.ExpectedRevision != sent.Revision ||
                reply.Trial <= 0 || reply.Revision <= sent.Revision || reply.Anchor == null ||
                (!inspect && (_identity == null || !_identity.SameMapping(reply.Identity) ||
                    _identity.Hit != reply.Identity.Hit)) ||
                (!inspect && reply.Trial != sent.Trial) ||
                (inspect && View != null && (reply.Trial == View.Trial || reply.Revision <= View.Revision)) ||
                (!stale && sent.Offset.HasValue && reply.Offset != sent.Offset.Value) ||
                GroundOffset.Number(reply.Offset) == null)
            {
                RequireRefresh();
                return false;
            }

            // A stale reply may resynchronise the revision without binding
            // or writing. An invalidated publication cannot restore a view.
            if (!stale && reply.Trial == _lostTrial && reply.Revision <= _lostRevision)
            {
                if (inspect) Lose();
                else Moved();
                return false;
            }
            bool copy = sent.Action == GroundAction.Copy && !stale;
            bool matches = copy && reply.Decision == GroundDecision.Verified && displayed != null &&
                displayed == View && displayed.Generation == _sentGeneration && displayed.Offset == reply.Offset &&
                displayed.Effective == reply.Effective && displayed.Standing.Code == StandingFailure.None &&
                reply.Standing.Code == StandingFailure.None && reply.Reusable && Visible &&
                _anchor.SamePlacement(reply.Anchor, displayed.Standing, reply.Standing);

            // A stale revision can recover an offset, never a new pose anchor.
            if (stale)
            {
                _binding.ForgetSurvey();
                if (_binding.Temporary) _binding.Stop();
            }
            if (!stale && reply.MemberWheels != null)
            {
                var a = reply.Anchor;
                try
                {
                    reply.Motion = reply.Reused || reply.Decision == GroundDecision.Verified ? _motion :
                        new GroundMotion(reply.Identity, a.World, a.Reference, a.Box, a.Static, reply.MemberWheels, reply.Wheels, _reader);
                }
                catch (ArgumentException) { RequireRefresh(); return false; }
            }
            if (!stale && !_binding.Bind(reply))
            {
                RequireRefresh();
                return false;
            }
            _identity = reply.Identity;
            _anchor = reply.Anchor;
            if (!stale) _motion = reply.Motion;
            Snapshot = reply;
            NeedsRefresh = !reply.Reusable || !_binding.Bound;
            _fit = deliverFit && !NeedsRefresh ? reply.Fit : null;
            if (_fit != null && !Agrees(reply))
            {
                _fit = null;
                matches = false;
            }
            Decision = reply.Standing.Code != StandingFailure.None ? GroundDecision.Rejected :
                matches ? GroundDecision.Verified :
                copy || stale || sent.Action == GroundAction.Refresh ||
                    (sent.Action == GroundAction.Adjust && ReviewAdjustment)
                    ? GroundDecision.Review : GroundDecision.Preview;
            Review = Decision == GroundDecision.Review;
            View = new GroundPrediction(reply.Trial, reply.Revision, ++_generation, reply.Effective,
                reply.Offset, reply.Standing, reply.Obstruction);
            // Keep at most one absolute target. Only a later input sample may
            // dispatch it. A sample taken before this reply cannot authorize it.
            if (!_wheel || stale || !reply.Reused || NeedsRefresh || Local ||
                reply.Standing.Code != StandingFailure.None ||
                (!_trailing.HasValue && (!_sampled || _steps == 0)))
                ResetWheel();
            else
            {
                // A notch can have been sampled just before delivery but
                // still await consumption by this simulation update.
                _trailing = _trailing ?? reply.Offset;
                _afterReply = false;
            }
            if (matches) _write(GroundOffset.Attribute(reply.Offset));
            return true;
        }

        private bool Agrees(GroundReply reply)
        {
            try
            {
                Vector3D? peak;
                var local = _fit.Evaluate(reply.Offset, out peak);
                return _anchor.SamePlacement(_anchor, local, reply.Standing);
            }
            catch (Exception) { return false; }
        }

        // Shift-click and other single adjustments never start a wheel gesture.
        public bool Adjust(int steps, bool fine, out GroundRequest? request)
        {
            request = null;
            Observe();
            if (Pending) return false;
            ResetWheel();
            return Change(steps, fine, false, out request);
        }

        private bool Change(int steps, bool fine, bool wheel, out GroundRequest? request)
        {
            request = null;
            float next;
            if (View == null || !GroundOffset.Step(View.Offset, steps, fine, out next)) return false;
            return Apply(next, wheel, out request);
        }

        private bool Apply(float next, bool wheel, out GroundRequest? request)
        {
            request = null;
            if (Local)
            {
                Vector3D? obstruction;
                Standing standing;
                try { standing = _fit.Evaluate(next, out obstruction); }
                catch (Exception)
                {
                    RequireRefresh();
                    request = Begin(new GroundRequest { Action = GroundAction.Refresh, Offset = next });
                    return request.HasValue;
                }
                Decision = standing.Code != StandingFailure.None ? GroundDecision.Rejected :
                    ReviewAdjustment ? GroundDecision.Review : GroundDecision.Preview;
                Review = Decision == GroundDecision.Review;
                View = new GroundPrediction(View.Trial, View.Revision, ++_generation, View.Effective,
                    next, standing, obstruction);
            }
            else
            {
                _wheel = wheel && !NeedsRefresh;
                request = Begin(new GroundRequest { Action = NeedsRefresh ? GroundAction.Refresh : GroundAction.Adjust,
                    Offset = next });
                return request.HasValue;
            }
            return true;
        }

        // Preserve order even across reversals. The magnitude encodes the
        // step size. Never combine steps before validating their storage.
        public bool SampleWheel(int steps, bool fine)
        {
            _sampled = true;
            _afterReply = !_sent.HasValue;
            int step = steps < 0 ? -1 : 1;
            while (steps != 0 && _steps < _batch.Length)
            {
                _batch[_steps++] = fine ? step : step * 25;
                steps -= step;
            }
            return steps == 0;
        }

        public void ResetWheel()
        {
            _steps = 0;
            _sampled = _wheel = _afterReply = false;
            _trailing = null;
        }

        public bool Update(bool eligible, bool cancel, out GroundRequest? request)
        {
            request = null;
            WheelRejected = false;
            if (cancel)
            {
                request = Cancel();
                Observe();
                return false;
            }
            Observe();
            if (_sent.HasValue && ++_age >= GroundService.Deadline)
            {
                RequireRefresh();
                return false;
            }
            if (!eligible || !_sampled)
            {
                ResetWheel();
                return false;
            }
            _sampled = false;
            int count = _steps;
            _steps = 0;
            if (View == null || (Pending ? !_wheel : count == 0)) return false;
            float target = Requested ?? View.Offset;
            for (int i = 0; i < count; i++)
            {
                int step = _batch[i];
                if (!GroundOffset.Step(target, step < 0 ? -1 : 1, step == 1 || step == -1, out target))
                {
                    WheelRejected = true;
                    ResetWheel();
                    return false;
                }
            }
            if (!Pending)
            {
                // Check every intermediate value above, even if a reversal
                // leaves the displayed prediction and server revision intact.
                if (target == View.Offset) return false;
                WheelRejected = !Apply(target, true, out request);
                return !WheelRejected;
            }
            if (_sent.HasValue)
            {
                _trailing = target == _sent.Value.Offset ? (float?)null : target;
                return true;
            }
            if (!_afterReply)
            {
                _trailing = target;
                return true;
            }
            _trailing = null;
            if (target == View.Offset)
            {
                ResetWheel();
                return false;
            }
            request = Begin(new GroundRequest { Action = GroundAction.Adjust, Offset = target });
            return true;
        }
    }
}
