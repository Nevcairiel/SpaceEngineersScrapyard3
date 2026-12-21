using System;
using Scrapyard.Engine.Commands;

namespace Scrapyard.Engine.Reports
{
    // One instance per client session. Never send or present across a state transition.
    public sealed class ReportClient
    {
        public const string Notice = "Errors found. /sy errors for details, /sy content for mods.";
        public const string Sent = "Sent to clipboard. Paste to verify.";
        private const string Invalid = "Invalid report. Repeat the command.";
        private readonly Func<byte[], bool> _send;
        private readonly Func<bool> _admin;
        private readonly Action<string> _chat, _copy, _notify;
        private Guid _key;
        private long _now, _next, _number, _deadline;
        private int _attempt, _count;
        private bool _decided, _closed, _ready, _denied;
        private ReportRequest _pending;
        private byte[] _body;
        private ulong _received;

        public ReportClient(Func<byte[], bool> send, Func<bool> admin, Action<string> chat, Action<string> copy, Action<string> notify)
        {
            _send = send;
            _admin = admin;
            _chat = chat;
            _copy = copy;
            _notify = notify;
        }

        public void Update(Guid connection)
        {
            if (_closed) return;
            _now++;
            if (_key != connection)
            {
                _key = connection;
                _attempt = 0;
                _next = _now;
                _ready = false;
                _denied = false;
                if (_pending != null) Fail("Connection changed. Repeat the command.");
            }
            if (_pending != null && _now >= _deadline) Fail("Report timed out. Repeat the command.");
            if (_decided || _key == Guid.Empty || _now < _next) return;
            _ready = true;
            _next = _now + (_attempt < 3 ? 120 << _attempt++ : 1800);
            Send(ReportWire.Control(ReportPacket.Ready, _key));
        }

        private bool Send(byte[] packet)
        {
            try { return !_closed && _send(packet); }
            catch (Exception) { return false; }
        }

        public void Request(AdminCommand command)
        {
            if (_closed) return;
            Clear();
            if (_key == Guid.Empty) { Fail("Reports unavailable. Retry once connected."); return; }
            var request = ReportRequest.Create(command, _key, ++_number);
            byte[] data;
            try { data = ReportWire.Request(request); }
            catch (ArgumentException) { data = null; }
            if (data == null) { Fail("Check the report command and ID length."); return; }
            _pending = request;
            _deadline = _now + 600;
            if (!Send(data) && _pending == request) Fail("Could not request report. Retry.");
        }

        public void Receive(byte[] data, bool fromServer)
        {
            if (_closed || !fromServer || _key == Guid.Empty) return;
            if (_ready && !_decided && (ReportWire.ControlMatches(data, ReportPacket.Silent, _key) ||
                ReportWire.ControlMatches(data, ReportPacket.Notice, _key)))
            {
                _decided = true;
                if (ReportWire.Is(data, ReportPacket.Notice) && _admin()) _chat(CommandWire.Error(Notice));
                return;
            }
            var request = _pending;
            if (request == null) return;
            if (ReportWire.ControlMatches(data, ReportPacket.Denied, _key))
            {
                // One unticketed denial per connection. A callback can start another request.
                if (!_denied && !_admin())
                {
                    _denied = true;
                    Clear();
                    _chat(CommandWire.Error(CommandChat.AdminsOnly));
                }
                return;
            }
            bool problem = ReportWire.HasPrefix(data, ReportPacket.Problem);
            bool empty = ReportWire.HasPrefix(data, ReportPacket.Empty);
            if ((!problem && !empty && !ReportWire.HasPrefix(data, ReportPacket.Part)) || !ReportWire.Matches(data, request)) return;
            bool allowed = _admin();
            if (_pending != request) return; // Access checks can cancel or replace this request.
            if (!allowed) { Clear(); return; }
            if (data.Length > ReportWire.MaxPacket) { Fail(Invalid); return; }
            if (empty)
            {
                if (request.Operation != ReportOperation.Errors || data.Length != ReportWire.Ticket || _body != null)
                {
                    Fail(Invalid);
                    return;
                }
                Clear();
                _chat("No errors or warnings.");
                return;
            }
            string text;
            try
            {
                if (problem)
                {
                    int length = data.Length - ReportWire.Ticket;
                    if (length < 1 || length > CommandWire.MostLineBytes) { Fail(Invalid); return; }
                    Fail(ReportText.Safe(ReportWire.Utf8.GetString(data, ReportWire.Ticket, length)));
                    return;
                }
                if (!Collect(data)) return;
                text = ReportWire.Utf8.GetString(_body);
            }
            catch (ArgumentException) { Fail(Invalid); return; }
            if (string.IsNullOrWhiteSpace(text) || text.IndexOf('\0') >= 0) { Fail(Invalid); return; }
            Clear();
            try { _copy(text); }
            catch (Exception) { _chat(CommandWire.Error("Clipboard failed. Repeat the command to retry.")); return; }
            _notify(Sent);
        }

        private bool Collect(byte[] data)
        {
            if (data.Length <= ReportWire.Header) { Fail(Invalid); return false; }
            int size = (int)ReportWire.Get(data, ReportWire.Ticket, 4);
            int parts = data[ReportWire.Ticket + 4];
            int i = data[ReportWire.Ticket + 5];
            const int payload = ReportWire.Payload;
            if (size <= 0 || size > ReportText.Limit || parts != (size + payload - 1) / payload ||
                i >= parts || data.Length != ReportWire.Header + Math.Min(payload, size - i * payload) ||
                (_body != null && size != _body.Length) || (_received & (1UL << i)) != 0)
            {
                Fail(Invalid);
                return false;
            }
            if (_body == null) _body = new byte[size];
            Buffer.BlockCopy(data, ReportWire.Header, _body, i * payload, data.Length - ReportWire.Header);
            _received |= 1UL << i;
            return ++_count == parts;
        }

        private void Fail(string reason)
        {
            Clear();
            if (!_closed && _admin()) _chat(CommandWire.Error(reason));
        }

        public void Cancel() => Clear();

        private void Clear()
        {
            _body = null;
            _received = 0;
            _count = 0;
            _pending = null;
        }

        public void Unload()
        {
            _closed = true;
            Clear();
            _key = Guid.Empty;
        }
    }
}
