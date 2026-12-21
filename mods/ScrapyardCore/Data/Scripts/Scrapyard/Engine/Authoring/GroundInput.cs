using System;

namespace Scrapyard.Engine.Authoring
{
    // One immutable description per draw. Keep the actual prediction even
    // when an adjustment returns to the same numerical offset.
    public sealed class GroundPanel
    {
        internal readonly ToolFocus Focus;
        internal readonly int Binding;
        internal readonly long Generation, Operation;
        public readonly GroundPrediction View;
        public readonly bool Shift, Refresh, Pending, Waiting;

        internal GroundPanel(GroundClient client, ToolFocus focus, ToolButtons buttons, long generation)
        {
            Focus = focus;
            Binding = buttons.BindingRevision;
            Generation = generation;
            Operation = client.Operation;
            View = client.Draft.View;
            Refresh = client.Draft.NeedsRefresh;
            Pending = client.Draft.Pending;
            Waiting = client.Waiting;
            Shift = buttons.Shift;
        }

        internal bool SameContext(ToolFocus focus, long generation)
        {
            return Generation == generation && Focus.Body == focus.Body && Focus.Item == focus.Item;
        }

        internal bool Matches(GroundClient client)
        {
            return Operation == client.Operation && Pending == client.Draft.Pending &&
                Waiting == client.Waiting && Refresh == client.Draft.NeedsRefresh && View == client.Draft.View;
        }

        internal bool SameButtons(ToolButtons buttons)
        {
            return Binding == buttons.BindingRevision && Shift == buttons.Shift;
        }
    }

    // Sampling never dispatches. GroundClient consumes before the host runs.
    public sealed class GroundInput
    {
        internal Action RetireCopies;
        private readonly GroundClient _client;
        private GroundPanel _shown, _press;
        private ToolButtons _buttons;
        private bool _armed, _wheelArmed, _left, _wheel, _blocked, _sampled, _overflow;
        private int _partial, _units;
        private long _generation, _copyPermit;
        internal bool Cancelling { get; private set; }
        internal bool Hidden { get; private set; } = true;

        internal GroundInput(GroundClient client) { _client = client; }

        public GroundPanel Capture(ToolButtons buttons)
        {
            var focus = _client.Focus();
            return Eligible(focus) ? new GroundPanel(_client, focus, buttons, _generation) : null;
        }

        public void Presented(GroundPanel panel) => Presented(panel, false, false);

        internal void Presented(GroundPanel panel, bool neutralAfterPaste, bool wheelBlocked)
        {
            var focus = _client.Focus();
            if (panel == null || !Eligible(focus) ||
                !panel.SameContext(focus, _generation) || !panel.Matches(_client))
            {
                Hide();
                return;
            }
            if (_shown == null || !_shown.SameContext(focus, _generation) || _shown.Binding != panel.Binding)
                Disarm();
            else if (_shown.Shift != panel.Shift)
            {
                _press = null;
                _partial = 0;
                _armed = false;
            }
            if (_shown != null && !_shown.Matches(_client))
            {
                // A new button action needs neutral buttons. A continuous
                // wheel gesture may span C predictions and B handoffs.
                if (!(_shown.Pending && panel.Pending && _shown.Operation == panel.Operation))
                    _armed = false;
                if (_shown.Operation != panel.Operation || _shown.Pending && !panel.Pending ||
                    _shown.Waiting != panel.Waiting || _shown.Refresh != panel.Refresh)
                {
                    _partial = 0;
                    _wheelArmed = false;
                }
            }
            Hidden = false;
            _shown = panel;
            if (neutralAfterPaste && !panel.Shift && !Cancelling)
            {
                _armed = true;
                _wheelArmed = !wheelBlocked;
            }
            if (!panel.Pending && !panel.Waiting) _client.Draft.Presented(panel.View);
        }

        private bool Eligible(ToolFocus focus)
        {
            return _client.Active && _client.Controls?.PasteBlocked != true && focus.Visible && !focus.Typing && focus.Item != null && focus.Body != null;
        }

        private void Disarm()
        {
            _press = null;
            _armed = _wheelArmed = _wheel = _overflow = false;
            _partial = 0;
            _client.Draft.ResetWheel();
        }

