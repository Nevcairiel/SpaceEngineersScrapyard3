using System;

namespace Scrapyard.Engine.Authoring
{
    public sealed class LootFeedback
    {
        public readonly string Message, Definition;
        public readonly bool Warning, Wildcard;
        internal LootFeedback(string message, bool warning, string definition = null, bool wildcard = false)
        {
            Message = message;
            Warning = warning;
            Definition = definition;
            Wildcard = wildcard;
        }
    }

    public sealed partial class LootClient
    {
        private LootTicket _browse;
        private const int LoadingDelay = 15; // 250 ms at normal simulation speed
        private long _showLoadingAt;
        private long _browseNumber, _nextBrowse, _browseDeadline, _feedbackUntil;
        private string _anchor;
        // The rules of the last paste scan. Only the wheel starts here, a click never uses them.
        private string _lastRules;
        private int _steps;
        private bool _queued;
        private LootChoice _displayed, _rollback;
        public LootChoice Choice { get; private set; }
        public LootFeedback Feedback { get; private set; }
        public bool Browsing => _anchor != null;

        // Spectator mode can show the retained result while the picker is suspended.
        internal bool PickerVisible(bool equipped) => equipped && Browsing;

        // The last painted key is just a label while the next selection is in flight.
        internal LootChoice PickerLabel => Choice ?? _rollback;
        internal bool ShowLoading => Browsing && Choice == null && _tick >= _showLoadingAt;
        internal bool CanScan => !Browsing || Choice != null && Choice == _displayed;

        // Only a painted final choice authorizes a click. A transport reply alone cannot.
        public void PresentedChoice(LootChoice choice)
        {
            _displayed = choice == Choice ? choice : null;
            if (_displayed != null) _rollback = _displayed;
        }

        internal void ExitLoot()
        {
            EndBrowse();
            Feedback = null;
        }

        internal void ModeChanged(LootOperation mode)
        {
            Feedback = null;
            _displayed = null;
            if (mode == LootOperation.Inspect) EndBrowse();
        }

        private void EndBrowse()
        {
            _browse = null;
            _anchor = null;
            _queued = false;
            _steps = 0;
            Choice = _displayed = _rollback = null;
        }

        internal void Scroll(int first, long steps)
        {
            if (!Authorized() || Waiting) return;
            Feedback = null;
            // Time the whole wait, including pacing and coalesced steps.
            if (!Browsing || Choice != null) _showLoadingAt = _tick + LoadingDelay;
            if (!Browsing)
            {
                // Consume the opening notch even when the batch immediately reverses.
                bool reopen = _lastRules != null;
                _anchor = _lastRules ?? "";
                steps -= first;
                if (!reopen && first < 0) steps--;
            }
            _steps = (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, (long)_steps + steps));
            _queued = true;
            Choice = _displayed = null;
        }

        private void BrowseFailed(string message)
        {
            var restore = _rollback;
            EndBrowse();
            if (restore != null)
            {
                Choice = _rollback = restore;
                _anchor = restore.Key;
            }
            Report(true, message);
        }

        private void UpdatePicker()
        {
            if (Feedback?.Message != null && _tick >= _feedbackUntil)
                Feedback = Feedback.Wildcard ? new LootFeedback(null, true, Feedback.Definition, true) : null;
            if (_browse != null)
            {
                if (_tick >= _browseDeadline) BrowseFailed("Rule selection timed out. Try again.");
                return;
            }
            if (!_queued || _tick < _nextBrowse) return;
            var ticket = new LootTicket(_connection, LootTicket.NewId(++_browseNumber), _browseNumber, LootOperation.Preview);
            var bytes = LootWire.BrowseRequest(ticket, _anchor, _steps);
            _browse = ticket;
            _browseDeadline = _tick + 180;
            _nextBrowse = _tick + 6;
            _queued = false;
            _steps = 0;
            if ((bytes == null || !(_local ?? _send)(bytes)) && _browse == ticket)
                BrowseFailed("Could not request rules. Try again.");
        }

        private bool AcceptChoice(byte[] bytes)
        {
            LootChoice choice;
            string error;
            var expected = _browse;
            if (!LootWire.ReadChoice(bytes, expected, out choice, out error)) return false;
            if (!Authorized() || expected != _browse || _tick >= _browseDeadline) return true;
            _browse = null;
            if (error != null) BrowseFailed(error);
            else
            {
                _anchor = choice.Key;
                if (!_queued) Choice = choice;
            }
            return true;
        }

        private void Report(bool handheld, string message, bool warning = true, string definition = null, bool wildcard = false)
        {
            if (!handheld)
            {
                _display(wildcard ? message + " Wildcard. Matches every subtype of this type." : message);
                return;
            }
            if (Controls?.Active != AuthorTool.Loot) return;
            Feedback = new LootFeedback(message, warning, definition, wildcard);
            _feedbackUntil = _tick + (warning ? 300 : 180);
        }

        private void ReportLoss(string message)
        {
            if (!_viewHandheld || !Browsing && Feedback == null && !Waiting && Controls?.LootMode != LootOperation.Inspect)
                Report(_viewHandheld, message);
        }
    }
}
