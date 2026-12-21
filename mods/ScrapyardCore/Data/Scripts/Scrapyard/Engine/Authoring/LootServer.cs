using System;
using System.Collections.Generic;
using Scrapyard.Engine.Reports;

namespace Scrapyard.Engine.Authoring
{
    // One scheduler for host and guests. Never enumerate blocks in a receive callback.
    public sealed partial class LootServer
    {
        private sealed class Job
        {
            public SelectionOwner Owner;
            public LootTicket Ticket;
            public LootSnapshot Scan;
            public LootWork Work;
            public Job Previous;
            public long Until, Pulse, Confirmed, NextConfirmation;
        }

        private readonly SelectionService _selection;
        private readonly MeasureServer _measure;
        private readonly SelectionAccess _access;
        private readonly Func<ILootRead> _reader;
        private readonly Func<long, bool> _pending;
        private readonly Func<ulong, byte[], bool> _send;
        private readonly Action<Exception> _fault;
        private readonly List<Job> _jobs = new List<Job>(), _views = new List<Job>();
        private readonly ReportPeer _host = new ReportPeer(Guid.Empty);
        private bool _closed, _updating;
        private long _tick;
        public Action<byte[]> Direct;
        public int Waiting => _jobs.Count;
        public int Retained => _views.Count;
        public int Comparisons { get; private set; }
        public int Checks { get; private set; }

        public LootServer(SelectionService selection, MeasureServer measure, SelectionAccess access,
            Func<ILootRead> reader, Func<long, bool> pending, Func<ulong, byte[], bool> send, Action<Exception> fault)
        {
            _selection = selection;
            _catalogue = new LootCatalogue(selection);
            _measure = measure;
            _access = access;
            _reader = reader;
            _pending = pending;
            _send = send;
            _fault = fault;
        }

        public bool Local(byte[] data)
        {
            if (_closed) return false;
            if (LootWire.IsBrowse(data)) return Browse(0, data);
            long serial;
            var pulse = LootWire.ReadPulse(data, false, out serial);
            if (pulse != null)
            {
                if (pulse.Connection != Guid.Empty) return false;
                foreach (var view in _views)
                    if (pulse.Same(view.Ticket)) return Keep(view, serial);
                return false;
            }
            var ticket = LootWire.Read(data);
            if (ticket == null || ticket.Connection != Guid.Empty) return false;
            if (ticket.Number <= _host.LastLoot) return false;
            _host.LastLoot = ticket.Number;
            var owner = _access.Local();
            if (owner != null) return Admit(owner, ticket);
            RevokeHost(_jobs);
            RevokeHost(_views);
            return false;
        }

        private void RevokeHost(List<Job> jobs)
        {
            for (int i = 0; i < jobs.Count; i++)
                if (jobs[i].Ticket.Connection == Guid.Empty) { Revoke(jobs[i].Owner.Id); return; }
        }

        public void Receive(ulong sender, bool fromServer, ulong host, byte[] data)
        {
            if (_closed || sender == 0 || fromServer || sender == host) return;
            if (LootWire.IsBrowse(data)) { Browse(sender, data); return; }
            long serial;
            var pulse = LootWire.ReadPulse(data, false, out serial);
            if (pulse != null)
            {
                var view = Find(_views, sender);
                if (view != null && pulse.Connection != Guid.Empty && pulse.Same(view.Ticket) &&
                    _access.GuestConnection(sender, pulse.Connection) == view.Owner.Session)
                    Keep(view, serial);
                return;
            }
            var ticket = LootWire.Read(data);
            if (ticket == null || ticket.Connection == Guid.Empty) return;
            // Fence older traffic even when this connection's new Clear arrives during demotion.
            var peer = _access.GuestConnection(sender, ticket.Connection);
            if (peer == null || ticket.Number <= peer.LastLoot) return;
            peer.LastLoot = ticket.Number;
            var owner = _access.Guest(sender, ticket.Connection);
            if (owner != null && owner.Session == peer) Admit(owner, ticket);
            else if (_access.GuestConnection(sender, ticket.Connection) == peer) Revoke(sender);
        }

