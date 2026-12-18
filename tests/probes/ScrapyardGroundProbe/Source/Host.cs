using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Game.Directing;
using VRage.Game.ModAPI;
using VRage.ModAPI;

namespace GroundProbe
{
    internal sealed class HostWorld
    {
        private LiveTarget _target;
        private GameDirectorWorld _world;
        private readonly List<MyPlanet> _bodies = new List<MyPlanet>();
        public Action<string> Log;
        public void Setup(int choice)
        {
            _world = new GameDirectorWorld(Log);
            _target = new LiveTarget(_world);
            var bodies = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(bodies,e => e is MyPlanet);
            foreach (var e in bodies) if (!e.MarkedForClose) _bodies.Add((MyPlanet)e);
            _bodies.Sort((x,y) => y.AverageRadius.CompareTo(x.AverageRadius));
            if (choice == 0 || choice == 3)
                Fixtures.RequireMap(_bodies.Count == 0 ? 0 : _bodies[0].AverageRadius,
                    _bodies.Count == 0 ? 0 : _bodies[_bodies.Count-1].AverageRadius);
        }

        public void Pin(int index) => _target.Pin(index);

        public Snapshot Select(int row, bool fresh)
        {
            if (row >= Fixtures.Live) return _target.Read(Fixtures.Fixture(row),fresh);
            bool second = (row >= 10 && row < 20) || row == 24;
            if (_bodies.Count == 0 || (second && _bodies[0].AverageRadius <= _bodies[_bodies.Count-1].AverageRadius))
                throw new InvalidOperationException("Need two distinct planet radii");
            var body = _bodies[second ? _bodies.Count-1 : 0];
            Log("fixture=" + row + " body=" + body.EntityId + " radius=" + body.AverageRadius +
                " step=" + GroundSamples.StepFor(body.AverageRadius));
            return Fixtures.Remote(body,row);
        }

        public bool Current() => _target == null || _target.Current();
        public string Loss() => _target?.Loss;
        public void Clear() => _target?.Clear();
        public void Close()
        {
            _bodies.Clear();
            _target?.Clear(); _target = null;
            _world?.Unload(); _world = null;
        }
    }

    internal sealed class Host
    {
        private Schedule _book;
        private Work _work;
        public Action<int> Setup = null;
        public Func<string> Loss = null;
        public Action Clear, Cleanup;
        public Action<int> Pin = null;
        private int _pin;
        private void Ready()
        {
            _pin = -1;
            var ready = _last.Reply(Op.Ready);
            ready.Session = _book.Session;
            Send(_owner,Wire.Encode(ready));
        }
        private ulong _owner;
        private object _player;
        private int _idle, _waitingJobs, _overlap;
        private int _waitingCalls, _overlapCalls;
        private double _waitingMs, _overlapMs;
        private readonly Stopwatch _wait = new Stopwatch();
        private double _workMs, _queueMs;
        private int _setupCalls;
        private void Compete(bool overlap)
        {
            // A director-style anchor job on an independent budget.
            var watch = Stopwatch.StartNew();
            var target = _work.Target;
            var terrain = Terrain(target.Planet);
            var anchor = new RolledSlot { Slot = new SlotDef() };
            anchor.Pieces.Add(new RolledPiece { Structure = Fixtures.Box(95,2,95,true) });
            var plan = new PlanJob(new RolledCluster { Theme = new ThemeDef(), Anchor = anchor },
                terrain,target.Site);
            Bits.Need(plan.Step(500) == PlanState.Planned && terrain.Calls <= 500,"Companion exceeded budget");
            if (overlap)
            {
                _overlap++;
                _overlapCalls += terrain.Calls;
                _overlapMs += watch.Elapsed.TotalMilliseconds;
            }
            else
            {
                _waitingJobs++;
                _waitingCalls += terrain.Calls;
                _waitingMs += watch.Elapsed.TotalMilliseconds;
            }
        }
        private bool _checking;
        private Packet _last;
        public Action<ulong,byte[]> Send;
        public Action<string> Log;
        public Func<ulong,object> Authorized;
        public Func<int,bool,Snapshot> Pick = null;
        public Func<long,Meter> Terrain = null;
        public Func<bool> StillBound = null;
        public bool Running => _book != null;

