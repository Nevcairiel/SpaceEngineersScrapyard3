using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Reports;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public class SelectionTests : SelectionTestBase
    {
        // Group expansion belongs to the game API. Guard all three reads (pick, watch and refresh)
        // against logical connector links and physical gear links without loading the game.
        // A pattern over the source text of Game/Authoring stands in for behaviour only the
        // game can show. It catches a read with another link type written out in a file at
        // the top of that folder; it fails on a reformat of the call and misses a read in a
        // subfolder or through a helper outside that folder. The in-game case live-selection
        // holds the gear part for a pick, with a real locked gear ("Locked gear joined its
        // bed"); for connectors this test is the only check.
        [Fact]
        public void SelectionNeverFollowsConnectorsOrLandingGear()
        {
            var folder = Path.Combine(RepositoryPaths.EngineSource, "..", "Game", "Authoring");
            var reads = Directory.GetFiles(folder, "*.cs").SelectMany(file =>
                Regex.Matches(File.ReadAllText(file), @"\.GetGridGroup\(([^)]+)\)").Cast<Match>()).ToList();
            Assert.NotEmpty(reads);
            Assert.All(reads, read => Assert.Equal("GridLinkTypeEnum.Mechanical", read.Groups[1].Value));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HostUsesNoPeerAndReReadsMovingParent(bool online)
        {
            _world.Online = online;
            long generation = Select().Generation;
            _world.Target.Grids[0].World = MatrixD.CreateTranslation(12, 4, 5);
            Assert.Equal(12, _service.Measure(_local, _ray, PinMode.Fixed).Pin.Placement.Offset.X);
            _world.Parent.Grids[0].World = MatrixD.CreateTranslation(10, 0, 0);
            _world.Parent.Grids[0].Linear = Vector3D.Right;
            var again = _service.Measure(_local, _ray, PinMode.Fixed);
            Assert.Equal(2, again.Pin.Placement.Offset.X);
            Assert.Equal(generation, again.Generation);
            Assert.True(again.Parent.Moving);
            Assert.Equal(0, _world.Peers);
            Assert.Equal(0, _world.Casts);
            Assert.Equal(0, _world.Gravity);
            Assert.Null(_service.Clear(_local).Failure);
            Assert.Null(_service.Clear(_local).Failure);
            Assert.Equal(1, _world.Watches.Single().Stops);
        }

        [Fact]
        public void SelectionFailuresKeepContextWithoutChangingTheHudCategory()
        {
            var selected = Select();
            _world.Target.Grids[0].Data.Blocks.Clear();
            var empty = _service.Measure(_local, _ray);
            Assert.Equal(MeasureFailure.Other, empty.Code);
            Assert.Contains("empty", empty.Failure);
            _world.Target = SupportTests.Grid(2, 91);
            var oversized = _service.Measure(_local, _ray);
            Assert.Equal(MeasureFailure.SizeLimit, oversized.Code);
            Assert.Contains("8192 blocks at grid 2", oversized.Failure);
            Assert.Equal(selected.Generation, oversized.Generation);
            _world.Parent = null;
            var lost = _service.Measure(_local, _ray);
            Assert.Equal(MeasureFailure.ParentLost, lost.Code);
            Assert.Contains("selected grid is gone", lost.Failure);
            Assert.Contains("/sy measure parent", lost.Failure);
            Assert.Equal(0, lost.Generation);
        }

        [Fact]
        public void GuestCannotClaimHostAndRenewalKeepsItsOwnSelection()
        {
            _world.Peer = new ReportPeer(Guid.NewGuid());
            Assert.Null(_world.Access.Guest(8, _world.Peer.Key));
            long hostGeneration = Select().Generation;
            _world.Online = true;
            Assert.Null(_world.Access.Guest(7, _world.Peer.Key));
            Assert.Null(_world.Access.Guest(8, Guid.Empty));
            Assert.Null(_world.Access.Guest(8, Guid.NewGuid()));
            var guest = _world.Access.Guest(8, _world.Peer.Key);
            var first = _service.From(guest, _ray);
            Assert.NotEqual(hostGeneration, first.Generation);
            Assert.Equal(2, _service.Count);
            _service.Sweep();
            _world.Parent = SupportTests.Grid(2);
            _world.Target = SupportTests.Grid(3);
            var renewed = _world.Access.Guest(8, _world.Peer.Key);
            Assert.Equal(first.Generation, _service.Measure(renewed, _ray).Generation);
            _world.Visitor = new object();
            Assert.NotNull(_service.Measure(guest, _ray).Failure);
            Assert.Equal(1, _service.Count);
            var next = _world.Access.Guest(8, _world.Peer.Key);
            Assert.Null(_service.From(next, _ray).Failure);
            Assert.NotNull(_service.Clear(guest).Failure);
            Assert.Equal(2, _service.Count);
            _world.Peer = new ReportPeer(_world.Peer.Key);
            _service.Sweep();
            Assert.Equal(1, _service.Count);
            _world.Parent = SupportTests.Grid(1);
            Assert.Equal(hostGeneration, _service.Measure(_local, _ray).Generation);
            _world.Host = 0;
            _service.Sweep();
            Assert.Equal(0, _service.Count);
            Assert.All(_world.Watches, w => Assert.Equal(1, w.Stops));
        }

        [Fact]
        public void SameSettledInputGivesSameResultForHostAndGuest()
        {
            _world.Online = true;
            _world.Peer = new ReportPeer(Guid.NewGuid());
            var guest = _world.Access.Guest(8, _world.Peer.Key);
            Assert.Null(_service.From(guest, _ray).Failure);
            Select();
            Assert.Equal(_service.Measure(guest, _ray).Pin.Xml, _service.Measure(_local, _ray).Pin.Xml);
            _world.Peer = null;
            _service.Sweep();
            Assert.Equal(1, _service.Count);
            _service.Unload();
            _service.Unload();
            Assert.All(_world.Watches, w => Assert.Equal(1, w.Stops));
            Assert.NotNull(_service.From(_local, _ray).Failure);
        }

        [Fact]
        public void FailedReplacementPreservesValidParentAndReleasesPartialHooks()
        {
            var id = Select().Generation;
            _world.WatchFails = true;
            Assert.NotNull(_service.From(_local, _ray).Failure);
            Assert.Equal(1, _world.Watches.Last().Stops);
            _world.Target = null;
            Assert.NotNull(_service.From(_local, _ray).Failure);
            _world.Target = SupportTests.Grid(3);
            Assert.Equal(id, _service.Measure(_local, _ray).Generation);
            _world.WatchFails = false;
            var replacement = _service.From(_local, _ray);
            Assert.True(replacement.Generation > id);
            Assert.Equal(1, _world.Watches.First().Stops);
            _world.Watches.Last().Current = false;
            Assert.NotNull(_service.Measure(_local, _ray).Failure);
            Assert.Equal(0, _service.Count);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void StaleParentCannotBeReused(int change)
        {
            Select();
            if (change == 0) _world.Parent = null;
            if (change == 1) _world.Parent = SupportTests.Grid(7);
            if (change == 2) _world.Parent.Grids.Add(SupportTests.Grid(4).Grids[0]);
            if (change == 3) _world.Player = new object();
            Assert.Null(_service.Measure(_local, _ray).Pin);
            Assert.Equal(0, _service.Count);
            Assert.Equal(1, _world.Watches.Single().Stops);
        }

        [Fact]
        public void NoWorldReadsUntilAuthorizedAndReady()
        {
            _world.Denied = true;
            Assert.NotNull(_service.From(_local, _ray).Failure);
            Assert.NotNull(_service.From(null, _ray).Failure);
            _world.Denied = false;
            Assert.NotNull(new SelectionService(_world, _content, null).From(_local, _ray).Failure);
            _world.Player = null;
            Assert.Null(_world.Access.Local());
            Assert.Equal(0, _world.Reads);
        }

        [Fact]
        public void InvalidRayAndConflictingModesDoNoWork()
        {
            foreach (var direction in new[] { Vector3D.Zero, new Vector3D(double.NaN), 1.01 * Vector3D.Up, new Vector3D(double.PositiveInfinity) })
                Assert.NotNull(_service.From(_local, new SelectionRay(Vector3D.Zero, direction)).Failure);
            Assert.NotNull(_service.From(_local, new SelectionRay(new Vector3D(1e8, 0, 0), Vector3D.Left)).Failure);
            Assert.NotNull(_service.From(_local, new SelectionRay(new Vector3D(99999999, 0, 0), Vector3D.Right)).Failure);
            Assert.Equal(0, _world.Reads);
            Select();
            Assert.NotNull(_service.Measure(_local, _ray, PinMode.Ground | PinMode.Fixed).Failure);
            Assert.Equal(1, _world.Reads);
        }

        [Fact]
        public void AnotherSubgridOfParentIsSelfEvenIfHitIsDifferent()
        {
            Select();
            _world.Target.Grids.Add(SupportTests.Grid(1).Grids[0]);
            Assert.Contains("outside", _service.Measure(_local, _ray).Failure);
            Assert.Equal(0, _world.Casts);
        }

        [Fact]
        public void MovingStationWheelNeverProbesEvenForFixedRefusal()
        {
            var generation = Select().Generation;
            var station = SupportTests.Grid(3).Grids[0];
            station.Data.Static = true;
            _world.Target.Grids.Add(station);
            Assert.NotNull(_service.Measure(_local, _ray, PinMode.Fixed).Failure);
            var result = _service.Measure(_local, _ray);
            Assert.True(result.Pin.Placement.OnGround);
            Assert.Equal(generation, result.Generation);
            Assert.Equal(2, result.Child.Count);
            Assert.Equal(2, result.Child.Hit);
            Assert.Equal(3, result.Child.Reference);
            _world.NoMap = true;
            Assert.Null(_service.Measure(_local, _ray).Pin);
            Assert.Equal(0, _world.Gravity);
            Assert.Equal(0, _world.Casts);
        }

        [Fact]
        public void OverlappingDeckPreservesParentAndAllowsExplicitModes()
        {
            var generation = Select().Generation;
            _world.SupportType = SurfaceKind.Terrain;
            _world.OverlappingDeck = true;
            var automatic = _service.Measure(_local, _ray);
            Assert.Null(automatic.Pin);
            Assert.Contains("overlap", automatic.Failure);
            Assert.Equal(SupportKind.Uncertain, automatic.Survey.Kind);
            int casts = _world.Casts;
            var floor = _service.Measure(_local, _ray, PinMode.Fixed);
            var terrain = _service.Measure(_local, _ray, PinMode.Ground);
            Assert.False(floor.Pin.Placement.OnGround);
            Assert.True(terrain.Pin.Placement.OnGround);
            Assert.Equal(generation, floor.Generation);
            Assert.Equal(generation, terrain.Generation);
            Assert.Equal(casts, _world.Casts);
        }

        [Fact]
        public void AutomaticSupportIsRecheckedAndNeverReplacesTheParent()
        {
            var generation = Select().Generation;
            var floor = _service.Measure(_local, _ray);
            Assert.False(floor.Pin.Placement.OnGround);
            Assert.Equal(1, floor.Parent.Reference);
            Assert.Equal(999, floor.Survey.SupportingGrid);
            _world.SupportType = SurfaceKind.Terrain;
            var terrain = _service.Measure(_local, _ray);
            Assert.True(terrain.Pin.Placement.OnGround);
            Assert.Contains("current pivots", terrain.Pin.Note);
            Assert.Equal(generation, terrain.Generation);
            Assert.Equal(2 * Support.MaxCasts, _world.Casts);
            _world.NoMap = true;
            _world.DownAxis = Vector3D.Zero;
            var advice = _service.Measure(_local, _ray).Failure;
            Assert.Contains("/sy measure fixed", advice);
            Assert.DoesNotContain("/sy measure ground", advice);
            Assert.NotNull(_service.Measure(_local, _ray, PinMode.Fixed).Pin);
            Assert.Null(_service.Measure(_local, _ray, PinMode.Ground).Pin);
            Assert.Equal(2 * Support.MaxCasts, _world.Casts);
            Assert.Equal(1, _service.Count);
        }

        [Fact]
        public void NamedFrameAppliesToOneRoleAndPreservesTheOriginalDefinition()
        {
            var def = PlanBuilder.Box(3, 5, 6).Static().Build();
            def.Mod = "A";
            def.Id = "Frame";
            def.Pivot = new Vector3(1, 0, 0);
            _content.Structures.Add(def.Key, def);
            _content.Structures.Add("B/Frame", def);
            Assert.NotNull(_service.From(_local, _ray, "Frame").Failure);
            Assert.NotNull(_service.From(_local, _ray, "Missing").Failure);
            Assert.Null(_service.From(_local, _ray, def.Key).Failure);
            _world.Target = SupportTests.Grid(2);
            Assert.Null(_service.Measure(_local, _ray, PinMode.Fixed, def.Key).Pin);
            var next = _service.Measure(_local, _ray, PinMode.Fixed);
            Assert.Equal(FrameSource.LiveOverride, next.Parent.Source);
            Assert.Equal(FrameSource.Live, next.Child.Source);
            Assert.Equal(-1, next.Pin.Placement.Offset.X);
            Assert.True(def.Piece.HasStatic);
            Assert.False(_world.Target.Grids[0].Data.Static);
        }
    }
}
