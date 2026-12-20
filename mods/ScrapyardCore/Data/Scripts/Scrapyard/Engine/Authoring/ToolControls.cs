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
        public bool Reload, NewReload, Rebind;
        public string ReloadHint;
        // The adapter supplies a binding revision and calibrated wheel units.
        public int BindingRevision, WheelDelta, UnitsPerNotch;
        public bool WheelReset, WheelBlocked, Dismissing;

        public void Binding(bool down, bool edge, int required, int held)
        {
            Reload |= down;
            // The input adapter reports both generic and side-specific bits.
            // Compare exactly after folding each family as MyControl does.
            Fold(ref held, required, 1, 8 | 16);     // Ctrl
            Fold(ref held, required, 2, 32 | 64);    // Shift
            Fold(ref held, required, 4, 128 | 256);  // Alt
            NewReload |= edge && held == required;
        }

        private static void Fold(ref int held, int required, int family, int sides)
        {
            if ((held & sides) == 0) return;
            if ((required & family) != 0) held = (held & ~sides) | family;
            else held &= ~family;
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
        internal LootClient Loot;
        private GroundClient _ground;
        private long _issued, _chosen;
        private object _body, _item;
        private bool _armed, _shown, _stopped;
        private long _nextPick, _generation, _revision;
        private Press _press;
        private MeasureAction _action;
        private ToolPending _waiting;
        private int _drawnBinding;

        public int Active { get; private set; }

        // The game can process paste between samples and before a reply.
        // Withdraw delivery permission at the event, not at the next tick.
        private bool _opening, _preview, _release, _trackingFailed;
        private bool _resumeAfterPaste, _neutral;
        private ToolButtons _resumeButtons;
        public bool PasteBlocked => _opening || _preview || _release || _trackingFailed;
        public bool TrackingFailed => _trackingFailed;
        public bool PasteActive => _opening || _preview;

        private void Interrupt()
        {
            _release = _resumeAfterPaste = true;
            Disarm();
            _ground?.Input.Hide();
            _client.LeaveTool(false);
        }

        public void PasteEntry()
        {
            _opening = true;
            Interrupt();
        }

        public void PreviewStarting()
        {
            _preview = true;
            Interrupt();
        }

        public void PreviewChanged(bool any, bool confirmed = true)
        {
            _preview = any;
            if (confirmed) _opening = false;
            Interrupt();
        }

        // Escape and slot 0 can dismiss an empty or failed paste. Never
        // discard a live grid, or treat a timeout as a dismissal.
        public void PasteDismissed()
        {
            if (!_opening) return;
            _opening = false;
            Interrupt();
        }

        public void TrackingFault()
        {
            _trackingFailed = true;
            Interrupt();
        }

        private bool AllowInput(ToolButtons buttons)
        {
            if (!_resumeAfterPaste) return !buttons.Dismissing;
            // Do not accept a click on the pause caption. Remember the
            // neutral sample for the first successful actionable draw.
            _neutral = !_trackingFailed && !_opening && !_preview && !buttons.Left && !buttons.Right &&
                !buttons.Reload && buttons.WheelDelta == 0 && !buttons.Conflict &&
                !buttons.Shift && !buttons.WheelReset && !buttons.Dismissing;
            if (_neutral)
            {
                _release = false;
                _resumeButtons = buttons;
            }
            return false;
        }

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

        internal void BindGround(GroundClient ground)
        {
            _ground = ground;
            ground.Controls = this;
        }

        public bool Busy => _client.Pending != ToolPending.None || _ground?.Draft.Pending == true;
        public bool Waiting => _client.Pending == ToolPending.Chat || _ground != null && _ground.TypedPending;

        // An aimed command can precede the first Measure tick. Establish
        // the shared session before numbering it, or Refresh would retire
        // the very choice the new player just made.
        internal long IssueGround() => _client.Authorized() ? Issue() : 0;

        internal long Issue()
        {
            Disarm();
            _ground?.Input.Hide();
            return ++_issued;
        }

        internal void Choose(int tool, long choice)
        {
            if (!Switching || choice <= _chosen) return;
            _chosen = choice;
            if (Active == tool) return;
            Disarm();
            _shown = false;
            _ground?.Input.Hide();
            Active = tool;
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
            _chosen = ++_issued;
            Active = 0;
            _nextPick = 0;
            Forget();
        }

        public void Stop()
        {
            _stopped = true;
            _ground?.Input.Hide();
            Disarm();
        }

        private void Disarm()
        {
            _neutral = _armed = false;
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
            _ground?.Input.Hide();
            if (!_shown) return;
            _shown = false;
            _client.LeaveTool(false);
        }

        // Draw submits the strip and any required details before clicks can arm.
        public void Presented(bool success, GroundPanel panel, int binding)
        {
            if (_drawnBinding != binding)
            {
                Disarm();
                _drawnBinding = binding;
            }
            Presented(success);
            bool active = _shown && !PasteBlocked && !Waiting && !_stopped;
            bool resume = active && _resumeAfterPaste && _neutral && _resumeButtons.BindingRevision == binding;
            if (active && Active == 1 && panel != null)
                _ground.Input.Presented(panel, resume, _resumeButtons.WheelBlocked);
            else if (_ground != null && !_ground.Input.Hidden)
                _ground.Input.Hide();
            if (active && _resumeAfterPaste && (Active == 0 || panel != null && !_ground.Input.Hidden))
            {
                _armed = resume;
                _neutral = _resumeAfterPaste = false;
            }
        }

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
            if (focus.Typing || _stopped)
            {
                Disarm();
                _ground?.Input.Hide();
            }
            return !input || _shown && !focus.Typing && !_stopped;
        }

        // Opening chat blocks new presses, not the result of an earlier click.
        internal bool CanDeliver() => Check(false) && _shown && !_stopped && !PasteBlocked;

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
            if (!_client.Authorized() || !Check(true) || !AllowInput(buttons)) return;
            if (buttons.BindingRevision != _drawnBinding)
            {
                Disarm();
                _ground?.Input.Hide();
                return;
            }
            if (Waiting)
            {
                Disarm();
                // Measure has always accepted a neutral sample while its
                // typed reply is in flight. Never queue a waiting press.
                if (Active == 0 && _client.Pending == ToolPending.Chat &&
                    (_ground == null || !_ground.TypedPending))
                    _armed = !buttons.Left && !buttons.Right && !(Switching && buttons.Reload);
                return;
            }
            if (_ground != null && Active == 1)
            {
                bool pending = _ground.Draft.Pending;
                _ground.Input.Sample(buttons);
                if (pending || !buttons.Reload && (buttons.Left || buttons.Right || buttons.WheelDelta != 0))
                {
                    Disarm();
                    return;
                }
            }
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
                if (buttons.NewReload && _waiting == ToolPending.None && buttons.WheelDelta == 0 &&
                    (_ground == null || !_ground.Draft.Pending)) _press = Press.Switch;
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
                if (Child) Loot?.CancelCopy();
                _press = Press.Pick;
            }
        }

        internal void Update()
        {
            _stopped = false;
            if (!Check(true) || PasteBlocked) return;
            var press = _press;
            _press = Press.None;
            if (press == Press.None || Waiting || _revision != _client.Revision || _waiting != _client.Pending ||
                _generation != _client.Generation) return;
            switch (press)
            {
                case Press.Toggle:
                    if (_waiting == ToolPending.Child) _client.CancelCopy();
                    _child[Active] = !Child;
                    break;
                case Press.Switch:
                    if (_ground == null) Active = (Active + 1) % _child.Length;
                    else if (!_ground.Draft.Pending) Choose(1 - Active, Issue());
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
