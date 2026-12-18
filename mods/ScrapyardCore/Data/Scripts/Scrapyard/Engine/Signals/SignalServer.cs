using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Reports;
using VRageMath;

namespace Scrapyard.Engine.Signals
{
    /// <summary>One session's registrations and last successful deliveries. Called on the update thread.</summary>
    public sealed class SignalServer
    {
        private const int RefreshTicks = 1800;
        internal const int RenewTicks = 1800;
        internal const int ExpireTicks = 3 * RenewTicks;
        private const int MaxSenders = 256;
        private const int WarningTicks = 3600;
        private static readonly int[] RetryDelays = { 120, 240, 480, 960 };

        // A delayed Register alone cannot displace a confirmed connection.
        private sealed class Slot
        {
            public long LastRequest = -1;
            public Peer Current, Candidate;
        }

        private sealed class Peer
        {
            public ulong Id;
            public Guid Key;
            public long Revision, Contact, Next;
            public bool Confirmed, AwaitingNotice;
            public ReportPeer Reports;
            public int Attempt;
            public Delivery Batch;
        }

        private sealed class Delivery
        {
            public bool Early;
            public bool Live;
            public bool Retry;
            public long Sequence;
            public long RefreshAt;
            public bool Unavailable;
            public SignalDisplay Display;
            public readonly List<SignalMarker> Last = new List<SignalMarker>();
        }

        private readonly SignalSettings _settings;
        private readonly ContentRegistry _content;
        private readonly Func<ulong, byte[], bool> _send;
        private readonly Action<string> _log;
        private readonly Dictionary<ulong, Slot> _slots = new Dictionary<ulong, Slot>();
        private readonly List<Peer> _due = new List<Peer>();
        private readonly List<ulong> _expired = new List<ulong>();
        private long _clock, _revision, _capacityWarning;
        private long _nextCheck = long.MaxValue;
        private bool _versionWarning;
        private readonly Dictionary<ulong, Vector3D?> _positions = new Dictionary<ulong, Vector3D?>();
        private readonly List<Peer> _recipients = new List<Peer>();
        private readonly List<SignalMarker> _eligible = new List<SignalMarker>();
        private readonly List<SignalMarker> _near = new List<SignalMarker>();
        private long _tick, _overflowWarning, _invalidWarning;
        private bool _unloaded;
        private Action<ulong> _noticeReady;

        public SignalServer(SignalSettings settings, ContentRegistry content, Func<ulong, byte[], bool> send, Action<string> log)
        {
            _settings = settings;
            _content = content;
            _send = send;
            _log = log;
        }

        public void ConnectReports(ReportServer server)
        {
            server.DeferNotice = DeferNotice;
            _noticeReady = server.Ready;
        }

        // Only a matching signal Confirm can promote this candidate. Replacing
        // or expiring it discards the bit with it, without a second peer table.
        private bool DeferNotice(ulong sender, byte[] bytes)
        {
            Slot slot;
            if (!_slots.TryGetValue(sender, out slot) || slot.Candidate == null ||
                !ReportWire.ControlMatches(bytes, ReportPacket.Ready, slot.Candidate.Key)) return false;
            slot.Candidate.AwaitingNotice = true;
            return true;
        }

        public ReportPeer ReportsFor(ulong sender)
        {
            Slot slot;
            return _slots.TryGetValue(sender, out slot) ? slot.Current?.Reports : null;
        }

        public long SentSets { get; private set; }
        public long FailedSets { get; private set; }
        public long Overflows { get; private set; }

        public int Registrations { get; private set; }
        public int Senders => _slots.Count;
        public bool Enabled => _settings.Enabled;
        public long Rejected { get; private set; }
        public long InvalidBatches { get; private set; }
        public long Selections { get; private set; }
        public long Confirmations { get; private set; }

        private void Schedule(Peer peer, long due)
        {
            peer.Next = due;
            _nextCheck = Math.Min(_nextCheck, Math.Min(due, peer.Contact + ExpireTicks));
        }

        private void SendState(Peer peer)
        {
            if (!peer.Confirmed)
            {
                int delay = peer.Attempt < RetryDelays.Length ? RetryDelays[peer.Attempt++] : RenewTicks;
                Schedule(peer, _clock + delay);
            }
            else
                Schedule(peer, long.MaxValue); // Only expiry remains unless the client responds.
            Send(peer.Id, SignalWire.State(peer.Key, peer.Revision, Enabled));
        }

        private void Contact(Peer peer)
        {
            peer.Contact = _clock;
            if (peer.Confirmed) Schedule(peer, _clock + 2 * RenewTicks);
        }

