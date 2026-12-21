using System;
using Scrapyard.Engine.Loot;
using Scrapyard.Engine.Reports;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    public enum LootOperation : byte { Inspect = 1, Preview, Overlaps, Clear }

    public sealed class LootTicket
    {
        public readonly Guid Connection, Id;
        public readonly long Number;
        public readonly LootOperation Action;
        public readonly SelectionRay Ray;
        public readonly string Rules;
        public readonly bool ReusePaste, PasteOnly;

        public LootTicket(Guid connection, Guid id, long number, LootOperation action,
            SelectionRay ray = default(SelectionRay), string rules = null, bool reusePaste = false, bool pasteOnly = false)
        {
            Connection = connection;
            Id = id;
            Number = number;
            Action = action;
            Ray = ray;
            Rules = rules;
            ReusePaste = reusePaste;
            PasteOnly = pasteOnly;
        }

        // Embed the monotonic serial. An old ID cannot be replayed under a later serial,
        // and the server needs no unbounded history of random IDs.
        public static Guid NewId(long number)
        {
            var bytes = Guid.NewGuid().ToByteArray();
            for (int i = 0; i < 8; i++) bytes[i] = (byte)(number >> (8 * i));
            return new Guid(bytes);
        }

        internal bool Same(LootTicket other) => other != null && Number == other.Number &&
            Action == other.Action && Connection == other.Connection && Id == other.Id;
    }

    public sealed class LootReply
    {
        public LootTicket Ticket;
        public string Error;
        public bool Lost;
        public LootBlock Inspect;
        public LootPreview View;
    }

    // One little-endian envelope for private packets and direct delivery. No client-supplied block IDs.
    public static partial class LootWire
    {
        private const byte Ask = 1, Result = 2, Problem = 3, Loss = 4, RefreshPaste = 5, Keep = 6, Confirm = 7;
        private const int Limit = ReportWire.MaxPacket;
        public static bool Family(byte[] b) => b != null && b.Length >= 4 &&
            b[0] == 'S' && b[1] == 'Y' && b[2] == 'L' && b[3] == 'T';

        private static void Require(bool valid)
        {
            if (!valid) throw new ArgumentException("Invalid loot packet.");
        }

        private sealed partial class Writer
        {
            private readonly byte[] _bytes = new byte[Limit];
            private int _at;
            internal Writer(byte kind, LootTicket q)
            {
                Put('S', 1); Put('Y', 1); Put('L', 1); Put('T', 1);
                Put(1, 1); Put(kind, 1);
                Bytes(q.Connection.ToByteArray()); Bytes(q.Id.ToByteArray());
                Put(q.Number); Put((byte)q.Action, 1);
            }

            private void Bytes(byte[] data)
            {
                if (data.Length <= Limit - _at) data.CopyTo(_bytes, _at);
                _at += data.Length;
            }

            internal void Put(long value, int width = 8)
            {
                if (_at <= Limit - width)
                    for (int i = 0; i < width; i++) _bytes[_at + i] = (byte)(value >> (8 * i));
                _at += width;
            }

            internal void Text(string value)
            {
                if (_at > Limit || value == null || value.Length > Limit) { _at = Limit + 1; return; }
                var bytes = ReportWire.Utf8.GetBytes(value);
                Put(bytes.Length, 2);
                Bytes(bytes);
            }

            internal void Vector(Vector3D v)
            {
                Put(BitConverter.DoubleToInt64Bits(v.X));
                Put(BitConverter.DoubleToInt64Bits(v.Y));
                Put(BitConverter.DoubleToInt64Bits(v.Z));
            }

            private void Identity(long grid, Vector3I min, long block)
            {
                Put(grid); Put(min.X, 4); Put(min.Y, 4); Put(min.Z, 4); Put(block);
            }

            internal void Hit(LootBlock hit)
            {
                Identity(hit.Grid, hit.Min, hit.Block);
                Text(hit.Type); Text(hit.Subtype);
            }

            internal byte[] Finish()
            {
                if (_at > Limit) return null;
                var result = new byte[_at];
                Buffer.BlockCopy(_bytes, 0, result, 0, _at);
                return result;
            }
        }

        private sealed partial class Reader
        {
            private readonly byte[] _bytes;
            private int _at = 6;
            internal readonly LootTicket Ticket;
            internal bool Done => _at == _bytes.Length;

            internal Reader(byte[] bytes)
            {
                Require(Family(bytes) && bytes.Length >= 47 && bytes.Length <= Limit && bytes[4] == 1);
                _bytes = bytes;
                Ticket = new LootTicket(Id(), Id(), Get(), (LootOperation)Get(1));
                Require(Ticket.Number > 0 && ReportWire.Get(Ticket.Id.ToByteArray(), 0, 8) == Ticket.Number &&
                    ReportWire.Get(Ticket.Id.ToByteArray(), 8, 8) != 0 &&
                    Ticket.Action >= LootOperation.Inspect && Ticket.Action <= LootOperation.Clear);
            }

            private int Take(int n)
            {
                Require(n <= _bytes.Length - _at);
                _at += n;
                return _at - n;
            }

            internal long Get(int n = 8) => ReportWire.Get(_bytes, Take(n), n);
            private Guid Id()
            {
                var bytes = new byte[16];
                Buffer.BlockCopy(_bytes, Take(16), bytes, 0, 16);
                return new Guid(bytes);
            }

            internal string Text(bool empty = false)
            {
                int n = (int)Get(2);
                string value = ReportWire.Utf8.GetString(_bytes, Take(n), n);
                Require(value.IndexOf('\0') < 0 && (empty && n == 0 || !string.IsNullOrWhiteSpace(value)));
                return value;
            }

            private double Real() => BitConverter.Int64BitsToDouble(Get());
            internal Vector3D Vector() => new Vector3D(Real(), Real(), Real());
            private Vector3I Min() => new Vector3I((int)Get(4), (int)Get(4), (int)Get(4));

            internal LootBlock Hit()
            {
                long grid = Get();
                var min = Min();
                long block = Get();
                Require(grid != 0 && (block == 0 || block != grid));
                return new LootBlock(Text(), Text(true), grid, min, block);
            }
        }

        public static byte[] Request(LootTicket q)
        {
            try
            {
                if (q == null || q.Rules != null && (string.IsNullOrWhiteSpace(q.Rules) ||
                    q.Action == LootOperation.Clear || q.Action == LootOperation.Inspect)) return null;
                if (q.PasteOnly && q.ReusePaste) return null;
                var w = new Writer(q.PasteOnly ? PickPaste : q.ReusePaste ? RefreshPaste : Ask, q);
                if (q.Action != LootOperation.Clear)
                {
                    w.Vector(q.Ray.Origin); w.Vector(q.Ray.Direction);
                    if (q.Action != LootOperation.Inspect) w.Text(q.Rules ?? "");
                }
                else if (q.Ray.Origin != Vector3D.Zero || q.Ray.Direction != Vector3D.Zero) return null;
                var data = w.Finish();
                return Read(data) == null ? null : data;
            }
            catch (ArgumentException) { return null; }
        }

        public static LootTicket Read(byte[] data)
        {
            try
            {
                var r = new Reader(data);
                var q = r.Ticket;
                bool reuse = data[5] == RefreshPaste;
                bool preference = data[5] == PickPaste;
                Require(data[5] == Ask || (reuse || preference) &&
                    (q.Action == LootOperation.Preview || q.Action == LootOperation.Overlaps));
                if (q.Action == LootOperation.Clear) return r.Done ? q : null;
                var ray = new SelectionRay(r.Vector(), r.Vector());
                Vector3D end;
                Require(ray.End(out end));
                string rules = q.Action == LootOperation.Inspect ? "" : r.Text(true);
                if (reuse && rules.Length != 0 || preference && rules.Length == 0) return null;
                return r.Done ? new LootTicket(q.Connection, q.Id, q.Number, q.Action, ray,
                    rules.Length == 0 ? null : rules, reuse, preference) : null;
            }
            catch (ArgumentException) { return null; }
        }

        // A pulse refers only to the original ticket. It cannot issue an action,
        // select a grid, replace a snapshot or advance the command serial.
        internal static byte[] Pulse(LootTicket ticket, long serial, bool confirmation)
        {
            var w = new Writer(confirmation ? Confirm : Keep, ticket);
            w.Put(serial);
            return w.Finish();
        }

        internal static LootTicket ReadPulse(byte[] data, bool confirmation, out long serial)
        {
            serial = 0;
            if (data == null || data.Length != 55 || data[5] != (confirmation ? Confirm : Keep)) return null;
            try
            {
                var r = new Reader(data);
                if (r.Ticket.Action != LootOperation.Preview && r.Ticket.Action != LootOperation.Overlaps) return null;
                serial = r.Get();
                return serial > 0 && r.Done ? r.Ticket : null;
            }
            catch (ArgumentException) { return null; }
        }

        internal static byte[] Failure(LootTicket q, string error)
        {
            var w = new Writer(Problem, q);
            w.Text(error);
            return w.Finish() ?? SizeError(q);
        }

        internal static byte[] SizeError(LootTicket q) => Failure(q, "Loot details exceed the private message size limit.");
        internal static byte[] Invalidate(LootTicket q) => new Writer(Loss, q).Finish();

        internal static byte[] Success(LootTicket q, LootSnapshot scan, LootPreview view)
        {
            var w = new Writer(Result, q);
            if (view == null)
            {
                if (LootSelector.Create(scan.Hit.Type, scan.Hit.Subtype) == null)
                    return Failure(q, "Cannot represent this block as a valid selector within the size limit.");
                w.Hit(scan.Hit);
            }
            else w.Preview(view);
            var data = w.Finish();
            return data == null || Reply(data) == null ? null : data;
        }

        public static LootReply Reply(byte[] data)
        {
            try
            {
                var r = new Reader(data);
                var answer = new LootReply { Ticket = r.Ticket };
                var action = r.Ticket.Action;
                Require(action != LootOperation.Clear);
                if (data[5] == Problem) answer.Error = r.Text();
                else if (data[5] == Loss) { Require(action != LootOperation.Inspect); answer.Lost = true; }
                else
                {
                    Require(data[5] == Result);
                    if (action == LootOperation.Inspect)
                    {
                        answer.Inspect = r.Hit();
                        Require(answer.Inspect.Block != 0 &&
                            LootSelector.Create(answer.Inspect.Type, answer.Inspect.Subtype) != null);
                    }
                    else answer.View = r.Preview();
                }
                return r.Done ? answer : null;
            }
            catch (ArgumentException) { return null; }
        }
    }
}
