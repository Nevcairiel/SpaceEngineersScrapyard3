using System;
using System.Collections.Generic;
using System.Globalization;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace GroundProbe
{
    // Non-cryptographic, ordered bit-pattern comparison for diagnostic logs.
    internal static class Bits
    {
        internal static long Add(long h, double v)
        {
            long x = BitConverter.DoubleToInt64Bits(v);
            return unchecked(((h ^ x) * 1099511628211L) ^ (x >> 31));
        }

        internal static long Point(long h, Vector3D p) => Add(Add(Add(h, p.X), p.Y), p.Z);
        internal static void Need(bool condition, string reason = "Invalid probe input")
        {
            if (!condition) throw new InvalidOperationException(reason);
        }

        internal static string Coordinates(Vector3D p) =>
            BitConverter.DoubleToInt64Bits(p.X) + "," + BitConverter.DoubleToInt64Bits(p.Y) + "," +
            BitConverter.DoubleToInt64Bits(p.Z);

        internal static string Number(double n) => n.ToString("R",CultureInfo.InvariantCulture);

        internal static float Step(float value, int sign)
        {
            decimal d;
            Bits.Need(sign == -1 || sign == 1);
            if (!decimal.TryParse(PinXml.Number(value), NumberStyles.Number, CultureInfo.InvariantCulture, out d))
                throw new InvalidOperationException("Invalid offset");
            var next = (float)double.Parse((d + sign * 0.25m).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            Need(Math.Abs((double)next - value - sign * 0.25) <= 0.0001 && PinXml.Number(next) != null);
            return next == 0 ? 0 : next;
        }
    }

    internal sealed class Meter : ITerrain
    {
        internal readonly ITerrain Source;
        internal int Calls;
        internal long Digest = 17;
        internal Vector3D Centre;
        internal double Nominal, Inner;
        internal bool Planet;
        internal readonly List<Vector3D> First = new List<Vector3D>();

        internal string Replay()
        {
            // Ordered prefix of up to four input/output pairs in exact double bits.
            var result = "";
            foreach (var point in First)
                result += " " + Bits.Coordinates(point);
            return result;
        }

        internal Meter(ITerrain source) { Source = source; }
        public double SampleStep => Source.SampleStep;
        public Vector3D UpAt(Vector3D p) => Source.UpAt(p);
        public Vector3D SurfaceAt(Vector3D p)
        {
            Bits.Need(p.IsValid());
            Calls++;
            var q = Source.SurfaceAt(p);
            if (!q.IsValid() || (Planet && (q - Centre).LengthSquared() < 1))
                throw new InvalidOperationException("Unreadable surface");
            Digest = Bits.Point(Bits.Point(Digest,p),q);
            if (First.Count < 8) { First.Add(p); First.Add(q); }
            return q;
        }
    }

    internal sealed class Basis
    {
        public Vector3D Origin, Ground, Up, Right, Forward;
        public double Heading, Step;
        public Vector3D[] Witness = new Vector3D[4];

        public static double Turn(MapFrame frame, Vector3D facing)
        {
            var dir = new Vector2D(Vector3D.Dot(facing, frame.Right), -Vector3D.Dot(facing, frame.Forward));
            Bits.Need(dir.Length() >= PlanJob.NoHeadingLength);
            return Headings.Of(dir);
        }

        public static Basis Read(Meter map, Vector3D site, Vector3D facing)
        {
            var frame = new MapFrame(map, site);
            var b = new Basis { Origin = frame.Origin, Heading = Turn(frame, facing), Step = map.SampleStep };
            b.Ground = map.SurfaceAt(frame.ToWorld(Vector2D.Zero));
            b.Up = map.UpAt(b.Ground);
            var f = frame.DirectionToWorld(b.Heading);
            b.Forward = Vector3D.Normalize(f - b.Up * Vector3D.Dot(f, b.Up));
            b.Right = Vector3D.Cross(b.Forward, b.Up);
            return b;
        }

        public bool FindWitnesses(Meter map, Vector3D site)
        {
            Witness[0] = site;
            Witness[1] = Origin;
            double radius = Vector3D.Distance(Origin,map.Centre);
            for (int i = 0; i < 6; i++)
            {
                Witness[2] = map.Centre + (i % 2 == 0 ? 1 : -1) * radius *
                    (i < 2 ? Vector3D.Right : i < 4 ? Vector3D.Up : Vector3D.Forward);
                Witness[3] = map.SurfaceAt(Witness[2]);
                if (Math.Abs(Vector3D.Distance(Witness[3],map.Centre) - radius) > 1) return true;
            }
            return false;
        }

        public string Mismatch(Meter map)
        {
            if (map == null) return "missing provider";
            if (map.SampleStep != Step)
                return "wrong step expected=" + Bits.Number(Step) + " actual=" + Bits.Number(map.SampleStep);
            if (Math.Abs(Vector3D.Distance(Witness[1],map.Centre) -
                Vector3D.Distance(Witness[3],map.Centre)) <= 1) return "inconclusive witnesses";
            for (int i = 0; i <= 2; i += 2)
            {
                var query = Witness[i];
                var expected = Witness[i+1];
                var actual = map.SurfaceAt(query);
                if (expected == actual && BitsEqual(expected.X,actual.X) &&
                    BitsEqual(expected.Y,actual.Y) && BitsEqual(expected.Z,actual.Z)) continue;
                return "witness mismatch index=" + i/2 + " queryBits=" + Bits.Coordinates(query) +
                    " expectedBits=" + Bits.Coordinates(expected) + " actualBits=" + Bits.Coordinates(actual) +
                    " radialDeltaM=" + Bits.Number(Vector3D.Distance(actual,map.Centre) - Vector3D.Distance(expected,map.Centre)) +
                    " separationM=" + Bits.Number(Vector3D.Distance(actual,expected));
            }
            return null;
        }

        private static bool BitsEqual(double a, double b) =>
            BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b);
    }

    internal sealed class Reading
    {
        public Standing Value;
        public int Stop, Low, High, Rule;
        public Vector3D? Peak;
        public bool Masked;
        public long Hash;
        public bool Valid => Rule == 0;

        public static Reading From(Standing s, StructureDef d, StandingTrace trace, int stop, Vector3D? peak)
        {
            int rule = s.Failure == null ? 0 : s.Failure.StartsWith("slope ", StringComparison.Ordinal) ? 1 :
                s.Failure.StartsWith("height variation ", StringComparison.Ordinal) ? 2 :
                s.Failure.StartsWith("it lies ", StringComparison.Ordinal) ? 3 :
                s.Failure.StartsWith("a small grid reaches ", StringComparison.Ordinal) ? 4 : 5;
            if (rule == 5) throw new InvalidOperationException(s.Failure);
            var r = new Reading { Value = s, Rule = rule, Stop = stop, Peak = peak,
                Low = trace.LowIndex, High = trace.HighIndex,
                Masked = d.Piece.HasStatic ? s.High + d.GroundOffset > s.Low - d.MinimumBurial : d.GroundOffset < 0 };
            long h = Bits.Add(Bits.Add(Bits.Add(Bits.Add(rule,stop),s.Samples),r.Low),r.High);
            h = Bits.Add(Bits.Add(Bits.Add(Bits.Add(h,s.Low),s.High),s.Slope),s.Bottom);
            h = Bits.Point(Bits.Point(Bits.Point(h,s.World.Translation),s.World.Forward),s.World.Up);
            h = Bits.Add(Bits.Add(Bits.Add(Bits.Add(h,s.Footprint.Centre.X),s.Footprint.Centre.Y),
                s.Footprint.Half.X),s.Footprint.Half.Y);
            r.Hash = Bits.Add(peak.HasValue ? Bits.Point(h,(Vector3)(peak.Value-trace.Ground)) : h,r.Masked ? 1 : 0);
            return r;
        }

        // Two centimetres and about 0.1 degrees, always relative to the captured pose.
        public const double PositionLimit = 0.02;
        private const double AxisLimit = 0.00175;
        public static bool Near(MatrixD a, MatrixD b) => PoseLoss(a,b) == null;

        public static string PoseLoss(MatrixD a, MatrixD b)
        {
            double metres = Vector3D.Distance(a.Translation,b.Translation);
            double forward = (a.Forward-b.Forward).Length();
            double up = (a.Up-b.Up).Length();
            if (metres <= PositionLimit && up <= AxisLimit && forward <= AxisLimit) return null;
            return "motion translationM=" + Bits.Number(metres) + " limitM=" + Bits.Number(PositionLimit) +
                " forward=" + Bits.Number(forward) + " up=" + Bits.Number(up) + " axisLimit=" + Bits.Number(AxisLimit);
        }

        public static string HubLoss(Vector3D a, Vector3D b)
        {
            double metres = Vector3D.Distance(a,b);
            return metres <= PositionLimit ? null : "hub motion translationM=" + Bits.Number(metres) +
                " limitM=" + Bits.Number(PositionLimit);
        }

        public bool Same(Reading b)
        {
            return b != null && Rule == b.Rule && Masked == b.Masked && Stop == b.Stop &&
                Value.Samples == b.Value.Samples && Near(Value.World,b.Value.World) &&
                Math.Abs(Value.Bottom-b.Value.Bottom) <= 0.02 && Math.Abs(Value.Slope-b.Value.Slope) <= 0.1;
        }
    }

    internal enum Terminal { Pending, Complete, Unreadable, Oversized }

    internal sealed class Fit
    {
        public StandingTrace Trace = new StandingTrace();
        public double Heading;
        public long Digest;
        public int Rectangles;
        public Terminal State;

        public Reading Evaluate(StructureDef source, float offset)
        {
            Bits.Need(State == Terminal.Complete && Trace.Checks.Count <= Rectangles,"Incomplete terrain cache");
            // A lower trial can encounter an earlier obstruction. Validate a
            // shortened prefix at its actual fill height before trusting it.
            if (offset != 0 && Trace.Checks.Count < Rectangles) Evaluate(source,0);
            var d = Copy(source,offset);
            var s = new Standing { Footprint = PieceStand.FootprintAt(d,Vector2D.Zero,Heading) };
            PieceStand.Finish(d,Vector2D.Zero,Heading,Trace.Ground,Trace.Up,Trace.Forward,Trace.Right,Trace.Fit,ref s,offset);
            int i = 0;
            Vector3D? peak = null;
            if (s.Failure == null && d.Piece.HasStatic)
            {
                foreach (var x in Trace.Checks)
                {
                    i++;
                    s.Samples += x.Count;
                    if (PieceStand.Small(d.Piece.Box.Min.Y,x.High,x.Lowest,ref s))
                    {
                        peak = x.Peak;
                        break;
                    }
                }
                Bits.Need(peak.HasValue || i == Rectangles,"Cache prefix ended without obstruction");
                if (offset == 0) Bits.Need(i == Trace.Checks.Count,"Cache extends past obstruction");
            }
            return Reading.From(s,d,Trace,i,peak);
        }

        public static StructureDef Copy(StructureDef d, float offset)
        {
            return new StructureDef { Piece = d.Piece, GroundOffset = offset, MinimumBurial = d.MinimumBurial,
                MaxSlope = d.MaxSlope, MaxHeightVariation = d.MaxHeightVariation };
        }
    }

    internal sealed class Job
    {
        private readonly StandingPreview _job;
        private readonly StructureDef _source;
        private readonly int _setup;
        internal readonly Meter Map;
        internal readonly Fit Result = new Fit();
        internal int Ticks, Reductions, PeakCalls, PeakReductions;
        internal Reading Fresh;

        internal Job(Meter map, StructureDef d, Vector3D site, Vector3D facing, Basis supplied = null, int priorCalls = 0)
        {
            Map = map;
            _source = d;
            var frame = new MapFrame(map,site);
            Result.Heading = supplied == null ? Basis.Turn(frame,facing) : supplied.Heading;
            _job = new StandingPreview(map,frame,d,Result.Heading);
            _setup = map.Calls + priorCalls;
            if (supplied != null)
            {
                Bits.Need(supplied.Origin == frame.Origin && map.SampleStep == supplied.Step);
                var t = _job.Capture;
                t.FixedAxes = true;
                t.Ground = supplied.Ground;
                t.Up = supplied.Up;
                t.Right = supplied.Right;
                t.Forward = supplied.Forward;
            }
            BoundingBox box;
            int index = 0;
            while (d.Piece.HasStatic && PieceStand.NextSmall(d.Piece,ref index,out box)) Result.Rectangles++;
        }

        internal bool Advance()
        {
            int start = Ticks == 0 ? _setup : 0, calls = 500 - start, reductions = 500;
            Ticks++;
            bool done;
            try { done = _job.Advance(ref calls,ref reductions); }
            catch { Result.State = Terminal.Unreadable; throw; }
            Reductions += 500 - reductions;
            PeakReductions = Math.Max(PeakReductions,500-reductions);
            PeakCalls = Math.Max(PeakCalls,500-calls);
            if (!done) return false;
            string failure = _job.Result.Value.Failure;
            if (failure != null && failure.Contains("terrain samples"))
            {
                Result.State = Terminal.Oversized;
                throw new InvalidOperationException(failure);
            }
            if (_job.Trace == null)
            {
                Result.State = Terminal.Unreadable;
                throw new InvalidOperationException(failure ?? "Incomplete");
            }
            Result.Trace = _job.Trace;
            Result.Digest = Map.Digest;
            Result.State = Terminal.Complete;
            Fresh = Reading.From(_job.Result.Value,_source,_job.Trace,_job.Trace.Checks.Count,_job.Trace.Obstruction);
            return true;
        }
    }
}
