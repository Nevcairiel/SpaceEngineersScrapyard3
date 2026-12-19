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
        }

        private bool Access()
        {
            if (_closed) return false;
            var player = _player();
            var key = _local == null ? _connection() : Guid.Empty;
            bool allowed = player != null && _admin() && (_local != null || key != Guid.Empty);
            if (player != _current || key != _key || !allowed && (_pending != null || Draft.View != null))
            {
                _action++;
                _pending = null;
                Draft.Lose();
                Feedback = null;
                _current = player;
                _key = key;
            }
            return allowed;
        }

        private bool Held()
        {
            var now = _focus();
            return now.Visible && !now.Typing && now.Body != null && now.Item != null &&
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

        private void Tell(string text)
        {
            Feedback = CommandWire.Fit(text, CommandWire.MostLineBytes);
            if (!_tool) _chat(Feedback);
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
            if (_writing) _action++;
            _writing = false;
            if (_pending?.Request.Action == GroundAction.Copy) Cancel();
        }

        public void Cancel()
        {
            _action++;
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
            Cancel();
            _tool = false;
            if (error != null || command == null)
            {
                Tell(CommandWire.Error(error ?? "Invalid Ground command."));
                return;
            }
            Start(command.Ground, command.Offset);
        }

        private void Start(GroundAction action, float? offset)
        {
            _action++;
            Feedback = null;
            if (action == GroundAction.Clear)
            {
                _pending = null;
                var clear = new GroundTicket(_key, Guid.NewGuid(), Draft.Clear());
                Tell(Send(clear) ? "Ground trial cleared." : "Ground cleared locally. Server unavailable.");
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
            _cancelOthers();
            var request = Draft.Check();
            if (request.HasValue) Dispatch(request.Value);
            else if (Draft.View == null) Tell("Select a grid with /sy ground first.");
            else if (!Draft.Visible || Draft.NeedsRefresh) Tell("Wait for the grid to stop or select it again.");
            else Present();
        }

        // Step 4 supplies input and calls Presented only after a visible draw.
        public void Tool(GroundAction action, int steps = 0, bool fine = false)
        {
            if (!Access() || _pending != null && action != GroundAction.Clear && action != GroundAction.Cancel) return;
            _held = _focus();
            if (!Held()) return;
            if (action == GroundAction.Cancel) { Cancel(); return; }
            _tool = true;
            if (action == GroundAction.Adjust)
            {
                _action++;
                GroundRequest? request;
                if (Draft.Adjust(steps, fine, out request) && request.HasValue) Dispatch(request.Value);
            }
            else Start(action, null);
        }

        public void SampleWheel(int steps, bool fine)
        {
            if (!Access() || Draft.View == null || _pending != null && (!_tool ||
                _pending.Request.Action != GroundAction.Adjust)) return;
            if (!_tool || !Draft.Pending) _held = _focus();
            if (!Held()) { Draft.ResetWheel(); return; }
            _tool = true;
            Draft.SampleWheel(steps, fine);
        }

        public void Update()
        {
            if (_closed || _pending == null && Draft.View == null) return;
            if (!Access()) return;
            bool eligible = _tool && Held();
            if (_tool && !eligible && Draft.Pending) { Cancel(); return; }
            if (_pending != null && ++_age >= GroundService.Deadline)
            {
                Cancel();
                Tell("Ground request timed out. Retry.");
                return;
            }
            GroundRequest? next;
            Draft.Update(eligible, false, out next);
            RetireInterrupted(SelectionLoss.Moved);
            if (next.HasValue) Dispatch(next.Value);
        }

        // Local observation and a server notice can race. Consume the ticket
        // before reporting the interruption so only the first one speaks.
        private void RetireInterrupted(SelectionLoss cause)
        {
            if (_pending == null || Draft.Pending) return;
            _pending = null;
            if (!_tool) Tell(cause == SelectionLoss.Moved
                ? "Grid moved. Wait for it to stop, then use /sy ground copy to refresh."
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
            if (ticket == null) return;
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
            if (_clipboardFailed) Tell("Clipboard failed. Copy again.");
            else if (_copied) Tell("Copied " + GroundOffset.Attribute(answer.Offset));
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
            string detail = string.Format(CultureInfo.InvariantCulture,
                "{0}Ground {1} ({2}). Hypothetical terrain placement, ignores decks. Offset {3} m, trial {4} m. " +
                "Slope {5:0.##}°, {6} samples. Low/high {7:0.##}/{8:0.##} m. Bottom {9:0.##} m. {10}{11}",
                state, result.Identity.Name, result.Identity.Source, GroundOffset.Number(shown.Effective),
                GroundOffset.Number(shown.Offset), s.Slope, s.Samples, s.Low, s.High, s.Bottom, s.Failure, warning);
            Tell(detail);
            if (!_tool) Draft.Presented(shown);
        }

        public void Unload()
        {
            _closed = true;
            _action++;
            _pending = null;
            Draft.Lose();
        }
    }
}
