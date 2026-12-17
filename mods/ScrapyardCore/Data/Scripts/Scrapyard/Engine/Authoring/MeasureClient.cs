using System;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Reports;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    // One session and one delivery path. A host never consults a peer or a network sender.
    public sealed class MeasureClient
    {
        private const string Again = "Select the parent with /sy measure from.";
        private readonly Func<MeasureRequest, MeasureResult> _local;
        private readonly Func<Guid> _connection;
        private readonly Func<object> _player;
        private readonly Func<bool> _admin;
        private readonly Func<SelectionRay?> _camera;
        private readonly Func<byte[], bool> _send;
        private readonly Action<string> _chat, _copy, _notify;
        private readonly Action _cancelReport;
        private MeasureRequest _pending;
        private MeasureDrawing _members;
        public Action AfterLocal;
        // Refresh can replace one admin with another and clear the previous selection.
        public bool CanDraw
        {
            get
            {
                if (From == null || !Refresh()) return false;
                return From != null;
            }
        }

        // Local topology evidence retires visuals only. The server owns the selection.
        public void Retire(MeasureRole role)
        {
            if (role == null || role != From && role != Last?.Measured) return;
            role.Drawing = null;
            Last = null;
        }

        private object _current;
        private Guid _key, _from;
        private long _number, _tick, _deadline, _preview, _accessUntil;
        private bool _closed, _denied, _wasAdmin;
        public long Generation { get; private set; }
        public MeasureRole From { get; private set; }
        public MeasureResult Last { get; private set; }
        private const int PreviewTicks = 1200;
        public float PreviewFraction => Last == null ? 0 :
            (float)Math.Max(0, Math.Min(1, (_preview - _tick) / (double)PreviewTicks));

        public MeasureClient(Func<MeasureRequest, MeasureResult> local, Func<Guid> connection,
            Func<object> player, Func<bool> admin, Func<SelectionRay?> camera, Func<byte[], bool> send,
            Action<string> chat, Action<string> copy, Action<string> notify, Action cancelReport)
        {
            _local = local;
            _connection = connection;
            _player = player;
            _admin = admin;
            _camera = camera;
            _send = send;
            _chat = chat;
            _copy = copy;
            _notify = notify;
            _cancelReport = cancelReport;
        }

        private void Forget()
        {
            Generation = 0;
            _from = Guid.Empty;
            From = null;
            _members = null;
            Last = null;
        }

        private bool Refresh()
        {
            if (_closed) return false;
            var player = _player();
            var key = _local == null ? _connection() : Guid.Empty;
            bool admin = player != null && _admin();
            if (player != _current || key != _key || (_wasAdmin && !admin))
            {
                _pending = null;
                Forget();
                _accessUntil = 0;
                _current = player;
                _key = key;
            }
            _wasAdmin = admin;
            return admin;
        }

        public void Update()
        {
            if (_closed) return;
            _tick++;
            if (_pending == null && From == null) return;
            Refresh();
            if (_pending != null && _tick >= _deadline) Fail("Measurement timed out.");
            if (Last != null && _tick >= _preview) Last = null;
        }

        public void CancelCopy()
        {
            if (_pending != null && _pending.Child) _pending = null;
        }

        private void Error(string text) => _chat(CommandWire.Error(text));

        private void Fail(string reason)
        {
            if (_pending == null) return;
            if (!_pending.Child) Forget();
            _pending = null;
            Last = null;
            if (Refresh()) Error(reason + (From == null ? " " + Again : " Repeat the command."));
        }

        public void Request(AdminCommand command, string syntax)
        {
            if (_closed) return;
            if (_pending != null && !_pending.Child) Forget();
            _pending = null;
            Last = null;
            bool admin = Refresh();
            _accessUntil = 0;
            var q = new MeasureRequest { Action = command == null ? 0 : command.Measure, Use = command?.Id,
                Id = Guid.NewGuid(), Connection = _key, Number = ++_number };
            if (q.Child) _cancelReport();
            if (_current == null || _local == null && _key == Guid.Empty)
            {
                if (admin) Error("Measurement unavailable. Retry once connected.");
                return;
            }
            if (!admin)
            {
                if (_local != null)
                {
                    if (!_denied) Error(CommandChat.AdminsOnly);
                    _denied = true;
                }
                else
                {
                    // Ask only for the server's shared, once-per-session refusal. Never transmit a ray.
                    _accessUntil = _tick + 600;
                    TrySend(q, MeasureWire.AccessCheck(_key));
                }
                return;
            }
            if (syntax != null || command == null) { Error(syntax ?? "Invalid measurement."); return; }
            if (q.Child && From == null) { Error(Again); return; }
            if (q.Child) q.Generation = Generation;
            if (q.Action != MeasureAction.Clear)
            {
                var ray = _camera();
                Vector3D end;
                if (!ray.HasValue || !ray.Value.End(out end)) { Error("No usable camera. Check the active view."); return; }
                q.Ray = ray.Value;
            }
            if (!q.Valid()) { Error("Check the structure ID. Use at most 1024 UTF-8 bytes."); return; }
            _pending = q;
            _deadline = _tick + 600;
            if (_local == null) TrySend(q, MeasureWire.Request(q));
            else
            {
                MeasureResult answer;
                try { answer = _local(q); }
                catch (Exception) { if (_pending == q) Fail("Measurement failed."); return; }
                try { Complete(q, answer); }
                finally { AfterLocal?.Invoke(); }
            }
        }

        private void TrySend(MeasureRequest q, byte[] bytes)
        {
            bool ok;
            try { ok = bytes != null && _send(bytes); }
            catch (Exception) { ok = false; }
            if (!ok && _pending == q) Fail("Could not request measurement.");
        }

        public void Receive(byte[] bytes, bool fromServer)
        {
            if (_closed || _local != null || !fromServer) return;
            bool admin = Refresh();
            var q = _pending;
            if (!admin)
            {
                if (_tick < _accessUntil && !_denied && MeasureWire.Denied(bytes, _key))
                {
                    _denied = true;
                    Error(CommandChat.AdminsOnly);
                }
                return;
            }
            Guid from;
            long generation;
            SelectionLoss cause;
            if (MeasureWire.ReadLoss(bytes, _key, out from, out generation, out cause))
                Lost(from, generation, cause);
            else if (q != null && MeasureWire.Matches(bytes, q)) Complete(q, MeasureWire.ReadReply(bytes, q));
        }

        public void Lost(Guid from, long generation, SelectionLoss cause)
        {
            if (!Refresh()) return;
            if (_pending != null && _pending.Action == MeasureAction.From && _pending.Id == from)
            {
                // Invalidation can overtake its From acknowledgement.
                _pending = null;
                Forget();
            }
            else if (From != null && _from == from && generation == Generation)
            {
                Forget();
                if (_pending != null && _pending.Child) _pending = null;
            }
            else return;
            _chat(CommandWire.FirstRow(cause == SelectionLoss.TrackingEnded
                ? "Tracking ended. The live frame may differ from the definition. " + Again
                : "Parent lost (" + cause + "). " + Again, ReplySeverity.Warning));
        }

        private bool MatchesParent(MeasureResult result)
        {
            if (result.From == null) return true; // A failure has no roles.
            if (!From.Same(result.From)) return false;
            if (_members == null) return true;
            if (result.From.Drawing != null) return _members.SameMembers(result.From.Drawing);
            // Even the short answer must respect every known member of the parent.
            return !_members.Contains(result.Measured.Hit) && !_members.Contains(result.Measured.Reference);
        }

        private void Complete(MeasureRequest q, MeasureResult result)
        {
            if (!Refresh() || _pending != q) return;
            if (result == null || !result.Valid(q) || q.Child && (q.Generation != Generation || From == null ||
                !MatchesParent(result)))
            {
                Forget();
                Fail("Invalid measurement reply.");
                return;
            }
            _pending = null;
            if (result.Outcome == SelectionOutcome.Failed)
            {
                bool retained = result.Generation == Generation && From != null;
                if (!retained) Forget();
                string hint = retained && q.Action == MeasureAction.From ? " Previous parent kept." : "";
                _chat(CommandWire.Error(ReportText.Safe(result.Error), hint));
                return;
            }
            if (result.Outcome == SelectionOutcome.Cleared)
            {
                Forget();
                _chat("Parent cleared.");
                return;
            }
            if (result.Outcome == SelectionOutcome.Selected)
            {
                _from = q.Id;
                Generation = result.Generation;
            }
            if (!q.Child || result.From.Drawing != null) _members = result.From.Drawing;
            From = result.From;
            if (q.Child)
            {
                Last = result;
                _preview = _tick + PreviewTicks;
            }
            // Consume pending state before any callbacks. Formatting is local, with no wire XML.
            if (result.Outcome == SelectionOutcome.Exportable)
            {
                var pin = result.Values.Export();
                if (pin.Failure != null) { Last = null; Error(pin.Failure); return; }
                if (!Refresh() || Last != result || _number != q.Number) return;
                try { _copy(pin.Xml); }
                catch (Exception)
                {
                    if (Last != result) return;
                    Last = null;
                    Error("Clipboard failed. Repeat the command to measure again.");
                    return;
                }
                _notify(ReportClient.Sent);
            }
            if (!_closed && _number == q.Number && From == result.From)
                MeasureText.Show(result, _chat);
        }

        public void Unload()
        {
            _closed = true;
            AfterLocal = null;
            _pending = null;
            _current = null;
            Forget();
        }
    }
}
