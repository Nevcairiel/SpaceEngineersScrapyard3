using System;
using System.Collections.Generic;
using Scrapyard.Engine.Reports;

namespace Scrapyard.Engine.Authoring
{
    // One entry per reply. Keys are never shortened on the wire.
    public sealed class LootChoice
    {
        public readonly string Key;
        public readonly int Position, Total, Skipped;

        internal LootChoice(string key, int position, int total, int skipped)
        {
            Key = key;
            Position = position;
            Total = total;
            Skipped = skipped;
        }
    }

    internal sealed class LootCatalogue
    {
        private readonly List<string> _keys = new List<string>();
        private readonly int _skipped;

        internal LootCatalogue(SelectionService selection)
        {
            if (selection?.Content == null) return;
            foreach (var key in selection.Content.LootRuleSets.Keys)
            {
                // The subsequent pick also needs its ticket, six doubles and a length.
                if (!LootWire.CanPick(key)) _skipped++;
                else _keys.Add(key);
            }
            _keys.Sort(StringComparer.Ordinal);
        }

        internal LootChoice Step(string anchor, int steps, out string error)
        {
            error = null;
            if (_keys.Count == 0)
            {
                error = _skipped == 0 ? "No loot rule sets loaded." : "All rule names exceed the size limit.";
                return null;
            }
            int start = anchor.Length == 0 ? 0 : _keys.BinarySearch(anchor, StringComparer.Ordinal);
            if (start < 0) { error = "Rule set unavailable. Choose again."; return null; }
            int index = (int)(((long)start + steps) % _keys.Count);
            if (index < 0) index += _keys.Count;
            return new LootChoice(_keys[index], index + 1, _keys.Count, _skipped);
        }
    }

    public static partial class LootWire
    {
        private const byte Browse = 8, Entry = 9, BrowseError = 10, PickPaste = 11;

        internal static bool CanPick(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || key.Length > Limit || key.IndexOf('\0') >= 0) return false;
            try { return ReportWire.Utf8.GetByteCount(key) <= Limit - ReportWire.Ticket - 48 - 2; }
            catch (ArgumentException) { return false; }
        }

        internal static bool IsBrowse(byte[] data) => data != null && data.Length >= 6 && data[5] == Browse;

        internal static byte[] BrowseRequest(LootTicket ticket, string anchor, int steps)
        {
            var w = new Writer(Browse, ticket);
            w.Text(anchor);
            w.Put(steps, 4);
            return w.Finish();
        }

        internal static LootTicket ReadBrowse(byte[] data, out string anchor, out int steps)
        {
            anchor = null;
            steps = 0;
            try
            {
                var r = new Reader(data);
                Require(data[5] == Browse && r.Ticket.Action == LootOperation.Preview);
                anchor = r.Text(true);
                steps = (int)r.Get(4);
                return r.Done && (anchor.Length == 0 || CanPick(anchor)) ? r.Ticket : null;
            }
            catch (ArgumentException) { return null; }
        }

        internal static byte[] BrowseReply(LootTicket ticket, LootChoice choice, string error)
        {
            var w = new Writer(choice == null ? BrowseError : Entry, ticket);
            if (choice == null) w.Text(error);
            else
            {
                w.Text(choice.Key);
                w.Put(choice.Position, 4);
                w.Put(choice.Total, 4);
                w.Put(choice.Skipped, 4);
            }
            return w.Finish();
        }

        internal static bool ReadChoice(byte[] data, LootTicket expected, out LootChoice choice, out string error)
        {
            choice = null;
            error = null;
            if (expected == null || data == null || data.Length < 6 ||
                data[5] != Entry && data[5] != BrowseError) return false;
            try
            {
                var r = new Reader(data);
                if (!expected.Same(r.Ticket)) return false;
                string text = r.Text();
                if (data[5] == BrowseError) error = text;
                else
                {
                    int position = (int)r.Get(4), count = (int)r.Get(4), skipped = (int)r.Get(4);
                    Require(position > 0 && position <= count && skipped >= 0 && CanPick(text));
                    choice = new LootChoice(text, position, count, skipped);
                }
                return r.Done;
            }
            catch (ArgumentException) { return false; }
        }
    }

    public sealed partial class LootServer
    {
        private readonly LootCatalogue _catalogue;

        // A browse never goes through Admit. It has no aim, watch or pick budget.
        private bool Browse(ulong sender, byte[] data)
        {
            string anchor;
            int steps;
            var ticket = LootWire.ReadBrowse(data, out anchor, out steps);
            bool local = sender == 0;
            if (ticket == null || local != (ticket.Connection == Guid.Empty)) return false;
            var peer = local ? _host : _access.GuestConnection(sender, ticket.Connection);
            if (peer == null || ticket.Number <= peer.LastBrowse) return false;
            peer.LastBrowse = ticket.Number;
            bool limited = _tick < peer.NextBrowse;
            if (limited && _tick < peer.NextBrowseNotice) return false;
            var owner = local ? _access.Local() : _access.Guest(sender, ticket.Connection);
            if (owner == null || !local && owner.Session != peer)
            {
                if (local) { RevokeHost(_jobs); RevokeHost(_views); }
                else Revoke(sender);
                return false;
            }
            string error;
            LootChoice choice = null;
            if (limited)
            {
                // A delayed guest packet can close the gap between two legitimate requests.
                peer.NextBrowseNotice = _tick + 30;
                error = "Scrolling too fast. Try again.";
            }
            else
            {
                peer.NextBrowse = _tick + 4;
                if (_selection == null || !_selection.Allowed(owner)) error = "Selection unavailable.";
                else choice = _catalogue.Step(anchor, steps, out error);
            }
            return Deliver(new Job { Owner = owner, Ticket = ticket }, LootWire.BrowseReply(ticket, choice, error));
        }
    }
}
