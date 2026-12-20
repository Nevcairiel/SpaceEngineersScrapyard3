namespace Scrapyard.Engine.Authoring
{
    public enum MotionFailure
    {
        None, Watch, Read, Exception, Membership, InvalidPose, InvalidVelocity,
        LinearSpeed, AngularSpeed, OffAxisSpeed, InvalidAxle, Translation,
        Forward, Up, LocalCorner, WorldCorner, WheelShape, Hub, Axle,
        RelativeHub, RelativeAxle, StaticWheelBounds, Footprint
    }

    // One observer's first rejection. No trace is needed for normal play.
    public sealed class MotionTrace
    {
        private long _member;
        public long Member
        {
            get { return _member; }
            internal set { if (Reason == MotionFailure.None) _member = value; }
        }

        public MotionFailure Reason { get; private set; }
        public double Value { get; private set; }
        public double Limit { get; private set; }

        internal static bool Fail(MotionTrace trace, MotionFailure reason,
            double value = double.NaN, double limit = double.NaN)
        {
            if (trace != null && trace.Reason == MotionFailure.None)
            {
                trace.Reason = reason;
                trace.Value = value;
                trace.Limit = limit;
            }
            return false;
        }
    }
}
