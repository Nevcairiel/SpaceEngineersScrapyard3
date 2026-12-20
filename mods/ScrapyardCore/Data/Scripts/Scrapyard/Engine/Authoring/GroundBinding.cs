using System;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    // One client's independent membership watch. Losing a floor hides its
    // marks only. Losing a member invalidates the entire prediction.
    internal sealed class GroundBinding
    {
        private readonly IGroundReader _reader;
        private IParentWatch _watch;
        private GroundMotion _motion;
        private WheelSurvey _wheels;
        private int _visible;

        internal GroundBinding(IGroundReader reader) { _reader = reader; }

        internal GroundEnvelope Envelope { get; private set; }
        internal int VisibleMask => _visible;

        internal void ForgetSurvey()
        {
            _wheels = null;
            _visible = 0;
        }

        internal bool Bound => _watch != null;
        internal bool Temporary { get; private set; }

        internal bool WaitForRefresh(LivePiece identity, GroundMotion previous)
        {
            if (Bound) return Check();
            _motion = previous.Pending(_reader);
            if (_motion == null) return false;
            _watch = _reader.Bind(identity);
            Temporary = true;
            return Check();
        }

        internal void Stop()
        {
            var watch = _watch;
            _watch = null;
            Temporary = false;
            _motion = null;
            Envelope = null;
            ForgetSurvey();
            watch?.Stop();
        }

        internal bool Bind(GroundReply reply)
        {
            var previous = reply.Motion == _motion && !Temporary ? Envelope : null;
            Stop();
            if (reply.Identity == null || reply.Motion == null) return false;
            _watch = _reader.Bind(reply.Identity);
            _motion = reply.Motion;
            _wheels = reply.Wheels;
            _visible = (1 << (_wheels?.Readings.Count ?? 0)) - 1;
            var capture = previous == null ? new GroundEnvelope(reply.Anchor.World) : null;
            if (!Check(null, capture)) return false;
            Envelope = previous ?? capture;
            return true;
        }

        internal WheelReading Marker(int index)
        {
            return index >= 0 && index < WheelSurvey.Limit && (_visible & (1 << index)) != 0
                ? _wheels.Readings[index] : null;
        }

        internal bool Check(MotionTrace trace = null, GroundEnvelope capture = null)
        {
            bool current = false;
            try
            {
                if (_watch == null || !_watch.Current) return MotionTrace.Fail(trace, MotionFailure.Watch);
                if (!_motion.Matches(_reader, null, trace, capture)) return false;
                for (int i = 0; _visible != 0 && i < _wheels.Readings.Count; i++)
                {
                    var mark = Marker(i);
                    if (mark == null) continue;
                    try
                    {
                        if (!Visible(mark)) _visible &= ~(1 << i);
                    }
                    catch (Exception) { _visible &= ~(1 << i); }
                }
                current = _watch.Current;
                return current || MotionTrace.Fail(trace, MotionFailure.Watch);
            }
            catch
            {
                MotionTrace.Fail(trace, MotionFailure.Exception);
                throw;
            }
            finally { if (!current) Stop(); }
        }

        private bool Visible(WheelReading mark)
        {
            GroundBody wheel;
            if (!_reader.Read(mark.Grid, mark.Cell, out wheel) ||
                !(Vector3D.Distance(wheel.Hub, mark.Hub) <= GroundMotion.Metres)) return false;
            if (mark.Surfaces.Count == 0 || mark.Surfaces.Count != mark.SupportWorlds.Count) return false;
            for (int i = 0; i < mark.Surfaces.Count; i++)
            {
                var hit = mark.Surfaces[i];
                var before = mark.SupportWorlds[i];
                GroundBody support;
                if (!_reader.Support(hit, out support) || !support.Stationary(false) ||
                    !GroundMotion.Close(before, support.World)) return false;
                var local = PiecePose.Relative(before, MatrixD.CreateTranslation(hit.Point)).Translation;
                if (!(Vector3D.Distance(Vector3D.Transform(local, support.World), hit.Point) <= GroundMotion.Metres))
                    return false;
            }
            return true;
        }
    }
}
