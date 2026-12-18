using System;
using System.Diagnostics;
using System.Globalization;
using Scrapyard.Engine.Planning;
using VRageMath;

namespace GroundProbe
{
    internal sealed class Guest
    {
        public Action<byte[]> Send;
        public Action<string> Log, Notice;
        public Func<long,Meter> Map;
        public Func<bool> Access;
        public Action<Snapshot> Bind;
        public Func<bool> Current;
        public Func<string> Loss = null;
        public Action Unbind;
        private Schedule _book;
        private Packet _sent, _reply;
        private readonly Sink _sink = new Sink();
        private int _wait, _tick, _issued, _size, _elapsedTicks, _draft, _failures, _fallbacks;
        private int _guestCalls, _guestReductions;
        private long _digest;
        private Guid _run;
        private Meter _replay;
        private int _priorCalls;
        private Snapshot _snapshot;
        private Fit _cache;
        private float _start, _offset;
        private Reading _value;
        private Job _job, _derived;
        private readonly Stopwatch _clock = new Stopwatch();
        private double _elapsed, _peak, _frame;
        private bool _timing;
        private int _idleControl;
        private double _idlePeak;
        public bool Running => _sent != null || _book != null;
        public int Failures => _failures;

        public void Start(int choice)
        {
            if (Running || !Access()) return;
            _failures = _fallbacks = _idleControl = 0;
            _idlePeak = 0;
            _run = Guid.NewGuid();
            Issue(new Packet { Action = Op.Start, Row = choice, Run = _run });
        }

        public void Close(string why, string detail = null)
        {
            if (Running)
            {
                string context = _book == null ? "run=" + _run + " side=guest stage=start" :
                    _book.Context("guest",_job != null ? "sampling" : _derived != null ? "derived" :
                        _sent != null ? _sent.Action.ToString() : "dispatch");
                Log("guest end " + why + " " + context + " errors=" + _failures + " fallbacks=" + _fallbacks +
                    " waitTicks=" + _wait + " actionTicks=" + (_timing ? _tick-_issued : 0) +
                    " detail=" + (Loss?.Invoke() ?? detail ?? "none"));
                try
                {
                    if (Access())
                    {
                        if (_book != null && !_book.Done) Send(Wire.Encode(_book.Make(Op.Stop)));
                        else if (_book == null && _sent != null && _sent.Action == Op.Start)
                            Send(Wire.Encode(_sent.Reply(Op.Stop)));
                    }
                }
                finally
                {
                    _timing = false;
                    _sink.Change(null);
                    _inspect = null;
                    _replay = null;
                    _value = null;
                    _book = null;
                    _sent = _reply = null;
                    _job = _derived = null;
                    _cache = null; _snapshot = null;
                    Unbind();
                    Notice(why + " | failures " + _failures + " | fallback " + _fallbacks);
                }
            }
        }

        private void Issue(Packet p)
        {
            _sent = p;
            _wait = 0;
            byte[] data = Wire.Encode(p);
            if (_timing) _size += data.Length;
            Send(data);
        }

        public void Receive(Packet p, int bytes)
        {
            if (p != null && p.Action == Op.Error && _book != null && p.Run == _book.Run && p.Session == _book.Session)
            { Close("Server invalidated trial. Check server Keen log."); return; }
            if (_sent == null || _reply != null || p == null || p.Run != _sent.Run || !Access()) return;
            if (p.Action == Op.Error && (_book == null || p.Session == _book.Session))
            { Close("Server invalidated trial. Check server Keen log."); return; }
            if (_sent.Action == Op.Start)
            {
                if (p.Serial != 0 || p.Row != _sent.Row || (p.Action != Op.Ready && p.Action != Op.Busy)) return;
            }
            else if (!_sent.Matches(p) ||
                p.Action != (_sent.Action == Op.Check || _sent.Action == Op.Local ? Op.Next : Op.Result)) return;
            _reply = p;
            if (_timing) _size += bytes;
        }

        private void Dispatch(Op op)
        {
            var p = _book.Make(op);
            p.Offset = _offset;
            if (op == Op.Check)
            {
                p.Hash = _value.Hash;
                p.Digest = _digest;
            }
            Issue(p);
        }

