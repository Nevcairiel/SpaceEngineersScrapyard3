using System;
using System.Globalization;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Reports;

namespace Scrapyard.Engine.Authoring
{
    // One session draft for typed commands and handheld input. A ticket
    // remembers the input source, even if the player switches tools later.
    public sealed class GroundClient
    {
        private readonly Func<GroundTicket, bool> _local;
        private readonly Func<Guid> _connection;
        private readonly Func<object> _player;
        private readonly Func<bool> _admin;
        private readonly Func<SelectionRay?> _aim;
        private readonly Func<byte[], bool> _send;
        private readonly Action<string> _chat, _copy;
        private readonly Action _cancelOthers, _denied;
        private readonly Func<ToolFocus> _focus;
        private object _current;
        private Guid _key;
        private GroundTicket _pending;
        private ToolFocus _held;
        private bool _tool, _closed, _writing, _clipboardFailed, _copied;
        private int _age;
        private long _tick, _until, _choice;
        internal ToolControls Controls;
        public readonly GroundInput Input;
        internal bool TypedPending => !_tool && Draft.Pending;
        internal bool Waiting => TypedPending || Controls != null && Controls.Waiting;
        internal bool Active => Controls == null || Controls.Active == AuthorTool.Ground;
        internal long Operation => _action;
        // Only a guest can be out of range. A host has every grid, so there a missing one is gone.
        internal bool OutOfRange => _local == null && Draft.NeedsRefresh && Draft.GridMissing;
        private string Unavailable => OutOfRange ? "Grid out of range. Return to it or clear the trial." :
            "Wait for the grid to stop or select it again.";
        public string ErrorCaption => _tick < _until ? _error : null;
        private GroundPrediction _copiedView;
        public bool Sent => _tick < _until && _error == null && Draft.Visible && Draft.Current(_copiedView);
        internal long CopyPermit { get; private set; }
        private string _error;
        private long _action;
        public readonly GroundDraft Draft;
        public string Feedback { get; private set; }

        public GroundClient(IGroundReader reader, Func<GroundTicket, bool> local, Func<Guid> connection,
            Func<object> player, Func<bool> admin, Func<SelectionRay?> aim, Func<byte[], bool> send,
            Action<string> chat, Action<string> copy, Action cancelOthers, Action denied, Func<ToolFocus> focus)
        {
            _local = local;
            _connection = connection;
            _player = player;
            _admin = admin;
            _aim = aim;
            _send = send;
            _chat = chat;
            _copy = copy;
            _cancelOthers = cancelOthers;
            _denied = denied;
            _focus = focus;
            Draft = new GroundDraft(reader, Current, Write);
            Input = new GroundInput(this);
        }

        private bool Access()
        {
            if (_closed) return false;
            var player = _player();
            var key = _local == null ? _connection() : Guid.Empty;
            bool allowed = player != null && _admin() && (_local != null || key != Guid.Empty);
            // Select can have a sampled press before a trial or ticket exists.
            if (player != _current || key != _key ||
                !allowed && (_pending != null || Draft.View != null || !Input.Hidden || _until != 0))
            {
                _action++;
                _pending = null;
                Draft.Lose();
                Input.Retire();
                _until = 0;
                Feedback = null;
                _current = player;
                _key = key;
            }
            return allowed;
        }

        internal ToolFocus Focus() => _focus();

        private bool Held()
        {
            var now = _focus();
            return Active && !Input.Hidden && !Input.Cancelling && now.Visible && !now.Typing && now.Body != null && now.Item != null &&
                now.Body == _held.Body && now.Item == _held.Item;
        }

        private bool Current() => !_closed && _current != null && _current == _player() && _admin() &&
            (_local != null || _key != Guid.Empty && _key == _connection()) && (!_tool || Held());

        private void Write(string xml)
        {
            // Player, access and focus checks can reenter this client. Nothing
            // may intervene between the last permit check and consumption.
            long action = _action;
            var shown = Draft.View;
            if (!_writing || !Current() || !_writing || action != _action ||
                !Draft.Current(shown) || !Draft.Visible || Draft.Decision != GroundDecision.Verified) return;
            _writing = false;
            try { _copy(xml); _copied = true; }
            catch (Exception) { _clipboardFailed = true; }
        }

        internal void Error(string text)
        {
            _error = text;
            _until = _tick + 300;
        }

        private void Tell(string text, bool error = true)
        {
            Feedback = CommandWire.Fit(text, CommandWire.MostLineBytes);
            if (!_tool) _chat(Feedback);
            else if (error) Error(Feedback);
        }

        private bool Send(GroundTicket ticket)
        {
            try
            {
                if (_local != null) return _local(ticket);
                var bytes = GroundWire.Request(ticket);
                return bytes != null && _send(bytes);
            }
            catch (Exception) { return false; }
        }

        private void Dispatch(GroundRequest request)
        {
            var ticket = new GroundTicket(_key, Guid.NewGuid(), request);
            _pending = ticket;
            _age = 0;
            if (!Send(ticket) && _pending == ticket)
            {
                _pending = null;
                Draft.RequireRefresh();
                Tell("Ground request failed. Retry.");
            }
        }

