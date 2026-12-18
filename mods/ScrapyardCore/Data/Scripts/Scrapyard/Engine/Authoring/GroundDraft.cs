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
        private StandingFit _fit;
        private long _number, _generation, _sentGeneration;
        private GroundRequest? _sent;
        private int _age;
        private bool _wheel;
        private float? _trailing;
        private bool _sampled, _fine, _afterReply;
        private int _steps;

        public GroundPrediction View { get; private set; }
        public bool Local => _fit != null && !NeedsRefresh;
        public bool NeedsRefresh { get; private set; }
        public bool Pending => _sent.HasValue || _trailing.HasValue;
        public float? Requested => _trailing ?? _sent?.Offset;
        public bool Current(GroundPrediction shown) => shown != null && View == shown && !NeedsRefresh && !Pending;

        private GroundRequest Begin(GroundRequest request)
        {
            request.Number = ++_number;
            if (request.Action != GroundAction.Inspect)
            {
                request.Trial = View.Trial;
                request.Revision = View.Revision;
            }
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
            if (View == null || Pending) return null;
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
            _sent = null;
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
            if (reply.Trial <= 0 || reply.Revision <= sent.Revision ||
                (!inspect && reply.Trial != sent.Trial) ||
                (inspect && View != null && (reply.Trial == View.Trial || reply.Revision <= View.Revision)) ||
                (!stale && sent.Offset.HasValue && reply.Offset != sent.Offset.Value) ||
                GroundOffset.Number(reply.Offset) == null)
            {
                RequireRefresh();
                return false;
            }

            _fit = deliverFit && reply.Reusable ? reply.Fit : null;
            NeedsRefresh = !reply.Reusable;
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
            return true;
        }

        // Shift-click and other single adjustments never start a wheel gesture.
        public bool Adjust(int steps, bool fine, out GroundRequest? request)
        {
            request = null;
            if (Pending) return false;
            ResetWheel();
            return Change(steps, fine, false, out request);
        }

        private bool Change(int steps, bool fine, bool wheel, out GroundRequest? request)
        {
            request = null;
            float next;
            if (View == null || !GroundOffset.Step(View.Offset, steps, fine, out next)) return false;
            if (Local)
            {
                Vector3D? obstruction;
                var standing = _fit.Evaluate(next, out obstruction);
                View = new GroundPrediction(View.Trial, View.Revision, ++_generation, View.Effective,
                    next, standing, obstruction);
            }
            else
            {
                _wheel = wheel && !NeedsRefresh;
                request = Begin(new GroundRequest { Action = NeedsRefresh ? GroundAction.Refresh : GroundAction.Adjust,
                    Offset = next });
            }
            return true;
        }

        // Step 4 supplies whole notches and a neutral sample on every eligible
        // input update. Simulation can consume each sample only once.
        public void SampleWheel(int steps, bool fine)
        {
            _sampled = true;
            _steps = steps;
            _fine = fine;
            _afterReply = !_sent.HasValue;
        }

        public void ResetWheel()
        {
            _sampled = _wheel = _afterReply = false;
            _trailing = null;
        }

        public bool Update(bool eligible, bool cancel, out GroundRequest? request)
        {
            request = null;
            if (cancel)
            {
                request = Cancel();
                return false;
            }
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
            if (!Pending) return _steps != 0 && Change(_steps, _fine, true, out request);
            if (!_wheel) return false;

            float target = Requested.Value;
            if (_steps != 0 && !GroundOffset.Step(target, _steps, _fine, out target))
            {
                ResetWheel();
                return false;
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
