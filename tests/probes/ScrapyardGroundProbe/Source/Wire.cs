using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Reports;
using VRageMath;

namespace GroundProbe
{
    internal enum Op { Start, Ready, Ask, Result, Local, Check, Next, Retry, Stop, Error, Busy }
    internal enum Arm { A, B, C, D }

    internal sealed class Mark
    {
        public long Wheel, Floor;
        public Vector3I Cell;
        public Vector3D Hub, End;
        public MatrixD Binding = MatrixD.Identity;
        public int Kind;
        public float Gap;
    }

    internal sealed class Snapshot
    {
        internal Survey Evidence; // Server only.
        public long Planet, Reference;
        public Vector3D Site, Facing;
        public MatrixD World = MatrixD.Identity, Anchor = MatrixD.Identity;
        public long[] Members = new long[0];
        public Mark[] Marks = new Mark[0];
        public int Wheels;
        public string Name = "", Label = "";
        public StructureDef Def = new StructureDef { Piece = new PieceMeasure() };
        public Basis Frame;
        public Fit Cache;
        public Reading Answer;
        public StandingTrace Drawing;
    }

    internal sealed class Packet
    {
        public Op Action;
        public Arm Mode;
        public Guid Run, Session;
        public int Serial, Row, Step, Revision;
        public bool Loaded, Fallback, Changed;
        public float Offset;
        public int Queue, Calls, Reductions;
        public long Hash, Digest;
        public Snapshot Data;

        public Packet Reply(Op action)
        {
            return new Packet { Action = action, Run = Run, Session = Session, Serial = Serial, Row = Row,
                Step = Step, Revision = Revision, Loaded = Loaded, Mode = Mode, Offset = Offset };
        }

        public bool Matches(Packet p)
        {
            return p != null && Session == p.Session && Run == p.Run && Serial == p.Serial && Row == p.Row &&
                Step == p.Step && Mode == p.Mode && Loaded == p.Loaded && Revision == p.Revision;
        }
    }

    // One bounded, little-endian codec for the test peer and dedicated host.
    internal sealed class Wire
    {
        internal const int Envelope = 87;
        private readonly byte[] _b;
        private readonly bool _read;
        private int _at;
        private Wire(byte[] b) { _read = b != null; _b = b ?? new byte[4096]; }

        internal static byte[] Encode(Packet p)
        {
            var w = new Wire(null);
            w.Transfer(p);
            var result = new byte[w._at];
            Buffer.BlockCopy(w._b,0,result,0,result.Length);
            return result;
        }

        internal static Packet Decode(byte[] b)
        {
            if (b == null || b.Length < Envelope || b.Length > 4096) return null;
            var w = new Wire(b);
            var p = new Packet();
            try { w.Transfer(p); return w._at == b.Length ? p : null; }
            catch (Exception) { return null; }
        }

        private int Take(int n)
        {
            Bits.Need(n >= 0 && n <= _b.Length - _at);
            int i = _at;
            _at += n;
            return i;
        }
        private void Put(byte[] bytes) { bytes.CopyTo(_b,Take(bytes.Length)); }
        private int Byte(int v, int max = 255)
        {
            int i = Take(1);
            if (_read) v = _b[i];
            Bits.Need(v >= 0 && v <= max);
            if (!_read) _b[i] = (byte)v;
            return v;
        }
        private bool Flag(bool b) => Byte(b ? 1 : 0,1) != 0;
        private int I(int v)
        {
            if (_read) return BitConverter.ToInt32(_b,Take(4));
            Put(BitConverter.GetBytes(v)); return v;
        }
        private long L(long v)
        {
            if (_read) return BitConverter.ToInt64(_b,Take(8));
            Put(BitConverter.GetBytes(v)); return v;
        }
        private double D(double v)
        {
            if (_read) v = BitConverter.ToDouble(_b,Take(8));
            else Put(BitConverter.GetBytes(v));
            Bits.Need(Math.Abs(v) < 1e10);
            return v;
        }
        private float F(float v)
        {
            if (_read) v = BitConverter.ToSingle(_b,Take(4));
            else Put(BitConverter.GetBytes(v));
            Bits.Need(Math.Abs(v) < 1e8);
            return v;
        }
        private Guid Key(Guid v)
        {
            if (!_read) { Put(v.ToByteArray()); return v; }
            var b = new byte[16];
            Buffer.BlockCopy(_b,Take(16),b,0,16);
            return new Guid(b);
        }
        private string Text(string s)
        {
            var utf = ReportWire.Utf8;
            int len = Byte(_read ? 0 : utf.GetByteCount(s),192);
            if (_read) return utf.GetString(_b,Take(len),len);
            Put(utf.GetBytes(s)); return s;
        }

