using System;
using System.Collections.Generic;
using Scrapyard.Engine.Reports;

namespace Scrapyard.Engine.Authoring
{
    // Network handlers authenticate and enqueue. Only the simulation update
    // may start a pick, after the scheduler has reserved its snapshot.
    public sealed class GroundServer
    {
        private sealed class Work
        {
            internal SelectionOwner Owner;
            internal GroundTicket Ticket;
        }

        private readonly GroundService _service;
        private readonly MeasureServer _measure;
        private readonly SelectionAccess _access;
        private readonly Func<ulong, ReportPeer> _peer;
        private readonly Func<ulong, bool> _admin, _first;
        private readonly Func<ulong, byte[], bool> _send;
        private readonly Action<Exception> _fault;
        private readonly List<Work> _inbox = new List<Work>();
        private readonly Dictionary<ulong, Work> _pending = new Dictionary<ulong, Work>();
        private readonly Dictionary<ulong, SelectionOwner> _bound = new Dictionary<ulong, SelectionOwner>();
        private long _lastHost;
        private bool _closed, _updating;
        public Action<byte[]> Direct;

        public GroundServer(GroundService service, MeasureServer measure, SelectionAccess access,
            Func<ulong, ReportPeer> peer, Func<ulong, bool> admin, Func<ulong, bool> first,
            Func<ulong, byte[], bool> send, Action<Exception> fault)
        {
            _service = service;
            _measure = measure;
            _access = access;
            _peer = peer;
            _admin = admin;
            _first = first;
            _send = send;
            _fault = fault;
            if (service == null) return;
            service.Completed = Complete;
            service.Invalidated = Lost;
            service.Revoked = Revoked;
        }

        public bool Local(GroundTicket ticket)
        {
            if (_closed || ticket == null || ticket.Connection != Guid.Empty || !ticket.Valid() ||
                ticket.Request.Number <= _lastHost) return false;
            var owner = _access.Local();
            if (owner == null) return false;
            _lastHost = ticket.Request.Number;
            Admit(owner, ticket);
            return true;
        }

        public void Receive(ulong sender, bool fromServer, ulong host, byte[] bytes)
        {
            if (_closed || fromServer || sender == 0 || sender == host) return;
            var peer = _peer(sender);
            if (peer == null) return;
            var ticket = GroundWire.Read(bytes, peer.Key);
            if (ticket == null || ticket.Request.Number <= peer.GroundArrival) return;
            peer.GroundArrival = ticket.Request.Number;
            if (!_admin(sender))
            {
                Revoke(sender);
                _measure.Revoke(sender);
                if (_first(sender) && _peer(sender) == peer)
                    _send(sender, GroundWire.Reply(ticket, new GroundReply(ticket.Request.Number, GroundStatus.Denied)));
                return;
            }
            var owner = _access.Guest(sender, peer.Key);
            if (owner != null && owner.Session == peer) Admit(owner, ticket);
        }

        private void Admit(SelectionOwner owner, GroundTicket ticket)
        {
            var work = new Work { Owner = owner, Ticket = ticket };
            var q = ticket.Request;
            Work old;
            if (_pending.TryGetValue(owner.Id, out old) && !owner.Same(old.Owner)) Revoke(owner.Id);
            if (_service == null)
            {
                Send(work, new GroundReply(q.Number, GroundStatus.Failed, "Ground tracking unavailable."));
                return;
            }
            if (q.Action == GroundAction.Clear || q.Action == GroundAction.Cancel)
            {
                // Fence a cancelled ticket even if it has not reached Submit yet.
                if (_pending.TryGetValue(owner.Id, out old) &&
                    (q.Action == GroundAction.Clear || old.Ticket.Request.Number == q.CancelNumber))
                {
                    _inbox.Remove(old);
                    _pending.Remove(owner.Id);
                }
                _service.Submit(owner, q);
                return;
            }
            if (_pending.Count >= GroundService.Capacity || _pending.ContainsKey(owner.Id) ||
                q.Action == GroundAction.Inspect && !_measure.AuthoringPick(owner))
            {
                Send(work, new GroundReply(q.Number, GroundStatus.Busy));
                return;
            }
            _pending.Add(owner.Id, work);
            _inbox.Add(work);
        }

