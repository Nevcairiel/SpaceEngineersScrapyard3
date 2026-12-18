using System;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using VRageMath;

namespace GroundProbe
{
    // One deterministic schedule on both ends. Only the server chooses fixture inputs.
    internal sealed class Schedule
    {
        public int Row, Step, Serial;
        public readonly int End;
        public readonly Guid Run, Session;
        public bool Fallback;
        public Schedule(Guid run, Guid session, int choice)
        {
            Bits.Need(choice >= 0 && choice <= 3);
            Run = run;
            Session = session;
            Row = choice == 1 || choice == 2 ? Fixtures.Live : 0;
            End = choice == 0 ? Fixtures.Live : choice == 2 ? Fixtures.Live + 32 : Fixtures.End;
        }

        public string Context(string side, string stage) =>
            "run=" + Run + " side=" + side + " row=" + Row + " step=" + Step + " arm=" + Mode +
            " stage=" + stage + (Row < Fixtures.Live || Done ? "" : " fixture=" + Fixtures.Fixture(Row));

        public bool Loaded => Fixtures.Loaded(Row);
        public Arm Mode => Fixtures.Mode(Row);
        public bool Local => !Fallback && Fixtures.Local(Step,Mode);
        public bool Done => Row >= End;
        public Packet Make(Op action)
        {
            return new Packet { Run = Run, Session = Session, Row = Row, Step = Step, Serial = ++Serial,
                Mode = Mode, Loaded = Fixtures.Loaded(Row), Revision = Row+1, Action = action, Fallback = Fallback };
        }
        public bool Accept(Packet p)
        {
            if (Done || p == null || p.Run != Run || p.Session != Session || p.Row != Row || p.Step != Step ||
                p.Serial != Serial+1 || p.Mode != Mode || p.Loaded != Fixtures.Loaded(Row) || p.Revision != Row+1)
                return false;
            Serial++;
            return true;
        }
        public void Advance()
        {
            if (Row == 22 || Row == 28 || Step == 7) { Row++; Step = 0; Fallback = false; }
            else Step++;
        }
    }

    internal sealed class Backlog
    {
        private Job _head;
        private int _waiting;
        public int Ticks, Calls, Reductions;
        internal bool Admit(int ahead)
        {
            if (ahead < 0 || ahead >= 8) return false;
            _waiting = ahead;
            Ticks = Calls = Reductions = 0;
            _head = null;
            return true;
        }
        internal bool Pump()
        {
            if (_waiting == 0) return true;
            if (_head == null)
                _head = new Job(new Meter(new Plane()),Fixtures.Box(110,1,110,true),Vector3D.Up*300,Vector3D.Forward);
            Ticks++;
            if (_head.Advance())
            {
                Bits.Need(_head.Fresh.Value.Samples == 530);
                Calls += _head.Map.Calls;
                Reductions += _head.Reductions;
                _head = null;
                _waiting--;
            }
            return false;
        }
    }

    // No interface to the system clipboard. Only the fresh server reply can
    // supply the value, and even a local rejection gets a server recheck.
    internal sealed class Sink
    {
        public Reading Display;
        public int Writes;
        public float Last;
        public bool Review;
        private int _draft;
        public int Change(Reading r) { Display = r; Review = false; return ++_draft; }
        public bool Deliver(int draft, float requested, Packet p, bool current)
        {
            if (!current || draft != _draft || p.Action != Op.Result || p.Step != 7 ||
                p.Offset != requested || p.Data == null || p.Data.Answer == null) return false;
            var fresh = p.Data.Answer;
            Review = p.Changed || Display == null || !Display.Same(fresh);
            Display = fresh;
            _draft++;
            if (Review || !fresh.Valid) return false;
            Last = p.Offset;
            Writes++;
            return true;
        }
    }

    internal sealed class Work
    {
        private readonly Func<long,Meter> _terrain;
        private Job _job;
        public readonly Backlog Line = new Backlog();
        public Snapshot Target;
        public Fit Saved;
        private StructureDef _original;
        public Packet Pending;
        public int Age;
        private bool _initialised, _cache, _baseline;
        private long _zeroDigest;
        private Meter _zeroMap;
        private int _extraCalls, _extraReductions, _witnessCalls;
        public Action<string> Log;
        public Func<int,bool,Snapshot> Select;
        public Func<bool> Current;
        public Work(Func<long,Meter> terrain) { _terrain = terrain; }

        public void Begin(Packet p)
        {
            Bits.Need(Pending == null);
            Pending = p;
            Age = 0;
            _job = null;
            _initialised = false;
            _cache = _baseline = false;
            _witnessCalls = _extraCalls = _extraReductions = 0;
            if (p.Action == Op.Check || p.Action == Op.Retry) Bits.Need(Line.Admit(0));
        }

        // Reserve the competing jobs before the guest is released to dispatch,
        // including the local arms. Pump them at the next request or barrier.
        public void Prepare(bool loaded)
        {
            Bits.Need(Line.Admit(loaded ? 7 : 0));
        }