        private Vector3D V(Vector3D v) => new Vector3D(D(v.X),D(v.Y),D(v.Z));
        private Vector3 P(Vector3 v) => new Vector3(F(v.X),F(v.Y),F(v.Z));
        private Vector3D Relative(Vector3D v, Vector3D origin)
        {
            var p = (Vector3)(v-origin);
            var result = P(p);
            return _read ? origin + result : v;
        }
        private MatrixD Pose(MatrixD m)
        {
            var p = V(m.Translation);
            var f = V(m.Forward);
            var up = V(m.Up);
            Bits.Need(Unit(f) && Unit(up) && Math.Abs(Vector3D.Dot(f,up)) < 0.001);
            if (_read)
            {
                m = MatrixD.Identity;
                m.Translation = p; m.Up = up; m.Forward = f; m.Right = Vector3D.Cross(f,up);
            }
            return m;
        }
        private static bool Unit(Vector3D v) => Math.Abs(v.LengthSquared()-1) < 0.001;

        private void Transfer(Packet p)
        {
            Bits.Need(I(0x50475953) == 0x50475953 && Byte(1) == 1);
            p.Action = (Op)Byte((int)p.Action,(int)Op.Busy);
            p.Run = Key(p.Run); p.Session = Key(p.Session);
            p.Serial = I(p.Serial); p.Row = I(p.Row);
            p.Step = Byte(p.Step,7); p.Mode = (Arm)Byte((int)p.Mode,3);
            p.Revision = I(p.Revision); p.Loaded = Flag(p.Loaded);
            Bits.Need(p.Run != Guid.Empty && p.Serial >= 0 && p.Serial <= 100000 &&
                p.Row >= 0 && p.Row < 2000 && p.Revision >= 0 &&
                (p.Action == Op.Start || (p.Action == Op.Stop && p.Serial == 0) ? p.Session == Guid.Empty : p.Session != Guid.Empty));
            p.Offset = F(p.Offset);
            p.Hash = L(p.Hash); p.Digest = L(p.Digest);
            p.Changed = Flag(p.Changed); p.Fallback = Flag(p.Fallback);
            p.Queue = I(p.Queue); p.Calls = I(p.Calls); p.Reductions = I(p.Reductions);
            Bits.Need(p.Queue >= 0 && p.Queue <= 600 && p.Calls >= 0 && p.Calls <= 300000 &&
                p.Reductions >= 0 && p.Reductions <= 300000);
            if (p.Action != Op.Result) return;
            if (_read) p.Data = new Snapshot();
            Snapshot s = p.Data;
            Common(s);
            if (p.Step == 0 && !p.Fallback && p.Mode == Arm.D) Geometry(s);
            else if (p.Step == 0 && !p.Fallback && p.Mode == Arm.C) Cached(s);
            else Answer(s);
        }

        private void Common(Snapshot s)
        {
            s.Name = Text(s.Name); s.Label = Text(s.Label);
            s.Planet = L(s.Planet); s.Reference = L(s.Reference);
            s.World = Pose(s.World); s.Anchor = Pose(s.Anchor);
            var d = s.Def;
            d.Piece.HasStatic = Flag(d.Piece.HasStatic);
            var box = d.Piece.Box;
            d.Piece.Box = new BoundingBox(P(box.Min),P(box.Max));
            box = d.Piece.Box;
            Bits.Need(box.Min.X <= box.Max.X && box.Min.Y <= box.Max.Y && box.Min.Z <= box.Max.Z);
            d.GroundOffset = F(d.GroundOffset); d.MinimumBurial = F(d.MinimumBurial);
            d.MaxSlope = F(d.MaxSlope); d.MaxHeightVariation = F(d.MaxHeightVariation);
            Bits.Need(d.MinimumBurial >= 0 && d.MaxHeightVariation >= 0 && d.MaxSlope >= 0 && d.MaxSlope <= 90);
            int n = Byte(s.Members.Length,64);
            if (_read) s.Members = new long[n];
            var ids = new HashSet<long>();
            for (int i=0; i<n; i++)
            {
                long id = s.Members[i] = L(s.Members[i]);
                Bits.Need(id != 0 && ids.Add(id));
            }
            Bits.Need(n == 0 ? s.Reference == 0 : ids.Contains(s.Reference));
            s.Wheels = I(s.Wheels);
            n = Byte(s.Marks.Length,8);
            Bits.Need(s.Wheels >= n && s.Wheels <= 8192);
            var used = new HashSet<long>();
            for (int i=0; i<n; i++)
            {
                if (_read && i == 0) s.Marks = new Mark[n];
                Mark m = _read ? new Mark() : s.Marks[i];
                m.Wheel = L(m.Wheel); m.Floor = L(m.Floor);
                m.Cell = new Vector3I(I(m.Cell.X),I(m.Cell.Y),I(m.Cell.Z));
                m.Hub = V(m.Hub); m.End = V(m.End);
                m.Binding = Pose(m.Binding); m.Kind = Byte(m.Kind,3); m.Gap = F(m.Gap);
                Bits.Need(ids.Contains(m.Wheel) && used.Add(m.Wheel) && !ids.Contains(m.Floor) &&
                    (m.Kind == 1 || m.Kind == 2 ? m.Floor != 0 : m.Floor == 0) &&
                    (m.Kind == 3 ? m.Gap > 0 : m.Gap == 0));
                s.Marks[i] = m;
            }
        }