        public void Update()
        {
            if (_closed || _updating || _service == null) return;
            _updating = true;
            try
            {
                _service.Update();
                // Detach this batch. Direct callbacks can clear, revoke or
                // submit another ticket without extending this tick's drain.
                if (_inbox.Count == 0) return;
                var batch = _inbox.ToArray();
                _inbox.Clear();
                foreach (var work in batch)
                {
                    var id = work.Owner.Id;
                    Work current;
                    if (!_pending.TryGetValue(id, out current) || work != current) continue;
                    try
                    {
                        if (!_access.Current(work.Owner)) { Revoke(id); continue; }
                        var answer = _service.Submit(work.Owner, work.Ticket.Request);
                        if (answer.Status != GroundStatus.Queued) Complete(id, answer);
                    }
                    catch (Exception ex)
                    {
                        Complete(id, new GroundReply(work.Ticket.Request.Number, GroundStatus.Failed));
                        _fault(ex);
                    }
                }
            }
            finally { _updating = false; }
        }

        private void Complete(ulong id, GroundReply answer)
        {
            Work work;
            if (_closed || !_pending.TryGetValue(id, out work) || work.Ticket.Request.Number != answer.Number) return;
            _pending.Remove(id);
            if (!_access.Current(work.Owner))
            {
                Deny(work);
                return;
            }
            if (answer.Status == GroundStatus.Ready) _bound[id] = work.Owner;
            Send(work, answer);
        }

        private void Send(Work work, GroundReply answer)
        {
            var peer = work.Owner.Session as ReportPeer;
            if (answer.Status == GroundStatus.Busy && peer != null && !_measure.AllowBusy(peer)) return;
            bool refused;
            var bytes = GroundWire.Reply(work.Ticket, answer, out refused);
            if (refused) _service.Discard(work.Owner, answer);
            if (bytes == null)
                bytes = GroundWire.Reply(work.Ticket, new GroundReply(answer.Number, GroundStatus.Failed));
            Deliver(work.Owner, bytes, false);
        }

        private void Deliver(SelectionOwner owner, byte[] bytes, bool accessLost)
        {
            if (_closed || bytes == null || !accessLost && !_access.Current(owner)) return;
            var peer = owner.Session as ReportPeer;
            if (peer == null) Direct?.Invoke(bytes);
            else if (_peer(owner.Id) == peer)
            {
                // A failed send cannot leave an invisible selection or pending
                // work on the server. Revoke without recursively sending loss.
                bool sent = false;
                try { sent = _send(owner.Id, bytes); }
                finally
                {
                    if (!sent && _peer(owner.Id) == peer)
                    {
                        _bound.Remove(owner.Id);
                        Work work;
                        if (_pending.TryGetValue(owner.Id, out work))
                        {
                            _pending.Remove(owner.Id);
                            _inbox.Remove(work);
                        }
                        _service?.Revoke(owner.Id);
                    }
                }
            }
        }

        private void Lost(ulong id, long trial, long revision, SelectionLoss cause)
        {
            SelectionOwner owner;
            if (!_bound.TryGetValue(id, out owner)) return;
            if (cause != SelectionLoss.Moved) _bound.Remove(id);
            if (cause == SelectionLoss.Replaced || cause == SelectionLoss.Cleared || cause == SelectionLoss.Unloaded) return;
            var peer = owner.Session as ReportPeer;
            Deliver(owner, GroundWire.Lost(peer?.Key ?? Guid.Empty, trial, revision, cause), cause == SelectionLoss.Access);
        }

        private void Deny(Work work)
        {
            Deliver(work.Owner, GroundWire.Reply(work.Ticket,
                new GroundReply(work.Ticket.Request.Number, GroundStatus.Denied)), true);
        }

        private void Revoked(ulong id, long number)
        {
            Work work;
            if (!_pending.TryGetValue(id, out work) || work.Ticket.Request.Number != number) return;
            _pending.Remove(id);
            _inbox.Remove(work);
            Deny(work);
        }

        public void Revoke(ulong id)
        {
            Work work;
            _pending.TryGetValue(id, out work);
            try { _service?.Revoke(id); }
            finally { if (work != null) Revoked(id, work.Ticket.Request.Number); }
        }

        public void Unload()
        {
            _closed = true;
            Direct = null;
            _inbox.Clear();
            _pending.Clear();
            _bound.Clear();
            _service?.Unload();
        }
    }
}