        private bool Keep(Job job, long serial)
        {
            if (serial <= job.Pulse || _tick >= job.Until) return false;
            if (!_access.Current(job.Owner)) { Revoke(job.Owner.Id); return false; }
            if (_tick < job.NextConfirmation || job.Pulse != job.Confirmed) return false;
            job.Pulse = serial;
            return true;
        }

        private bool Admit(SelectionOwner owner, LootTicket ticket)
        {
            if (_closed) return false;
            var peer = owner.Session as ReportPeer ?? _host;
            var view = Find(_views, owner.Id);
            var active = Find(_jobs, owner.Id);
            if (active != null) Drop(active);
            var job = new Job { Owner = owner, Ticket = ticket, Until = _tick + LootLimits.Deadline };
            if (view != null && (ticket.Action != LootOperation.Inspect || !view.Owner.Same(owner)))
            {
                if (ticket.ReusePaste && view.Owner.Same(owner) && view.Scan.Paste)
                {
                    _views.Remove(view);
                    job.Previous = view;
                }
                else Drop(view);
            }
            if (ticket.Action == LootOperation.Clear) return true;
            if (!_measure.AuthoringPick(owner) || Waiting >= LootLimits.Jobs)
            {
                if (peer == _host || _measure.AllowBusy(peer)) Fail(job, "Loot authoring busy. Try again.");
                else Drop(job);
            }
            else if (_selection == null) Fail(job, "Selection unavailable.");
            else if (ticket.Action != LootOperation.Inspect && Retained >= LootLimits.Retained)
                Fail(job, "All loot preview slots are in use. Try again.");
            else _jobs.Add(job);
            return true;
        }

        private static Job Find(List<Job> jobs, ulong id)
        {
            foreach (var job in jobs) if (job.Owner.Id == id) return job;
            return null;
        }

        private void Drop(Job job)
        {
            _jobs.Remove(job);
            _views.Remove(job);
            job.Work = null;
            ReleasePrevious(job);
            try { job.Scan?.Stop(); }
            catch (Exception ex) { _fault(ex); }
        }

        private void ReleasePrevious(Job job)
        {
            var previous = job.Previous;
            job.Previous = null;
            if (previous != null) Drop(previous);
        }

        public void Revoke(ulong id)
        {
            var job = Find(_jobs, id);
            var view = Find(_views, id);
            if (job != null) Drop(job);
            if (view != null)
            {
                try { Lose(view); }
                catch (Exception ex) { _fault(ex); }
            }
        }

        private bool Deliver(Job job, byte[] bytes, bool invalidation = false)
        {
            if (_closed || !(invalidation ? _access.SameConnection(job.Owner) : _access.Current(job.Owner))) return false;
            if (job.Ticket.Connection != Guid.Empty) return _send(job.Owner.Id, bytes);
            if (Direct == null) return false;
            Direct(bytes);
            return true;
        }

        private void Fail(Job job, string reason)
        {
            Drop(job);
            Deliver(job, LootWire.Failure(job.Ticket, reason));
        }

        private void Lose(Job job)
        {
            Drop(job);
            Deliver(job, LootWire.Invalidate(job.Ticket), true);
        }

        // Iterate a fixed snapshot. Delivery may synchronously Clear, replace or unload the owner.
        private readonly Job[] _sweep = new Job[LootLimits.Retained];