        private void Geometry(Snapshot s)
        {
            if (_read) s.Frame = new Basis();
            var b = s.Frame;
            s.Site = V(s.Site); s.Facing = V(s.Facing);
            b.Origin = V(b.Origin); b.Ground = V(b.Ground);
            b.Up = V(b.Up); b.Right = V(b.Right); b.Forward = V(b.Forward);
            b.Step = D(b.Step); b.Heading = D(b.Heading);
            Bits.Need(Unit(s.Facing) && Unit(b.Up) && Unit(b.Forward) && Unit(b.Right) &&
                (Vector3D.Cross(b.Forward,b.Up)-b.Right).Length() < 0.001 && b.Step >= 1 && b.Step <= 5);
            for (int i=0; i<4; i++) b.Witness[i] = V(b.Witness[i]);
            var piece = s.Def.Piece;
            int j = 0, n = 0;
            BoundingBox box;
            if (!_read && piece.HasStatic)
                while (PieceStand.NextSmall(piece,ref j,out box)) n++;
            n = Byte(n,63); j = 0;
            Bits.Need(n == 0 || piece.HasStatic);
            for (int i=0; i<n; i++)
            {
                box = default(BoundingBox);
                if (!_read) Bits.Need(PieceStand.NextSmall(piece,ref j,out box));
                var min = P(box.Min);
                var max = new Vector3(F(box.Max.X),min.Y,F(box.Max.Z));
                Bits.Need(min.X <= max.X && min.Z <= max.Z);
                if (_read) piece.Grids.Add(new GridMeasure { Blocks = 1, Box = new BoundingBox(min,max) });
            }
        }

        private void Points(StandingTrace t, Vector3D anchor)
        {
            t.Count = Byte(t.Count,64);
            t.Low = Byte(t.Low,63); t.High = Byte(t.High,63);
            Bits.Need(t.Low < t.Count && t.High < t.Count);
            for (int i=0; i<t.Count; i++) t.Points[i] = Relative(t.Points[i],anchor);
        }

        private void Cached(Snapshot s)
        {
            if (_read) s.Cache = new Fit();
            else Bits.Need(s.Cache.State == Terminal.Complete);
            var cache = s.Cache;
            var t = cache.Trace;
            cache.Heading = D(cache.Heading); cache.Digest = L(cache.Digest);
            t.Ground = V(t.Ground); t.Up = V(t.Up); t.Right = V(t.Right); t.Forward = V(t.Forward);
            var f = t.Fit;
            f.Low = D(f.Low); f.High = D(f.High); f.Slope = D(f.Slope);
            f.Normal = V(f.Normal); f.TiltedLow = D(f.TiltedLow); f.TiltedHigh = D(f.TiltedHigh);
            f.Samples = I(f.Samples);
            Bits.Need(f.Samples >= 9 && f.Samples <= 100000 && Unit(f.Normal) && Unit(t.Up) && Unit(t.Forward)
                && Unit(t.Right) && f.High >= f.Low && f.TiltedHigh >= f.TiltedLow && f.Slope >= 0 && f.Slope <= 90);
            t.Fit = f;
            t.LowIndex = I(t.LowIndex); t.HighIndex = I(t.HighIndex);
            Bits.Need(t.LowIndex >= -1 && t.LowIndex < f.Samples && t.HighIndex >= -1 && t.HighIndex < f.Samples);
            cache.Rectangles = Byte(cache.Rectangles,63);
            int n = Byte(t.Checks.Count,cache.Rectangles);
            Bits.Need(s.Def.Piece.HasStatic || cache.Rectangles == 0);
            for (int i=0; i<n; i++)
            {
                var x = _read ? new Extra() : t.Checks[i];
                x.High = D(x.High); x.Lowest = F(x.Lowest); x.Count = I(x.Count);
                Bits.Need(x.Count >= 9 && x.Count <= 100000);
                x.Peak = Relative(x.Peak,t.Ground);
                if (_read) t.Checks.Add(x);
            }
            Points(t,t.Ground);
            s.Drawing = t;
            cache.State = Terminal.Complete;
        }

        private void Answer(Snapshot s)
        {
            if (_read) { s.Answer = new Reading(); s.Drawing = new StandingTrace(); }
            var r = s.Answer;
            r.Hash = L(r.Hash); r.Rule = Byte(r.Rule,4); r.Masked = Flag(r.Masked);
            r.Low = I(r.Low); r.High = I(r.High); r.Stop = I(r.Stop);
            var v = r.Value;
            v.Low = D(v.Low); v.High = D(v.High); v.Bottom = D(v.Bottom); v.Slope = D(v.Slope);
            v.World = Pose(v.World); v.Samples = I(v.Samples);
            Bits.Need(v.High >= v.Low && v.Slope >= 0 && v.Slope <= 90 && v.Samples > 0 && v.Samples <= 300000 &&
                r.Stop >= 0 && r.Stop <= 8192 && r.Low >= -1 && r.Low < 100000 && r.High >= -1 && r.High < 100000);
            r.Value = v;
            if (Flag(r.Peak.HasValue)) r.Peak = V(r.Peak.GetValueOrDefault());
            Bits.Need((r.Rule == 4) == r.Peak.HasValue);
            Points(s.Drawing,v.World.Translation);
        }
    }
}