        public void Hide()
        {
            if (_client.Draft.Pending && !_client.TypedPending) Cancelling = true;
            Hidden = true;
            _shown = null;
            _generation++;
            Disarm();
        }

        internal void Retire()
        {
            Hide();
            Cancelling = false;
        }

        private void Conflict()
        {
            _blocked = true;
            Disarm();
        }

        public void Sample(ToolButtons buttons) => Sample(buttons, _client.CopyPermit);

        internal void Sample(ToolButtons buttons, long permit)
        {
            if (Cancelling || _blocked) return;
            var focus = _client.Focus();
            if (!Eligible(focus)) { Hide(); return; }
            if (_client.Waiting || _shown == null) return;
            var draft = _client.Draft;
            bool pending = draft.Pending;
            bool same = _shown.SameContext(focus, _generation) && _shown.SameButtons(buttons);
            bool current = same && _shown.Matches(_client);
            bool handoff = same && draft.WheelPending && _shown.Pending && _shown.Operation == _client.Operation;
            bool click = buttons.Left || buttons.Right;
            if ((current || handoff) && pending && _armed && buttons.NewRight && buttons.Right &&
                !buttons.Left && !buttons.Shift && !buttons.Conflict && !buttons.Reload && !_shown.Shift)
            {
                Cancelling = true;
                Disarm();
                return;
            }
            if (buttons.WheelReset || buttons.Reload || buttons.Conflict)
            {
                Conflict();
                if (buttons.WheelReset) _client.Error("Wheel reset. Retry or Shift-click.");
                return;
            }
            if (!current && !handoff) { Disarm(); return; }
            if (_sampled && _buttons.BindingRevision != buttons.BindingRevision)
            {
                Conflict();
                return;
            }
            _sampled = true;
            _buttons = buttons;
            if (click)
            {
                if (_wheel || buttons.WheelDelta != 0 || buttons.Left && buttons.Right)
                {
                    Conflict();
                    return;
                }
                bool edge = buttons.Left ? buttons.NewLeft : buttons.NewRight;
                // The first edge already disarmed the buttons. A second
                // edge still conflicts, but holding the button does not.
                if (edge && _press != null) { Conflict(); return; }
                if (_armed && !pending && current && edge)
                {
                    _press = _shown;
                    _copyPermit = permit;
                    _left = buttons.Left;
                    // Focus can reenter chat and give a newer request the clipboard.
                    if (_left && !_press.Shift && _press.View != null && !_press.Refresh && permit == _client.CopyPermit)
                        RetireCopies?.Invoke();
                }
                _armed = false;
                return;
            }
            // Even a delta we cannot use (including in Select) competes
            // with a click in this batch. Only Cancel takes precedence.
            _wheel |= buttons.WheelDelta != 0;
            if (_press != null && _wheel) { Conflict(); return; }
            if (buttons.WheelDelta == 0) _armed = true;
            if (buttons.WheelBlocked || draft.View == null || pending && !draft.WheelPending ||
                buttons.UnitsPerNotch <= 0)
            {
                _partial = 0;
                _wheelArmed = false;
                if (draft.WheelPending || buttons.WheelBlocked) draft.ResetWheel();
                return;
            }
            if (buttons.WheelDelta == 0) _wheelArmed = true;
            if (!_wheelArmed || _press != null) return;
            if (_units != buttons.UnitsPerNotch) _partial = 0;
            _units = buttons.UnitsPerNotch;
            long total = (long)_partial + buttons.WheelDelta;
            _partial = (int)(total % _units);
            _overflow |= !_client.SampleWheel((int)(total / _units), buttons.Shift, focus);
        }

        internal bool Current(GroundPanel press, ToolFocus focus)
        {
            return !Hidden && !Cancelling && !_client.Waiting && Eligible(focus) &&
                press.SameContext(focus, _generation) && press.SameButtons(_buttons) && press.Matches(_client);
        }

        internal void Consume(out bool limited)
        {
            var press = _press;
            _press = null;
            _blocked = _wheel = false;
            if (!_sampled)
            {
                _partial = 0;
                _armed = _wheelArmed = false;
            }
            _sampled = false;
            limited = _overflow;
            _overflow = false;
            if (Cancelling) { _client.Cancel(); return; }
            if (press == null) return;
            _armed = false;
            _client.Tool(press, _left, _copyPermit);
        }
    }
}
