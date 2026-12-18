using System;
using Scrapyard.Tests;
using Scrapyard.Tests.Cases;
using VRage.Utils;

namespace GroundProbe
{
    // One planet and two in-process endpoints. No latency claims from this case.
    public sealed class GroundProbeCase : IGameTest, IAbandonableGameTest
    {
        public string Name => "ground-probe";
        public int TimeoutTicks => 9500;
        private Host _host;
        private Guest _guest;
        private int _total, _fallback, _phase;
        private bool _completed;
        private static void Note(string line) => MyLog.Default.WriteLineAndConsole("ScrapyardTests: ground-probe " + line);
        private void Observe(string line)
        {
            if (line.StartsWith("sample ",StringComparison.Ordinal))
            {
                _total++;
                if (line.Contains("fallback=True")) _fallback++;
                if (line.Contains(" row=28 ") || line.Contains(" row=22 ") || line.Contains(" row=23 ") || line.Contains(" row=24 ")) Note(line);
            }
            else if (line.StartsWith("director run=",StringComparison.Ordinal) || line.StartsWith("FAIL",StringComparison.Ordinal) || line.StartsWith("host stopped",StringComparison.Ordinal)
                || line.StartsWith("guest end",StringComparison.Ordinal)) Note(line);
        }
        public void Abandon()
        {
            _guest?.Close("Stopped");
            _host?.Close();
        }
        public GameTestStatus Update(GameTestContext context)
        {
            try
            {
                if (_host == null)
                {
                    RevisionProof.Witness();
                    RevisionProof.Support();
                    RevisionProof.Copy();
                    RevisionProof.Expiry();
                    ProbeProof.Transitions();
                    ProbeProof.Delivery();
                    ProbeProof.Queue();
                    ProbeProof.MissingMap();
                    Note(ProbeProof.Packets());
                    var planet = ClusterPlansTest.FindPlanet();
                    _host = new Host { Authorized = id => id == 1 ? this : null, Log = Observe,
                        Pick = (row,fresh) => Fixtures.Remote(planet,row >= Fixtures.Live ? 0 : row),
                        StillBound = () => true, Terrain = Fixtures.Terrain,
                        Send = (id,data) => _guest.Receive(Wire.Decode(data),data.Length) };
                    _guest = new Guest { Map = Fixtures.Terrain, Access = () => true, Current = () => true,
                        Bind = s => {}, Unbind = () => {}, Log = Observe,
                        Notice = line => { if (line.StartsWith("Probe complete",StringComparison.Ordinal)) _completed = true; },
                        Send = data => _host.Receive(1,Wire.Decode(data)) };
                    _guest.Start(0);
                }
                _host.Tick();
                _guest.Tick(16.7);
                if (_guest.Running) return GameTestStatus.Running;
                Note("phase=" + _phase + " actions=" + _total + " fallbacks=" + _fallback + " tick=" + context.Tick);
                Bits.Need(_completed && !_host.Running && _guest.Failures == 0 && _total == (_phase==0 ? 218 : 256) &&
                    _fallback == (_phase==0 ? 24 : 0));
                if (++_phase == 2) return GameTestStatus.Passed;
                _total = _fallback = 0;
                _completed = false;
                _guest.Start(2);
                return GameTestStatus.Running;
            }
            catch (Exception ex)
            {
                Note("failed at " + _total + " " + ex);
                Abandon();
                context.Message = ex.Message;
                return GameTestStatus.Failed;
            }
        }
    }
}
