using System;
using System.Collections.Generic;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Tracking;
using Scrapyard.UnitTests.Prefabs;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public partial class SelectionTests
    {
        private readonly ClusterRecord _record = new ClusterRecord { Id = 1 };
        private PieceMeasure _shed;
        private ClusterTable _table;

        private SelectionService Warehouse(bool twoVehicles = false, bool dynamic = false)
        {
            var builder = new PrefabBuilder("Shed").Grid(isStatic: !dynamic).Armor(0, 0, 0)
                .Grid().Armor(0, 0, 0).Armor(1, 0, 0);
            if (twoVehicles) builder.Grid().Armor(0, 0, 0).Armor(1, 0, 0);
            var def = new StructureDef { Mod = "T", Id = "Shed", Pivot = new Vector3(1, 0, -1) };
            _shed = def.Piece = PieceMeasurer.Measure(builder.Build(), def, null, null, new List<PieceProblem>());
            _content.Structures.Add(def.Key, def);
            for (int j = 0; j < _shed.Grids.Count; j++)
                _record.Grids.Add(new TrackedGrid { EntityId = 10 + j, Grid = j, Structure = def.Key, Ownable = j > 0 });
            _record.Grids.Add(new TrackedGrid { EntityId = 20, Piece = 1, Structure = "T/Truck", Ownable = true });
            var truck = new StructureDef { Mod = "T", Id = "Truck" };
            truck.Piece = PieceMeasurer.Measure(new PrefabBuilder("Truck").Grid().Armor(0, 0, 0).Armor(1, 0, 0).Build(),
                truck, null, null, new List<PieceProblem>());
            _content.Structures.Add(truck.Key, truck);
            _table = new ClusterTable(0, 2, new[] { _record }, new EndedCluster[0]);
            return new SelectionService(_world, _content, _table);
        }

        private LiveGroup Member(long id)
        {
            var group = SupportTests.Grid(id);
            var grid = group.Grids[0];
            grid.Data.Large = true;
            grid.Data.Static = id == 10;
            grid.Name = id == 10 ? "Shed" : "Truck";
            grid.World = MatrixD.CreateTranslation((id - 10) * 5, 0, 0);
            return group;
        }

        [Theory]
        [InlineData(10, 11, PinMode.Auto, PinMode.Fixed)]
        [InlineData(11, 10, PinMode.Auto, PinMode.Ground)]
        [InlineData(11, 12, PinMode.Fixed, PinMode.Fixed)]
        [InlineData(11, 20, PinMode.Fixed, PinMode.Fixed)]
        [InlineData(20, 11, PinMode.Ground, PinMode.Ground)]
        public void IndependentGroupOnEitherSideNeverExports(int from, int to, PinMode request, PinMode actual)
        {
            var service = Warehouse(true);
            _world.Target = _world.Parent = Member(from);
            var selection = service.From(_local, _ray);
            Assert.Equal(SelectionOutcome.Selected, selection.Outcome);
            _world.Target = Member(to);
            var result = service.Measure(_local, _ray, request);
            Assert.Null(result.Failure);
            Assert.Equal(SelectionOutcome.MeasuredOnly, result.Outcome);
            Assert.Null(result.Pin);
            Assert.Equal(actual, result.Values.Mode);
            Assert.Equal(selection.Generation, result.Generation);
            var delta = result.Child.World.Translation - result.Parent.World.Translation;
            Assert.Equal(delta.X, result.Values.OffsetMetres.X, 6);
            if (actual == PinMode.Fixed)
            {
                Assert.Equal(delta, result.Values.OffsetMetres);
                Assert.Equal(Vector3D.Forward, result.Values.Forward);
                Assert.Equal(Vector3D.Up, result.Values.Up);
            }
            else
            {
                Assert.Contains("current pivots", result.Values.Note);
                Assert.Equal(0, result.Values.YawRadians, 6);
            }
            foreach (var piece in new[] { result.Parent, result.Child })
            {
                if (piece.Hit != 11 && piece.Hit != 12) continue;
                Assert.Equal(FrameSource.PrefabGroup, piece.Source);
                Assert.Equal("T/Shed", piece.OwnerKey);
                Assert.Null(piece.Key);
                Assert.Equal(FrameNotice.ProcessedGroup, piece.Notice);
                Assert.Contains("Processing", piece.Warning);
                Assert.DoesNotContain("helper", piece.Warning);
                Assert.Equal(piece.Hit - 10, piece.Component);
                Assert.Equal("Truck", piece.HitName);
                Assert.Equal("Truck", piece.ReferenceName);
            }
        }

        [Fact]
        public void BuildingAndSeparateTruckKeepTheirOwnSlots()
        {
            var service = Warehouse();
            _world.Parent = _world.Target = Member(10);
            var selection = service.From(_local, _ray, "Shed");
            Assert.Equal(FrameNotice.OtherGroupsRespawn, selection.Parent.Notice);
            Assert.Contains("original prefab positions", selection.Parent.Warning);
            Assert.Equal(2, selection.Parent.PrefabGrids);
            Assert.Equal(2, selection.Parent.PrefabGroups);
            Assert.Equal(1, selection.Parent.Count);
            _world.Target = Member(20);
            var first = service.Measure(_local, _ray);
            Assert.Equal(SelectionOutcome.Exportable, first.Outcome);
            Assert.Equal("T/Truck", first.Child.Key);
            _world.Target = Member(11);
            var part = service.Measure(_local, _ray);
            Assert.Null(part.Pin);
            Assert.True(part.Child.IsPart);
            Assert.Equal(selection.Generation, part.Generation);
            foreach (var name in new[] { "Truck", "T/Shed", "Missing" })
            {
                Assert.Contains("Split the prefab", service.From(_local, _ray, name).Failure);
                var refused = service.Measure(_local, _ray, PinMode.Fixed, name);
                Assert.Null(refused.Values);
                Assert.Equal(selection.Generation, refused.Generation);
            }
            _table.Untrack(11);
            _world.Target = Member(20);
            Assert.Equal(first.Pin.Xml, service.Measure(_local, _ray).Pin.Xml);
            Assert.Equal(1, service.Count);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        [InlineData(6)]
        [InlineData(7)]
        public void IncompleteOrConflictingMembershipNeverGrantsPartStatus(int fault)
        {
            var service = Warehouse(dynamic: fault == 0);
            _world.Target = Member(10);
            if (fault == 0 || fault == 1) _world.Target.Grids[0].Data.Static = false;
            if (fault == 2) _world.Target.Grids.Add(Member(11).Grids[0]);
            if (fault == 3) _shed.Components = null;
            if (fault == 4) _record.Grids[1].Grid = 0;
            if (fault == 5) _record.Grids[1].Structure = "T/Truck";
            if (fault == 6) _record.Grids[1].Grid = -1;
            if (fault == 7) _record.Grids[1].EntityId = 10;
            var result = service.From(_local, _ray);
            Assert.Equal(SelectionOutcome.Failed, result.Outcome);
            Assert.Null(result.Parent);
            Assert.Equal(0, service.Count);
        }

        [Fact]
        public void OnlyAnIdentifiableProcessingSplitCanCoexistWithTheStaticReference()
        {
            var service = Warehouse();
            var basis = _shed.Grids[0];
            basis.BlocksInFile = 20;
            basis.Blocks = 18;
            _table.Add(_record.Id, new TrackedGrid { EntityId = 19, Grid = -1, Structure = "T/Shed" });
            _world.Target = Member(19);
            Assert.Contains("Detached", service.From(_local, _ray).Failure);
            _world.Target = Member(10);
            Assert.Equal(10, service.From(_local, _ray).Parent.Reference);
            _world.Target = Member(11);
            Assert.True(service.From(_local, _ray).Parent.IsPart);

            _shed.Grids[1].BlocksInFile++;
            Assert.Contains("fragment", service.From(_local, _ray).Failure);
            _shed.Grids[1].BlocksInFile--;
            _world.Target = Member(10);
            basis.Blocks = _world.Target.Grids[0].Data.Blocks.Count;
            Assert.Contains("fragments", service.From(_local, _ray).Failure);
            _table.Untrack(10);
            _world.Target = Member(11);
            Assert.Contains("Missing original", service.From(_local, _ray).Failure);
        }

        [Fact]
        public void MissingAttachedGridCannotBeReclassifiedAsASeparatePart()
        {
            var service = Warehouse(true);
            _shed.Components[2] = 1;
            _world.Target = Member(11);
            _world.Target.Grids.Add(Member(12).Grids[0]);
            var complete = service.From(_local, _ray);
            Assert.True(complete.Parent.IsPart);
            _table.Untrack(12);
            _world.Target = Member(11);
            var damaged = service.From(_local, _ray);
            Assert.Contains("Missing prefab grid 2", damaged.Failure);
            Assert.Null(damaged.Parent);
            _world.Parent = _world.Target;
            _world.Target = Member(10);
            Assert.Null(service.Measure(_local, _ray).Values);
            Assert.Equal(0, service.Count);
        }

        [Fact]
        public void SecondStaticGroupRequiresGroundButCannotRepresentTheBuilding()
        {
            var service = Warehouse();
            _shed.Grids[0].Blocks = _shed.Grids[0].BlocksInFile = 3;
            _shed.Grids[1].Static = true;
            _world.Parent = _world.Target = Member(10);
            Assert.Null(service.From(_local, _ray).Failure);
            _world.Target = Member(11);
            _world.Target.Grids[0].Data.Static = true;
            var part = service.Measure(_local, _ray);
            Assert.Equal(SelectionOutcome.MeasuredOnly, part.Outcome);
            Assert.Equal(PinMode.Ground, part.Values.Mode);
            Assert.Null(service.Measure(_local, _ray, PinMode.Fixed).Values);
            Assert.Equal(0, _world.Casts);
        }

        [Fact]
        public void APartCanMeasureWithoutPassingThroughXmlPrecisionLimits()
        {
            var service = Warehouse();
            _world.Parent = _world.Target = Member(10);
            Assert.Null(service.From(_local, _ray).Failure);
            var position = MatrixD.CreateTranslation(16000000.125, 0, 0);
            _world.Target = Member(20);
            _world.Target.Grids[0].World = position;
            var refused = service.Measure(_local, _ray, PinMode.Fixed);
            Assert.Contains("1 mm", refused.Failure);
            Assert.Null(refused.Values);
            _world.Target = Member(11);
            _world.Target.Grids[0].World = position;
            var part = service.Measure(_local, _ray, PinMode.Fixed);
            Assert.Equal(SelectionOutcome.MeasuredOnly, part.Outcome);
            Assert.Null(part.Pin);
            Assert.Equal(part.Child.World.Translation - part.Parent.World.Translation, part.Values.OffsetMetres);
        }

        [Fact]
        public void TrackingEndInvalidatesPartInsteadOfSwitchingToLive()
        {
            var service = Warehouse();
            _world.Parent = _world.Target = Member(11);
            var old = service.From(_local, _ray);
            Assert.True(old.Parent.IsPart);
            _table.Untrack(11);
            _world.Target = Member(20);
            var refused = service.Measure(_local, _ray);
            Assert.Contains("Tracking ended", refused.Failure);
            Assert.Null(refused.Values);
            Assert.Equal(0, service.Count);
            _world.Target = Member(11);
            Assert.Equal(FrameSource.Live, service.From(_local, _ray).Parent.Source);
        }

        [Fact]
        public void WatchLossKeepsCauseAndGenerationWhileFailedPicksKeepFrom()
        {
            var losses = new List<(ulong, long, SelectionLoss)>();
            _service.Invalidated = (id, generation, cause) => losses.Add((id, generation, cause));
            var first = Select();
            var old = _world.Watches[0];
            old.Cause = SelectionLoss.Merged;
            old.Current = false;
            _service.Sweep();
            _service.Sweep();
            Assert.Equal((_local.Id, first.Generation, SelectionLoss.Merged), Assert.Single(losses));
            _world.Target = _world.Parent;
            var next = Select();
            old.Stop();
            _service.Sweep();
            _world.Target = null;
            Assert.Equal(next.Generation, _service.From(_local, _ray).Generation);
            Assert.Equal(next.Generation, _service.Measure(_local, _ray).Generation);
            Assert.Single(losses);
            Assert.Equal(1, _service.Count);
        }
    }
}
