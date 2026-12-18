using System;
using System.Collections.Generic;

namespace Scrapyard.Engine.Signals
{
    /// <summary>One connection. Tick only once the adapter can send, independently of camera and character.</summary>
    public sealed class SignalClient
    {
        private static readonly int[] Attempts = { 0, 120, 360, 840, 1800 };
        private const int AssemblyExpireTicks = 600;
        private readonly Func<byte[], bool> _request;
        private readonly Action<string> _log;
        private Guid _key = Guid.NewGuid();
        private int _attempt;
        private long _tick, _highest, _next, _lastState;
        private bool _versionWarning;
        private Assembly _pending;

        public SignalClient(Func<byte[], bool> request, Action<string> log)
        {
            _request = request;
            _log = log;
        }

        public Guid Connection => Enabled.HasValue ? _key : Guid.Empty;
        public long Revision { get; private set; }
        public bool? Enabled { get; private set; }
        public bool Unavailable { get; private set; }
        public long Rejected { get; private set; }
        public long Applied { get; private set; }
        public SignalDisplay Display { get; private set; }

        /// <summary>Read only. Null until a complete set arrives, on overflow and after unload.</summary>
        public SignalMarker[] Markers { get; private set; }

        public void Update()
        {
            if (_key == Guid.Empty)
                return;
            _tick++;
            if (_pending != null && _tick >= _pending.Expires)
                _pending = null; // Keep _highest, even on expiry.
            if (Enabled.HasValue && _tick - _lastState >= SignalServer.ExpireTicks)
            {
                Clear();
                _key = Guid.NewGuid();
                _attempt = 0;
                _next = _tick;
            }
            if (_tick < _next) return;
            int delay = SignalServer.RenewTicks;
            if (!Enabled.HasValue && _attempt < Attempts.Length - 1)
            {
                delay = Attempts[_attempt + 1] - Attempts[_attempt];
                _attempt++;
            }
            _next = _tick + delay;
            Send(SignalWire.Register(_key));
        }

        // All deadlines and state must be committed before synchronous host dispatch.
        private void Send(byte[] packet)
        {
            try { _request(packet); }
            catch (Exception) { } // The other end retries an unconfirmed State.
        }

        public void Receive(ushort channel, byte[] bytes, bool fromServer)
        {
            if (_key == Guid.Empty)
                return;
            if (!_versionWarning && channel == SignalWire.Channel && fromServer && SignalWire.WrongVersion(bytes))
            {
                _versionWarning = true;
                _log("Scrapyard: warning: incompatible signal protocol from server");
            }
            SignalReply reply = channel == SignalWire.Channel && fromServer ? SignalWire.ReadReply(bytes, _key) : null;
            if (reply == null || !Accept(reply, bytes))
                Rejected++;
        }

        private bool Accept(SignalReply reply, byte[] bytes)
        {
            if (reply.Kind == SignalKind.State)
            {
                if (reply.Revision < Revision || (reply.Revision == Revision && Enabled != reply.Enabled))
                    return false;
                if (reply.Revision != Revision)
                {
                    if (!Enabled.HasValue) _next = _tick + SignalServer.RenewTicks;
                    Clear();
                    Revision = reply.Revision;
                    Enabled = reply.Enabled;
                }
                _lastState = _tick;
                Send(SignalWire.Confirm(_key, Revision));
                return true;
            }

            if (Enabled != true || reply.Revision != Revision || reply.Sequence < _highest)
                return false;
            if (reply.Sequence > _highest)
            {
                _highest = reply.Sequence;
                _pending = null;
                if (reply.Kind == SignalKind.Unavailable)
                {
                    bool first = !Unavailable;
                    Unavailable = true;
                    Markers = null;
                    if (first)
                        _log("Scrapyard: warning: signals hidden because the set exceeds 64 messages");
                    return true;
                }
                _pending = new Assembly(reply, _tick + AssemblyExpireTicks);
            }

            if (_pending == null || reply.Kind != SignalKind.Part)
                return false;
            if (!_pending.Add(reply, bytes))
            {
                _pending = null;
                return false;
            }
            if (_pending.Complete)
            {
                Markers = _pending.Join();
                Display = _pending.Parts[0].Display;
                Applied = _highest;
                _pending = null;
                Unavailable = false;
            }
            return true;
        }

        public void Unload()
        {
            _key = Guid.Empty;
            Clear();
        }

        private void Clear()
        {
            Revision = Applied = _highest = 0;
            Display = default(SignalDisplay);
            _pending = null;
            Markers = null;
            Enabled = null;
            Unavailable = false;
        }

        // Retain copies for exact duplicate checks. No receive buffer belongs to us.
        private sealed class Assembly
        {
            public readonly long Expires;
            public readonly SignalReply[] Parts;
            private readonly byte[][] _bytes;
            private readonly HashSet<long> _ids = new HashSet<long>();
            private readonly int _total;
            private int _received;

            public Assembly(SignalReply first, long expires)
            {
                Expires = expires;
                Parts = new SignalReply[first.Parts];
                _bytes = new byte[first.Parts][];
                _total = first.Total;
            }

            public bool Complete
            {
                get { return _received == Parts.Length; }
            }

            public bool Add(SignalReply part, byte[] bytes)
            {
                if (part.Total != _total || part.Parts != Parts.Length)
                    return false;
                byte[] previous = _bytes[part.Index];
                if (previous != null)
                {
                    if (previous.Length != bytes.Length)
                        return false;
                    for (int i = 0; i < bytes.Length; i++)
                        if (previous[i] != bytes[i])
                            return false;
                    return true;
                }

                foreach (SignalMarker marker in part.Markers)
                    if (!_ids.Add(marker.Id))
                        return false;

                int remaining = Parts.Length - ++_received;
                int capacity = remaining * SignalWire.MaxRecords;
                if (part.Index != 0 && Parts[0] == null) capacity -= SignalWire.MaxRecords - SignalWire.FirstRecords;
                if (_ids.Count + remaining > _total || _ids.Count + capacity < _total)
                    return false;
                Parts[part.Index] = part;
                _bytes[part.Index] = (byte[])bytes.Clone();
                return true;
            }

            public SignalMarker[] Join()
            {
                var result = new SignalMarker[_total];
                int at = 0;
                foreach (SignalReply part in Parts)
                {
                    part.Markers.CopyTo(result, at);
                    at += part.Markers.Length;
                }
                return result;
            }
        }
    }
}
