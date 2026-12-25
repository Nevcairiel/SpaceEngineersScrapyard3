using System;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Reports;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    // One SYME packet per message. All numbers are little endian, text lengths count UTF-8 bytes.
    // The local host never enters this codec.
    public static class MeasureWire
    {
        private const byte Ask = 1, Answer = 2, Lost = 3, Denial = 4, Access = 5, Preview = 6, Version = 8;
        private const int Prefix = 22, Ticket = Prefix + 25;
        private const int Limit = ReportWire.MaxPacket;

        public static bool Family(byte[] b)
        {
            return b != null && b.Length >= 6 && b[0] == 'S' && b[1] == 'Y' && b[2] == 'M' && b[3] == 'E' && b[4] == Version;
        }

        private static bool At(byte[] b, int at, Guid id)
        {
            if (id == Guid.Empty || b.Length < at + 16) return false;
            var bytes = id.ToByteArray();
            for (int i = 0; i < bytes.Length; i++) if (bytes[i] != b[at + i]) return false;
            return true;
        }

        private static bool Kind(byte[] b, byte kind, Guid key)
        {
            return Family(b) && b[5] == kind && At(b, 6, key);
        }

        public static bool IsRequest(byte[] b, Guid key) => Kind(b, Ask, key) && b.Length >= Ticket && b.Length <= Limit;
        public static bool Denied(byte[] b, Guid key) => Kind(b, Denial, key) && b.Length == Prefix;
        public static bool CheckingAccess(byte[] b, Guid key) => Kind(b, Access, key) && b.Length == Prefix;
        public static byte[] AccessCheck(Guid key) => new Writer(Access, key).Finish();
        public static byte[] Deny(Guid key) => new Writer(Denial, key).Finish();

        public static byte[] Loss(Guid key, Guid from, long generation, SelectionLoss cause)
        {
            var w = new Writer(Lost, key);
            w.GuidBytes(from);
            w.Put(generation);
            w.Put((int)cause, 1);
            return w.Finish();
        }

        public static bool ReadLoss(byte[] b, Guid key, out Guid from, out long generation, out SelectionLoss cause)
        {
            from = Guid.Empty;
            generation = 0;
            cause = SelectionLoss.None;
            if (!Kind(b, Lost, key) || b.Length != Prefix + 25) return false;
            var r = new Reader(b);
            from = r.GuidBytes();
            generation = r.Get();
            cause = (SelectionLoss)r.Get(1);
            return from != Guid.Empty && generation > 0 && cause > SelectionLoss.None && cause <= SelectionLoss.Unloaded;
        }

        public static byte[] Request(MeasureRequest q)
        {
            if (!q.Valid() || q.Connection == Guid.Empty) return null;
            var w = new Writer(Ask, q.Connection);
            w.Header(q);
            if (q.Action != MeasureAction.Clear)
            {
                if (q.Child) w.Put(q.Generation);
                w.Vector(q.Ray.Origin);
                w.Vector(q.Ray.Direction);
                w.Text(q.Use);
                w.Put(q.Expect);
            }
            return w.Finish();
        }

        public static MeasureRequest Read(byte[] b, Guid key)
        {
            if (!IsRequest(b, key)) return null;
            try
            {
                var r = new Reader(b);
                var q = new MeasureRequest { Connection = key, Id = r.GuidBytes(), Number = r.Get(), Action = (MeasureAction)r.Get(1) };
                if (q.Action != MeasureAction.Clear)
                {
                    if (q.Child) q.Generation = r.Get();
                    q.Ray = new SelectionRay(r.Vector(), r.Vector());
                    q.Use = r.Text(1024);
                    q.Expect = r.Get();
                }
                return r.Done && q.Valid() ? q : null;
            }
            catch (ArgumentException) { return null; }
        }

        public static bool Matches(byte[] b, MeasureRequest q)
        {
            return (Kind(b, Answer, q.Connection) || Kind(b, Preview, q.Connection)) && b.Length >= Ticket && At(b, Prefix, q.Id) &&
                ReportWire.Get(b, Prefix + 16, 8) == q.Number && b[Ticket - 1] == (byte)q.Action;
        }

        public static byte[] Reply(MeasureRequest q, MeasureResult result)
        {
            if (!result.Valid(q)) return null;
            var w = new Writer(Answer, q.Connection);
            w.Header(q);
            w.Put((int)result.Outcome, 1);
            w.Put(result.Generation);
            if (result.Error != null)
            {
                w.Put((int)result.Failure | (result.EmptyMiss ? 128 : 0), 1);
                w.Text(result.Error);
            }
            if (result.From != null) w.Role(result.From);
            if (result.Measured != null)
            {
                w.Role(result.Measured);
                w.Put((int)result.Reason, 1);
                var m = result.Values;
                w.Put((int)m.Mode, 1);
                w.Vector(m.OffsetMetres);
                if (m.Mode == PinMode.Fixed)
                {
                    w.Vector(m.Forward);
                    w.Vector(m.Up);
                }
                else w.Real(m.YawRadians);
            }
            if (result.From?.Drawing != null) w.Drawings(result.From.Drawing, result.Measured?.Drawing);
            return w.Finish();
        }

        public static MeasureResult ReadReply(byte[] b, MeasureRequest q)
        {
            if (!Matches(b, q) || b.Length > Limit) return null;
            try
            {
                var r = new Reader(b, Ticket);
                var result = new MeasureResult { Outcome = (SelectionOutcome)r.Get(1), Generation = r.Get() };
                switch (result.Outcome)
                {
                    case SelectionOutcome.Failed:
                        int failure = (int)r.Get(1);
                        result.EmptyMiss = (failure & 128) != 0;
                        result.Failure = (MeasureFailure)(failure & 127);
                        result.Error = r.Text(CommandWire.MostLineBytes);
                        break;
                    case SelectionOutcome.Cleared: break;
                    case SelectionOutcome.Selected: result.From = r.Role(); break;
                    case SelectionOutcome.MeasuredOnly:
                    case SelectionOutcome.Exportable:
                        result.From = r.Role();
                        result.Measured = r.Role();
                        result.Reason = (MeasureReason)r.Get(1);
                        var mode = (PinMode)r.Get(1);
                        var offset = r.Vector();
                        if (mode == PinMode.Fixed)
                        {
                            var matrix = MatrixD.Identity;
                            matrix.Translation = offset;
                            matrix.Forward = r.Vector();
                            matrix.Up = r.Vector();
                            matrix.Right = Vector3D.Cross(matrix.Forward, matrix.Up);
                            result.Values = new Measurement(matrix);
                        }
                        else if (mode == PinMode.Ground) result.Values = new Measurement(offset, r.Real(), GroundMap.CurrentNote);
                        else return null;
                        break;
                    default: return null;
                }
                if (b[5] == Preview)
                {
                    if (result.From == null) return null;
                    result.From.Drawing = r.Drawing(result.From.Count);
                    if (result.Measured != null) result.Measured.Drawing = r.Drawing(result.Measured.Count);
                }
                return r.Done && result.Valid(q) ? result : null;
            }
            catch (ArgumentException) { return null; }
        }

        private sealed class Writer
        {
            private readonly byte[] _b = new byte[Limit];
            private int _at;
            public Writer(byte kind, Guid key)
            {
                _b[0] = (byte)'S'; _b[1] = (byte)'Y'; _b[2] = (byte)'M'; _b[3] = (byte)'E';
                _b[4] = Version; _b[5] = kind;
                _at = 6;
                GuidBytes(key);
            }
            public void Header(MeasureRequest q)
            {
                GuidBytes(q.Id);
                Put(q.Number);
                Put((int)q.Action, 1);
            }
            public void GuidBytes(Guid key)
            {
                key.ToByteArray().CopyTo(_b, _at);
                _at += 16;
            }
            public void Put(long n, int size = 8)
            {
                if (_at + size <= Limit)
                    for (int i = 0; i < size; i++) _b[_at + i] = (byte)(n >> (8 * i));
                _at += size;
            }
            public void Real(double v) => Put(BitConverter.DoubleToInt64Bits(v));
            public void Vector(Vector3D v) { Real(v.X); Real(v.Y); Real(v.Z); }
            public void Text(string s)
            {
                int n = s == null ? 0 : ReportWire.Utf8.GetByteCount(s);
                Put(n, 2);
                if (n > 0 && _at + n <= Limit) ReportWire.Utf8.GetBytes(s, 0, s.Length, _b, _at);
                _at += n;
            }
            public void Role(MeasureRole v)
            {
                Put((int)v.Source, 1); Put((int)v.Notice, 1);
                Put((v.Moving ? 1 : 0) | (v.RequiresGround ? 2 : 0) | (v.Cell.HasValue ? 4 : 0) | (v.Check == null ? 0 : 8) | ((int)v.Problem << 4) |
                    (v.HasPoses ? 128 : 0), 1);
                Put(v.Hit); Put(v.Reference); Put(v.Cluster);
                if (v.Cell.HasValue)
                {
                    var cell = v.Cell.Value;
                    Put(cell.X, 4); Put(cell.Y, 4); Put(cell.Z, 4);
                }
                Put(v.Piece, 4); Put(v.Component, 4); Put(v.Count, 1); Put(v.Grids, 4); Put(v.Groups, 4);
                Text(v.Owner);
                if (v.Source == FrameSource.LiveOverride) Text(v.Key);
                Text(v.HitName);
                if (v.Hit != v.Reference) Text(v.ReferenceName);
                Text(v.Block); Text(v.Warning);
                var check = v.Check;
                if (check == null) return;
                Put(check.Suggestion ? 1 : 0, 1); Put(check.Unknown ? 1 : 0, 1);
                Put(check.Groups, 4); Put(check.Excluded, 2);
                Real(check.Metres); Real(check.Turn); Real(check.Lift); Text(check.Hint);
            }
            public void Drawings(MeasureDrawing from, MeasureDrawing measured)
            {
                // Both or neither. An intact base answer is still an exportable result.
                if (_at + 120 + 8 * from.Count + (measured == null ? 0 : 120 + 8 * measured.Count) > Limit) return;
                _b[5] = Preview;
                Drawing(from);
                if (measured != null) Drawing(measured);
            }
            private void Drawing(MeasureDrawing d)
            {
                Vector(d.ToPiece.Translation); Vector(d.ToPiece.Forward); Vector(d.ToPiece.Up);
                Point(d.Box.Min); Point(d.Box.Max); Point(d.MeasuredBox.Min); Point(d.MeasuredBox.Max);
                for (int i = 0; i < d.Count; i++) Put(d.Member(i));
            }
            private void Point(Vector3 v)
            {
                Single(v.X); Single(v.Y); Single(v.Z);
            }
            private void Single(float value)
            {
                BitConverter.GetBytes(value).CopyTo(_b, _at);
                _at += 4;
            }
            public byte[] Finish()
            {
                if (_at > Limit) return null;
                var result = new byte[_at];
                Buffer.BlockCopy(_b, 0, result, 0, _at);
                return result;
            }
        }

        private sealed class Reader
        {
            private readonly byte[] _b;
            private int _at;
            public Reader(byte[] b, int start = Prefix) { _b = b; _at = start; }
            public bool Done => _at == _b.Length;
            private int Take(int size)
            {
                if (size > _b.Length - _at) throw new ArgumentException();
                _at += size;
                return _at - size;
            }
            public long Get(int size = 8) => ReportWire.Get(_b, Take(size), size);
            public Guid GuidBytes()
            {
                var bytes = new byte[16];
                Buffer.BlockCopy(_b, Take(16), bytes, 0, 16);
                return new Guid(bytes);
            }
            public double Real() => BitConverter.Int64BitsToDouble(Get());
            public Vector3D Vector() => new Vector3D(Real(), Real(), Real());
            public string Text(int limit)
            {
                int size = (int)Get(2);
                if (size > limit) throw new ArgumentException();
                return size == 0 ? null : ReportWire.Utf8.GetString(_b, Take(size), size);
            }
            private float Single() => BitConverter.ToSingle(_b, Take(4));
            private Vector3 Point() => new Vector3(Single(), Single(), Single());
            public MeasureDrawing Drawing(int count)
            {
                if (count < 1 || count > LivePiece.MaxGrids) throw new ArgumentException();
                var local = MatrixD.Identity;
                local.Translation = Vector();
                local.Forward = Vector();
                local.Up = Vector();
                local.Right = Vector3D.Cross(local.Forward, local.Up);
                var box = new BoundingBox(Point(), Point());
                var measured = new BoundingBox(Point(), Point());
                var ids = new long[count];
                for (int i = 0; i < count; i++) ids[i] = Get();
                return new MeasureDrawing(local, box, measured, ids);
            }
            public MeasureRole Role()
            {
                var v = new MeasureRole { Source = (FrameSource)Get(1), Notice = (FrameNotice)Get(1) };
                int flags = (int)Get(1);
                v.Problem = (FrameProblem)(flags >> 4 & 7);
                v.HasPoses = (flags & 128) != 0;
                v.Moving = (flags & 1) != 0; v.RequiresGround = (flags & 2) != 0;
                v.Hit = Get(); v.Reference = Get(); v.Cluster = Get();
                if ((flags & 4) != 0) v.Cell = new Vector3I((int)Get(4), (int)Get(4), (int)Get(4));
                v.Piece = (int)Get(4); v.Component = (int)Get(4); v.Count = (int)Get(1);
                v.Grids = (int)Get(4); v.Groups = (int)Get(4);
                v.Owner = Text(1024);
                v.Key = v.Source == FrameSource.LiveOverride ? Text(1024) : v.Source == FrameSource.Tracked ? v.Owner : null;
                v.HitName = Text(512);
                v.ReferenceName = v.Hit == v.Reference ? v.HitName : Text(512);
                v.Block = Text(512); v.Warning = Text(1024);
                if ((flags & 8) != 0)
                {
                    long suggestion = Get(1);
                    long unknown = Get(1);
                    if (suggestion > 1 || unknown > 1) throw new ArgumentException();
                    v.Check = new FrameCheck { Suggestion = suggestion == 1, Unknown = unknown == 1, Groups = (int)Get(4),
                        Excluded = (int)Get(2), Metres = Real(), Turn = Real(), Lift = Real(), Hint = Text(1024) };
                }
                return v;
            }
        }
    }
}