        public void CancelCopy()
        {
            // A sampled click can outlive a competing report, even before
            // there is a ticket. Leave Inspect, Adjust and refresh alone.
            CopyPermit++;
            if (_writing) _action++;
            _writing = false;
            if (_pending?.Request.Action == GroundAction.Copy) Cancel();
        }

        internal void LeaveTool()
        {
            if (_tool && Draft.Pending) Cancel();
            else Input.Hide();
        }

        public void Cancel()
        {
            _action++;
            Input.Retire();
            _writing = false;
            _pending = null;
            var cancel = Draft.Cancel();
            if (cancel.HasValue && Access()) Send(new GroundTicket(_key, Guid.NewGuid(), cancel.Value));
        }

        public void Request(AdminCommand command, string error)
        {
            if (_closed) return;
            if (!Access())
            {
                if (!_admin()) _denied();
                else _chat("Ground unavailable. Retry once connected.");
                return;
            }
            if (error != null || command == null)
            {
                CancelCopy();
                _chat(CommandWire.Error(error ?? "Invalid Ground command."));
                return;
            }
            Cancel();
            _tool = false;
            _choice = Controls?.IssueCommand() ?? 0;
            Start(command.Ground, command.Offset);
        }

        private void Start(GroundAction action, float? offset)
        {
            _action++;
            _until = 0;
            Feedback = null;
            if (action == GroundAction.Clear)
            {
                _pending = null;
                var clear = new GroundTicket(_key, Guid.NewGuid(), Draft.Clear());
                if (Send(clear)) Tell("Ground trial cleared.", false);
                else Tell("Ground cleared locally. Server unavailable.");
                return;
            }
            if (action == GroundAction.Inspect)
            {
                var ray = _aim();
                if (!ray.HasValue) { Tell("Aim at a grid with an active camera."); return; }
                var pick = Draft.Inspect(ray.Value, offset);
                if (pick.HasValue) Dispatch(pick.Value);
                return;
            }
            long permit = CopyPermit;
            long actionNumber = _action;
            // The displayed Refresh action cannot write. It must leave an
            // unrelated clipboard request alone, regardless of issue order.
            if (action == GroundAction.Copy) _cancelOthers();
            if (actionNumber != _action || permit != CopyPermit && !Draft.NeedsRefresh) return;
            var request = Draft.Check();
            if (actionNumber != _action) return;
            if (request?.Action == GroundAction.Copy && (action != GroundAction.Copy || permit != CopyPermit))
            {
                Draft.Cancel();
                return;
            }
            if (request.HasValue) Dispatch(request.Value);
            else if (Draft.View == null) Tell("Select a grid with /sy ground first.");
            else if (!Draft.Visible || Draft.NeedsRefresh) Tell(Unavailable);
            else Present();
        }

        internal void Tool(GroundPanel shown, bool left, long permit)
        {
            Draft.Observe();
            var focus = _focus();
            if (Draft.Pending || !Input.Current(shown, focus)) return;
            if (left && !shown.Shift && shown.View != null && !shown.Refresh && permit != CopyPermit) return;
            _held = focus;
            _tool = true;
            if (shown.View == null)
            {
                if (left && !shown.Shift) Start(GroundAction.Inspect, null);
                return;
            }
            if (!shown.Shift)
            {
                var primary = shown.Refresh ? GroundAction.Refresh : GroundAction.Copy;
                Start(left ? primary : GroundAction.Clear, null);
                return;
            }
            _action++;
            GroundRequest? request;
            if (!Draft.Adjust(left ? 1 : -1, false, out request))
            {
                AdjustmentFailed();
                return;
            }
            _until = 0;
            if (request.HasValue) Dispatch(request.Value);
        }

        private void AdjustmentFailed()
        {
            Error(Draft.NeedsRefresh ? Unavailable : "Cannot adjust this offset.");
        }

        internal bool SampleWheel(int steps, bool fine, ToolFocus focus)
        {
            if (!Draft.Pending && steps == 0) return true;
            if (!Draft.Pending) _held = focus;
            _tool = true;
            return Draft.SampleWheel(steps, fine);
        }

        public void Update()
        {
            if (_closed) return;
            _tick++;
            try
            {
                if (!Access()) return;
                bool limited;
                Input.Consume(out limited);
                if (_pending != null || Draft.View != null) Advance(limited);
            }
            catch
            {
                Input.Hide();
                Draft.ObservationGap();
                if (_pending != null && !Draft.Pending) _pending = null;
                throw;
            }
        }

        private void Advance(bool limited)
        {
            bool eligible = _tool && Held();
            if (_tool && !eligible && Draft.Pending) { Cancel(); return; }
            if (_pending != null && ++_age >= GroundService.Deadline)
            {
                Cancel();
                Tell("Ground request timed out. Retry.");
                return;
            }
            GroundRequest? next;
            var before = Draft.View;
            Draft.Update(eligible, false, out next);
            if (Draft.WheelRejected) AdjustmentFailed();
            else if (limited) Error("Wheel limited to eight steps.");
            else if (Draft.View != before || next.HasValue) _until = 0;
            RetireInterrupted(SelectionLoss.Moved);
            if (next.HasValue) Dispatch(next.Value);
        }

