using System;

namespace Scrapyard.Engine.Authoring
{
    // Character and item are local identity tokens. Neither goes on the wire.
    public struct ToolFocus
    {
        public object Body, Item;
        public bool Visible, Typing;
    }

    public struct ToolButtons
    {
        public bool Left, Right, NewLeft, NewRight, Shift, Conflict;
        public bool Reload, NewReload;

        public void Binding(bool down, bool edge, int required, int held)
        {
            Reload |= down;
            NewReload |= edge && (required == 0 ? held == 0 : (held & required) == required);
        }
    }

    public enum ToolPending { None, Chat, From, Child }

    // Only HandleInput samples buttons. The simulation owns mode changes and picks.
    public sealed class ToolControls
    {
        // Ticks between two picks of the tool: above the server's window, with slack
        // for a reply path that is faster for the second packet than for the first.
        public const int PickSpacing = MeasureServer.PickWindow + 3;

        private enum Press { None, Pick, Toggle, Placement, Switch }
        private readonly MeasureClient _client;
        private readonly Func<ToolFocus> _focus;
        private readonly bool[] _child;
        private object _body, _item;
        private bool _armed, _shown, _stopped;
        private long _nextPick, _generation, _revision;
        private Press _press;
        private MeasureAction _action;
        private ToolPending _waiting;

        public int Active { get; private set; }
        public bool Switching => _child.Length > 1;
        public bool Child => _child[Active];
        public MeasureAction Placement { get; private set; } = MeasureAction.Auto;
        private const int ErrorTicks = 300, CopyTicks = 180;
        private long _until;
        private MeasureFailure _failure;
        private MeasureAction _failedAction;
        public MeasureFailure Failure => _client.Tick < _until ? _failure : MeasureFailure.None;
        public string ErrorCaption => Failure == MeasureFailure.None ? null : MeasureError.Caption(_failure, _failedAction);
        public bool Sent => _failure == MeasureFailure.None && _client.Last != null && _client.Tick < _until;

        public ToolControls(MeasureClient client, Func<ToolFocus> focus, int tools = 1)
        {
            _client = client;
            _focus = focus;
            _child = new bool[tools];
            _child[0] = client.From != null;
            client.Controls = this;
        }

        internal void Selected()
        {
            _child[0] = true;
            Placement = MeasureAction.Auto;
        }

        internal void Forget()
        {
            Placement = MeasureAction.Auto;
            ClearFeedback();
        }

        internal void Reset()
        {
            Hide();
            _body = _item = null;
            Array.Clear(_child, 0, _child.Length);
            Active = 0;
            _nextPick = 0;
            Forget();
        }

        public void Stop()
        {
            _stopped = true;
            Disarm();
        }

        private void Disarm()
        {
            _armed = false;
            _press = Press.None;
        }

        public void Hide()
        {
            ClearFeedback();
            Suspend();
        }

        // A failed frame withdraws copy permission. A caption already issued
        // can still be drawn on recovery, up to its original deadline.
        internal void Suspend()
        {
            Disarm();
            if (!_shown) return;
            _shown = false;
            _client.LeaveTool(false);
        }

        // Draw submits the strip and any required details before clicks can arm.
        public void Presented(bool success)
        {
            if (!_client.Authorized() || !Check(false)) Hide();
            else if (success) _shown = true;
            else Suspend();
        }

        internal bool Check(bool input)
        {
            var focus = _focus();
            if (_body != focus.Body || _item != focus.Item || !focus.Visible || focus.Item == null || focus.Body == null)
            {
                if (_body != focus.Body || focus.Body == null) _client.LeaveTool(true);
                Hide();
                _body = focus.Body;
                _item = focus.Item;
                if (!focus.Visible || _body == null || _item == null) return false;
            }
            if (focus.Typing || _stopped) Disarm();
            return !input || _shown && !focus.Typing && !_stopped;
        }

        // Opening chat blocks new presses, not the result of an earlier click.
        internal bool CanDeliver() => Check(false) && _shown && !_stopped;

        internal void ClearFeedback()
        {
            _until = 0;
            _failure = MeasureFailure.None;
        }

        internal void Error(MeasureFailure code, MeasureAction action)
        {
            if (!_shown) return;
            _failure = code;
            _failedAction = action;
            _until = _client.Tick + ErrorTicks;
        }

        internal void Copied()
        {
            _failure = MeasureFailure.None;
            _until = _client.Tick + CopyTicks;
        }

        public void Sample(ToolButtons buttons)
        {
            if (!_client.Authorized() || !Check(true)) return;
            bool switching = Switching && buttons.Reload;
            if (!buttons.Left && !buttons.Right && !switching)
            {
                _armed = true;
                return;
            }
            if (!_armed) return;
            _armed = false;
            if (_press != Press.None || (buttons.Left ? 1 : 0) + (buttons.Right ? 1 : 0) + (switching ? 1 : 0) != 1)
                return;
            _waiting = _client.Pending;
            if (_waiting == ToolPending.Chat || _waiting == ToolPending.From) return;
            _generation = _client.Generation;
            _revision = _client.Revision;
            if (switching)
            {
                if (buttons.NewReload && _waiting == ToolPending.None) _press = Press.Switch;
                return;
            }
            if (buttons.Conflict) return;
            if (buttons.NewRight && buttons.Right)
            {
                if (!buttons.Shift) _press = Press.Toggle;
                else if (Active == 0 && Child && _generation > 0 && _waiting == ToolPending.None)
                    _press = Press.Placement;
            }
            else if (buttons.NewLeft && buttons.Left && Active == 0 &&
                _waiting == ToolPending.None && (!Child || _generation > 0))
            {
                _action = Child ? Placement : MeasureAction.From;
                _press = Press.Pick;
            }
        }

        internal void Update()
        {
            _stopped = false;
            if (!Check(true)) return;
            var press = _press;
            _press = Press.None;
            if (press == Press.None || _revision != _client.Revision || _waiting != _client.Pending ||
                _generation != _client.Generation) return;
            switch (press)
            {
                case Press.Toggle:
                    if (_waiting == ToolPending.Child) _client.CancelCopy();
                    _child[Active] = !Child;
                    break;
                case Press.Switch:
                    Active = (Active + 1) % _child.Length;
                    break;
                case Press.Placement:
                    Placement = Placement == MeasureAction.Auto ? MeasureAction.Fixed :
                        Placement == MeasureAction.Fixed ? MeasureAction.Ground : MeasureAction.Auto;
                    break;
                case Press.Pick:
                    if (_client.Tick < _nextPick) return;
                    _nextPick = _client.Tick + PickSpacing;
                    _client.Pick(_action);
                    break;
            }
        }
    }
}
