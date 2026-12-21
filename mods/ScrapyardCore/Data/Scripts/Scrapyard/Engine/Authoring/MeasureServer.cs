using System;
using System.Collections.Generic;
using Scrapyard.Engine.Reports;

namespace Scrapyard.Engine.Authoring
{
    // One world service for direct host calls and authenticated guest work.
    public sealed class MeasureServer
    {
        // A guest pick that comes sooner than this after the previous one is Busy. The
        // tool spaces its picks wider (ToolControls.PickSpacing), so that a packet that
        // travels a little faster than the one before it is still accepted.
        public const int PickWindow = 15;

        private sealed class Work
        {
            public SelectionOwner Owner;
            public MeasureRequest Request;
        }

        private sealed class Receipt
        {
            public SelectionOwner Owner;
            public Guid From;
            public SelectionLoss Cause;
            public long Generation;
        }

        private readonly SelectionService _selection;
        private readonly Func<ulong, ReportPeer> _peer;
        private readonly Func<ulong, bool> _admin, _refuse;
        private readonly Func<ulong, Guid, SelectionOwner> _guest;
        private readonly Func<ulong, byte[], bool> _send;
        private readonly Action<Exception> _fault;
        private readonly List<Work> _queue = new List<Work>();
        private readonly Dictionary<ulong, Receipt> _receipts = new Dictionary<ulong, Receipt>();
        private readonly List<ulong> _revoked = new List<ulong>();
        private long _tick, _localNumber, _nextGround, _nextMeasure;
        private ulong _executing;
        private Receipt _deferred;
        private bool _closed;
        public Action<Guid, long, SelectionLoss> LocalLoss;
        public Action<MeasureAction, MeasureRole> TraceHit;
        public int Waiting => _queue.Count;

        public MeasureServer(SelectionService selection, Func<ulong, ReportPeer> peer, Func<ulong, bool> admin,
            Func<ulong, bool> refuse, Func<ulong, Guid, SelectionOwner> guest, Func<ulong, byte[], bool> send,
            Action<Exception> fault)
        {
            _selection = selection;
            _peer = peer;
            _admin = admin;
            _refuse = refuse;
            _guest = guest;
            _send = send;
            _fault = fault;
            if (selection != null) selection.Invalidated += Lost;
        }

        private void Lost(ulong id, long generation, SelectionLoss cause)
        {
            // Sweep can observe a demotion between two queued guests. A replacement
            // from that owner must not survive it, even if they are promoted next tick.
            if (cause == SelectionLoss.Access)
                _queue.RemoveAll(item => item.Owner.Id == id && !item.Owner.Same(_guest(id, item.Request.Connection)));
            Receipt receipt;
            if (!_receipts.TryGetValue(id, out receipt) || receipt.Generation != generation) return;
            _receipts.Remove(id);
            if (_closed || cause == SelectionLoss.Unloaded || cause == SelectionLoss.Replaced ||
                cause == SelectionLoss.Cleared) return;
            receipt.Cause = cause;
            // A cancelled or timed-out child may never consume the correlated reply.
            if (_executing == id) _deferred = receipt;
            else NotifyLoss(receipt);
        }

        public void FlushLoss()
        {
            if (_deferred == null || _executing != 0 || _closed) return;
            var receipt = _deferred;
            _deferred = null;
            NotifyLoss(receipt);
        }

        private void NotifyLoss(Receipt receipt)
        {
            var id = receipt.Owner.Id;
            var generation = receipt.Generation;
            var cause = receipt.Cause;
            try
            {
                var peer = receipt.Owner.Session as ReportPeer;
                if (peer == null) LocalLoss?.Invoke(receipt.From, generation, cause);
                else if (peer == _peer(id) && (cause == SelectionLoss.Access || receipt.Owner.Same(_guest(id, peer.Key))))
                    _send(id, MeasureWire.Loss(peer.Key, receipt.From, generation, cause));
            }
            catch (Exception ex) { _fault(ex); }
        }

        // Authoring packets use this clock and one allowance per guest.
        internal bool AllowBusy(ReportPeer peer)
        {
            if (_tick < peer.NextBusy) return false;
            peer.NextBusy = _tick + PickWindow;
            return true;
        }

        // Guests already share a per-peer clock. Direct host measurements
        // remain synchronous, with the same spacing across tools.
        internal bool AuthoringPick(SelectionOwner owner)
        {
            var peer = owner.Session as ReportPeer;
            if (peer != null)
            {
                if (_tick < peer.NextPick) return false;
                peer.NextPick = _tick + PickWindow;
            }
            else
            {
                if (_tick < _nextGround) return false;
                _nextGround = _nextMeasure = _tick + PickWindow;
            }
            return true;
        }

        public MeasureResult Local(SelectionOwner owner, MeasureRequest request)
        {
            if (_closed || owner == null || owner.Session is ReportPeer || request.Connection != Guid.Empty ||
                !request.Valid() || request.Number <= _localNumber)
                return MeasureResult.Failed(MeasureError.InvalidOwner);
            _localNumber = request.Number;
            if (request.Action != MeasureAction.Clear)
            {
                if (_tick < _nextMeasure) return Failure(owner, request, MeasureError.Busy);
                _nextGround = _tick + PickWindow;
            }
            return Execute(owner, request);
        }