        private void CheckViews()
        {
            int count = _views.Count;
            _views.CopyTo(_sweep);
            bool full = false;
            for (int i = 0; i < count; i++)
            {
                var job = _sweep[i];
                _sweep[i] = null;
                if (!_views.Contains(job)) continue;
                try
                {
                    if (!_access.Current(job.Owner)) { Lose(job); continue; }
                    if (_tick >= job.Until || !job.Scan.CandidatesCurrent()) { Lose(job); continue; }
                    int grids = job.Scan.GridCount;
                    if (full || grids > LootLimits.Checks - Checks) { full = true; continue; }
                    Checks += grids;
                    // Move only checked snapshots to the back. The first skipped one gets the next turn.
                    _views.Remove(job);
                    _views.Add(job);
                    if (!job.Scan.Current(true)) { Lose(job); continue; }
                    if (job.Pulse != job.Confirmed && _views.Contains(job))
                    {
                        // Only the normal, budgeted watch check may renew a live snapshot.
                        job.Confirmed = job.Pulse;
                        job.NextConfirmation = _tick + LootLimits.PulseInterval / 2;
                        job.Until = _tick + LootLimits.WatchTimeout;
                        if (!Deliver(job, LootWire.Pulse(job.Ticket, job.Confirmed, true))) Drop(job);
                    }
                }
                catch (Exception ex)
                {
                    bool retained = _views.Contains(job);
                    Drop(job);
                    _fault(ex);
                    if (retained)
                    {
                        try { Deliver(job, LootWire.Invalidate(job.Ticket), true); }
                        catch (Exception failed) { _fault(failed); }
                    }
                }
            }
        }

        // Even a job waiting for its turn must not survive a transient disconnect or demotion.
        private void CheckWaiting()
        {
            for (int i = _jobs.Count - 1; i >= 0; i--)
            {
                var job = _jobs[i];
                try { if (!_access.Current(job.Owner)) Drop(job); }
                catch (Exception ex) { Drop(job); _fault(ex); }
            }
        }

        public void Update()
        {
            if (_closed || _updating) return;
            _updating = true;
            try
            {
                _tick++;
                Checks = Comparisons = 0;
                CheckViews();
                CheckWaiting();
                if (_jobs.Count == 0) return;
                var job = _jobs[0];
                _jobs.RemoveAt(0);
                _jobs.Add(job);
                try
                {
                    if (_tick >= job.Until) Fail(job, "Loot authoring timed out. Try again.");
                    else if (job.Scan == null) Collect(job);
                    else if (job.Scan.Lost) Fail(job, LootSnapshot.Changed);
                    else if (job.Work != null && !job.Work.Complete) Match(job);
                    else Publish(job);
                }
                catch (Exception ex)
                {
                    _fault(ex);
                    if (!_jobs.Contains(job)) { Drop(job); return; }
                    try { Fail(job, "Could not read the selected build."); }
                    catch (Exception failed) { _fault(failed); }
                }
            }
            finally { _updating = false; }
        }

        private void Collect(Job job)
        {
            var q = job.Ticket;
            bool inspect = q.Action == LootOperation.Inspect;
            string error = LootSnapshot.Capture(_selection, job.Owner, _reader(), q.Ray, inspect,
                q.Rules, out job.Scan, _fault,
                job.Previous != null && _tick < job.Previous.Until ? job.Previous.Scan : null, q.PasteOnly);
            ReleasePrevious(job);
            if (!_jobs.Contains(job)) { Drop(job); return; }
            if (error == null && !inspect)
            {
                job.Work = new LootWork();
                error = job.Work.Prepare(job.Scan);
                if (error == null) Match(job);
            }
            if (error != null) Fail(job, error);
        }

        private void Match(Job job)
        {
            int remaining = LootLimits.PerUpdate;
            job.Work.Match(ref remaining);
            Comparisons = LootLimits.PerUpdate - remaining;
        }

        private void Publish(Job job)
        {
            string error = job.Scan.Publish(_pending);
            if (!_jobs.Contains(job)) return;
            if (error != null) { Fail(job, error); return; }
            var view = job.Work?.Result(job.Scan);
            if (view != null && Retained >= LootLimits.Retained)
            {
                Fail(job, "All loot preview slots are in use. Try again.");
                return;
            }
            var bytes = LootWire.Success(job.Ticket, job.Scan, view);
            if (view == null || bytes == null) Drop(job);
            else
            {
                _jobs.Remove(job);
                job.Work = null;
                job.Until = _tick + LootLimits.WatchTimeout;
                _views.Add(job);
            }
            if (!Deliver(job, bytes ?? LootWire.SizeError(job.Ticket))) Drop(job);
        }

        public void Unload()
        {
            _closed = true;
            while (_jobs.Count != 0) Drop(_jobs[0]);
            while (_views.Count != 0) Drop(_views[0]);
        }
    }
}