        private bool Current() => _player != null && Authorized(_owner) == _player &&
            StillBound();

        public void Close()
        {
            _book = null;
            _work = null;
            _player = null;
            _last = null;
            _checking = false;
            Cleanup?.Invoke();
        }

        public void Fail(string reason)
        {
            if (!Running) return;
            // Before Ready there is no timed row. Name the fixture being
            // pinned, even in a combined run whose schedule starts on a map.
            string context = _pin >= 0 ? "run=" + _book.Run + " side=server stage=pin fixture=" + _pin +
                " name=" + Fixtures.Names[_pin] :
                _book.Context("server",_work?.Pending == null ? "wait" : "work");
            Log("host stopped " + context + " waitTicks=" + _idle + " reason=" + (Loss?.Invoke() ?? reason));
            try
            {
                if (_last != null && _book != null && Authorized(_owner) == _player)
                {
                    var p = _last.Reply(Op.Error);
                    p.Session = _book.Session;
                    Send(_owner,Wire.Encode(p));
                }
            }
            finally { Close(); }
        }

        public void Receive(ulong sender, Packet p)
        {
            if (p == null || sender == 0) return;
            object player = Authorized(sender);
            if (player == null) return;
            if (p.Action == Op.Start && p.Row <= 3 && p.Step == 0 && p.Serial == 0 && p.Revision == 0)
            {
                if (Running)
                {
                    var busy = p.Reply(Op.Busy);
                    busy.Session = Guid.NewGuid();
                    Send(sender,Wire.Encode(busy));
                    return;
                }
                _owner = sender; _player = player;
                _book = new Schedule(p.Run,Guid.NewGuid(),p.Row);
                _last = p;
                _idle = 0;
                _pin = -1;
                Setup?.Invoke(p.Row);
                _work = new Work(Terrain) { Select = Pick, Current = Current, Log = Log };
                _work.Prepare(_book.Loaded);
                _waitingJobs = _overlap = _waitingCalls = _overlapCalls = 0;
                _waitingMs = _overlapMs = 0;
                if (p.Row != 0 && Pin != null) _pin = 0;
                else Ready();
                return;
            }
            if (!Running || sender != _owner || player != _player || p.Run != _book.Run) return;
            if (p.Action == Op.Stop && p.Session == Guid.Empty && _book.Serial == 0 && _last.Action == Op.Start)
            {
                Close();
                return;
            }
            if (p.Session != _book.Session) return;
            if (p.Action == Op.Stop)
            {
                // A cancellation can cross a delivery, but never a session boundary.
                if (p.Serial == _book.Serial+1 && p.Revision == p.Row+1 &&
                    (p.Row == _book.Row || p.Row == _book.Row-1)) Close();
                return;
            }
            if (_pin >= 0 || _work.Pending != null) return;
            bool retry = _checking && p.Step == 0 && p.Mode == Arm.D && !_book.Fallback && p.Action == Op.Retry;
            if (!retry && p.Action != (_checking ? Op.Check : _book.Local ? Op.Local : Op.Ask)) return;
            if (p.Fallback != _book.Fallback || !_book.Accept(p)) return;
            _last = p;
            _idle = 0;
            if (p.Step != 0 && p.Offset != Fixtures.Offset(p.Row,p.Step,_work.Target.Def.GroundOffset))
                throw new InvalidOperationException("Stale draft");
            _wait.Restart();
            _setupCalls = 0;
            _workMs = _queueMs = 0;
            _work.Begin(p);
        }

