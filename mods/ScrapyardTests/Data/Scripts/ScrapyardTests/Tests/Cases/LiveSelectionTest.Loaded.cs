using System;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Authoring;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    public sealed partial class LiveSelectionTest
    {
        private GroundBody _rest;
        private MatrixD _chassis;
        private BoundingBox _bounds;
        private GroundMotion _parked;
        private Vector3D _spokeBefore;
        private double _rotation;
        private int _contacts, _slipping, _turning, _loadedTurns;

        // Leave gravity and suspension travel free. Restrain the chassis
        // horizontally and drive one tyre between actual simulation steps.
        private void LoadedWheel(int tick)
        {
            var world = new SelectionWorld(null, _planets, null);
            var ray = Wheel("loaded");
            LiveGroup group;
            Require(world.Pick(_owner, ray.Origin, ray.Origin + ray.Direction * 4, out group) == null,
                "Missing loaded rover");
            LivePiece piece;
            string error = LivePiece.Resolve(group, null, ScrapyardSession.Content, new ClusterTable(), out piece);
            Require(error == null, error);
            var main = _grids["loaded"];
            var wheel = _grids["loaded-wheel0"];
            var body = GroundBody.From(group.Grids.Find(g => g.Id == wheel.EntityId));
            var down = world.Down(body.Hub);
            var survey = Support.ReadWheels(group, down, world);
            var mark = survey.Readings.Find(r => r.Grid == wheel.EntityId);
            bool contact = mark?.Hit?.Id == _grids["test-deck"].EntityId;
            var box = piece.Pose.Measure.Box;
            if (tick == 0)
            {
                Require(contact && body.Wheel.HasValue && !main.IsStatic, "Expected a loaded tyre on deck");
                _rest = body;
                _bounds = box;
                _parked = new GroundMotion(piece, group);
                _chassis = main.WorldMatrix;
            }
            else
            {
                var trace = new MotionTrace();
                _parked.Matches(world, null, trace);
                double angle = Math.Atan2(Vector3D.Dot(Vector3D.Cross(_spokeBefore, body.World.Forward),
                    body.Axle), Vector3D.Dot(_spokeBefore, body.World.Forward));
                _rotation += angle;
                if (Math.Abs(angle) > 0.0001) _turning++;
                if (contact) _contacts++;
                if (contact && Math.Abs(angle) > 0.0001) _loadedTurns++;
                double slip = contact ? (body.Linear + Vector3D.Cross(body.Angular,
                    mark.Hit.Value.Point - body.Hub)).Length() : double.NaN;
                if (slip > 0.1) _slipping++;
                var original = new BoundingBoxD(_bounds.Min, _bounds.Max);
                var current = new BoundingBoxD(box.Min, box.Max);
                double bounds = 0;
                for (int i = 0; i < 8; i++)
                    bounds = Math.Max(bounds, Vector3D.Distance(original.GetCorner(i), current.GetCorner(i)));
                MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection loaded tick=" + tick +
                    " contact=" + contact + " slipSpeed=" + slip + " rotation=" + angle +
                    " hub=" + Vector3D.Distance(_rest.Hub, body.Hub) +
                    " axle=" + Vector3D.Distance(_rest.Axle, body.Axle) + " bounds=" + bounds +
                    " chassis=" + Vector3D.Distance(_chassis.Translation, main.WorldMatrix.Translation) +
                    " reason=" + trace.Reason + " member=" + trace.Member +
                    " value=" + trace.Value + " limit=" + trace.Limit);
            }
            if (tick == 120)
            {
                MyLog.Default.WriteLineAndConsole("ScrapyardTests: live-selection loaded turns=" + _turning +
                    " radians=" + _rotation + " contacts=" + _contacts + " loadedTurns=" + _loadedTurns + " slip=" + _slipping);
                Require(_loadedTurns == 120 && Math.Abs(_rotation) > 0.1,
                    "Expected 120 consecutive ticks of loaded rotation");
                return;
            }
            _spokeBefore = body.World.Forward;
            main.Physics.AngularVelocity = Vector3.Zero;
            main.Physics.LinearVelocity = (Vector3)(down * Vector3D.Dot(main.Physics.LinearVelocity, down));
            wheel.Physics.AngularVelocity = (Vector3)(body.Axle * 4);
        }
    }
}
