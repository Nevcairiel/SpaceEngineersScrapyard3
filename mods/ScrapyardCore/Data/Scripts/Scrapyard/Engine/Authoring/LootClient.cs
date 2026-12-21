using System;
using Scrapyard.Engine.Loot;

namespace Scrapyard.Engine.Authoring
{
    // Private author state. A handheld caller supplies a check bound to its mode, item and character.
    public sealed partial class LootClient
    {
        private readonly Func<byte[], bool> _local, _send;
        private readonly Func<Guid> _key;
        private readonly Func<object> _player;
        private readonly Func<bool> _admin;
        private readonly Func<SelectionRay?> _aim;
        private readonly Action<string> _display, _copy;
        private readonly Func<LootBlock, bool> _matches;
        private readonly Action _cancelOthers;
        private object _author;
        private Guid _connection;
        private LootTicket _waiting, _shown;
        private Func<bool> _focus;
        private long _tick, _deadline, _expires, _number, _intent, _sample;
        private long _hiddenUntil, _nextPulse, _pulse, _confirmed;
        internal ToolControls Controls;
        public Func<LootPreview, ILootBinding> Bind;
        private ILootBinding _binding;
        private readonly VRageMath.Vector3D[] _points = new VRageMath.Vector3D[LootLimits.Markers];

        public VRageMath.Vector3D[] Positions(bool equipped = true)
        {
            if (PickerVisible(equipped) || Bind == null || !Authorized() || View == null) return null;
            if (_binding == null) _binding = Bind(View);
            return _binding != null && _binding.Positions(_points) && !_binding.Changed ? _points : null;
        }

        private long _choice, _nextPick;
        internal bool Ready => !Waiting && _tick >= _nextPick;
        private bool _closed, _releaseView, _handheld, _viewHandheld;
        public bool Waiting => _waiting != null;
        internal bool HandheldPending => Waiting && _handheld;
        internal bool InspectPending => _waiting?.Action == LootOperation.Inspect;
        public LootPreview View { get; private set; }

        public LootClient(Func<byte[], bool> local, Func<Guid> key, Func<object> player, Func<bool> admin,
            Func<SelectionRay?> aim, Func<byte[], bool> send, Action<string> display, Action<string> copy,
            Func<LootBlock, bool> matches, Action cancelOthers)
        {
            _local = local;
            _key = key;
            _player = player;
            _admin = admin;
            _aim = aim;
            _send = send;
            _display = display;
            _copy = copy;
            _matches = matches;
            _cancelOthers = cancelOthers;
        }

        private void Hide()
        {
            _releaseView = false;
            _shown = null;
            View = null;
            var old = _binding;
            _binding = null;
            old?.Stop();
        }

        private void Cancel()
        {
            _intent++;
            _waiting = null;
            _sample = 0;
            _focus = null;
        }

        internal void Reset()
        {
            ExitLoot();
            Cancel();
            Hide();
            _lastRules = null;
            _nextPick = 0;
        }

        internal void LeaveTool()
        {
            _displayed = null;
            if (_focus != null) CancelCopy();
        }

        public void CancelCopy()
        {
            if (_waiting == null || _waiting.Action == LootOperation.Inspect) Cancel();
        }

        private bool Authorized()
        {
            try { return CheckAuthor(); }
            catch { Reset(); throw; }
        }

        private bool Focused()
        {
            try { return _focus == null || _focus(); }
            catch { CancelCopy(); throw; }
        }

        private bool CheckAuthor()
        {
            var key = _local == null ? _key() : Guid.Empty;
            var author = _player();
            if (_closed || author == null || !_admin() || _local == null && key == Guid.Empty)
            {
                Reset();
                return false;
            }
            if (_connection != key || _author != author)
            {
                Reset();
                _connection = key;
                _author = author;
            }
            return true;
        }

        // A Clear cancels pending Inspect on the server. Wait for its reply or
        // cancellation before retiring a different, locally invalidated preview.
        private void ReleaseIfIdle()
        {
            if (_releaseView && !Waiting && _sample == 0) Start(LootOperation.Clear, null, 0, false);
        }

