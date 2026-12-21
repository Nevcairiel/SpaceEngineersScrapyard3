using System;
using System.Collections.Generic;

namespace Scrapyard.Engine.Reports
{
    // Owned by a signal peer, surviving enable/disable and expiring with the key.
    public sealed class ReportPeer
    {
        public readonly Guid Key;
        internal long LastRequest, LastTick = -1, NextNotice;
        internal long LastMeasure, LastGround, GroundArrival, NextPick, NextBusy;
        internal long LastLoot, LastBrowse, NextBrowse, NextBrowseNotice;
        internal ReportPacket Decision;
        public ReportPeer(Guid key) { Key = key; }
    }

    public sealed class ReportServer
    {
        private sealed class Work
        {
            public ulong Sender;
            public ReportPeer Peer;
            public ReportRequest Request;
            public long Deadline;
            public byte[] Body;
            public int Part;
        }

        private readonly Func<ulong, ReportPeer> _current;
        private readonly Func<ulong, bool> _admin, _firstDenial;
        private readonly Func<bool?> _errors;
        private readonly Func<ReportRequest, ReportResult> _render;
        private readonly Func<ulong, byte[], bool> _send;
        private readonly List<Work> _queue = new List<Work>();
        private long _now;
        private bool _closed;

        public ReportServer(Func<ulong, ReportPeer> current, Func<ulong, bool> admin, Func<ulong, bool> firstDenial,
            Func<bool?> errors, Func<ReportRequest, ReportResult> render, Func<ulong, byte[], bool> send)
        {
            _current = current;
            _admin = admin;
            _firstDenial = firstDenial;
            _errors = errors;
            _render = render;
            _send = send;
        }

        internal Func<ulong, byte[], bool> DeferNotice;

        internal void Ready(ulong sender)
        {
            if (_closed) return;
            var peer = _current(sender);
            if (peer == null || _now < peer.NextNotice) return;
            bool? errors = _errors();
            if (!errors.HasValue) return; // The client retries until validation completes.
            peer.NextNotice = _now + 60;
            if (!_admin(sender) || !errors.Value) peer.Decision = ReportPacket.Silent;
            else if (peer.Decision == 0) peer.Decision = ReportPacket.Notice;
            Send(sender, ReportWire.Control(peer.Decision, peer.Key));
        }

        public void Receive(ulong sender, bool fromServer, ulong host, byte[] bytes)
        {
            if (_closed || sender == 0 || (fromServer && sender != host)) return;
            ReportPeer peer = _current(sender);
            if (ReportWire.Is(bytes, ReportPacket.Ready) && bytes.Length == ReportWire.Prefix)
            {
                if (peer != null && ReportWire.ControlMatches(bytes, ReportPacket.Ready, peer.Key)) Ready(sender);
                else DeferNotice?.Invoke(sender, bytes);
                return;
            }
            if (peer == null) return;
            if (!_admin(sender))
            {
                if (_firstDenial(sender)) Send(sender, ReportWire.Control(ReportPacket.Denied, peer.Key));
                return;
            }
            var request = ReportWire.Read(bytes, peer.Key);
            if (request == null || request.Number <= peer.LastRequest) return;
            peer.LastRequest = request.Number;
            _queue.RemoveAll(item => item.Sender == sender);
            if (_queue.Count >= 8 || peer.LastTick == _now)
            {
                Send(sender, ReportWire.Problem(request, "Reports busy. Repeat the command."));
                return;
            }
            peer.LastTick = _now;
            _queue.Add(new Work { Sender = sender, Peer = peer, Request = request, Deadline = _now + 600 });
        }

        private bool Send(ulong sender, byte[] bytes)
        {
            try { return !_closed && _send(sender, bytes); }
            catch (Exception) { return false; }
        }

        private bool Current(Work work)
        {
            return !_closed && _now < work.Deadline && work.Request.Number == work.Peer.LastRequest &&
                _current(work.Sender) == work.Peer && _admin(work.Sender);
        }

        // At most one render and eight sends per tick. No queued list iterator
        // survives a synchronous reply or a superseding request on a host.
        public void Update()
        {
            if (_closed) return;
            _now++;
            bool rendered = false;
            for (int left = 8; left > 0 && _queue.Count > 0; left--)
            {
                var work = _queue[0];
                _queue.RemoveAt(0);
                if (!Current(work)) continue;
                if (work.Body == null)
                {
                    if (rendered) { _queue.Add(work); continue; }
                    rendered = true;
                    ReportResult result;
                    try { result = _render(work.Request); }
                    catch (Exception) { result = ReportResult.Problem("Report failed. Check the server log."); }
                    if (!Current(work)) continue;
                    if (result == ReportResult.EmptyErrors && work.Request.Operation == ReportOperation.Errors)
                    {
                        Send(work.Sender, ReportWire.Empty(work.Request));
                        continue;
                    }
                    if (result == null || string.IsNullOrEmpty(result.Text))
                    {
                        Send(work.Sender, ReportWire.Problem(work.Request, result?.Error ?? "No report available."));
                        continue;
                    }
                    try { work.Body = ReportWire.Utf8.GetBytes(result.Text); }
                    catch (ArgumentException)
                    {
                        Send(work.Sender, ReportWire.Problem(work.Request, "Report contains invalid text."));
                        continue;
                    }
                }
                var packet = ReportWire.Part(work.Request, work.Body, work.Part++);
                if (!Send(work.Sender, packet))
                {
                    if (Current(work)) Send(work.Sender, ReportWire.Problem(work.Request, "Report delivery failed. Retry."));
                    continue;
                }
                if (work.Part * ReportWire.Payload < work.Body.Length && Current(work)) _queue.Add(work);
            }
        }

        public void Unload()
        {
            _closed = true;
            _queue.Clear();
        }
    }
}