        internal static byte[] Pack(Packet r)
        {
            if (r.Action != Op.Result || r.Step != 0 || r.Fallback || r.Mode != Arm.C)
                return Wire.Encode(r);
            var t = r.Data.Cache.Trace;
            int count = t.Count;
            try
            {
                // Capture places the pivot, corners and extrema first.
                int required = Math.Min(7,count);
                while (true)
                {
                    try { return Wire.Encode(r); }
                    catch (InvalidOperationException)
                    {
                        if (t.Count <= required) break;
                        t.Count = Math.Max(required,t.Count-8);
                    }
                }
            }
            finally { t.Count = count; }
            r.Fallback = true;
            return Wire.Encode(r);
        }

        public void Tick()
        {
            if (!Running) return;
            if (++_idle >= 600) { Fail("Server timeout"); return; }
            if (_player == null || Authorized(_owner) != _player) { Fail("Server access or player lost"); return; }
            if (!StillBound()) { Fail("Server binding lost"); return; }
            if (_pin >= 0)
            {
                Pin(_pin);
                if (++_pin == Fixtures.Names.Length) Ready();
                return;
            }
            if (_book.Row == 28 && _checking && _work.Pending == null)
            {
                Compete(false);
                return;
            }
            if (_work.Pending == null) return;
            int ahead = _work.Line.Ticks;
            var slice = Stopwatch.StartNew();
            Packet result = _work.Tick();
            if (_work.Line.Ticks != ahead) _queueMs = _wait.Elapsed.TotalMilliseconds;
            else _workMs += slice.Elapsed.TotalMilliseconds;
            // Run after the reference slice and outside the fit stopwatch.
            if (_book.Row == 28 && _last.Action == Op.Check) Compete(true);
            if (result == null) return;
            result.Calls += _setupCalls;
            byte[] data;
            try { data = Pack(result); }
            catch (InvalidOperationException)
            {
                if (result.Action != Op.Result || result.Mode != Arm.D || result.Step != 0 || result.Fallback) throw;
                var fallback = _last.Reply(Op.Retry);
                fallback.Fallback = true;
                Log("D encoding fallback " + _book.Context("server","encode") + " calls=" + result.Calls);
                _setupCalls = result.Calls;
                _work.Begin(fallback);
                return;
            }
            if (result.Fallback) _book.Fallback = true;
            bool check = _last.Action == Op.Check;
            Log("server run=" + _book.Run + " seq=" + result.Serial + " row=" + result.Row + " step=" + result.Step +
                " action=" + _last.Action + " arm=" + result.Mode + " bytes=" + data.Length + " queued=" +
                result.Queue + " queueMs=" + _queueMs.ToString("F4",CultureInfo.InvariantCulture) +
                " workMs=" + _workMs.ToString("F4",CultureInfo.InvariantCulture) + " queueCalls=" + _work.Line.Calls + " queueReductions=" + _work.Line.Reductions +
                " calls=" + result.Calls + " reductions=" + result.Reductions + " digest=" + result.Digest +
                " result=" + result.Hash + " fallback=" + result.Fallback);
            _checking = !check;
            if (check)
            {
                if (_book.Step == 7) Clear?.Invoke();
                if ((_book.Step == 0 || _book.Step == 7) && _work.Target.Evidence != null)
                    Log(_work.Target.Evidence.Record(result));
                if (_book.Row == 28)
                {
                    Bits.Need(_overlap == _work.Age && _overlap > 0,"Missing director overlap");
                    Log("director run=" + _book.Run + " row=28 waitJobs=" + _waitingJobs +
                        " waitCalls=" + _waitingCalls + " waitWorkMs=" + Bits.Number(_waitingMs) +
                        " overlap=" + _overlap + " companionCalls=" + _overlapCalls +
                        " companionMs=" + Bits.Number(_overlapMs) + " fitTicks=" + _work.Age +
                        " fitCalls=" + result.Calls + " fitMs=" + Bits.Number(_workMs));
                }
                _book.Advance();
                if (!_book.Done) _work.Prepare(_book.Loaded);
            }
            _idle = 0;
            Send(_owner,data);
            if (_book.Done) Close();
        }
    }
}