        private MeasureResult Execute(SelectionOwner owner, MeasureRequest request)
        {
            if (_selection == null) return MeasureResult.Failed(MeasureError.NoTracking);
            _executing = owner.Id;
            try
            {
                SelectionResult result;
                if (request.Action == MeasureAction.Clear) result = _selection.Clear(owner);
                else if (request.Action == MeasureAction.From) result = _selection.From(owner, request.Ray, request.Use, request.Expect);
                else
                {
                    if (_selection.CurrentGeneration(owner) != request.Generation)
                        return MeasureResult.Failed(MeasureError.ParentChanged);
                    var mode = request.Action == MeasureAction.Auto ? PinMode.Auto :
                        request.Action == MeasureAction.Ground ? PinMode.Ground : PinMode.Fixed;
                    result = _selection.Measure(owner, request.Ray, mode, request.Use, request.Expect);
                }
                // Cover an installed watch even if capture or reply packing fails.
                if (result.Outcome == SelectionOutcome.Selected)
                    _receipts[owner.Id] = new Receipt { Owner = owner, Generation = result.Generation, From = request.Id };
                var answer = MeasureResult.Capture(result);
                if (!answer.Valid(request)) return Failure(owner, request, MeasureError.InvalidResult);
                if (answer.From != null) TraceHit?.Invoke(request.Action, answer.Measured ?? answer.From);
                return answer;
            }
            catch (Exception ex)
            {
                _fault(ex);
                return Failure(owner, request, MeasureError.ServerFault);
            }
            finally { _executing = 0; }
        }

        private MeasureResult Failure(SelectionOwner owner, MeasureRequest request, MeasureError error)
        {
            return MeasureResult.Failed(error, request.Child ? _selection.CurrentGeneration(owner) : 0);
        }

        public void Revoke(ulong id)
        {
            if (_closed) return;
            _queue.RemoveAll(item => item.Owner.Id == id);
            _selection?.Revoke(id);
            _receipts.Remove(id);
        }

        public void Receive(ulong sender, bool fromServer, ulong host, byte[] data)
        {
            if (_closed || fromServer || sender == 0 || sender == host) return;
            var peer = _peer(sender);
            if (peer == null || !(MeasureWire.IsRequest(data, peer.Key) || MeasureWire.CheckingAccess(data, peer.Key))) return;
            if (!_admin(sender))
            {
                Revoke(sender);
                if (_refuse(sender))
                {
                    var denied = MeasureWire.Read(data, peer.Key);
                    _send(sender, denied == null ? MeasureWire.Deny(peer.Key) : MeasureWire.Reply(denied,
                        MeasureResult.Failed(MeasureError.AdminsOnly)));
                }
                return;
            }
            var request = MeasureWire.Read(data, peer.Key);
            if (request == null || request.Number <= peer.LastMeasure) return;
            peer.LastMeasure = request.Number;
            _queue.RemoveAll(item => item.Owner.Id == sender);
            var owner = _guest(sender, peer.Key);
            if (owner == null || owner.Session != peer) return;
            // At most eight entries wait and Update runs one each, which bounds the wait.
            if (_queue.Count >= 8 || request.Action != MeasureAction.Clear && _tick < peer.NextPick)
            {
                if (AllowBusy(peer))
                {
                    long generation = _selection?.CurrentGeneration(owner) ?? 0;
                    Send(owner, request, MeasureResult.Failed(MeasureError.Busy, generation));
                }
                return;
            }
            if (request.Action != MeasureAction.Clear) peer.NextPick = _tick + PickWindow;
            _queue.Add(new Work { Owner = owner, Request = request });
        }

        private bool Current(SelectionOwner owner, MeasureRequest q)
        {
            var peer = owner.Session as ReportPeer;
            if (_closed || peer == null || peer.LastMeasure != q.Number || peer != _peer(owner.Id)) return false;
            if (!_admin(owner.Id))
            {
                Revoke(owner.Id);
                return false;
            }
            return owner.Same(_guest(owner.Id, q.Connection));
        }

        private void Send(SelectionOwner owner, MeasureRequest q, MeasureResult result)
        {
            if (!Current(owner, q)) return;
            var bytes = MeasureWire.Reply(q, result);
            if (bytes == null && result.Measured?.Check?.Suggestion == true)
            {
                // The pin is worth more than the advice about its child.
                result.Measured.Check = null;
                bytes = MeasureWire.Reply(q, result);
            }
            bytes = bytes ?? MeasureWire.Reply(q, Failure(owner, q, MeasureError.ReplyTooLong));
            _send(owner.Id, bytes);
        }

        public void Update()
        {
            if (_closed) return;
            FlushLoss();
            _tick++;
            // A one-tick demotion must invalidate selections and queued work even
            // between topology sweeps. Do not enumerate players or read grids here.
            _revoked.Clear();
            foreach (var receipt in _receipts)
                if (!_admin(receipt.Key)) _revoked.Add(receipt.Key);
            foreach (var item in _queue)
                if (!_admin(item.Owner.Id)) _revoked.Add(item.Owner.Id);
            foreach (var id in _revoked) Revoke(id);
            if (_queue.Count == 0) return;
            var work = _queue[0];
            _queue.RemoveAt(0);
            try
            {
                if (!Current(work.Owner, work.Request)) return;
                var result = Execute(work.Owner, work.Request);
                Send(work.Owner, work.Request, result);
            }
            catch (Exception ex) { _fault(ex); }
            finally { FlushLoss(); }
        }

        public void Unload()
        {
            _closed = true;
            if (_selection != null) _selection.Invalidated -= Lost;
            LocalLoss = null;
            TraceHit = null;
            _queue.Clear();
            _receipts.Clear();
            _deferred = null;
        }
    }
}
