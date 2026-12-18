using System;
using System.Collections.Generic;
using System.Reflection;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Settings;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public sealed class GroundSchedulingTests : SelectionTestBase
    {
        private sealed class Unstable : FakeTerrain
        {
            public int Crash;
            public override Vector3D UpAt(Vector3D p) => Vector3D.Up;

            protected override Vector3D Surface(Vector3D p)
            {
                if (Calls == Crash) throw new InvalidOperationException();
                return new Vector3D(p.X, 10, p.Z);
            }
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(11)]
        [InlineData(0)]
        public void SamplingFaultFailsClosedButSurveyFaultKeepsThePlacement(int crash)
        {
            var terrain = new Unstable { Crash = crash };
            var planet = new PlanetGround { Id = 11, Centre = new Vector3D(0, -60000, 0), Terrain = terrain };
            _world.Parent = _world.Target;
            var service = new GroundService(_service, _ => planet, new WorldSettings { SamplesPerTick = 2 });
            if (crash == 0) _world.OnDown = () => throw new InvalidOperationException();
            var faults = new List<Exception>();
            service.Fault = faults.Add;
            var results = new List<GroundReply>();
            service.Completed = (_, r) => results.Add(r);
            var pick = new GroundRequest { Number = 1, Action = GroundAction.Inspect, Ray = _ray };
            Assert.Equal(GroundStatus.Queued, service.Submit(_local, pick).Status);
            for (int i = 0; i < 20; i++) service.Update();
            var reply = Assert.Single(results);
            Assert.Single(faults);
            Assert.Equal(0, service.Waiting);
            if (crash == 0)
            {
                Assert.Equal(GroundStatus.Ready, reply.Status);
                Assert.True(reply.Wheels.Incomplete);
            }
            else
            {
                Assert.Equal(GroundStatus.Failed, reply.Status);
                Assert.Null(reply.Fit);
                Assert.Equal(1, Assert.Single(_world.Watches).Stops);
            }
            _world.OnDown = null;
            pick.Number++;
            Assert.Equal(GroundStatus.Queued, service.Submit(_local, pick).Status);
            for (int i = 0; i < 20; i++) service.Update();
            Assert.Equal(2, results.Count);
            Assert.Equal(GroundStatus.Ready, results[1].Status);
            service.Unload();
            Assert.All(_world.Watches, w => Assert.Equal(1, w.Stops));
        }

        [Fact]
        public void ForecastMatchesBothPassesAcrossSuccessiveRectangles()
        {
            Warehouse();
            Assert.Null(LivePiece.Resolve(Member(10), null, _content, _table, out var piece));
            Assert.Null(GroundTrial.Create(piece, _content, 0.5f, null, out var trial));
            var estimate = typeof(GroundTrial).Assembly.GetType("Scrapyard.Engine.Authoring.GroundJob")
                .GetMethod("Ticks", BindingFlags.Static | BindingFlags.NonPublic);
            var rng = new Random(2287);
            var terrain = new FlatTerrain(10);
            var planet = new PlanetGround { Id = 1, Centre = new Vector3D(0, -60000, 0), Terrain = terrain };
            for (int k = 0; k < 100; k++)
            {
                while (_shed.Grids.Count > 2) _shed.Grids.RemoveAt(2);
                _shed.Box = new BoundingBox(Vector3.Zero, new Vector3(rng.Next(1, 370), 1, rng.Next(1, 370)));
                int count = rng.Next(0, 12);
                for (int j = 0; j < count; j++)
                    _shed.Grids.Add(new GridMeasure { Blocks = 1,
                        Box = new BoundingBox(new Vector3(0, 20, 0), new Vector3(rng.Next(1, 200), 25, rng.Next(1, 200))) });
                int limit = rng.Next(1, 501);
                long forecast = (long)estimate.Invoke(null, new object[] { trial, terrain.SampleStep, limit });
                Assert.Null(trial.StartFit(planet, false, out var preview));
                int ticks = 0;
                do
                {
                    int calls = limit - (ticks == 0 ? 1 : 0), reductions = 500;
                    ticks++;
                    preview.Advance(ref calls, ref reductions);
                } while (!preview.Complete);
                Assert.Equal(StandingFailure.None, preview.Result.Value.Code);
                Assert.Equal(forecast, ticks + 1);
            }
        }
    }
}