        // Only a successful details draw counts. A holstered meter can still
        // display a typed preview. Off-screen markers do not hide the panel.
        public void Displayed(LootPreview view, bool equipped = true)
        {
            if (!PickerVisible(equipped) && view != null && View == view) _hiddenUntil = _tick + LootLimits.HiddenTicks;
        }

        private void MaintainView()
        {
            if (_shown == null) return;
            if (_tick >= _hiddenUntil || _tick >= _expires || _binding?.Changed == true)
            {
                bool hidden = _tick >= _hiddenUntil;
                Hide();
                _releaseView = true;
                if (!hidden) ReportLoss("Loot preview changed or lost contact. Scan again.");
                return;
            }
            if (_tick < _nextPulse) return;
            _nextPulse = _tick + LootLimits.PulseInterval;
            // A failed send never extends either deadline. Retry on the next interval.
            (_local ?? _send)(LootWire.Pulse(_shown, ++_pulse, false));
        }

        public void Update()
        {
            _tick++;
            if (_closed || _waiting == null && _shown == null && _sample == 0 && !_releaseView &&
                !Browsing && Feedback == null) return;
            if (!Authorized()) return;
            MaintainView();
            UpdatePicker();
            if (!Focused()) CancelCopy();
            if (_waiting != null && _tick >= _deadline)
            {
                // A successfully dispatched preview may already have acquired a server slot.
                bool handheld = _handheld;
                if (_waiting.Action == LootOperation.Inspect) Cancel();
                else Start(LootOperation.Clear, null, 0, false);
                Report(handheld, "Loot request timed out. Try again.");
            }
            ReleaseIfIdle();
        }

        public long SampleInspect(Func<bool> focus)
        {
            if (focus == null || !Authorized() || Waiting && _waiting.Action != LootOperation.Inspect) return 0;
            CancelCopy();
            if (!focus()) return 0;
            _cancelOthers();
            _focus = focus;
            return _sample = _intent;
        }

        public void Inspect(long sample)
        {
            if (sample == 0 || !Authorized() || sample != _sample) return;
            _sample = 0;
            Submit(LootOperation.Inspect, null, 0, false, true);
        }

        internal void Command(LootOperation action, string rules)
        {
            ExitLoot();
            if (action == LootOperation.Clear)
            {
                Controls?.CancelLootInput();
                _lastRules = null;
                Request(action);
                _display("Loot preview cleared.");
                return;
            }
            if (!Authorized()) { _display("Loot requires a connected admin."); return; }
            if (!Ready)
            {
                if (action == LootOperation.Inspect) { CancelCopy(); _cancelOthers(); }
                _display("Loot busy. Try again shortly.");
                return;
            }
            long choice = Controls?.IssueCommand() ?? 0;
            Start(action, rules, choice, false);
        }

        internal void Handheld(LootOperation action)
        {
            if (Ready && CanScan) Start(action, Choice?.Key, 0, !Browsing && View != null && View.Paste, true);
        }

        public void Request(LootOperation action, string rules = null)
        {
            ExitLoot();
            Start(action, rules, 0, false);
        }

        private void Start(LootOperation action, string rules, long choice, bool reuse, bool handheld = false)
        {
            // Fence unfinished preview work even if its replacement cannot aim or encode.
            if (action != LootOperation.Clear && Waiting && _waiting.Action != LootOperation.Inspect)
                Request(LootOperation.Clear);
            Cancel();
            if (action == LootOperation.Clear) Hide();
            if (action == LootOperation.Inspect) _cancelOthers();
            if (!Authorized()) return;
            Submit(action, rules, choice, reuse, handheld);
        }

