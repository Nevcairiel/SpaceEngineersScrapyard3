using System;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    public static partial class GroundWire
    {
        private const int LabelBytes = 384, CheckBytes = 28;
        private const int Local = 1, Reusable = 2, Reused = 4, Static = 8, HasPoses = 16;

        // A size pass counts bytes beyond the buffer without writing them.
        // The trace reserves pivot, corners and extrema in its first seven slots.
        public static byte[] Reply(GroundTicket ticket, GroundReply reply)
        {
            bool refused;
            return Reply(ticket, reply, out refused);
        }

        internal static byte[] Reply(GroundTicket ticket, GroundReply reply, out bool refused)
        {
            refused = false;
            if (ticket == null || !ticket.Valid() || reply == null || reply.Number != ticket.Request.Number ||
                reply.Status == GroundStatus.Queued) return null;
            bool snapshot = reply.Status == GroundStatus.Ready || reply.Status == GroundStatus.Stale && reply.Trial > 0;
            if (!snapshot)
            {
                var w = new Writer(Answer, ticket.Connection);
                w.Ticket(ticket);
                w.Put((int)(reply.Status == GroundStatus.Stale ? GroundStatus.Lost : reply.Status), 1);
                w.Text(reply.Error, CommandWire.MostLineBytes);
                return w.Finish();
            }
            if (reply.Action != ticket.Request.Action || reply.ExpectedRevision != ticket.Request.Revision ||
                reply.Trace == null || reply.Identity == null || reply.Anchor == null || reply.Motion == null) return null;
            int dots = reply.Trace.Count;
            bool local = reply.Reusable && reply.Fit != null && reply.Fit.Count <= Limit / CheckBytes;
            while (true)
            {
                var w = new Writer(Answer, ticket.Connection);
                w.Ticket(ticket);
                w.Put((int)reply.Status, 1);
                w.Snapshot(reply, dots, local);
                if (w.Size <= Limit) return w.Finish();
                int reduced = dots - (w.Size - Limit + 11) / 12;
                if (reduced >= 7) dots = reduced;
                else if (local) { local = false; dots = reply.Trace.Count; }
                else
                {
                    refused = true;
                    return Reply(ticket, new GroundReply(reply.Number, GroundStatus.Budget,
                        "Ground result exceeds the packet limit. Select a smaller group."));
                }
            }
        }

        public static GroundReply ReadReply(byte[] data, GroundTicket ticket)
        {
            if (ticket == null || !ticket.Valid() || !Kind(data, Answer)) return null;
            try
            {
                var r = new Reader(data, ticket.Connection);
                Require(r.Id() == ticket.Id);
                var q = ticket.Request;
                var echo = r.Header();
                Require(echo.Number == q.Number && echo.Action == q.Action && echo.Trial == q.Trial &&
                    echo.Revision == q.Revision && echo.CancelNumber == q.CancelNumber);
                var status = (GroundStatus)r.Count((int)GroundStatus.Ready);
                Require(status != GroundStatus.Queued);
                if (status == GroundStatus.Ready || status == GroundStatus.Stale)
                {
                    Require(q.Action <= GroundAction.Copy);
                    var answer = r.Snapshot(q, status);
                    r.End();
                    return answer;
                }
                Require((status != GroundStatus.Cancelled || q.Action == GroundAction.Cancel) &&
                    (status != GroundStatus.Cleared || q.Action == GroundAction.Clear));
                var error = r.Text(CommandWire.MostLineBytes);
                r.End();
                return new GroundReply(q.Number, status, error.Length == 0 ? null : error);
            }
            catch (ArgumentException) { return null; }
        }

        private sealed partial class Writer
        {
            internal void Snapshot(GroundReply reply, int dots, bool local)
            {
                var a = reply.Anchor;
                Put(reply.Trial); Put(reply.Revision); Put(reply.Planet);
                Float(reply.Offset); Float(reply.Effective);
                Put((int)reply.Decision, 1);
                Put((local ? Local : 0) | (reply.Reusable ? Reusable : 0) |
                    (reply.Reused ? Reused : 0) | (a.Static ? Static : 0) | (reply.Identity.HasPoses ? HasPoses : 0), 1);
                var piece = reply.Identity;
                Put((int)piece.Source, 1); Put((int)piece.Notice, 1);
                Put(piece.Hit); Put(piece.Reference); Put(piece.Count, 1);
                for (int i = 0; i < piece.Count; i++)
                {
                    Put(piece.Member(i));
                    var wheel = reply.Motion.Wheel(i);
                    Put(wheel.HasValue ? 1 : 0, 1);
                    if (wheel.HasValue) Cell(wheel.Value);
                }
                Text(piece.Name, LabelBytes); Text(piece.HitName, LabelBytes); Text(piece.ReferenceName, LabelBytes);
                Vector(a.Site); Pose(a.World); Pose(a.Reference); Point(a.Box.Min); Point(a.Box.Max);
                Float(a.MaxSlope); Float(a.MaxVariation); Float(a.Burial); Put(a.Eligible, 2);
                var s = reply.Standing;
                var t = reply.Trace;
                Real(s.Footprint.Heading);
                Vector(t.Ground); Vector(t.Up); Vector(t.Forward); Vector(t.Right);
                var f = t.Primary;
                Real(f.Low); Real(f.High); Real(f.TiltedLow); Real(f.TiltedHigh); Real(f.Slope);
                Vector(f.Normal); Put(f.Samples, 4);
                Put((int)s.Code, 1); Put((int)s.Limit, 1);
                Put(s.CheckedGrids, 2); Put(s.Samples, 4);
                Real(s.Low); Real(s.High); Real(s.Bottom); Real(s.Slope); Pose(s.World);
                if (s.Code == StandingFailure.SmallGrid) Point((Vector3)(reply.Obstruction.Value - t.Ground));
                Put(dots, 1); Put(t.Low, 1); Put(t.High, 1);
                for (int i = 0; i < dots; i++) Point((Vector3)(t.Points[i] - t.Ground));
                if (local)
                {
                    Put(reply.Fit.Count, 2);
                    for (int i = 0; i < reply.Fit.Count; i++)
                    {
                        var grid = reply.Fit.Check(i);
                        Float(grid.Box.Min.Y); Real(grid.High); Put(grid.Samples, 4);
                        Point((Vector3)(grid.Peak - t.Ground));
                    }
                }
                Wheels(reply.Wheels, a.Site);
            }
        }

        private sealed partial class Reader
        {
            internal GroundReply Snapshot(GroundRequest q, GroundStatus status)
            {
                var reply = new GroundReply(q.Number, status)
                {
                    Action = q.Action, ExpectedRevision = q.Revision,
                    Trial = Get(), Revision = Get(), Planet = Get(), Offset = Float(), Effective = Float(),
                    Decision = (GroundDecision)Count((int)GroundDecision.Verified)
                };
                int flags = Count(31);
                bool local = (flags & Local) != 0, isStatic = (flags & Static) != 0, hasPoses = (flags & HasPoses) != 0;
                reply.Reusable = (flags & Reusable) != 0;
                reply.Reused = (flags & Reused) != 0;
                bool pick = q.Action == GroundAction.Inspect, stale = status == GroundStatus.Stale;
                Require(reply.Planet != 0 && reply.Trial > 0 && reply.Revision > q.Revision &&
                    (pick ? !stale && reply.Trial == reply.Revision : reply.Trial == q.Trial) &&
                    (stale || !q.Offset.HasValue || reply.Offset == q.Offset.Value) &&
                    (!local || reply.Reusable) && (!reply.Reused || !stale && reply.Reusable && q.Action == GroundAction.Adjust));
                var source = (FrameSource)Count((int)FrameSource.Live);
                var notice = (FrameNotice)Count((int)FrameNotice.OtherGroupsRespawn);
                Require(source == FrameSource.Live ? notice == FrameNotice.LiveHelpers :
                    notice == FrameNotice.None || notice == FrameNotice.OtherGroupsRespawn);
                Require(!hasPoses || source == FrameSource.Tracked);
                long hit = Get(), reference = Get();
                var ids = new long[Count(LivePiece.MaxGrids)];
                var wheels = new Vector3I?[ids.Length];
                bool hasHit = false, hasReference = false;
                for (int i = 0; i < ids.Length; i++)
                {
                    ids[i] = Get();
                    Require(ids[i] != 0 && (i == 0 || ids[i] > ids[i - 1]));
                    hasHit |= ids[i] == hit;
                    hasReference |= ids[i] == reference;
                    if (Count(1) != 0)
                    {
                        Require(ids[i] != reference);
                        wheels[i] = Cell();
                    }
                }
                Require(hasHit && hasReference);
                reply.Identity = LivePiece.Received(ids, hit, reference, source, notice, hasPoses,
                    Text(LabelBytes), Text(LabelBytes), Text(LabelBytes));
                reply.MemberWheels = wheels;
                var site = Vector();
                var world = Pose();
                var basis = Pose();
                var box = new BoundingBox(Point(), Point());
                Require(box.Min.X < box.Max.X && box.Min.Y < box.Max.Y && box.Min.Z < box.Max.Z);
                var def = new StructureDef
                {
                    Piece = new PieceMeasure { Box = box, HasStatic = isStatic },
                    MaxSlope = Float(), MaxHeightVariation = Float(), MinimumBurial = Float()
                };
                int eligible = Count((StandingPreview.MostCalls - 2) / 9, 2);
                Require(def.MaxSlope >= 0 && def.MaxSlope <= 90 && def.MaxHeightVariation >= 0 &&
                    def.MinimumBurial >= 0 && (isStatic || eligible == 0));
                reply.Anchor = new GroundAnchor(reply.Planet, site, world, basis, box, isStatic, def.MaxSlope,
                    def.MaxHeightVariation, def.MinimumBurial, reply.Effective, eligible, null);
                ReadStanding(reply, def, local);
                var code = reply.Standing.Code;
                if (stale) Require(reply.Decision == GroundDecision.Preview);
                else if (code != StandingFailure.None) Require(reply.Decision == GroundDecision.Rejected);
                else if (q.Action == GroundAction.Copy)
                    Require(reply.Decision == GroundDecision.Review || reply.Decision == GroundDecision.Verified && reply.Reusable);
                else Require(reply.Decision == GroundDecision.Preview);
                reply.Wheels = Wheels(ids, wheels, site, stale);
                return reply;
            }

            // Recompute the primary placement in both modes. Only C carries
            // the ordered small-grid prefix needed for arbitrary local steps.
            private void ReadStanding(GroundReply reply, StructureDef def, bool local)
            {
                double heading = Real();
                var t = new StandingTrace { Ground = Vector(), Up = Vector(), Forward = Vector(), Right = Vector() };
                Require(heading >= 0 && heading < 2 * Math.PI && PiecePose.Unit(t.Up) && PiecePose.Unit(t.Forward) &&
                    PiecePose.Unit(t.Right) && Math.Abs(Vector3D.Dot(t.Up, t.Forward)) < 1e-5 &&
                    Vector3D.Distance(t.Right, Vector3D.Cross(t.Forward, t.Up)) < 1e-5);
                var f = new GroundFit
                {
                    Low = Real(), High = Real(), TiltedLow = Real(), TiltedHigh = Real(), Slope = Real(),
                    Normal = Vector(), Samples = Count(GroundSamples.MostForOnePiece, 4)
                };
                Require(f.Samples >= 9 && f.Low <= f.High && f.TiltedLow <= f.TiltedHigh &&
                    f.Slope >= 0 && f.Slope <= 90 && PiecePose.Unit(f.Normal) &&
                    Math.Abs(Vector3D.Dot(f.Normal, t.Up) - Math.Cos(f.Slope * Math.PI / 180)) <= 1e-5);
                Require(Math.Abs(f.Low) < 1e8 && Math.Abs(f.High) < 1e8 &&
                    Math.Abs(f.TiltedLow) < 1e8 && Math.Abs(f.TiltedHigh) < 1e8);
                t.Primary = f;
                var code = (StandingFailure)Count((int)StandingFailure.SmallGrid);
                var limit = (StandingLimit)Count((int)StandingLimit.DynamicSink);
                int checkedGrids = Count(reply.Anchor.Eligible, 2), samples = Count(StandingPreview.MostCalls, 4);
                double low = Real(), high = Real(), bottom = Real(), slope = Real();
                var pose = Pose();
                bool small = code == StandingFailure.SmallGrid;
                if (small) t.Obstruction = t.Ground + Point();
                t.Total = f.Samples + (PieceStand.IncludesPivot(def.Piece.Box) ? 1 : 0);
                t.Count = Count(Math.Min(StandingTrace.Limit, t.Total));
                Require(t.Count >= 7);
                t.Low = Count(Math.Min(6, t.Count - 1)); t.High = Count(Math.Min(6, t.Count - 1));
                for (int i = 0; i < t.Count; i++) t.Points[i] = t.Ground + Point();
                if (PieceStand.IncludesPivot(def.Piece.Box)) Require(t.Points[0] == t.Ground);
                reply.Trace = t;
                reply.Obstruction = t.Obstruction;
                var s = new Standing { Footprint = PieceStand.FootprintAt(def, Vector2D.Zero, heading) };
                PieceStand.Finish(def, Vector2D.Zero, heading, t.Ground, t.Up, t.Forward, t.Right, f, ref s, reply.Offset);
                if (local)
                {
                    int n = Count(Math.Min(reply.Anchor.Eligible, Limit / CheckBytes), 2);
                    var checks = new SmallStanding[n];
                    int total = f.Samples + 2;
                    for (int i = 0; i < n; i++)
                    {
                        float y = Float();
                        var sample = new GroundFit { High = Real(), Samples = Count(GroundSamples.MostForOnePiece, 4) };
                        total += sample.Samples;
                        Require(total <= StandingPreview.MostCalls && sample.Samples >= 9 &&
                            Math.Abs(y) < 1e8 && Math.Abs(sample.High) < 1e8);
                        checks[i] = new SmallStanding(i, new BoundingBox(new Vector3(0, y, 0), new Vector3(0, y, 0)));
                        checks[i].Record(sample, t.Ground + Point());
                    }
                    reply.Fit = StandingFit.Received(def, reply.Anchor.Site, heading, t, checks, reply.Anchor.Eligible);
                    Vector3D? peak;
                    s = reply.Fit.Evaluate(reply.Offset, out peak);
                    Require(peak == t.Obstruction);
                }
                else if (s.Code == StandingFailure.None)
                {
                    Require(small ? checkedGrids > 0 : checkedGrids == reply.Anchor.Eligible);
                    Require(samples >= s.Samples + 9 * checkedGrids &&
                        samples <= s.Samples + (long)GroundSamples.MostForOnePiece * checkedGrids);
                    s.CheckedGrids = checkedGrids;
                    s.Samples = samples;
                    if (small) { s.Code = code; s.Failure = "A small grid reaches into the ground."; }
                }
                Require(s.Code == code && s.Limit == limit && s.CheckedGrids == checkedGrids && s.Samples == samples &&
                    s.Low == low && s.High == high && s.Bottom == bottom && s.Slope == slope &&
                    Vector3D.Distance(s.World.Translation, pose.Translation) < 1e-6 &&
                    Vector3D.Distance(s.World.Forward, pose.Forward) < 1e-6 && Vector3D.Distance(s.World.Up, pose.Up) < 1e-6);
                reply.Standing = s;
            }
        }
    }
}