        // Local observation and a server notice can race. Consume the ticket
        // before reporting the interruption so only the first one speaks.
        private void RetireInterrupted(SelectionLoss cause)
        {
            if (_pending == null || Draft.Pending) return;
            _pending = null;
            if (!_tool) Tell(OutOfRange
                ? "Grid out of range or gone. If it is still there, return and use /sy ground copy."
                : cause == SelectionLoss.Moved ? "Grid moved. Wait for it to stop, then use /sy ground copy to refresh."
                : "Ground selection lost. Select again with /sy ground.");
        }

        public void Receive(byte[] bytes, bool fromServer)
        {
            if (_local == null && fromServer) Accept(bytes);
        }

        public void Direct(byte[] bytes)
        {
            if (_local != null) Accept(bytes);
        }

        private void Accept(byte[] bytes)
        {
            if (!Access()) return;
            long trial, revision;
            SelectionLoss cause;
            if (GroundWire.ReadLoss(bytes, _key, out trial, out revision, out cause))
            {
                Draft.Lost(trial, revision, cause);
                RetireInterrupted(cause);
                return;
            }
            var ticket = _pending;
            if (ticket == null || Input.Cancelling) return;
            var answer = GroundWire.ReadReply(bytes, ticket);
            if (_pending != ticket) return;
            if (answer == null)
            {
                if (GroundWire.Addressed(bytes, ticket))
                {
                    Cancel();
                    Tell("Invalid Ground response. Retry.");
                }
                return;
            }
            bool current = Current();
            if (_pending != ticket) return;
            if (!current) { Cancel(); return; }
            _pending = null;
            long action = _action;
            _copied = _clipboardFailed = false;
            _writing = ticket.Request.Action == GroundAction.Copy;
            bool accepted;
            try { accepted = Draft.Receive(answer, answer.Fit != null); }
            finally { _writing = false; }
            if (action != _action || !Current() || action != _action) return;
            if (!accepted)
            {
                Tell(answer.Error ?? (answer.Status == GroundStatus.Busy ? "Ground busy. Retry." :
                    answer.Status == GroundStatus.Denied ? CommandChat.AdminsOnly :
                    answer.Status == GroundStatus.Lost ? "Ground selection lost. Select again." :
                    "Ground changed or unavailable. Retry or select again."));
                return;
            }
            // A correlated loss may have retired this snapshot inside the
            // last access or clipboard callback.
            if (Draft.Snapshot != answer || Draft.View == null) return;
            if (!_tool && (ticket.Request.Action == GroundAction.Inspect || Draft.Review))
                Controls?.Choose(AuthorTool.Ground, _choice);
            if (_clipboardFailed) Tell("Clipboard failed. Copy again.");
            else if (_copied)
            {
                if (_tool)
                {
                    _error = null;
                    _copiedView = Draft.View;
                    _until = _tick + 180;
                }
                string sent = GroundOffset.Attribute(answer.Offset) + ". " + ReportClient.Sent;
                Tell(answer.Identity.HasPoses
                    ? CommandWire.FirstRow(sent + " " + MeasureText.PosesOf(answer.Identity.Name), ReplySeverity.Warning)
                    : sent, false);
            }
            else Present();
        }

        private void Present()
        {
            var shown = Draft.View;
            var result = Draft.Snapshot;
            var s = shown.Standing;
            string state = !Draft.Visible || Draft.NeedsRefresh ? "Refresh required. " :
                Draft.Review ? "Changed. Review before copying again. " : "";
            string warning = shown.Warning == GroundWarning.None ? "" : " " + shown.Warning;
            // Before the readings, as a long message loses its end.
            string scope = result.Identity.Source == FrameSource.Live ?
                "Default limits " + GroundLayout.DefaultLimits + ", this grid's static state and helper blocks. Check a spawned copy. " :
                result.Identity.Notice == FrameNotice.OtherGroupsRespawn ? "Other groups respawn. Avoid duplicate slots. " : "";
            if (result.Identity.HasPoses) scope += MeasureText.PosesOf(result.Identity.Name) + " ";
            string detail = string.Format(CultureInfo.InvariantCulture,
                "{0}Ground {1} ({2}). Hypothetical terrain placement, ignores decks. {12}Offset {3} m, trial {4} m. " +
                "Slope {5:0.##}°, {6} samples. Low/high {7:0.##}/{8:0.##} m. Bottom {9:0.##} m. {10}{11}",
                state, result.Identity.Name, result.Identity.Source, GroundOffset.Number(shown.Effective),
                GroundOffset.Number(shown.Offset), s.Slope, s.Samples, s.Low, s.High, s.Bottom, s.Failure, warning, scope);
            Tell(result.Identity.HasPoses ? CommandWire.FirstRow(detail, ReplySeverity.Warning) : detail, false);
            if (!_tool) Draft.Presented(shown);
        }

        public void Unload()
        {
            _closed = true;
            Input.Retire();
            _until = 0;
            _action++;
            _pending = null;
            Draft.Lose();
        }
    }
}