        public Packet Tick()
        {
            var p = Pending;
            Bits.Need(p != null && Current(),"Server binding lost");
            Bits.Need(++Age < 580,"Server work timeout at 580 ticks");
            if (!Line.Pump()) return null;
            var reply = p.Reply(Op.Result);
            reply.Queue = Line.Ticks;
            reply.Fallback = p.Fallback || p.Action == Op.Retry;
            bool check = p.Action == Op.Check;
            bool inspect = p.Step == 0;
            if (!_initialised)
            {
                _initialised = true;
                if (inspect && p.Action == Op.Ask)
                {
                    Saved = null;
                    _original = null;
                    Target = Select(p.Row,true);
                }
                else if (!check && p.Row >= Fixtures.Live && p.Step == 7)
                {
                    var refreshed = Select(p.Row,false);
                    Bits.Need(SameGeometry(Target,refreshed),"Copy geometry, mapping or settings changed");
                    Target = refreshed;
                }
                Bits.Need(Target != null && Current());
                if (p.Action == Op.Local)
                {
                    // This is an untimed synchronization barrier after a local action.
                    reply.Action = Op.Next;
                    Pending = null;
                    return reply;
                }
                if (!check && inspect && p.Mode == Arm.D && !reply.Fallback)
                {
                    var meter = _terrain(Target.Planet);
                    var frame = Basis.Read(meter,Target.Site,Target.Facing);
                    if (Target.Planet == -1 || Target.Planet == -2 || frame.FindWitnesses(meter,Target.Site))
                    {
                        Target.Frame = frame;
                        reply.Data = Target;
                        reply.Offset = Target.Def.GroundOffset;
                        reply.Calls = meter.Calls;
                        Pending = null;
                        return reply;
                    }
                    _witnessCalls = meter.Calls;
                    Log("inconclusive witnesses run=" + p.Run + " side=server stage=inspect row=" + p.Row + " step=0 arm=D calls=" + meter.Calls);
                    reply.Fallback = p.Fallback = true;
                    // Defer the fit to keep setup inside the surface budget.
                    _initialised = false;
                    p.Action = Op.Retry;
                    return null;
                }
                _cache = inspect && !check && p.Mode != Arm.A;
                if (check || inspect || p.Mode == Arm.A || p.Step == 7)
                {
                    _baseline = check && inspect && p.Digest != 0 && Target.Def.GroundOffset != 0;
                    float offset = _cache || _baseline ? 0 : Fixtures.Offset(p.Row,p.Step,Target.Def.GroundOffset);
                    _job = new Job(_terrain(Target.Planet), Fit.Copy(Target.Def,offset),Target.Site,Target.Facing);
                }
            }

            reply.Offset = Fixtures.Offset(p.Row,p.Step,Target.Def.GroundOffset);
            if (_job == null && _extraCalls != 0)
                _job = new Job(_terrain(Target.Planet),Fit.Copy(Target.Def,reply.Offset),Target.Site,Target.Facing);
            if (_job != null)
            {
                if (!_job.Advance()) return null;
                if (_baseline)
                {
                    _zeroDigest = _job.Result.Digest;
                    _zeroMap = _job.Map;
                    _extraCalls = _job.Map.Calls;
                    _extraReductions = _job.Reductions;
                    _baseline = false;
                    _job = null;
                    return null;
                }
                reply.Calls = _witnessCalls + _extraCalls + _job.Map.Calls;
                reply.Reductions = _extraReductions + _job.Reductions;
                reply.Digest = _extraCalls > 0 ? _zeroDigest : _job.Result.Digest;
                if (_cache)
                {
                    Saved = _job.Result;
                    // Live refresh replaces Target with an independent snapshot.
                    _original = Target.Def;
                }
            }
            var value = _job == null || _cache ? Saved.Evaluate(_original,reply.Offset) : _job.Fresh;
            reply.Hash = value.Hash;
            if (check)
            {
                reply.Action = Op.Next;
                if (p.Hash != reply.Hash) Log("verdict mismatch run=" + p.Run + " arm=" + p.Mode + " side=server stage=check row=" + p.Row + " step=" + p.Step);
                if (inspect && p.Digest != 0 && p.Digest != reply.Digest)
                    Log("ordered terrain mismatch run=" + p.Run + " arm=" + p.Mode + " side=server stage=check step=0 row=" + p.Row + " prefix=" + (_extraCalls > 0 ? _zeroMap : _job.Map).Replay());
            }
            else
            {
                if (p.Step == 7 && Saved != null)
                    reply.Changed = !Saved.Evaluate(_original,reply.Offset).Same(value);
                Target.Cache = Saved;
                Target.Answer = value;
                Target.Drawing = (_job == null ? Saved : _job.Result).Trace;
                reply.Data = Target;
            }
            Bits.Need(Current());
            Pending = null;
            return reply;
        }

        public static bool SameGeometry(Snapshot a, Snapshot b)
        {
            if (a.Reference != b.Reference || a.Planet != b.Planet || !Reading.Near(a.World,b.World) ||
                a.Def.Piece.HasStatic != b.Def.Piece.HasStatic || a.Def.MaxSlope != b.Def.MaxSlope ||
                a.Def.MaxHeightVariation != b.Def.MaxHeightVariation || a.Def.MinimumBurial != b.Def.MinimumBurial ||
                a.Def.GroundOffset != b.Def.GroundOffset) return false;
            var x = a.Def.Piece.Box;
            var y = b.Def.Piece.Box;
            if ((x.Min-y.Min).Length() > 0.02 || (x.Max-y.Max).Length() > 0.02) return false;
            if (!a.Def.Piece.HasStatic) return true;
            int i = 0, j = 0;
            while (PieceStand.NextSmall(a.Def.Piece,ref i,out x))
                if (!PieceStand.NextSmall(b.Def.Piece,ref j,out y) ||
                    (x.Min-y.Min).Length() > 0.02 || (x.Max-y.Max).Length() > 0.02) return false;
            return !PieceStand.NextSmall(b.Def.Piece,ref j,out y);
        }
    }
}
