using System;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    // Reads only live transforms and velocities. No block enumeration, terrain
    // queries or support rays on the per-update path.
    public interface IGroundReader
    {
        IParentWatch Bind(LivePiece identity);
        // False on a client whose player is out of range, or if the grid is gone.
        bool Exists(long id);
        bool Read(long id, Vector3I? wheel, out GroundBody body);
        bool Support(SurfaceHit hit, out GroundBody body);
    }

    public struct GroundBody
    {
        public MatrixD World;
        public Vector3D Linear, Angular;
        public Vector3I? Wheel;
        public Vector3D Axis;
        public BoundingBox Cells;
        public BoundingBox? LocalBox;
        public Vector3D Hub => Vector3D.Transform((Vector3D)Cells.Center, World);
        internal Vector3D Axle => Vector3D.TransformNormal(Axis, World);

        public static GroundBody From(LiveGrid grid)
        {
            var body = new GroundBody { World = grid.World, Linear = grid.Linear, Angular = grid.Angular };
            if (grid.Data.Blocks.Count == 1)
            {
                var block = grid.Data.Blocks[0];
                if (grid.Wheels.Contains(block.Min) && block.Size.X == block.Size.Z)
                {
                    body.Wheel = block.Min;
                    body.Cells = GridBoxes.OfBlock(grid.Data, block);
                    body.Axis = Base6Directions.GetIntVector(block.Up);
                }
            }
            return body;
        }

        public bool Stationary(bool spin, MotionTrace trace = null)
        {
            MatrixD rigid;
            if (!PiecePose.Rigid(World, out rigid)) return MotionTrace.Fail(trace, MotionFailure.InvalidPose);
            if (!Linear.IsValid() || !Angular.IsValid()) return MotionTrace.Fail(trace, MotionFailure.InvalidVelocity);
            if (Linear.LengthSquared() > 0.01)
                return MotionTrace.Fail(trace, MotionFailure.LinearSpeed, Linear.Length(), 0.1);
            if (spin && !PiecePose.Unit(Axle)) return MotionTrace.Fail(trace, MotionFailure.InvalidAxle);
            var rotation = spin ? Vector3D.Cross(Angular, Axle) : Angular;
            return rotation.LengthSquared() <= 0.0001 || MotionTrace.Fail(trace,
                spin ? MotionFailure.OffAxisSpeed : MotionFailure.AngularSpeed, rotation.Length(), 0.01);
        }
    }

    internal sealed class GroundMotion
    {
        // Allow one nanometre of subtraction error at planet coordinates
        // when an exact two-centimetre displacement lands just above 0.02.
        internal const double Metres = 0.02 + 1e-9, Direction = 0.00175;
        private readonly GroundBody[] _members;
        private readonly long[] _ids;
        private readonly BoundingBox?[] _localBoxes;
        private readonly int _reference;
        private readonly MatrixD _world;
        private readonly BoundingBox _box;
        private readonly BoundingBoxD _fixed;
        private readonly bool _live, _static;
        internal readonly bool Stationary;

        internal GroundMotion(LivePiece piece, LiveGroup group)
        {
            _world = piece.World;
            _box = piece.Pose.Measure.Box;
            _live = piece.Source == FrameSource.Live;
            _static = piece.Pose.Measure.HasStatic;
            _members = new GroundBody[group.Grids.Count];
            _ids = new long[_members.Length];
            _localBoxes = new BoundingBox?[_members.Length];
            var bounds = BoundingBoxD.CreateInvalid();
            Stationary = true;
            for (int i = 0; i < _members.Length; i++)
            {
                var grid = group.Grids[i];
                _ids[i] = grid.Id;
                var body = GroundBody.From(grid);
                if (grid.Id == piece.Reference)
                {
                    _reference = i;
                    // A spinning reference changes the authored heading.
                    body.Wheel = null;
                }
                _members[i] = body;
                if (!body.Stationary(body.Wheel.HasValue)) Stationary = false;
                if (_live && !body.Wheel.HasValue)
                {
                    _localBoxes[i] = piece.Pose.Measure.Grids[i].LocalBox;
                    var box = piece.Pose.Measure.Grids[i].Box;
                    if (box.HasValue) bounds.Include(new BoundingBoxD(box.Value.Min, box.Value.Max));
                }
            }
            _fixed = bounds;
        }

        internal Vector3I? Wheel(int index) => _members[index].Wheel;

        // The server retains every pose. Guests know the reference transform
        // and capture the other members when replication first allows a bind.
        internal GroundMotion(LivePiece piece, MatrixD world, MatrixD reference, BoundingBox box,
            bool isStatic, Vector3I?[] wheels, WheelSurvey survey, IGroundReader reader)
        {
            _world = world;
            _box = box;
            _live = piece.Source == FrameSource.Live;
            _static = isStatic;
            _members = new GroundBody[piece.Count];
            _ids = new long[piece.Count];
            _localBoxes = new BoundingBox?[piece.Count];
            var bounds = BoundingBoxD.CreateInvalid();
            Stationary = true;
            for (int i = 0; i < piece.Count; i++)
            {
                _ids[i] = piece.Member(i);
                GroundBody body;
                if (!reader.Read(_ids[i], wheels[i], out body) || !body.Stationary(wheels[i].HasValue))
                    throw new ArgumentException("Waiting for stationary grids.");
                if (_ids[i] == piece.Reference)
                {
                    _reference = i;
                    if (!Close(reference, body.World)) throw new ArgumentException("Reference moved.");
                    body.World = reference;
                }
                if (wheels[i].HasValue)
                {
                    // A hub may move inside the chassis without changing the
                    // footprint. Do not anchor to an old replicated pose.
                    foreach (var mark in survey.Readings)
                    {
                        if (mark.Grid != _ids[i]) continue;
                        var size = body.Cells.Size;
                        double radius = Math.Max(size.X, Math.Max(size.Y, size.Z)) * 0.5;
                        if (body.Wheel != mark.Cell || radius != mark.Radius ||
                            !(Vector3D.Distance(body.Hub, mark.Hub) <= Metres))
                            throw new ArgumentException("Waiting for the wheel position.");
                    }
                }
                else
                {
                    body.Wheel = null;
                    if (_live && body.LocalBox.HasValue)
                    {
                        _localBoxes[i] = body.LocalBox;
                        bounds.Include(TransformBox(body.LocalBox.Value, body.World, world));
                    }
                }
                _members[i] = body;
            }
            _fixed = bounds;
        }

        // While a moved target is being refreshed, observe its new live
        // pose. This provisional reading can never restore a preview or fit.
        private GroundMotion(GroundMotion previous, GroundBody[] members)
        {
            _members = members;
            _ids = previous._ids;
            _localBoxes = previous._localBoxes;
            _reference = previous._reference;
            _world = PiecePose.Relative(previous._members[_reference].World, previous._world) *
                members[_reference].World;
            _live = previous._live;
            _static = previous._static;
            _box = previous._box;
            Stationary = true;
            if (!_live) return;

            // Rebuild the footprint at the new pose. An articulated member
            // may have settled elsewhere since the previous observation.
            var bounds = BoundingBoxD.CreateInvalid();
            for (int i = 0; i < members.Length; i++)
                if (_localBoxes[i].HasValue)
                    bounds.Include(TransformBox(_localBoxes[i].Value, members[i].World, _world));
            _fixed = bounds;
            for (int i = 0; i < members.Length; i++)
                if (members[i].Wheel.HasValue) bounds.Include(WheelBox(members[i], _world));
            if (bounds.Min.X <= bounds.Max.X) _box = new BoundingBox((Vector3)bounds.Min, (Vector3)bounds.Max);
        }

        internal GroundMotion Pending(IGroundReader reader)
        {
            var members = new GroundBody[_ids.Length];
            for (int i = 0; i < members.Length; i++)
            {
                var cell = _members[i].Wheel;
                if (!reader.Read(_ids[i], cell, out members[i]) || !members[i].Stationary(cell.HasValue))
                    return null;
                if (!cell.HasValue) members[i].Wheel = null;
            }
            return new GroundMotion(this, members);
        }

        internal static bool Close(MatrixD a, MatrixD b, MotionTrace trace = null)
        {
            double delta = Vector3D.Distance(a.Translation, b.Translation);
            if (!(delta <= Metres)) return MotionTrace.Fail(trace, MotionFailure.Translation, delta, Metres);
            delta = Vector3D.Distance(a.Forward, b.Forward);
            if (!(delta <= Direction)) return MotionTrace.Fail(trace, MotionFailure.Forward, delta, Direction);
            delta = Vector3D.Distance(a.Up, b.Up);
            return delta <= Direction || MotionTrace.Fail(trace, MotionFailure.Up, delta, Direction);
        }

        // Check a retained pose either against a fresh full snapshot or
        // against the lightweight reader between snapshots.
        internal bool Matches(IGroundReader reader, LiveGroup group = null, MotionTrace trace = null,
            GroundEnvelope capture = null)
        {
            if (trace != null) trace.Member = _ids[_reference];
            GroundBody reference;
            if (group != null)
            {
                if (group.Grids.Count != _ids.Length) return MotionTrace.Fail(trace, MotionFailure.Membership);
                reference = GroundBody.From(group.Grids[_reference]);
            }
            else if (!reader.Read(_ids[_reference], null, out reference)) return MotionTrace.Fail(trace, MotionFailure.Read);
            var anchor = _members[_reference].World;
            if (!reference.Stationary(false, trace) || !Close(anchor, reference.World, trace)) return false;
            capture?.Include(reference, false);
            MatrixD world = PiecePose.Relative(anchor, _world) * reference.World;
            if (!Close(_world, world, trace) || !SameBox(_box, _world, _box, world, trace)) return false;
            var bounds = _fixed;
            bool wheels = false;
            for (int i = 0; i < _members.Length; i++)
            {
                if (trace != null) trace.Member = _ids[i];
                if (group != null && group.Grids[i].Id != _ids[i]) return MotionTrace.Fail(trace, MotionFailure.Membership);
                if (i == _reference) continue;
                var saved = _members[i];
                GroundBody now;
                if (group != null) now = GroundBody.From(group.Grids[i]);
                else if (!reader.Read(_ids[i], saved.Wheel, out now)) return MotionTrace.Fail(trace, MotionFailure.Read);
                if (!now.Stationary(saved.Wheel.HasValue, trace)) return false;
                capture?.Include(now, saved.Wheel.HasValue);
                if (!saved.Wheel.HasValue)
                {
                    if (_localBoxes[i].HasValue && !SameBox(_localBoxes[i].Value, saved.World,
                        _localBoxes[i].Value, now.World, trace)) return false;
                    if (!Close(saved.World, now.World, trace) ||
                        !Close(PiecePose.Relative(anchor, saved.World), PiecePose.Relative(reference.World, now.World), trace))
                        return false;
                    continue;
                }
                if (now.Wheel != saved.Wheel || saved.Axis != now.Axis || saved.Cells != now.Cells)
                    return MotionTrace.Fail(trace, MotionFailure.WheelShape);
                double delta = Vector3D.Distance(saved.Hub, now.Hub);
                if (delta > Metres) return MotionTrace.Fail(trace, MotionFailure.Hub, delta, Metres);
                delta = Vector3D.Distance(saved.Axle, now.Axle);
                if (delta > Direction) return MotionTrace.Fail(trace, MotionFailure.Axle, delta, Direction);
                var before = PiecePose.Relative(anchor, saved.World);
                var after = PiecePose.Relative(reference.World, now.World);
                delta = Vector3D.Distance(Vector3D.Transform((Vector3D)saved.Cells.Center, before),
                    Vector3D.Transform((Vector3D)now.Cells.Center, after));
                if (delta > Metres) return MotionTrace.Fail(trace, MotionFailure.RelativeHub, delta, Metres);
                delta = Vector3D.Distance(Vector3D.TransformNormal(saved.Axis, before),
                    Vector3D.TransformNormal(now.Axis, after));
                if (delta > Direction) return MotionTrace.Fail(trace, MotionFailure.RelativeAxle, delta, Direction);

                // Tracked pieces always use their authored boxes. On a live
                // paste, rotation of the wheel's square cells can change the
                // measured footprint even when the cylindrical hub is still.
                if (!_live) continue;
                wheels = true;
                var current = WheelBox(now, world);
                if (_static && !NearBox(WheelBox(saved, _world), current, trace, MotionFailure.StaticWheelBounds)) return false;
                bounds.Include(current);
            }
            if (trace != null) trace.Member = _ids[_reference];
            return !wheels || NearBox(new BoundingBoxD(_box.Min, _box.Max), bounds, trace, MotionFailure.Footprint);
        }

        private static BoundingBoxD WheelBox(GroundBody body, MatrixD world)
        {
            return TransformBox(body.Cells, body.World, world);
        }

        internal static BoundingBoxD TransformBox(BoundingBox cells, MatrixD member, MatrixD world)
        {
            var box = new BoundingBoxD(cells.Min, cells.Max);
            var result = BoundingBoxD.CreateInvalid();
            var transform = PiecePose.Relative(world, member);
            for (int j = 0; j < 8; j++) result.Include(Vector3D.Transform(box.GetCorner(j), transform));
            return result;
        }

        private static bool NearBox(BoundingBoxD a, BoundingBoxD b, MotionTrace trace, MotionFailure reason)
        {
            for (int i = 0; i < 8; i++)
            {
                double delta = Vector3D.Distance(a.GetCorner(i), b.GetCorner(i));
                if (!(delta <= Metres)) return MotionTrace.Fail(trace, reason, delta, Metres);
            }
            return true;
        }

        internal static bool SameBox(BoundingBox original, MatrixD from, BoundingBox current, MatrixD to, MotionTrace trace = null)
        {
            var a = new BoundingBoxD(original.Min, original.Max);
            var b = new BoundingBoxD(current.Min, current.Max);
            for (int i = 0; i < 8; i++)
            {
                var x = a.GetCorner(i);
                var y = b.GetCorner(i);
                double delta = Vector3D.Distance(x, y);
                if (!(delta <= Metres)) return MotionTrace.Fail(trace, MotionFailure.LocalCorner, delta, Metres);
                delta = ((from.Translation - to.Translation) + (Vector3D.TransformNormal(x, from) -
                    Vector3D.TransformNormal(y, to))).Length();
                if (!(delta <= Metres)) return MotionTrace.Fail(trace, MotionFailure.WorldCorner, delta, Metres);
            }
            return true;
        }
    }
}
