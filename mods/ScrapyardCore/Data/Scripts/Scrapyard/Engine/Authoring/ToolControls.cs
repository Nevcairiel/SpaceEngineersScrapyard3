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

    public enum AuthorTool { Measure, Ground, Loot }

    public enum ToolPending { None, Chat, From, Child }

    // Only HandleInput samples buttons. The simulation owns mode changes and picks.
    public sealed class ToolControls
    {
        // Ticks between two picks of the tool: above the server's window, with slack
        // for a reply path that is faster for the second packet than for the first.
        public const int PickSpacing = MeasureServer.PickWindow + 3;

        private enum Press { None, Pick, Apply, Toggle, Placement, Switch, LootPick }
        private readonly MeasureClient _client;
        private readonly Func<ToolFocus> _focus;
        private readonly bool _allowGround;
        private bool _child;
        private long _inspect;
        private LootChoice _picked;
        private int _wheelFirst, _wheelSteps, _units, _partial;
        private bool _wheelSample;
        public LootOperation LootMode { get; private set; } = LootOperation.Inspect;
        public AuthorTool Next
        {
            get
            {
                if (Active == AuthorTool.Measure && Loot != null) return AuthorTool.Loot;
                if (Active != AuthorTool.Ground && _allowGround && _ground != null) return AuthorTool.Ground;
                return AuthorTool.Measure;
            }
        }
        internal LootClient Loot;
        private Action _retireCopies;
        private GroundClient _ground;
        private long _issued, _chosen;
        private object _body, _item;
        private bool _armed, _shown, _stopped, _lootConflict;
        private long _nextPick, _generation, _revision;
        private Press _press;
        private MeasureAction _action;
        private MeasureRole _applied;
        private ToolPending _waiting;
        private int _drawnBinding;

        public AuthorTool Active { get; private set; }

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
            Loot?.LeaveTool();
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

        public bool Switching => Loot != null || _allowGround && _ground != null;
        public bool Child => _child;
        // The build on show that a click in this mode replaces.
        private MeasureRole OnShow => Child ? _client.Last?.Measured : _client.From;
        public MeasureAction Placement { get; private set; } = MeasureAction.Auto;
        private const int ErrorTicks = 300, CopyTicks = 180;
        private long _until;
        private MeasureFailure _failure;
        private MeasureAction _failedAction;
        public MeasureFailure Failure => _client.Tick < _until ? _failure : MeasureFailure.None;
        public string ErrorCaption => Failure == MeasureFailure.None ? null : MeasureError.Caption(_failure, _failedAction);
        public bool Sent => _failure == MeasureFailure.None && _client.Last != null && _client.Tick < _until;

        public ToolControls(MeasureClient client, Func<ToolFocus> focus, bool allowGround = true)
        {
            _client = client;
            _focus = focus;
            _allowGround = allowGround;
            _child = client.From != null;
            client.Controls = this;
        }

        internal void Bind(GroundClient ground, LootClient loot, Action retireCopies)
        {
            _retireCopies = retireCopies;
            _ground = ground;
            Loot = loot;
            if (ground != null) ground.Controls = this;
            if (loot != null) loot.Controls = this;
        }

        public bool Busy => Loot?.Waiting == true || _client.Pending != ToolPending.None || _ground?.Draft.Pending == true;
        public bool Waiting => _client.Pending == ToolPending.Chat || _ground != null && _ground.TypedPending ||
            Loot?.Waiting == true && (Active == AuthorTool.Loot || !Loot.InspectPending);

        // An aimed command can precede the first Measure tick. Establish
        // the shared session before numbering it, or Refresh would retire
        // the very choice the new player just made.
        internal long IssueCommand() => _client.Authorized() ? Issue() : 0;

        internal long Issue()
        {
            Loot?.LeaveTool();
            Disarm();
            _ground?.Input.Hide();
            return ++_issued;
        }

        internal void Choose(AuthorTool tool, long choice, LootOperation mode = LootOperation.Inspect)
        {
            if (!Switching || choice <= _chosen || tool == AuthorTool.Ground && !_allowGround) return;
            bool modeChanged = tool == AuthorTool.Loot && LootMode != mode;
            if (tool == AuthorTool.Loot) LootMode = mode;
            _chosen = choice;
            if (Active == tool && !modeChanged) return;
            Disarm();
            _shown = false;
            _ground?.Input.Hide();
            if (Active == AuthorTool.Loot && tool != Active) Loot.ExitLoot();
            Active = tool;
        }

        internal void Selected()
        {
            _child = true;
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
            _child = false;
            LootMode = LootOperation.Inspect;
            Loot?.Reset();
            _chosen = ++_issued;
            Active = AuthorTool.Measure;
            _nextPick = 0;
            Forget();
        }

        public void Stop()
        {
            _stopped = true;
            Loot?.LeaveTool();
            _ground?.Input.Hide();
            Disarm();
        }

        private void Disarm()
        {
            if (_press == Press.LootPick && _inspect != 0) Loot?.LeaveTool();
            _wheelFirst = _wheelSteps = _partial = 0;
            _wheelSample = false;
            _picked = null;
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
            Loot?.LeaveTool();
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
                Loot?.LeaveTool();
                Disarm();
                _drawnBinding = binding;
            }
            Presented(success);
            bool active = _shown && !PasteBlocked && !Waiting && !_stopped;
            bool resume = active && _resumeAfterPaste && _neutral && _resumeButtons.BindingRevision == binding;
            if (active && Active == AuthorTool.Ground && panel != null)
                _ground.Input.Presented(panel, resume, _resumeButtons.WheelBlocked);
            else if (_ground != null && !_ground.Input.Hidden)
                _ground.Input.Hide();
            if (active && _resumeAfterPaste && (Active != AuthorTool.Ground || panel != null && !_ground.Input.Hidden))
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
                if (_body != focus.Body || _item != focus.Item) Loot?.ExitLoot();
                if (_body != focus.Body || focus.Body == null) _client.LeaveTool(true);
                Hide();
                _body = focus.Body;
                _item = focus.Item;
                if (!focus.Visible || _body == null || _item == null) return false;
            }
            if (focus.Typing || _stopped)
            {
                Disarm();
                Loot?.LeaveTool();
                _ground?.Input.Hide();
            }
            return !input || _shown && !focus.Typing && !_stopped;
        }

        // Opening chat blocks new presses, not the result of an earlier click.
        internal bool CanDeliver() => Check(false) && _shown && !_stopped && !PasteBlocked;

        internal void CancelLootInput()
        {
            if (Active == AuthorTool.Loot) Disarm();
        }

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

        private void Wheel(ToolButtons buttons)
        {
            _wheelSample = true;
            if (!_armed || Busy || LootMode == LootOperation.Inspect || buttons.Rebind || buttons.Shift ||
                buttons.Conflict || buttons.WheelBlocked || buttons.UnitsPerNotch <= 0)
            {
                Disarm();
                _lootConflict = true;
                return;
            }
            if (_units != buttons.UnitsPerNotch) _partial = 0;
            _units = buttons.UnitsPerNotch;
            long total = (long)_partial + buttons.WheelDelta;
            _partial = (int)(total % _units);
            long count = total / _units;
            if (_wheelFirst == 0) _wheelFirst = Math.Sign(count);
            _wheelSteps = (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, _wheelSteps + count));
        }

        public void Sample(ToolButtons buttons)
        {
            // A report started by an access or focus callback supersedes a copy click.
            long revision = _client.Revision, permit = _ground?.CopyPermit ?? 0;
            if (!_client.Authorized() || !Check(true) || !AllowInput(buttons)) return;
            if (buttons.BindingRevision != _drawnBinding)
            {
                Disarm();
                Loot?.LeaveTool();
                _ground?.Input.Hide();
                return;
            }
            if (Waiting)
            {
                Disarm();
                // Measure has always accepted a neutral sample while its
                // typed reply is in flight. Never queue a waiting press.
                if (Active == AuthorTool.Measure && _client.Pending == ToolPending.Chat &&
                    (_ground == null || !_ground.TypedPending))
                    _armed = !buttons.Left && !buttons.Right && !(Switching && buttons.Reload);
                return;
            }
            if (_ground != null && Active == AuthorTool.Ground)
            {
                bool pending = _ground.Draft.Pending;
                _ground.Input.Sample(buttons, permit);
                if (pending || !buttons.Reload && (buttons.Left || buttons.Right || buttons.WheelDelta != 0))
                {
                    Disarm();
                    return;
                }
            }
            bool switching = Switching && buttons.Reload;
            if (Active == AuthorTool.Loot)
            {
                // Several input samples can arrive before simulation consumes one press.
                // Holding the same button is fine. A competing edge cancels the entire batch.
                bool competing = _press != Press.None && (buttons.NewLeft || buttons.NewRight || buttons.NewReload ||
                    buttons.Left && _press != Press.LootPick || buttons.Right && _press != Press.Toggle ||
                    switching && _press != Press.Switch);
                if (_lootConflict || competing || buttons.Left && buttons.Right ||
                    switching && (buttons.Left || buttons.Right) || buttons.WheelReset ||
                    (_wheelSample || buttons.WheelDelta != 0) &&
                        (_press != Press.None || buttons.Left || buttons.Right || switching) ||
                    !switching && (buttons.Left || buttons.Right) && (buttons.Shift || buttons.Conflict || buttons.Rebind))
                {
                    _lootConflict = true;
                    Disarm();
                    return;
                }
                if (buttons.WheelDelta != 0) { Wheel(buttons); return; }
                if (buttons.Left || buttons.Right || switching || buttons.WheelBlocked || buttons.Shift ||
                    buttons.Conflict || buttons.Rebind || buttons.UnitsPerNotch > 0 && _units != buttons.UnitsPerNotch)
                    _partial = 0;
            }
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
                if (buttons.NewReload && !buttons.Rebind && _waiting == ToolPending.None && buttons.WheelDelta == 0 &&
                    (_ground == null || !_ground.Draft.Pending)) _press = Press.Switch;
                return;
            }
            if (buttons.Conflict) return;
            if (Active == AuthorTool.Loot)
            {
                if (Busy || buttons.Shift || buttons.WheelDelta != 0 || buttons.WheelReset || buttons.Rebind) return;
                if (buttons.NewRight && buttons.Right) _press = Press.Toggle;
                else if (buttons.NewLeft && buttons.Left && Loot.Ready && Loot.CanScan)
                {
                    _picked = Loot.Choice;
                    _inspect = 0;
                    if (LootMode == LootOperation.Inspect)
                    {
                        var body = _body;
                        var item = _item;
                        int binding = _drawnBinding;
                        _inspect = Loot.SampleInspect(() => LootFocused(body, item, binding));
                        if (_inspect == 0) return;
                        _revision = _client.Revision;
                    }
                    _press = Press.LootPick;
                }
                return;
            }
            if (buttons.NewRight && buttons.Right)
            {
                if (!buttons.Shift) _press = Press.Toggle;
                else if (Active == AuthorTool.Measure && Child && _generation > 0 && _waiting == ToolPending.None)
                    _press = Press.Placement;
            }
            else if (buttons.NewLeft && buttons.Left && Active == AuthorTool.Measure &&
                _waiting == ToolPending.None && (!Child || _generation > 0))
            {
                // Update advances the clock before consuming this edge. An early
                // click cannot take a measurement or supersede a pending copy.
                if (Child && (revision != _client.Revision || _client.Tick + 1 < _nextPick)) return;
                _action = Child ? Placement : MeasureAction.From;
                if (Child) _retireCopies?.Invoke();
                _applied = buttons.Shift && OnShow?.Definition != null ? OnShow : null;
                _press = _applied == null ? Press.Pick : Press.Apply;
            }
        }

        private bool LootFocused(object body, object item, int binding)
        {
            var focus = _focus();
            return Active == AuthorTool.Loot && LootMode == LootOperation.Inspect && _shown && !PasteBlocked &&
                !_stopped && _drawnBinding == binding && focus.Visible && !focus.Typing &&
                focus.Body == body && focus.Item == item;
        }

        internal void Update()
        {
            _lootConflict = _stopped = false;
            if (!Check(true) || PasteBlocked) return;
            if (_wheelSample)
            {
                int first = _wheelFirst, steps = _wheelSteps;
                _wheelFirst = _wheelSteps = 0;
                _wheelSample = false;
                if (first != 0 && !Busy && Active == AuthorTool.Loot) Loot.Scroll(first, steps);
                return;
            }
            var press = _press;
            _press = Press.None;
            if (press == Press.None || Waiting || _revision != _client.Revision || _waiting != _client.Pending ||
                _generation != _client.Generation) return;
            switch (press)
            {
                case Press.Toggle:
                    if (_waiting == ToolPending.Child) _client.CancelCopy();
                    if (Active == AuthorTool.Loot)
                    {
                        LootMode = LootMode == LootOperation.Inspect ? LootOperation.Preview :
                            LootMode == LootOperation.Preview ? LootOperation.Overlaps : LootOperation.Inspect;
                        Loot.ModeChanged(LootMode);
                        _shown = false;
                    }
                    else _child = !_child;
                    break;
                case Press.Switch:
                    if (!Busy) Choose(Next, Issue(), LootMode);
                    break;
                case Press.LootPick:
                    if (LootMode == LootOperation.Inspect) Loot.Inspect(_inspect);
                    else if (_picked == Loot.Choice) Loot.Handheld(LootMode);
                    break;
                case Press.Placement:
                    Placement = Placement == MeasureAction.Auto ? MeasureAction.Fixed :
                        Placement == MeasureAction.Fixed ? MeasureAction.Ground : MeasureAction.Auto;
                    break;
                case Press.Pick:
                case Press.Apply:
                    // A build withdrawn since the press takes its definition with it. Its
                    // live measurement is not what the author asked for.
                    if (_client.Tick < _nextPick || press == Press.Apply && _applied != OnShow) return;
                    _nextPick = _client.Tick + PickSpacing;
                    if (press == Press.Apply) _client.Apply(_action, _applied);
                    else _client.Pick(_action);
                    break;
            }
        }
    }
}
