using System;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Reports;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    // One immutable ticket for both the direct host and the secure channel.
    public sealed class GroundTicket
    {
        public readonly Guid Connection, Id;
        public readonly GroundRequest Request;

        public GroundTicket(Guid connection, Guid id, GroundRequest request)
        {
            Connection = connection;
            Id = id;
            Request = request;
        }

        internal bool Valid()
        {
            var q = Request;
            if (Id == Guid.Empty || q.Number <= 0 ||
                (q.Offset.HasValue && GroundOffset.Number(q.Offset.Value) == null)) return false;
            if (q.Action == GroundAction.Inspect)
            {
                Vector3D end;
                return q.Trial == 0 && q.Revision == 0 && q.CancelNumber == 0 && q.Ray.End(out end);
            }
            if (q.Action == GroundAction.Cancel || q.Action == GroundAction.Clear)
                return q.Trial == 0 && q.Revision == 0 && !q.Offset.HasValue &&
                    (q.Action == GroundAction.Clear ? q.CancelNumber == 0 : q.CancelNumber > 0 && q.CancelNumber < q.Number);
            return q.Action >= GroundAction.Refresh && q.Action <= GroundAction.Copy && q.Trial > 0 &&
                q.Revision >= q.Trial && q.Offset.HasValue && q.CancelNumber == 0;
        }
    }

    public static partial class GroundWire
    {
        private const byte Version = 2, Ask = 1, Answer = 2, Loss = 3;
        private const int Limit = ReportWire.MaxPacket;
        public static bool Family(byte[] b) => b != null && b.Length >= 4 &&
            b[0] == 'S' && b[1] == 'Y' && b[2] == 'G' && b[3] == 'R';

        private static bool Kind(byte[] b, byte kind) => Family(b) && b.Length >= 22 &&
            b.Length <= Limit && b[4] == Version && b[5] == kind;

        private static void Require(bool valid)
        {
            if (!valid) throw new ArgumentException("Invalid Ground packet.");
        }

        private sealed partial class Writer
        {
            private readonly byte[] _bytes = new byte[Limit];
            private int _at;
            internal Writer(byte kind, Guid key)
            {
                Put('S', 1); Put('Y', 1); Put('G', 1); Put('R', 1);
                Put(Version, 1); Put(kind, 1); Bytes(key.ToByteArray());
            }
            private void Bytes(byte[] data)
            {
                if (_at + data.Length <= Limit) data.CopyTo(_bytes, _at);
                _at += data.Length;
            }
            internal void Put(long value, int size = 8)
            {
                if (_at + size <= Limit)
                    for (int i = 0; i < size; i++) _bytes[_at + i] = (byte)(value >> (8 * i));
                _at += size;
            }
            internal void Float(float value) => Bytes(BitConverter.GetBytes(value));
            private void Real(double value) => Put(BitConverter.DoubleToInt64Bits(value));
            internal void Vector(Vector3D v) { Real(v.X); Real(v.Y); Real(v.Z); }
            private void Point(Vector3 v) { Float(v.X); Float(v.Y); Float(v.Z); }
            private void Pose(MatrixD m) { Vector(m.Translation); Vector(m.Forward); Vector(m.Up); }
            internal void Text(string s, int maximum)
            {
                var bytes = ReportWire.Utf8.GetBytes(CommandWire.Fit(ReportText.Safe(s ?? ""), maximum));
                Put(bytes.Length, 2);
                Bytes(bytes);
            }
            internal void Ticket(GroundTicket ticket)
            {
                var q = ticket.Request;
                Bytes(ticket.Id.ToByteArray());
                Put(q.Number); Put((int)q.Action, 1);
                if (q.Action == GroundAction.Cancel) Put(q.CancelNumber);
                else if (q.Action != GroundAction.Clear && q.Action != GroundAction.Inspect)
                {
                    Put(q.Trial); Put(q.Revision);
                }
            }
            internal int Size => _at;
            internal byte[] Finish()
            {
                if (_at > Limit) return null;
                var bytes = new byte[_at];
                Buffer.BlockCopy(_bytes, 0, bytes, 0, _at);
                return bytes;
            }
        }

        private sealed partial class Reader
        {
            private readonly byte[] _bytes;
            private int _at = 6;
            internal Reader(byte[] bytes, Guid key)
            {
                _bytes = bytes;
                Require(Id() == key);
            }
            private int Take(int n)
            {
                Require(n >= 0 && n <= _bytes.Length - _at);
                _at += n;
                return _at - n;
            }
            internal long Get(int size = 8) => ReportWire.Get(_bytes, Take(size), size);
            internal int Count(int max, int size = 1)
            {
                long n = Get(size);
                Require(n <= max);
                return (int)n;
            }
            internal Guid Id()
            {
                var bytes = new byte[16];
                Buffer.BlockCopy(_bytes, Take(16), bytes, 0, 16);
                return new Guid(bytes);
            }
            internal float Float()
            {
                float value = BitConverter.ToSingle(_bytes, Take(4));
                Require(Math.Abs(value) <= float.MaxValue);
                return value;
            }
            private double Real()
            {
                double d = BitConverter.Int64BitsToDouble(Get());
                Require(Math.Abs(d) <= double.MaxValue);
                return d;
            }
            internal Vector3D Vector()
            {
                var v = new Vector3D(Real(), Real(), Real());
                Require(v.LengthSquared() < 1e16);
                return v;
            }
            private Vector3 Point()
            {
                var v = new Vector3(Float(), Float(), Float());
                Require(v.LengthSquared() < 1e16);
                return v;
            }
            private MatrixD Pose()
            {
                var pose = MatrixD.Identity;
                pose.Translation = Vector(); pose.Forward = Vector(); pose.Up = Vector();
                pose.Right = Vector3D.Cross(pose.Forward, pose.Up);
                MatrixD rigid;
                Require(PiecePose.Rigid(pose, out rigid));
                return pose;
            }
            internal string Text(int maximum)
            {
                int n = Count(maximum, 2);
                string text = ReportWire.Utf8.GetString(_bytes, Take(n), n);
                Require(ReportText.Safe(text) == text);
                return text;
            }
            internal GroundRequest Header()
            {
                var q = new GroundRequest { Number = Get(), Action = (GroundAction)Count((int)GroundAction.Clear) };
                if (q.Action == GroundAction.Cancel) q.CancelNumber = Get();
                else if (q.Action != GroundAction.Clear && q.Action != GroundAction.Inspect)
                {
                    q.Trial = Get(); q.Revision = Get();
                }
                return q;
            }
            internal void End() => Require(_at == _bytes.Length);
        }

        public static byte[] Request(GroundTicket ticket)
        {
            if (ticket == null || !ticket.Valid() || ticket.Connection == Guid.Empty) return null;
            var w = new Writer(Ask, ticket.Connection);
            w.Ticket(ticket);
            var q = ticket.Request;
            if (q.Action == GroundAction.Inspect)
            {
                w.Vector(q.Ray.Origin); w.Vector(q.Ray.Direction);
                w.Put(q.Offset.HasValue ? 1 : 0, 1);
            }
            if (q.Offset.HasValue) w.Float(q.Offset.Value);
            return w.Finish();
        }

        public static GroundTicket Read(byte[] data, Guid key)
        {
            if (key == Guid.Empty || !Kind(data, Ask)) return null;
            try
            {
                var r = new Reader(data, key);
                var id = r.Id();
                var q = r.Header();
                if (q.Action == GroundAction.Inspect)
                {
                    q.Ray = new SelectionRay(r.Vector(), r.Vector());
                    if (r.Count(1) == 1) q.Offset = r.Float();
                }
                else if (q.Action != GroundAction.Clear && q.Action != GroundAction.Cancel) q.Offset = r.Float();
                r.End();
                var ticket = new GroundTicket(key, id, q);
                return ticket.Valid() ? ticket : null;
            }
            catch (ArgumentException) { return null; }
        }

        // A corrupt answer for this exact ticket retires the pending action.
        // Old tickets and other packet families cannot cancel it.
        internal static bool Addressed(byte[] bytes, GroundTicket ticket)
        {
            if (!Family(bytes) || bytes.Length < 47 || bytes[4] != Version || bytes[5] != Answer) return false;
            try
            {
                var reader = new Reader(bytes, ticket.Connection);
                return reader.Id() == ticket.Id && reader.Get() == ticket.Request.Number;
            }
            catch (ArgumentException) { return false; }
        }

        public static byte[] Lost(Guid key, long trial, long revision, SelectionLoss cause)
        {
            var w = new Writer(Loss, key);
            w.Put(trial); w.Put(revision); w.Put((int)cause, 1);
            return w.Finish();
        }

        public static bool ReadLoss(byte[] data, Guid key, out long trial, out long revision, out SelectionLoss cause)
        {
            trial = revision = 0;
            cause = SelectionLoss.None;
            if (!Kind(data, Loss) || data.Length != 39) return false;
            try
            {
                var r = new Reader(data, key);
                trial = r.Get(); revision = r.Get(); cause = (SelectionLoss)r.Get(1);
                return trial > 0 && revision >= trial && cause > SelectionLoss.None && cause <= SelectionLoss.Moved;
            }
            catch (ArgumentException) { return false; }
        }
    }
}