        private void Begin()
        {
            if (_book.Done) { Close("Probe complete"); return; }
            if (_book.Step == 0)
            {
                Unbind();
                _snapshot = null;
                _value = null;
                _cache = null;
                _start = 0;
                if (_book.Row < Fixtures.Live || (_book.Row-Fixtures.Live) % 32 == 0)
                    Notice("Trial " + (_book.Row+1) + "/" + _book.End);
            }
            _guestCalls = _guestReductions = _size = 0;
            _digest = 0;
            _priorCalls = 0;
            _replay = null;
            _peak = _frame = 0;
            _timing = true;
            _issued = _tick;
            _clock.Restart();
            _offset = _book.Step == 0 ? 0 : Fixtures.Offset(_book.Row,_book.Step,_start);
            if (_book.Local)
            {
                _value = _cache.Evaluate(_snapshot.Def,_offset);
                _draft = _sink.Change(_value);
                FinishTiming();
                Dispatch(Op.Local);
            }
            else Dispatch(Op.Ask);
        }

        private void FinishTiming()
        {
            Bits.Need(Access(),"Guest access lost");
            Bits.Need(Current(),"Guest binding lost");
            _clock.Stop();
            _elapsed = _clock.Elapsed.TotalMilliseconds;
            _elapsedTicks = _tick - _issued;
            _timing = false;
        }

        private void Record(Packet p)
        {
            var s = _value.Value;
            Log(string.Format(CultureInfo.InvariantCulture,
                "sample run={0} row={1} step={2} arm={3} loaded={4} fallback={5} ms={6:F4} ticks={7} bytes={8} queue={9} server={10} guest={11} reductions={12} peakMs={13:F4} frameMs={14:F4} offset={15:R} samples={16} stop={17} rule={18} masked={19} low={20:R} high={21:R} slope={22:R} bottom={23:R} hash={24} digest={25}",
                _book.Run,_book.Row,_book.Step,_book.Mode,_book.Loaded,_book.Fallback,_elapsed,_elapsedTicks,_size,p.Queue,
                _priorCalls + p.Calls,_guestCalls,_guestReductions,_peak,_frame,_offset,s.Samples,_value.Stop,_value.Rule,_value.Masked,
                s.Low,s.High,s.Slope,s.Bottom,_value.Hash,_digest));
        }

        private void Compare(Packet p)
        {
            bool correct = p.Hash == _value.Hash && (_digest == 0 || p.Digest == _digest);
            if (p.Row == 23 || p.Row == 24)
                correct &= _value.Rule == (p.Step < 6 && p.Step % 2 == 0 ? 4 : 0);
            if (p.Row == 22 || p.Row == 28) correct &= _value.Value.Samples == 99856;
            if (p.Row >= 25 && p.Row <= 27) correct &= _book.Fallback;
            else if (p.Row < Fixtures.Live && _book.Fallback) correct = false;
            if (!correct)
            {
                _failures++;
                Log("FAIL " + _book.Context("guest","check") + " expected=" + p.Hash + " actual=" +
                    _value.Hash + " referenceDigest=" + p.Digest + " actualDigest=" + _digest + " prefix=" + _replay?.Replay());
            }
            if (p.Step == 0 && p.Mode == Arm.D && !_book.Fallback && p.Row < 20)
            {
                _derived = new Job(Map(_snapshot.Planet),Fit.Copy(_snapshot.Def,0),_snapshot.Site,_snapshot.Facing);
                return;
            }
            _book.Advance();
            if (_book.Step == 0)
            {
                _sink.Change(null);
                Unbind();
            }
        }

        private void Retry(string reason)
        {
            Log("B fallback " + _book.Context("guest","inspect") + " reason=" + reason);
            _priorCalls += _inspect.Calls;
            if (_job != null)
            {
                _guestCalls += _job.Map.Calls;
                _guestReductions += _job.Reductions;
            }
            _job = null;
            Dispatch(Op.Retry);
        }

