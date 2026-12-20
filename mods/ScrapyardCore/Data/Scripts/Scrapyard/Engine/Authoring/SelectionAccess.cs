using System;
using Scrapyard.Engine.Reports;

namespace Scrapyard.Engine.Authoring
{
    // Only the adapter chooses Local. A network request must always pass through Guest.
    public sealed class SelectionAccess
    {
        private readonly object _session = new object();
        private readonly Func<ulong, bool> _admin;
        private readonly Func<ulong, ReportPeer> _peer;
        private readonly Func<ulong, object> _player;
        private readonly Func<ulong> _host;
        private readonly Func<bool> _online;

        public SelectionAccess(Func<ulong> host, Func<bool> online, Func<ulong, object> player,
            Func<ulong, bool> admin, Func<ulong, ReportPeer> peer)
        {
            _host = host;
            _online = online;
            _player = player;
            _admin = admin;
            _peer = peer;
        }

        public SelectionOwner Local()
        {
            return Owner(_host(), _session);
        }

        public SelectionOwner Guest(ulong sender, Guid key)
        {
            var peer = GuestConnection(sender, key);
            return peer == null ? null : Owner(sender, peer);
        }

        private SelectionOwner Owner(ulong id, object token)
        {
            if (id == 0 || !_admin(id)) return null;
            var player = _player(id);
            return player == null ? null : new SelectionOwner(id, player, token);
        }

        // Between full identity checks a retained guest needs only the live
        // peer and privilege. Submissions and publication still resolve the player.
        public bool Connected(SelectionOwner owner)
        {
            var peer = owner.Session as ReportPeer;
            return peer == null ? Current(owner) :
                _online() && owner.Id != _host() && _peer(owner.Id) == peer && _admin(owner.Id);
        }

        // A ticket-only invalidation may still go to the original connection after demotion.
        internal bool SameConnection(SelectionOwner owner)
        {
            if (owner.Session == _session) return owner.Id == _host();
            return _online() && owner.Id != _host() && owner.Session == _peer(owner.Id);
        }

        internal ReportPeer GuestConnection(ulong sender, Guid key)
        {
            if (sender == 0 || key == Guid.Empty || !_online() || sender == _host()) return null;
            var peer = _peer(sender);
            return peer != null && peer.Key == key ? peer : null;
        }

        public bool Current(SelectionOwner owner)
        {
            if (owner == null) return false;
            if (owner.Session == _session) return owner.Same(Local());
            var peer = owner.Session as ReportPeer;
            return peer != null && owner.Same(Guest(owner.Id, peer.Key));
        }
    }
}