        private void Submit(LootOperation action, string rules, long choice, bool reuse, bool handheld)
        {
            if (handheld) Feedback = null;
            long intent = _intent;
            var ray = action == LootOperation.Clear ? default(SelectionRay) : _aim();
            if (!ray.HasValue) { Report(handheld, "Cannot aim here."); return; }
            long number = ++_number;
            var q = new LootTicket(_connection, LootTicket.NewId(number), number, action, ray.Value, rules, reuse, handheld && rules != null);
            var bytes = LootWire.Request(q);
            if (bytes == null) { Report(handheld, "Invalid or oversized loot request."); return; }
            if (!Current(intent)) return;
            if (action != LootOperation.Clear)
            {
                _handheld = handheld;
                _choice = choice;
                _nextPick = _tick + ToolControls.PickSpacing;
                _waiting = q;
                _deadline = _tick + LootLimits.Deadline;
            }
            try
            {
                var previous = _shown;
                bool sent = (_local ?? _send)(bytes);
                if (sent && previous == _shown && (action == LootOperation.Preview || action == LootOperation.Overlaps))
                    Hide();
                if (!sent && _waiting == q)
                {
                    Cancel();
                    Report(handheld, "Could not send loot request.");
                }
            }
            catch
            {
                if (_waiting == q) Cancel();
                throw;
            }
        }

        private bool Current(long intent) => Authorized() && Focused() && _intent == intent;

        public void Direct(byte[] bytes)
        {
            if (_local != null) Accept(bytes);
        }

        public void Receive(byte[] bytes, bool fromServer)
        {
            if (_local == null && fromServer) Accept(bytes);
        }

        private void Accept(byte[] bytes)
        {
            if (_closed || AcceptChoice(bytes) || _waiting == null && _shown == null) return;
            long serial;
            var pulse = LootWire.ReadPulse(bytes, true, out serial);
            if (pulse != null)
            {
                if (Authorized() && pulse.Same(_shown) && serial > _confirmed && serial == _pulse &&
                    _tick < _expires && _tick < _hiddenUntil)
                {
                    _confirmed = serial;
                    _expires = _tick + LootLimits.WatchTimeout;
                }
                return;
            }
            var reply = LootWire.Reply(bytes);
            if (reply == null || !Authorized()) return;
            var q = reply.Ticket;
            if (reply.Lost)
            {
                if (q.Same(_shown))
                {
                    Hide();
                    ReportLoss("Loot preview expired or changed. Scan again.");
                }
                if (q.Same(_waiting)) Cancel();
                return;
            }
            if (!q.Same(_waiting)) return;
            _waiting = null;
            long intent = _intent;
            try
            {
                if (!Current(intent)) return;
                if (reply.Error != null) { Report(_handheld, reply.Error); return; }
                if (reply.View != null)
                {
                    Hide();
                    EndBrowse();
                    _viewHandheld = _handheld;
                    View = reply.View;
                    View.Handheld = _handheld;
                    if (View.Paste) _lastRules = View.Key;
                    _shown = q;
                    _pulse = _confirmed = 0;
                    _nextPulse = _tick + LootLimits.PulseInterval;
                    _expires = _tick + LootLimits.WatchTimeout;
                    _hiddenUntil = _tick + LootLimits.HiddenTicks;
                    Controls?.Choose(AuthorTool.Loot, _choice, q.Action);
                    string extra = _handheld ? null : LootLayout.Extra(View);
                    if (extra != null) _display(extra);
                    return;
                }
                Write(reply.Inspect, intent);
            }
            finally
            {
                if (_intent == intent) Cancel();
                ReleaseIfIdle();
            }
        }

        private void Write(LootBlock hit, long intent)
        {
            var selector = LootSelector.Create(hit.Type, hit.Subtype);
            if (selector == null) return;
            bool matches;
            try { matches = _matches(hit); }
            catch (Exception) { matches = false; }
            if (!Current(intent)) return;
            if (!matches) { Report(_handheld, "Inventory block missing or changed. Inspect again."); return; }
            long choice = _choice;
            bool sent = false;
            string message;
            try
            {
                _copy(selector.Xml);
                message = "Sent to clipboard. Paste to verify.";
                sent = true;
            }
            catch (Exception) { message = "Clipboard failed. Inspect again to retry."; }
            if (sent && _intent == intent) Controls?.Choose(AuthorTool.Loot, choice, LootOperation.Inspect);
            if (_intent == intent)
                Report(_handheld, message, !sent, hit.Type + (selector.Wildcard ? "" : "/" + hit.Subtype), selector.Wildcard);
        }

        public void Unload()
        {
            _closed = true;
            Reset();
        }
    }
}
