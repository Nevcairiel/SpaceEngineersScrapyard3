using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Reports;
using Scrapyard.Engine.Settings;
using Scrapyard.Engine.Tracking;
using Scrapyard.UnitTests.Directing;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public sealed class GroundServiceTests : SelectionTestBase
    {
        private readonly WorldSettings _settings = new WorldSettings { StaticBurial = 1.25f };
        private readonly FlatTerrain _terrain = new FlatTerrain(10);
        private PlanetGround _planet;
        private readonly List<GroundReply> _results = new();
        private readonly List<SelectionLoss> _losses = new();
        private readonly List<Exception> _faults = new();
        private readonly GroundService _ground;

        public GroundServiceTests()
        {
            _planet = new PlanetGround { Id = 12, Terrain = _terrain, Centre = new Vector3D(0, -60000, 0) };
            _world.Parent = _world.Target;
            _world.Parent.Grids[0].Data.Large = _world.Parent.Grids[0].Data.Static = true;
            _ground = Start(_service);
        }

        private GroundService Start(SelectionService service) => new(service, _ => _planet, _settings)
        {
            Completed = (_, reply) => _results.Add(reply),
            Invalidated = (_, _, _, cause) => _losses.Add(cause),
            Fault = _faults.Add
        };

        private GroundRequest Inspect(long number = 1) =>
            new() { Number = number, Action = GroundAction.Inspect, Ray = _ray };

        private GroundStatus Send(GroundAction action, long number, long revision = 0, float offset = 0,
            long cancel = 0) => _ground.Submit(_local, new GroundRequest { Action = action, Number = number,
                Trial = _results.LastOrDefault()?.Trial ?? 0, Revision = revision, Offset = offset, CancelNumber = cancel }).Status;

        private GroundReply Drain(GroundService service = null)
        {
            service ??= _ground;
            int ticks = 0;
            while (service.Waiting > 0)
            {
                Assert.True(++ticks <= GroundService.Deadline);
                service.Update();
                Assert.InRange(service.Calls, 0, Math.Min(_settings.SamplesPerTick, 500));
                Assert.InRange(service.Reductions, 0, 500);
            }
            Assert.Empty(_faults);
            return _results.Last();
        }

        [Fact]
        public void IndependentParentAndGroundWithFreshCopyAndCachedAdjust()
        {
            var parent = _service.From(_local, _ray);
            Assert.Null(parent.Failure);
            Assert.Equal(GroundStatus.Queued, _ground.Submit(_local, Inspect()).Status);
            Assert.Equal(GroundStatus.Busy, _ground.Submit(_local, Inspect(2)).Status);
            Assert.Equal(0, _terrain.Calls);
            var first = Drain();
            Assert.Equal(GroundStatus.Ready, first.Status);
            Assert.Equal(1, first.Number);
            Assert.Null(first.Identity.Pose);
            Assert.Equal(1.25f, first.Fit.Burial);
            Assert.Equal(-1.25, first.Standing.Bottom);
            Assert.Equal(11, _terrain.Calls);
            Assert.Equal(4, _world.Reads);
            Assert.Equal(GroundStatus.Stale, Send(GroundAction.Adjust, 3));
            Assert.Equal(GroundStatus.Queued, Send(GroundAction.Adjust, 4, first.Revision, -2));
            var step = Drain();
            Assert.Same(first.Fit, step.Fit);
            Assert.True(step.Reused);
            Assert.Equal(-2, step.Standing.Bottom);
            Assert.Equal(11, _terrain.Calls);
            Assert.True(step.Revision > first.Revision);
            Assert.Equal(GroundStatus.Queued, Send(GroundAction.Copy, 5, step.Revision, -2));
            var copy = Drain();
            Assert.False(copy.Reused);
            Assert.NotSame(step.Fit, copy.Fit);
            Assert.Equal(step.Standing, copy.Standing);
            Assert.Equal(22, _terrain.Calls);
            Assert.Equal(GroundStatus.Queued, Send(GroundAction.Refresh, 6, copy.Revision, -3));
            Assert.Equal(-3, Drain().Standing.Bottom);
            Assert.Equal(33, _terrain.Calls);
            Assert.Equal(GroundStatus.Cleared, Send(GroundAction.Clear, 7));
            Assert.Equal(new[] { SelectionLoss.Cleared }, _losses);
            Assert.Equal(1, _service.Count);
            Assert.True(_world.Watches[0].Current);
            Assert.Equal(1, _world.Watches[1].Stops);
        }

        [Fact]
        public void CancelMatchesOnlyItsTicketAndClearFencesAnOlderPick()
        {
            Assert.Equal(GroundStatus.Queued, _ground.Submit(_local, Inspect()).Status);
            Assert.Equal(GroundStatus.Stale, Send(GroundAction.Cancel, 2, cancel: 99));
            var first = Drain();
            Assert.Equal(GroundStatus.Queued, Send(GroundAction.Copy, 3, first.Revision));
            _ground.Update();
            Assert.Equal(GroundStatus.Cancelled, Send(GroundAction.Cancel, 4, cancel: 3));
            Assert.True(_world.Watches.Single().Current);
            Assert.Equal(GroundStatus.Queued, Send(GroundAction.Adjust, 5, first.Revision));
            Assert.Equal(GroundStatus.Cleared, Send(GroundAction.Clear, 7));
            Assert.Equal(GroundStatus.Stale, _ground.Submit(_local, Inspect(6)).Status);
            _ground.Update();
            Assert.Equal(0, _ground.Waiting);
            Assert.Single(_results);
            Assert.Equal(1, _world.Watches.Single().Stops);
        }

        private (World world, GroundService service, SelectionOwner[] owners) Crowd()
        {
            var peers = Enumerable.Range(0, 10).Select(_ => new ReportPeer(Guid.NewGuid())).ToArray();
            var access = new SelectionAccess(() => 0, () => true, id => peers[id], _ => true, id => peers[id]);
            var world = new World(access);
            world.Parent = world.Target;
            var owners = Enumerable.Range(1, 9).Select(i => access.Guest((ulong)i, peers[i].Key)).ToArray();
            _settings.SamplesPerTick = 1;
            return (world, Start(new SelectionService(world, _content, new ClusterTable())), owners);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void OneReadPerTickEightAuthorsAndNoQueuedSampling(bool unload)
        {
            var (world, service, owners) = Crowd();
            Assert.Equal(GroundStatus.Queued, service.Submit(owners[0], Inspect()).Status);
            Assert.Equal(GroundStatus.Busy, service.Submit(owners[1], Inspect()).Status);
            service.Update();
            Assert.Equal(GroundStatus.Busy, service.Submit(owners[1], Inspect(2)).Status);
            for (int i = 1; i < 8; i++)
            {
                service.Update();
                Assert.Equal(GroundStatus.Queued, service.Submit(owners[i], Inspect(i + 2)).Status);
            }
            service.Update();
            Assert.Equal(GroundStatus.Busy, service.Submit(owners[8], Inspect()).Status);
            Assert.Equal(9, world.Reads);
            Assert.Equal(9, _terrain.Calls);
            Assert.Equal(8, service.Waiting);
            if (!unload)
            {
                Drain(service);
                Assert.Equal(new long[] { 1, 3, 4, 5, 6, 7, 8, 9 }, _results.Select(r => r.Number));
                Assert.All(_results, r => Assert.Equal(GroundStatus.Ready, r.Status));
                Assert.Equal(24, world.Reads);
            }
            service.Unload();
            service.Update();
            Assert.Equal(0, service.Waiting);
            Assert.Null(service.Completed);
            Assert.Null(service.Invalidated);
            Assert.Null(service.Fault);
            Assert.All(world.Watches, w => Assert.Equal(1, w.Stops));
            Assert.Equal(GroundStatus.Denied, service.Submit(owners[0], Inspect(20)).Status);
        }

        [Theory]
        [InlineData(SelectionLoss.Split)]
        [InlineData(SelectionLoss.Merged)]
        [InlineData(SelectionLoss.Membership)]
        [InlineData(SelectionLoss.Closed)]
        public void QueuedGroupLossNeverRecasts(SelectionLoss cause)
        {
            var (world, service, owners) = Crowd();
            service.Submit(owners[0], Inspect());
            service.Update();
            service.Update();
            service.Submit(owners[1], Inspect(12));
            world.Watches[1].Cause = cause;
            world.Watches[1].Current = false;
            service.Update();
            Assert.Equal(GroundStatus.Lost, _results.Single().Status);
            Assert.Equal(3, world.Reads);
            Assert.Equal(1, service.Waiting);
            service.Unload();
            Assert.All(world.Watches, w => Assert.Equal(1, w.Stops));
        }

        [Theory]
        [InlineData("motion")]
        [InlineData("moving")]
        [InlineData("burial")]
        [InlineData("planet")]
        [InlineData("step")]
        [InlineData("geometry")]
        [InlineData("hit")]
        [InlineData("watch")]
        [InlineData("membership")]
        public void RecheckBeforePublication(string change)
        {
            _ground.Submit(_local, Inspect());
            _ground.Update();
            var grid = _world.Parent.Grids[0];
            switch (change)
            {
                case "motion": grid.World = MatrixD.CreateTranslation(0, 0.021, 0); break;
                case "moving": grid.Linear = Vector3D.Right; break;
                case "burial": _settings.StaticBurial += 0.01f; break;
                case "planet": _planet = null; break;
                case "step": _terrain.SampleStep -= 1; break;
                case "geometry": grid.Data.Blocks.RemoveAll(b => b.Min.X == 3); break;
                case "hit": _world.Parent.Hit++; break;
                case "watch": _world.Watches.Single().Current = false; break;
                case "membership": _world.Parent.Grids.Add(SupportTests.Grid(2).Grids.Single()); break;
            }
            var failed = Drain();
            Assert.NotEqual(GroundStatus.Ready, failed.Status);
            Assert.Null(failed.Fit);
            Assert.Equal(1, _world.Watches.Single().Stops);
        }

        [Fact]
        public void RevokeDuringSurveyAndReconnectWithNewPlayer()
        {
            _world.OnDown = () => _world.Denied = true;
            _ground.Submit(_local, Inspect());
            _ground.Update();
            _ground.Update();
            Assert.Empty(_results);
            Assert.Equal(0, _ground.Waiting);
            Assert.Equal(1, _world.Watches.Single().Stops);
            _world.OnDown = null;
            _world.Denied = false;
            _world.Player = new object();
            Assert.Equal(GroundStatus.Denied, _ground.Submit(_local, Inspect(2)).Status);
            _ground.Update();
            Assert.Equal(GroundStatus.Queued, _ground.Submit(_world.Access.Local(), Inspect()).Status);
            Assert.Equal(GroundStatus.Ready, Drain().Status);
            _world.Player = null;
            _ground.Update();
            Assert.Equal(SelectionLoss.Access, _losses.Single());
            Assert.All(_world.Watches, w => Assert.Equal(1, w.Stops));
        }

        [Fact]
        public void TrackingEndsWithTheTargetStillInTheWorld()
        {
            var service = Start(Warehouse());
            _world.Parent = _world.Target = Member(10);
            Assert.Equal(GroundStatus.Queued, service.Submit(_local, Inspect()).Status);
            var first = Drain(service);
            Assert.Equal(GroundStatus.Ready, first.Status);
            _record.Grids[0].Grid++;
            service.Update();
            Assert.Equal(SelectionLoss.Changed, _losses.Single());
            Assert.Equal(1, _world.Watches.Single().Stops);
        }

        [Fact]
        public void QueueTimeCountsBeforeAllocatingOrReadingTerrain()
        {
            var (world, service, owners) = Crowd();
            // 23 x 23 at a 1 m step, 0.5 m cells.
            _terrain.SampleStep = 1;
            world.Parent = world.Target = SupportTests.Grid(1, 44);
            service.Submit(owners[0], Inspect());
            service.Update();
            service.Update();
            service.Submit(owners[1], Inspect(2));
            Drain(service);
            Assert.Equal(new[] { GroundStatus.Ready, GroundStatus.Budget }, _results.Select(x => x.Status));
            Assert.Equal(531, _terrain.Calls);
            Assert.Equal(1, world.Watches[1].Stops);
        }

        [Theory]
        [InlineData(500, 400)]
        [InlineData(270, 570)]
        [InlineData(269, 0)]
        public void BothPassesAndFinalReadMustFit(int limit, int ticks)
        {
            var service = Start(Warehouse());
            _shed.Box = new BoundingBox(Vector3.Zero, new Vector3(1570, 1, 1580));
            _world.Parent = _world.Target = Member(10);
            _settings.SamplesPerTick = limit;
            Assert.Equal(GroundStatus.Queued, service.Submit(_local, Inspect()).Status);
            int count = 0, reductions = 0;
            while (service.Waiting > 0)
            {
                int before = _terrain.Calls;
                service.Update();
                Assert.Equal(service.Calls, _terrain.Calls - before);
                Assert.InRange(service.Calls, 0, limit);
                Assert.InRange(service.Reductions, 0, 500);
                reductions += service.Reductions;
                Assert.True(++count <= GroundService.Cutoff);
            }
            Assert.Empty(_faults);
            Assert.Equal(ticks == 0 ? 1 : ticks, count);
            Assert.Equal(ticks == 0 ? 0 : 99857, _terrain.Calls);
            Assert.Equal(ticks == 0 ? 0 : 99855, reductions);
            Assert.Equal(ticks == 0 ? GroundStatus.Budget : GroundStatus.Ready, _results.Single().Status);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ReplacingPlanetOrProviderForcesServerRefit(bool replacePlanet)
        {
            _ground.Submit(_local, Inspect());
            var first = Drain();
            if (replacePlanet)
                _planet = new PlanetGround { Id = _planet.Id, Centre = _planet.Centre, Radius = _planet.Radius };
            var other = new FlatTerrain(21);
            _planet.Terrain = other;
            Assert.Equal(GroundStatus.Queued, Send(GroundAction.Adjust, 2, first.Revision, -2));
            var changed = Drain();
            Assert.Equal(GroundStatus.Ready, changed.Status);
            Assert.False(changed.Reused);
            Assert.Equal(11, other.Calls);
            Assert.Equal(21, changed.Fit.Ground.Y);
            Assert.Equal(first.Trial, changed.Trial);
            Assert.NotSame(first.Fit, changed.Fit);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ReplacementCallbacksCannotResurrectOrSwallowAResult(bool clear)
        {
            _ground.Submit(_local, Inspect());
            var first = Drain();
            for (int i = 0; i < 16; i++) _ground.Update();
            _ground.Invalidated += (_, _, _, cause) =>
            {
                if (cause != SelectionLoss.Replaced) return;
                if (clear) Assert.Equal(GroundStatus.Cleared, Send(GroundAction.Clear, 3));
                else throw new InvalidOperationException("callback");
            };
            Assert.Equal(GroundStatus.Queued, _ground.Submit(_local, Inspect(2)).Status);
            _ground.Update();
            _ground.Update();
            if (clear)
            {
                Assert.Single(_results);
                Assert.Empty(_faults);
                Assert.All(_world.Watches, w => Assert.Equal(1, w.Stops));
            }
            else
            {
                Assert.Equal("callback", Assert.Single(_faults).Message);
                Assert.Equal(2, _results.Count);
                Assert.NotEqual(first.Trial, _results.Last().Trial);
                var stale = _ground.Submit(_local, new GroundRequest { Action = GroundAction.Copy,
                    Trial = first.Trial, Revision = first.Revision, Offset = -1, Number = 4 });
                Assert.Equal(GroundStatus.Stale, stale.Status);
                Assert.Null(stale.Fit);
            }
        }

        [Fact]
        public void AFailedReplacementCannotCopyTheOldSelection()
        {
            _ground.Submit(_local, Inspect());
            var first = Drain();
            for (int i = 0; i < 16; i++) _ground.Update();
            _world.Target = null;
            Assert.Equal(GroundStatus.Failed, _ground.Submit(_local, Inspect(2)).Status);
            Assert.Equal(GroundStatus.Failed, Send(GroundAction.Copy, 3, first.Revision));
            Assert.Equal(GroundStatus.Queued, Send(GroundAction.Refresh, 4, first.Revision));
            var current = Drain();
            Assert.Equal(first.Trial, current.Trial);
            Assert.Equal(GroundStatus.Queued, Send(GroundAction.Copy, 5, current.Revision));
            Assert.Equal(GroundStatus.Ready, Drain().Status);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void StaleRevisionWithholdsFitAfterFailedPickOrProviderChange(bool failedPick)
        {
            _ground.Submit(_local, Inspect());
            var first = Drain();
            Assert.Equal(GroundStatus.Queued, Send(GroundAction.Adjust, 2, first.Revision, -2));
            var current = Drain();
            Assert.True(current.Reusable);
            if (failedPick)
            {
                for (int i = 0; i < 16; i++) _ground.Update();
                _world.Target = null;
                Assert.Equal(GroundStatus.Failed, _ground.Submit(_local, Inspect(3)).Status);
            }
            else _planet.Terrain = new FlatTerrain(21);

            var stale = _ground.Submit(_local, new GroundRequest { Action = GroundAction.Refresh,
                Trial = first.Trial, Revision = first.Revision, Number = 4, Offset = -3 });
            Assert.Equal(GroundStatus.Stale, stale.Status);
            Assert.Equal(current.Revision, stale.Revision);
            Assert.Equal(-2, stale.Offset);
            Assert.Null(stale.Fit);
            Assert.False(stale.Reusable);
            Assert.Equal(0, _ground.Waiting);
        }

        [Fact]
        public void AccessLossDoesNotForgetTheGuestSerialFence()
        {
            var (_, service, owners) = Crowd();
            Assert.Equal(GroundStatus.Queued, service.Submit(owners[0], Inspect(20)).Status);
            service.Revoke(owners[0].Id);
            service.Update();
            Assert.Equal(GroundStatus.Stale, service.Submit(owners[0], Inspect(19)).Status);
            Assert.Equal(GroundStatus.Queued, service.Submit(owners[0], Inspect(21)).Status);
        }

        [Fact]
        public void IdleGuestChecksPeerAndAdminEveryTickWithoutRepeatedPlayerQueries()
        {
            var peer = new ReportPeer(Guid.NewGuid());
            int lookups = 0;
            bool admin = true;
            var access = new SelectionAccess(() => 1, () => true, _ => { lookups++; return peer; },
                _ => admin, _ => peer);
            var world = new World(access);
            var service = new GroundService(new SelectionService(world, _content, new ClusterTable()),
                _ => _planet, _settings, access.Connected);
            var owner = access.Guest(2, peer.Key);
            Assert.Equal(GroundStatus.Queued, service.Submit(owner, Inspect()).Status);
            service.Update();
            service.Update();
            int initial = lookups;
            for (int i = 0; i < 55; i++) service.Update();
            Assert.Equal(initial, lookups);
            admin = false;
            service.Update();
            Assert.Equal(1, world.Watches.Single().Stops);
        }

        [Fact]
        public void ABlockedInspectorGetsAnOpeningUnderContinuousAdjustments()
        {
            var (world, service, owners) = Crowd();
            service.Submit(owners[0], Inspect());
            var first = Drain(service);
            var adjust = new GroundRequest { Number = 2, Action = GroundAction.Adjust, Trial = first.Trial,
                Revision = first.Revision, Offset = 1 };
            Assert.Equal(GroundStatus.Queued, service.Submit(owners[0], adjust).Status);
            for (int i = 1; i <= 2; i++)
            {
                service.Update();
                Assert.Equal(GroundStatus.Busy, service.Submit(owners[1], Inspect(i)).Status);
            }
            adjust.Number++;
            adjust.Revision = _results.Last().Revision;
            Assert.Equal(GroundStatus.Queued, service.Submit(owners[0], adjust).Status);
            int before = world.Reads;
            service.Update();
            Assert.Equal(GroundStatus.Queued, service.Submit(owners[1], Inspect(3)).Status);
            Assert.Equal(before + 1, world.Reads);
            Assert.Equal(GroundStatus.Ready, Drain(service).Status);
            Assert.Equal(4, _results.Count);
        }

        [Fact]
        public void LossCallbackCannotTakeAnotherSnapshotInsideUpdate()
        {
            var (world, service, owners) = Crowd();
            service.Submit(owners[0], Inspect());
            Drain(service);
            service.Update();
            Assert.Equal(GroundStatus.Queued, service.Submit(owners[1], Inspect()).Status);
            world.Watches[0].Current = false;
            GroundStatus? status = null;
            service.Invalidated += (_, _, _, _) => status = service.Submit(owners[2], Inspect()).Status;
            int before = world.Reads;
            service.Update();
            Assert.Equal(GroundStatus.Busy, status);
            Assert.Equal(before + 1, world.Reads);
            Assert.Equal(GroundStatus.Ready, Drain(service).Status);
        }

        [Fact]
        public void InheritedStaticLiftIsReportedAndRetainedExactly()
        {
            var service = Start(Warehouse());
            var definition = _content.Structures["T/Shed"];
            Assert.False(definition.GroundOffsetIsOwn);
            definition.GroundOffset = 0.75f;
            _world.Parent = _world.Target = Member(10);
            var draft = new GroundDraft(_world, () => true, _copies.Add);
            service.Submit(_local, draft.Inspect(_ray).Value);
            Assert.True(draft.Receive(Drain(service), true));
            Assert.Equal(0.75f, draft.View.Effective);
            Assert.Equal(GroundWarning.StaticLift, draft.View.Warning);
            var check = draft.Check().Value;
            Assert.Equal(GroundAction.Copy, check.Action);
            Assert.Equal(GroundStatus.Queued, service.Submit(_local, check).Status);
            Assert.Equal("GroundOffset=\"0.75\"", GroundOffset.Attribute(Drain(service).Offset));
        }

        private sealed class ConcurrentDirector : DirectorTestBase
        {
            public ConcurrentDirector()
            {
                Put(Player(1, OnA(0)));
                for (int i = 0; i < 60; i++) Tick();
                Assert.Single(D.Jobs);
            }

            internal int Step(int budget)
            {
                int before = _terrainA.Calls;
                Tick(budget);
                return _terrainA.Calls - before;
            }
        }

        [Theory]
        [InlineData(500)]
        [InlineData(5)]
        public void DirectorReceivesItsFullIndependentBudget(int budget)
        {
            var baseline = new ConcurrentDirector();
            var director = new ConcurrentDirector();
            _settings.SamplesPerTick = budget;
            _world.Parent = _world.Target = SupportTests.Grid(1, 64);
            _ground.Submit(_local, Inspect());
            bool overlap = false;
            for (int i = 0; i < 80; i++)
            {
                _ground.Update();
                int actual = director.Step(budget);
                Assert.Equal(baseline.Step(budget), actual);
                Assert.InRange(_ground.Calls, 0, budget);
                overlap |= actual > 0 && _ground.Calls > 0;
            }
            Assert.True(overlap);
            Assert.Equal(GroundStatus.Ready, _results.Single().Status);
        }
    }
}