        // Separate from the discovery cadence. At rest the only work is a clock comparison.
        public void Update()
        {
            if (_unloaded || ++_clock < _nextCheck) return;
            _nextCheck = long.MaxValue;
            foreach (var item in _slots)
            {
                var slot = item.Value;
                if (slot.Current != null && !Keep(slot.Current))
                {
                    slot.Current = null;
                    Registrations--;
                }
                if (slot.Candidate != null && !Keep(slot.Candidate))
                    slot.Candidate = null;
                if (slot.Current == null && slot.Candidate == null) _expired.Add(item.Key);
            }
            foreach (ulong id in _expired) _slots.Remove(id);
            _expired.Clear();
            foreach (var peer in _due)
                if (peer.Next <= _clock && Known(peer)) SendState(peer);
            _due.Clear();
        }

        private bool Keep(Peer peer)
        {
            if (_clock - peer.Contact >= ExpireTicks) return false;
            if (peer.Next <= _clock) _due.Add(peer);
            else Schedule(peer, peer.Next);
            return true;
        }

        private bool Known(Peer peer)
        {
            Slot slot;
            return _slots.TryGetValue(peer.Id, out slot) && (peer == slot.Current || peer == slot.Candidate);
        }

        /// <summary>Pass the local human's id on a host. Returns a revision only on its first confirmation by this peer.</summary>
        public long? Receive(ushort channel, byte[] bytes, ulong sender, bool fromServer, ulong? host = null)
        {
            if (_unloaded) return null;
            if (channel != SignalWire.Channel || sender == 0 || (fromServer && host != sender))
            {
                Rejected++;
                return null;
            }
            Guid key;
            long revision;
            if (SignalWire.ReadRegistration(bytes, out key))
                Register(sender, key);
            else if (SignalWire.ReadConfirmation(bytes, out key, out revision))
                return Confirm(sender, key, revision);
            else
            {
                Rejected++;
                if (!_versionWarning && SignalWire.WrongVersion(bytes))
                {
                    _versionWarning = true;
                    _log("Scrapyard: warning: incompatible signal protocol from client");
                }
            }
            return null;
        }

        private void Register(ulong id, Guid key)
        {
            Slot slot;
            if (!_slots.TryGetValue(id, out slot))
            {
                if (_slots.Count >= MaxSenders)
                {
                    Rejected++;
                    if (_clock >= _capacityWarning)
                    {
                        _capacityWarning = _clock + WarningTicks;
                        _log("Scrapyard: warning: signal registration capacity reached");
                    }
                    return;
                }
                slot = new Slot();
                _slots.Add(id, slot);
            }
            if (slot.LastRequest == _clock) { Rejected++; return; }
            slot.LastRequest = _clock;
            var peer = slot.Current?.Key == key ? slot.Current : slot.Candidate;
            if (peer == null || peer.Key != key)
            {
                peer = new Peer { Id = id, Key = key, Revision = ++_revision, Contact = _clock };
                slot.Candidate = peer;
                SendState(peer);
                return;
            }

            // A duplicate must not postpone the first retry or reset the set sequence.
            Contact(peer);
            Send(id, SignalWire.State(key, peer.Revision, Enabled));
        }

        private long? Confirm(ulong id, Guid key, long revision)
        {
            Slot slot;
            if (!_slots.TryGetValue(id, out slot)) { Rejected++; return null; }
            var peer = slot.Current?.Key == key ? slot.Current : slot.Candidate;
            if (peer == null || peer.Key != key || peer.Revision != revision) { Rejected++; return null; }
            if (peer == slot.Candidate)
            {
                if (slot.Current == null) Registrations++;
                slot.Current = peer;
                slot.Candidate = null;
            }
            bool first = !peer.Confirmed;
            peer.Confirmed = true;
            if (peer.Reports == null) peer.Reports = new ReportPeer(key);
            Confirmations++;
            Contact(peer);
            if (peer.AwaitingNotice)
            {
                peer.AwaitingNotice = false;
                _noticeReady?.Invoke(id);
            }
            return first ? (long?)revision : null;
        }

        // Invalidate every recipient before the first synchronous callback, including on a host.
        public void SetEnabled(bool enabled)
        {
            if (_unloaded || Enabled == enabled) return;
            _settings.Enabled = enabled;
            long revision = ++_revision;
            var peers = new List<Peer>();
            foreach (var slot in _slots.Values)
            {
                if (slot.Current != null) peers.Add(slot.Current);
                if (slot.Candidate != null) peers.Add(slot.Candidate);
            }
            foreach (var peer in peers)
            {
                peer.Batch = null;
                peer.Revision = revision;
                peer.Confirmed = false;
                peer.Attempt = 0;
            }
            foreach (var peer in peers)
                if (peer.Revision == revision && Known(peer)) SendState(peer);
        }

