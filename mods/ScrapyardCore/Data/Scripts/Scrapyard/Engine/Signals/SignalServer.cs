using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content;
using VRageMath;

namespace Scrapyard.Engine.Signals
{
    /// <summary>One session's registrations and last successful deliveries. Called on the update thread.</summary>
    public sealed class SignalServer
    {
        private const int RefreshTicks = 1800;
        private const int MaxPending = 256;
        private const int WarningTicks = 3600;

        private sealed class Peer
        {
            public ulong Id;
            public Guid Key;
            public bool Listed;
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
        private readonly Dictionary<ulong, Peer> _peers = new Dictionary<ulong, Peer>();
        private readonly List<Peer> _pending = new List<Peer>();
        private readonly Dictionary<ulong, Vector3D?> _positions = new Dictionary<ulong, Vector3D?>();
        private readonly List<Peer> _recipients = new List<Peer>();
        private readonly List<SignalMarker> _eligible = new List<SignalMarker>();
        private readonly List<SignalMarker> _near = new List<SignalMarker>();
        private long _tick, _capacityWarning, _overflowWarning, _invalidWarning;
        private bool _unloaded;

        public SignalServer(SignalSettings settings, ContentRegistry content, Func<ulong, byte[], bool> send, Action<string> log)
        {
            _settings = settings;
            _content = content;
            _send = send;
            _log = log;
        }

        public int Registrations
        {
            get { return _peers.Count; }
        }

        internal bool Enabled => _settings.Enabled;
        public long Rejected { get; private set; }
        public long InvalidBatches { get; private set; }
        public long Selections { get; private set; }

        /// <summary>Pass the local human's id on a host. A dedicated server has none.</summary>
        public void Receive(ushort channel, byte[] bytes, ulong sender, bool fromServer, ulong? host = null)
        {
            if (_unloaded)
                return;
            Guid key;
            if (channel != SignalWire.Channel || sender == 0 || (fromServer && host != sender) ||
                !SignalWire.ReadRegistration(bytes, out key))
            {
                Rejected++;
                return;
            }

            if (Enabled)
            {
                Peer old;
                if (!_peers.TryGetValue(sender, out old) || old.Key != key)
                {
                    if (old != null)
                        _pending.Remove(old);
                    if (_pending.Count == MaxPending)
                    {
                        _peers.Remove(_pending[0].Id);
                        _pending.RemoveAt(0);
                        Warn(ref _capacityWarning, "oldest pending signal registration evicted");
                    }

                    // Even a quick reconnect must be seen in a new roster before absence means departure.
                    var peer = new Peer { Id = sender, Key = key };
                    _peers[sender] = peer;
                    _pending.Add(peer);
                }
            }
            Send(sender, SignalWire.Acknowledge(key, Enabled));
        }

        internal void Sample(SignalScan scan, List<SignalPlayer> roster, long tick)
        {
            _tick = tick;
            try
            {
                bool select = false;
                foreach (SignalPlayer player in roster)
                {
                    if (!_peers.ContainsKey(player.SteamId))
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
                _recipients.AddRange(_peers.Values);
                foreach (Peer peer in _recipients)
                {
                    if (!Current(peer))
                        continue;
                    Vector3D? position;
                    if (!_positions.TryGetValue(peer.Id, out position))
                    {
                        if (peer.Listed)
                            _peers.Remove(peer.Id);
                        continue;
                    }
                    if (!peer.Listed)
                    {
                        _pending.Remove(peer);
                        peer.Listed = true;
                    }
                    Deliver(peer, position);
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
            Peer current;
            return _peers.TryGetValue(peer.Id, out current) && peer == current;
        }

        private void Deliver(Peer peer, Vector3D? position)
        {
            bool transition = position.HasValue != peer.Live;
            peer.Live = position.HasValue;
            if (!peer.Live && !transition && !peer.Retry)
                return;

            var display = new SignalDisplay(_settings);
            _near.Clear();
            if (peer.Live)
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

            bool force = transition || peer.Retry || _tick >= peer.RefreshAt;
            if (!force && !peer.Unavailable && display.Same(peer.Display) && SameMarkers(peer.Last, _near))
                return;

            byte[][] packets = SignalWire.Pack(peer.Key, peer.Sequence + 1, display, _near);
            if (packets == null)
            {
                peer.Retry = true;
                InvalidBatches++;
                Warn(ref _invalidWarning, "cannot encode signal set because local settings or marker data are invalid");
                return;
            }

            bool unavailable = SignalWire.IsUnavailable(packets);
            if (unavailable)
            {
                if (!force && peer.Unavailable)
                    return;
                Warn(ref _overflowWarning, "signal set exceeds 64 messages, hiding markers until it fits");
            }

            // Consume a sequence even on partial failure. The next sample retries from current world data.
            peer.Sequence++;
            peer.Retry = true;
            foreach (byte[] packet in packets)
                if (!Current(peer) || !Send(peer.Id, packet))
                    return;

            peer.Retry = false;
            peer.RefreshAt = _tick + RefreshTicks;
            peer.Display = display;
            peer.Unavailable = unavailable;
            peer.Last.Clear();
            if (!unavailable)
                peer.Last.AddRange(_near);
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
            _peers.Clear();
            _pending.Clear();
        }
    }
}
