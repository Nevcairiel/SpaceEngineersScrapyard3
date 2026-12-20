using System;
using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Tracking;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public sealed partial class GroundCopyTests
    {
        [Theory]
        [InlineData(true, 23)]
        [InlineData(true, 45)]
        [InlineData(true, 90)]
        [InlineData(false, 23)]
        [InlineData(false, 45)]
        [InlineData(false, 90)]
        public void SpinDependsOnThePlannerBox(bool tracked, int degrees)
        {
            var data = WheelPivotTests.Rover(0);
            _world.Target = _world.Parent = Vehicle(10, data, MatrixD.Identity);
            if (tracked)
            {
                var def = Register("Rover", "Rover", data: data);
                for (int i = 0; i < 2; i++)
                    _record.Grids.Add(new TrackedGrid { EntityId = 10 + i, Grid = i, Structure = def.Key });
                Start(new SelectionService(_world, _content, new ClusterTable(0, 2, new[] { _record }, new EndedCluster[0])));
            }
            var first = Inspect(offset: 0.25f);
            Assert.Equal(tracked ? FrameSource.Tracked : FrameSource.Live, first.Identity.Source);
            var initial = DrawTrial().Edges.Where(e => e.Kind == GroundLine.Bottom).ToArray();
            Assert.NotEmpty(initial);
            var wheel = _world.Parent.Grids[1];
            var hub = GroundBody.From(wheel).Hub;
            wheel.World = Vehicle(10, WheelPivotTests.Rover(degrees), MatrixD.Identity).Grids[1].World;
            wheel.Angular = wheel.World.Up * 2;
            Assert.True(Vector3D.Distance(hub, GroundBody.From(wheel).Hub) < 1e-8);
            var trace = new MotionTrace();
            _draft.Observe(trace);
            _ground.Observation = new MotionTrace();
            _ground.Update();
            bool valid = tracked || degrees == 90;
            Assert.Equal(valid ? MotionFailure.None : MotionFailure.Footprint, trace.Reason);
            Assert.Equal(trace.Reason, _ground.Observation.Reason);
            Assert.Equal(valid, _draft.Visible);
            if (!valid)
            {
                Assert.True(trace.Value > trace.Limit);
                Assert.Equal(first.Identity.Reference, trace.Member);
                Assert.Equal(trace.Member, _ground.Observation.Member);
            }
            else
            {
                Assert.True(_draft.Receive(Run(_draft.Check()), true));
                Assert.Single(_copies);
                Assert.Equal(initial, DrawTrial().Edges.Where(e => e.Kind == GroundLine.Bottom));
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SpeedLimitsApplyToTransverseRotation(bool wheel)
        {
            var body = new GroundBody { World = MatrixD.Identity, Axis = Vector3D.Up,
                Linear = new Vector3D(.06, .08, 0), Angular = new Vector3D(.01, wheel ? 50 : 0, 0) };
            Assert.Equal(.01, body.Linear.LengthSquared());
            Assert.True(body.Stationary(wheel));
            var trace = new MotionTrace();
            body.Linear.X += 1e-9;
            Assert.False(body.Stationary(wheel, trace));
            Assert.Equal(MotionFailure.LinearSpeed, trace.Reason);
            Assert.Equal(.1, trace.Limit);
            body.Linear = Vector3D.Zero;
            trace = new MotionTrace();
            body.Angular.X += 1e-9;
            Assert.False(body.Stationary(wheel, trace));
            Assert.Equal(wheel ? MotionFailure.OffAxisSpeed : MotionFailure.AngularSpeed, trace.Reason);
            Assert.Equal(.01, trace.Limit);
            Assert.True(trace.Value > trace.Limit);
        }

        [Fact]
        public void ReusingTraceKeepsTheMemberOfTheFirstFailure()
        {
            var wheel = Wheel();
            Inspect();
            var trace = _ground.Observation = new MotionTrace();
            wheel.World.Translation += Vector3D.Right * .03;
            _ground.Update();
            Assert.Equal(MotionFailure.Hub, trace.Reason);
            Assert.Equal(wheel.Id, trace.Member);
            var first = (trace.Member, trace.Reason, trace.Value, trace.Limit);

            // The server sweeps the reference again even after motion
            // latched. Then observe a new failure on that reference.
            _ground.Update();
            Assert.Equal(first, (trace.Member, trace.Reason, trace.Value, trace.Limit));
            Assert.True(_draft.Receive(Run(_draft.Check()), true));
            Assert.True(_draft.Visible && !_draft.NeedsRefresh);
            _world.Parent.Grids[0].Linear = Vector3D.Right;
            _draft.Observe(trace);
            Assert.True(_draft.NeedsRefresh);
            Assert.Equal(first, (trace.Member, trace.Reason, trace.Value, trace.Limit));
        }

        [Theory]
        [InlineData("watch")]
        [InlineData("read")]
        [InlineData("exception")]
        [InlineData("hub")]
        public void FirstFailureSurvivesReturnToRest(string fault)
        {
            var wheel = Wheel();
            Inspect();
            var pose = wheel.World;
            var trace = new MotionTrace();
            wheel.World.Translation += Vector3D.Right * .02;
            _draft.Observe(trace);
            Assert.True(_draft.Visible);
            if (fault == "watch") _world.Bindings.Last().Current = false;
            if (fault == "read") _world.MissingBody = true;
            if (fault == "hub") wheel.World.Translation += Vector3D.Right * .000001;
            if (fault == "exception")
            {
                _world.OnBodyRead = () => throw new InvalidOperationException();
                Assert.Throws<InvalidOperationException>(() => _draft.Observe(trace));
                _world.OnBodyRead = null;
            }
            else _draft.Observe(trace);
            Assert.Equal(fault switch { "watch" => MotionFailure.Watch, "read" => MotionFailure.Read,
                "exception" => MotionFailure.Exception, _ => MotionFailure.Hub }, trace.Reason);
            if (fault == "hub")
            {
                Assert.Equal(wheel.Id, trace.Member);
                Assert.True(trace.Value > trace.Limit);
                _ground.Observation = new MotionTrace();
                _ground.Update();
                Assert.Equal(MotionFailure.Hub, _ground.Observation.Reason);
            }
            wheel.World = pose;
            _world.MissingBody = false;
            _draft.Observe();
            Assert.True(_draft.NeedsRefresh);
            Assert.False(_draft.Visible);
            Assert.Equal(GroundAction.Refresh, _draft.Check().Value.Action);
        }
    }
}
