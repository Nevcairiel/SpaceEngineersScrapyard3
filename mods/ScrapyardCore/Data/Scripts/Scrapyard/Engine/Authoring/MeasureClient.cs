using System;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Reports;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    // One session and one delivery path. A host never consults a peer or a network sender.
    public sealed class MeasureClient
    {
        // How long a request or an access check waits for the server's answer.
        private const int ReplyTicks = 600;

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
        private bool _toolRequest, _toolParent, _quiet;
        internal ToolControls Controls;
        internal long Tick => _tick;
        internal long Revision { get; private set; }
        public bool Uncertain { get; private set; }
        public ToolPending Pending => _pending == null ? ToolPending.None : !_toolRequest ?
            ToolPending.Chat : _pending.Child ? ToolPending.Child : ToolPending.From;

        internal bool Authorized() => Refresh();

        internal void LeaveTool(bool lostBody)
        {
            if (_pending == null || !_toolRequest) return;
            if (_pending.Child) CancelCopy();
            else if (lostBody)
            {
                _pending = null;
                Forget(true);
            }
            else _quiet = true;
        }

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
        private long _choice, _number, _tick, _deadline, _preview, _accessUntil;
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

        private void Forget(bool uncertain)
        {
            Revision++;
            Uncertain = uncertain;
            _toolParent = false;
            Controls?.Forget();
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
                if (_wasAdmin) _cancelReport();
                Forget(false);
                Controls?.Reset();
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
            if (_pending == null && From == null && Controls == null) return;
            if (!Refresh()) return;
            // Input can cancel a pick on its deadline. A focus fault must still let the clocks run.
            try { Controls?.Update(); }
            finally
            {
                if (_pending != null && _tick >= _deadline) Fail(MeasureError.Timeout);
                if (Last != null && _tick >= _preview) Last = null;
            }
        }

        public void CancelCopy()
        {
            Revision++;
            if (_pending != null && _pending.Child) _pending = null;
        }

        private void Error(string text) => _chat(CommandWire.Error(text));

        private void Reject(MeasureRequest q, bool tool, MeasureError error, bool retry = false)
        {
            if (!tool) Error(retry ? error.WithRetry(From != null) : error.Detail);
            else ToolError(q, error.Code);
        }

        private void ToolError(MeasureRequest q, MeasureFailure code)
        {
            if (MeasureError.NeedsParent(code, q.Child && From == null)) code = MeasureFailure.ParentLost;
            if (!_quiet) Controls.Error(code, q.Action);
        }

        private void Fail(MeasureError error)
        {
            var q = _pending;
            if (q == null) return;
            if (!q.Child) Forget(true);
            _pending = null;
            if (Refresh()) Reject(q, _toolRequest, error, retry: true);
        }

        public void Request(AdminCommand command, string syntax)
        {
            Begin(command == null ? 0 : command.Measure, command?.Id,
                syntax ?? (command == null ? MeasureError.InvalidCommand : null), false);
        }

        internal void Pick(MeasureAction action) => Begin(action, null, null, true);

        // Measure the same build again with its definition. The server refuses any other grid.
        internal void Apply(MeasureAction action, MeasureRole role) =>
            Begin(action, role.Definition, null, true, role.Reference);

        private void Begin(MeasureAction action, string use, string syntax, bool tool, long expect = 0)
        {
            if (_closed) return;
            long revision = Revision;
            bool admin = Refresh();
            // A newer copy can arrive during the access, focus or camera callbacks.
            if (tool && (!admin || _pending != null || !Controls.Check(true) || revision != Revision)) return;
            if (syntax != null && admin && _current != null && (_local != null || _key != Guid.Empty))
            {
                // A usage error sends nothing, so the selection and the preview stay. It
                // still withdraws an older child's copy.
                if (_pending != null && _pending.Child) _pending = null;
                Error(syntax);
                return;
            }
            if (_pending != null && !_pending.Child) Forget(true);
            _pending = null;
            // An applied definition comes from the child on show. Keep it for another try, longer
            // than a reply and its error take. Setting it aside would lose a split of its grid.
            if (expect != 0 && action != MeasureAction.From) _preview = _tick + PreviewTicks;
            else Last = null;
            revision = ++Revision;
            Controls?.ClearFeedback();
            _accessUntil = 0;
            _quiet = false;
            var q = new MeasureRequest { Action = action, Use = use, Expect = expect,
                Id = Guid.NewGuid(), Connection = _key, Number = ++_number };
            if (q.Child) _cancelReport();
            if (_current == null || _local == null && _key == Guid.Empty)
            {
                if (admin) Reject(q, tool, MeasureError.Disconnected);
                return;
            }
            if (!admin)
            {
                if (_local != null)
                {
                    if (!_denied) Error(MeasureError.AdminsOnly.Detail);
                    _denied = true;
                }
                else
                {
                    // Ask only for the server's shared, once-per-session refusal. Never transmit a ray.
                    _accessUntil = _tick + ReplyTicks;
                    TrySend(q, MeasureWire.AccessCheck(_key));
                }
                return;
            }
            if (q.Child && From == null) { Reject(q, tool, MeasureError.SelectParent); return; }
            if (q.Child) q.Generation = Generation;
            if (q.Action != MeasureAction.Clear)
            {
                var ray = _camera();
                if (q.Child && revision != Revision) return;
                Vector3D end;
                if (!ray.HasValue || !ray.Value.End(out end))
                {
                    Reject(q, tool, MeasureError.NoCamera);
                    return;
                }
                q.Ray = ray.Value;
            }
            if (!q.Valid())
            {
                Reject(q, tool, MeasureError.InvalidId);
                return;
            }
            _choice = !tool && action != MeasureAction.Clear && Controls != null ? Controls.Issue() : 0;
            _toolRequest = tool;
            _pending = q;
            _deadline = _tick + ReplyTicks;
            if (_local == null) TrySend(q, MeasureWire.Request(q));
            else
            {
                MeasureResult answer;
                try { answer = _local(q); }
                catch (Exception) { if (_pending == q) Fail(MeasureError.LocalFault); return; }
                try { Complete(q, answer); }
                finally { AfterLocal?.Invoke(); }
            }
        }

        private void TrySend(MeasureRequest q, byte[] bytes)
        {
            bool ok;
            try { ok = bytes != null && _send(bytes); }
            catch (Exception) { ok = false; }
            if (!ok && _pending == q) Fail(MeasureError.SendFailed);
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
                    Error(MeasureError.AdminsOnly.Detail);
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
            bool selecting = _pending != null && _pending.Action == MeasureAction.From && _pending.Id == from;
            if (!selecting && (From == null || _from != from || generation != Generation)) return;
            bool interrupted = selecting || _pending != null && _pending.Child;
            bool tool = interrupted ? _toolRequest : _toolParent;
            var action = interrupted ? _pending.Action : MeasureAction.From;
            if (interrupted) _pending = null;
            Forget(true);
            if (tool)
            {
                if (interrupted && !_quiet && Controls.Check(false)) Controls.Error(MeasureFailure.ParentLost, action);
                return;
            }
            _chat(CommandWire.FirstRow(MeasureError.Loss(cause), ReplySeverity.Warning));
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
            bool tool = _toolRequest;
            if (tool) Controls.Check(false);
            if (_pending != q) return;
            if (result == null || !result.Valid(q) || q.Child && (q.Generation != Generation || From == null ||
                !MatchesParent(result)))
            {
                Forget(true);
                Fail(MeasureError.InvalidReply);
                return;
            }
            _pending = null;
            Revision++;
            if (result.Outcome == SelectionOutcome.Failed)
            {
                bool retained = result.Generation == Generation && From != null;
                if (!retained) Forget(Uncertain || From != null || !result.EmptyMiss);
                if (tool) ToolError(q, result.Failure);
                else
                {
                    string hint = retained && q.Action == MeasureAction.From ? MeasureError.PreviousKept : "";
                    string detail = ReportText.Safe(result.Error);
                    string line = CommandWire.Error(detail, hint);
                    // Check the fitted line so a clipped command still gets a complete reminder.
                    if (MeasureError.NeedsParent(result.Failure, q.Child && !retained) && !line.Contains(MeasureError.FromCommand))
                        line = CommandWire.Error(detail, " " + MeasureError.SelectParent.Detail);
                    _chat(line);
                }
                return;
            }
            if (result.Outcome == SelectionOutcome.Cleared)
            {
                Forget(false);
                _chat("Parent cleared.");
                return;
            }
            if (result.Outcome == SelectionOutcome.Selected)
            {
                _from = q.Id;
                _toolParent = tool;
                Uncertain = false;
                Generation = result.Generation;
                Controls?.Selected();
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
                if (pin.Failure != null) { Last = null; Reject(q, tool, MeasureError.Other(pin.Failure)); return; }
                string xml = PinXml.Clipboard(result.Values, pin.Xml);
                long revision = Revision;
                if (!Refresh() || Last != result || _number != q.Number) return;
                if (tool && (Controls.Active != AuthorTool.Measure || !Controls.CanDeliver())) { Last = null; return; }
                if (revision != Revision || Last != result) return;
                try { _copy(xml); }
                catch (Exception)
                {
                    if (Last != result || revision != Revision || !Refresh()) return;
                    if (q.Expect == 0) Last = null;
                    Reject(q, tool, MeasureError.Clipboard);
                    return;
                }
                if (!Refresh() || Last != result || revision != Revision) return;
                if (!tool) _notify(ReportClient.Sent);
                else if (Controls.CanDeliver()) Controls.Copied();
            }
            if (!tool && !_closed && _number == q.Number && From == result.From)
            {
                Controls?.Choose(AuthorTool.Measure, _choice);
                MeasureText.Show(result, _chat);
            }
        }

        public void Unload()
        {
            _closed = true;
            AfterLocal = null;
            _pending = null;
            _current = null;
            Forget(false);
            Controls?.Reset();
            Controls = null;
        }
    }
}