        private void OnData(Packet p)
        {
            var s = p.Data;
            if (p.Fallback && !_book.Fallback) { _book.Fallback = true; _fallbacks++; }
            if (_book.Step == 0)
            {
                _snapshot = s;
                Unbind();
                Bind(s);
                _offset = _start = s.Def.GroundOffset;
                if (!_book.Fallback && p.Mode == Arm.D)
                {
                    try
                    {
                        Meter map;
                        try { map = p.Row == 25 ? null : Map(s.Planet); }
                        catch (Exception ex) { Retry("missing provider " + ex.Message); return; }
                        if (map == null) { Retry("missing provider"); return; }
                        if (p.Row == 26 || p.Row == 27)
                        {
                            double radius = p.Row == 26 ? map.Nominal : map.Inner;
                            map = new Meter(new Sphere { Centre = map.Centre, Radius = radius,
                                SampleStep = map.SampleStep }) { Centre = map.Centre, Planet = true };
                        }
                        if (map.Planet)
                        {
                            string mismatch;
                            try { mismatch = s.Frame.Mismatch(map); }
                            finally { _guestCalls += map.Calls; }
                            if (mismatch != null) { Retry(mismatch); return; }
                        }
                        if (p.Row >= 25 && p.Row <= 27) { _failures++; throw new InvalidOperationException("Fault not detected"); }
                        _job = new Job(Map(s.Planet),Fit.Copy(s.Def,0),s.Site,s.Facing,s.Frame,_guestCalls);
                        return;
                    }
                    catch (Exception ex) { Retry(ex.Message); return; }
                }
                if (!_book.Fallback && p.Mode == Arm.C)
                {
                    _cache = s.Cache;
                    _digest = _cache.Digest;
                    _value = _cache.Evaluate(s.Def,_offset);
                    Bits.Need(_value.Hash == p.Hash);
                }
                else _value = s.Answer;
            }
            else _value = s.Answer;
            Bits.Need(p.Offset == _offset && _value != null);
            if (p.Step == 7)
            {
                bool written = _sink.Deliver(_draft,_offset,p,Current() && Access());
                FinishTiming();
                Log("sink run=" + _run + " row=" + p.Row + " write=" + written + " review=" + _sink.Review);
                if (written != _value.Valid || _sink.Review) _failures++;
            }
            else { _draft = _sink.Change(_value); FinishTiming(); }
            Record(p);
            Dispatch(Op.Check);
        }

        public void Tick(double frameMs)
        {
            _tick++;
            if (!Running) return;
            if (!Access()) { Close("Access lost. Check client log."); return; }
            if (!Current()) { Close("Binding lost. Check client log."); return; }
            if (_timing)
            {
                _frame = Math.Max(_frame,frameMs);
                if (_tick-_issued >= 600) { _failures++; Close("Action timeout. Check client log."); return; }
            }
            if (_derived != null)
            {
                if (!_derived.Advance()) return;
                var r = _derived.Result.Evaluate(_snapshot.Def,_offset);
                Log("derived run=" + _run + " row=" + _book.Row + " calls=" + _derived.Map.Calls + " digest=" + _derived.Result.Digest +
                    " heightDelta=" + Math.Abs(r.Value.Bottom-_value.Value.Bottom) +
                    " tiltDelta=" + Math.Abs(r.Value.Slope-_value.Value.Slope) +
                    " positionDelta=" + Vector3D.Distance(r.Value.World.Translation,_value.Value.World.Translation));
                _derived = null;
                _book.Advance();
                return;
            }
            if (_job != null) { AdvanceJob(); return; }
            if (_sent == null)
            {
                if (_book.Row == 22 && _idleControl < 399)
                {
                    _idlePeak = Math.Max(_idlePeak,frameMs);
                    if (++_idleControl == 399) Log("idle run=" + _run + " frames=399 peakMs=" + _idlePeak.ToString(CultureInfo.InvariantCulture));
                    return;
                }
                Begin();
                return;
            }
            if (++_wait >= 600) { _failures++; Close("Network timeout. Check client log."); return; }
            if (_reply == null) return;
            var response = _reply;
            Op action = _sent.Action;
            if (response.Action == Op.Busy) { Close("Busy"); return; }
            _sent = _reply = null;
            if (action == Op.Start) { _book = new Schedule(response.Run,response.Session,response.Row); return; }
            if (action == Op.Check) { Compare(response); return; }
            if (action == Op.Local) { Record(response); Dispatch(Op.Check); return; }
            if (response.Step == 0) _inspect = response;
            var watch = Stopwatch.StartNew();
            OnData(response);
            if (_job != null) AdvanceJob(watch);
        }

        private void AdvanceJob(Stopwatch first = null)
        {
            if (_job != null)
            {
                var timer = first ?? Stopwatch.StartNew();
                bool done;
                try { done = _job.Advance(); }
                catch (Exception ex) { Retry(ex.Message); return; }
                _peak = Math.Max(_peak,timer.Elapsed.TotalMilliseconds);
                if (!done) return;
                _replay = _job.Map;
                _cache = _job.Result;
                _guestCalls += _job.Map.Calls;
                _guestReductions += _job.Reductions;
                _digest = _cache.Digest;
                _job = null;
                _value = _cache.Evaluate(_snapshot.Def,_offset);
                _draft = _sink.Change(_value);
                FinishTiming();
                Record(_inspect);
                Dispatch(Op.Check);
                return;
            }
        }

        private Packet _inspect;
    }
}
