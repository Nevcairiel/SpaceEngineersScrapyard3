using System;
using Scrapyard.Engine.Loot;

namespace Scrapyard.Engine.Authoring
{
    // Private author state. A handheld caller supplies a check bound to its mode, item and character.
    public sealed class LootClient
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
        private bool _closed;
        public bool Waiting => _waiting != null;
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
            _shown = null;
            View = null;
        }

        private void Cancel()
        {
            _intent++;
            _waiting = null;
            _sample = 0;
            _focus = null;
        }

        public void CancelCopy()
        {
            if (_waiting == null || _waiting.Action == LootOperation.Inspect) Cancel();
        }

        private bool Authorized()
        {
            try { return CheckAuthor(); }
            catch { Cancel(); Hide(); throw; }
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
                Cancel();
                Hide();
                return false;
            }
            if (_connection != key || _author != author)
            {
                Cancel();
                Hide();
                _connection = key;
                _author = author;
            }
            return true;
        }

        public void Update()
        {
            if (_closed || _waiting == null && _shown == null && _sample == 0) return;
            _tick++;
            if (!Authorized()) return;
            if (_shown != null && _tick >= _expires) Hide();
            if (!Focused()) CancelCopy();
            if (_waiting != null && _tick >= _deadline)
            {
                // A successfully dispatched preview may already have acquired a server slot.
                if (_waiting.Action == LootOperation.Inspect) Cancel();
                else Request(LootOperation.Clear);
                _display("Loot request timed out. Try again.");
            }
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
            Submit(LootOperation.Inspect, null);
        }

        public void Request(LootOperation action, string rules = null)
        {
            // Fence unfinished preview work even if its replacement cannot aim or encode.
            if (action != LootOperation.Clear && Waiting && _waiting.Action != LootOperation.Inspect)
                Request(LootOperation.Clear);
            Cancel();
            if (action == LootOperation.Clear) Hide();
            if (action == LootOperation.Inspect) _cancelOthers();
            if (!Authorized()) return;
            Submit(action, rules);
        }

        private void Submit(LootOperation action, string rules)
        {
            long intent = _intent;
            var ray = action == LootOperation.Clear ? default(SelectionRay) : _aim();
            if (!ray.HasValue) { _display("Cannot aim here."); return; }
            long number = ++_number;
            var q = new LootTicket(_connection, LootTicket.NewId(number), number, action, ray.Value, rules);
            var bytes = LootWire.Request(q);
            if (bytes == null) { _display("Invalid or oversized loot request."); return; }
            if (!Current(intent)) return;
            if (action != LootOperation.Clear)
            {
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
                    _display("Could not send loot request.");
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
            if (_closed || _waiting == null && _shown == null) return;
            var reply = LootWire.Reply(bytes);
            if (reply == null || !Authorized()) return;
            var q = reply.Ticket;
            if (reply.Lost)
            {
                if (q.Same(_shown)) Hide();
                if (q.Same(_waiting)) Cancel();
                return;
            }
            if (!q.Same(_waiting)) return;
            _waiting = null;
            long intent = _intent;
            try
            {
                if (!Current(intent)) return;
                if (reply.Error != null) { _display(reply.Error); return; }
                if (reply.View != null)
                {
                    View = reply.View;
                    _shown = q;
                    _expires = _tick + LootLimits.Lifetime;
                    return;
                }
                Write(reply.Inspect, intent);
            }
            finally { if (_intent == intent) Cancel(); }
        }

        private void Write(LootBlock hit, long intent)
        {
            var selector = LootSelector.Create(hit.Type, hit.Subtype);
            if (selector == null) return;
            bool matches;
            try { matches = _matches(hit); }
            catch (Exception) { matches = false; }
            if (!Current(intent)) return;
            if (!matches) { _display("Inventory block missing or changed. Inspect again."); return; }
            string message;
            try
            {
                _copy(selector.Xml);
                message = "Sent to clipboard. Paste to verify.";
            }
            catch (Exception) { message = "Clipboard failed. Inspect again to retry."; }
            if (selector.Wildcard) message += " Wildcard selector matches every subtype of this block type.";
            _display(message);
        }

        public void Unload()
        {
            _closed = true;
            Cancel();
            Hide();
        }
    }
}