        internal void Sample(SignalScan scan, List<SignalPlayer> roster, long tick)
        {
            if (!Enabled || _unloaded) return;
            _tick = tick;
            long revision = _revision;
            try
            {
                bool select = false;
                foreach (SignalPlayer player in roster)
                {
                    Slot slot;
                    if (!_slots.TryGetValue(player.SteamId, out slot) || slot.Current == null)
                        continue;
                    Vector3D? position;
                    if (!_positions.TryGetValue(player.SteamId, out position) || !position.HasValue)
                        _positions[player.SteamId] = player.Position;
                    if (player.Position.HasValue)
                        select = true;
                }
                if (select)
                {
                    Selections++;
                    scan.Select(_content, _eligible);
                }

                // Sending can synchronously reach a client. Never enumerate the dictionary across a send.
                foreach (var slot in _slots.Values)
                    if (slot.Current != null) _recipients.Add(slot.Current);
                foreach (Peer peer in _recipients)
                {
                    if (!Current(peer) || peer.Revision > revision)
                        continue;
                    Vector3D? position;
                    if (!_positions.TryGetValue(peer.Id, out position))
                    {
                        if (peer.Batch != null) peer.Batch.Retry = true;
                        continue;
                    }
                    if (peer.Batch == null)
                    {
                        if (!position.HasValue) continue;
                        peer.Batch = new Delivery();
                    }
                    Deliver(peer, peer.Batch, position);
                }
            }
            finally
            {
                _positions.Clear();
                _recipients.Clear();
                _eligible.Clear();
                _near.Clear();
            }
        }

        private bool Current(Peer peer)
        {
            Slot slot;
            return Enabled && _slots.TryGetValue(peer.Id, out slot) && peer == slot.Current;
        }

        private void Deliver(Peer peer, Delivery batch, Vector3D? position)
        {
            bool transition = position.HasValue != batch.Live;
            batch.Live = position.HasValue;
            if (!batch.Live && !transition && !batch.Retry)
                return;

            var display = new SignalDisplay(_settings);
            _near.Clear();
            if (batch.Live)
            {
                double limit = display.DeliveryLimitSquared;
                foreach (SignalMarker marker in _eligible)
                {
                    double distance = Vector3D.DistanceSquared(marker.Centre, position.Value);
                    if (distance <= limit && !double.IsInfinity(distance))
                    {
                        _near.Add(marker);
                        if (_near.Count > SignalWire.MaxMarkers)
                            break; // Enough to guarantee overflow even with one-byte labels.
                    }
                }
            }

            bool force = transition || batch.Retry || (batch.Early && peer.Confirmed) || _tick >= batch.RefreshAt;
            if (!force && !batch.Unavailable && display.Same(batch.Display) && SameMarkers(batch.Last, _near))
                return;

            byte[][] packets = SignalWire.Pack(peer.Key, peer.Revision, batch.Sequence + 1, display, _near);
            if (packets == null)
            {
                batch.Retry = true;
                InvalidBatches++;
                Warn(ref _invalidWarning, "cannot encode signal set because local settings or marker data are invalid");
                return;
            }

            bool unavailable = SignalWire.IsUnavailable(packets);
            if (unavailable)
            {
                if (!force && batch.Unavailable)
                    return;
                Overflows++;
                Warn(ref _overflowWarning, "signal set exceeds 64 messages, hiding markers until it fits");
            }

            // Consume a sequence even on partial failure. The next sample retries from current world data.
            batch.Early = !peer.Confirmed;
            batch.Sequence++;
            batch.Retry = true;
            foreach (byte[] packet in packets)
            {
                if (!Current(peer) || peer.Batch != batch) return;
                if (!Send(peer.Id, packet)) { FailedSets++; return; }
            }

            if (!Current(peer) || peer.Batch != batch) return;
            if (!unavailable) SentSets++;
            batch.Retry = false;
            batch.RefreshAt = _tick + RefreshTicks;
            batch.Display = display;
            batch.Unavailable = unavailable;
            batch.Last.Clear();
            if (!unavailable)
                batch.Last.AddRange(_near);
        }

        private static bool SameMarkers(List<SignalMarker> last, List<SignalMarker> current)
        {
            if (last.Count != current.Count)
                return false;
            for (int i = 0; i < last.Count; i++)
            {
                SignalMarker a = last[i], b = current[i];
                if (a.Id != b.Id || a.Centre != b.Centre || a.Colour != b.Colour || a.Label != b.Label)
                    return false;
            }
            return true;
        }

        private bool Send(ulong id, byte[] bytes)
        {
            try
            {
                return _send(id, bytes);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void Warn(ref long next, string reason)
        {
            if (_tick < next)
                return;
            next = _tick + WarningTicks;
            _log("Scrapyard: warning: " + reason);
        }

        public void Unload()
        {
            _unloaded = true;
            _slots.Clear();
            Registrations = 0;
        }
    }
}
