using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Tracking;
using Scrapyard.Engine.Directing;
using Scrapyard.UnitTests.Planning;
using Scrapyard.UnitTests.Prefabs;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public class LivePieceTests
    {
        private readonly ContentRegistry _content = new ContentRegistry(new ContentLog());
        private readonly ClusterRecord _record = new ClusterRecord { Id = 9 };
        private readonly StructureDef _structure = new StructureDef { Mod = "T", Id = "Truck" };
        private readonly LiveGroup _group = SupportTests.Grid(10);
        private ClusterTable Table() => new ClusterTable(0, 10, new[] { _record }, new EndedCluster[0]);

        public LivePieceTests()
        {
            _content.Structures.Add(_structure.Key, _structure);
            _structure.Piece = new PieceMeasure { SourceGrid = 2 };
            _structure.Piece.Grids.Add(new GridMeasure { BlocksInFile = 12 });
            _structure.Piece.Grids.Add(new GridMeasure
            {
                Blocks = 3, BlocksInFile = 7, Removed = new List<int> { 2 }, ToPiece = MatrixD.CreateTranslation(1, 2, 3)
            });
            _structure.Piece.Grids.Add(new GridMeasure { Blocks = 5, BlocksInFile = 5, ToPiece = MatrixD.Identity });
            _group.Grids.Add(SupportTests.Grid(20).Grids[0]);
            _group.Grids[1].World = MatrixD.CreateTranslation(20, 0, 0);
            _record.Grids.Add(new TrackedGrid { EntityId = 10, Structure = _structure.Key, Grid = 2 });
            _record.Grids.Add(new TrackedGrid { EntityId = 20, Structure = _structure.Key, Grid = 1 });
        }

        [Theory]
        [InlineData(5)]
        [InlineData(6)]
        public void ReferenceUsesBuilderCountEvenWhenSourceAndMostKnownBlocksDiffer(int count)
        {
            _structure.Piece.Grids[2].BlocksInFile = count;
            Assert.Null(LivePiece.Resolve(_group, "Truck", _content, Table(), out var initial));
            Assert.Equal(20, initial.Reference);
            Assert.Equal(new Vector3D(19, -2, -3), initial.World.Translation);
            _group.Grids[0].World = MatrixD.CreateRotationY(1.7);
            _group.Grids.Reverse();
            Assert.Null(LivePiece.Resolve(_group, null, _content, Table(), out var moved));
            Assert.Equal(initial.World, moved.World);
            Assert.Equal(FrameSource.Tracked, moved.Source);
            _content.Structures.Add("T/Other", new StructureDef { Mod = "T", Id = "Other" });
            Assert.Contains("belongs", LivePiece.Resolve(_group, "Other", _content, Table(), out _));
        }

        [Theory]
        [InlineData(0, "Detached")]
        [InlineData(1, "Missing prefab")]
        [InlineData(2, "tracks only part of this build")]
        [InlineData(3, "different")]
        [InlineData(4, "different")]
        [InlineData(5, "index")]
        [InlineData(6, "index")]
        [InlineData(7, "index")]
        [InlineData(8, "Missing tracked")]
        [InlineData(9, "outside")]
        [InlineData(10, "finish")]
        [InlineData(11, "index")]
        public void IncompleteOrConflictingTrackedPiecesCannotFallBackToLive(int change, string expected)
        {
            switch (change)
            {
                case 0: _record.Grids[1].Grid = -1; break;
                case 1: _group.Grids.RemoveAt(1); break;
                case 2: _record.Grids.RemoveAt(1); break;
                case 3: _record.Grids[1].Piece++; break;
                case 4: _record.Grids[1].Structure = "T/Other"; break;
                case 5: _record.Grids[1].Grid = 3; break;
                case 6: _record.Grids[1].Grid = 2; break;
                case 7: _record.Grids[1].Grid = 0; break;
                case 8: _content.Structures.Clear(); break;
                case 9: _record.Grids.Add(new TrackedGrid { EntityId = 30, Grid = -1, Structure = _structure.Key }); break;
                case 11: _group.Grids[1].Data.Large = true; break;
            }
            var table = Table();
            if (change == 10) _record.Placing = true;
            Assert.Contains(expected, LivePiece.Resolve(_group, null, _content, table, out var result));
            Assert.Null(result);
        }

        [Fact]
        public void DamageToTheFirstGridExplainsPartialTrackingWithoutAnEntityId()
        {
            _record.Grids[1].Ownable = true; // Keep the remaining grid tracked after the split.
            var table = Table();
            table.Untrack(10);
            Assert.Equal("Scrapyard tracks only part of this build. It may have been damaged or modified. Try measuring an intact copy.",
                LivePiece.Resolve(_group, null, _content, table, out var result));
            Assert.Null(result);
        }

        [Fact]
        public void JoinedSpawnsExplainWhyTheGridsMustBeSeparated()
        {
            var other = new ClusterRecord { Id = 10 };
            other.Grids.Add(_record.Grids[1]);
            _record.Grids.RemoveAt(1);
            var table = new ClusterTable(0, 11, new[] { _record, other }, new EndedCluster[0]);
            Assert.Contains("separate Scrapyard spawns", LivePiece.Resolve(_group, null, _content, table, out var result));
            Assert.Null(result);
        }

        [Fact]
        public void StableLiveOrderAndFrameMatchIndependentPrefabAtLargeCoordinates()
        {
            var a = _group.Grids[0];
            var b = _group.Grids[1];
            var tilt = MatrixD.CreateRotationX(0.35);
            var position = new Vector3D(10000000, -20000000, 30000000);
            a.World = tilt * MatrixD.CreateTranslation(position);
            b.World = MatrixD.CreateTranslation(20, 0, 0) * a.World;
            foreach (var grid in _group.Grids)
            {
                grid.Data.Blocks.Clear();
                grid.Data.Blocks.Add(new BlockData { Type = "RemoteControl", Min = Vector3I.One, Role = BlockRole.RemoteControl, Forward = Base6Directions.Direction.Left });
                grid.Data.Blocks.Add(new BlockData { Type = "RemoteControl", Min = Vector3I.Zero, Role = BlockRole.RemoteControl });
            }
            var expected = new PrefabBuilder("Truck").Grid(large: false).Remote(0, 0, 0).Remote(1, 1, 1)
                .Grid(large: false, saved: MatrixD.CreateTranslation(20, 0, 0)).Remote(0, 0, 0).Remote(1, 1, 1).Build();
            var measure = PieceMeasurer.Measure(expected, new StructureDef(), null, null, new List<PieceProblem>());
            Assert.Null(LivePiece.Resolve(_group, null, _content, new ClusterTable(), out var first));
            Assert.Equal(10, first.Reference);
            Assert.Contains("equally good", first.Warning);
            Assert.True((first.World.Translation - (MatrixD.Invert(measure.Grids[0].ToPiece) * a.World).Translation).Length() < 1e-6);
            _group.Grids.Reverse();
            _group.Hit = 20;
            foreach (var grid in _group.Grids) grid.Data.Blocks.Reverse();
            Assert.Null(LivePiece.Resolve(_group, null, _content, new ClusterTable(), out var second));
            Assert.Equal(first.World, second.World);
            Assert.Equal(first.Reference, second.Reference);
        }

        [Fact]
        public void LiveStaticSmallDeckDoesNotRelaxPrefabRules()
        {
            _group.Grids[1].Data.Static = true;
            Assert.Null(LivePiece.Resolve(_group, null, _content, new ClusterTable(), out var live));
            Assert.True(live.Pose.RequiresGround);
            Assert.Equal(20, live.Reference);
            var problems = new List<PieceProblem>();
            var prefab = new PrefabData { Grids = _group.Grids.Select(g => g.Data).ToList() };
            Assert.Null(PieceMeasurer.Measure(prefab, new StructureDef(), null, null, problems));
            Assert.Contains(problems, p => p.IsError && p.Text.Contains("small grid"));
        }

        [Fact]
        public void RefuseOverflowAndInvalidFrames()
        {
            var over = SupportTests.Grid(20, 91);
            Assert.Contains("8192", LivePiece.Resolve(over, null, _content, new ClusterTable(), out _));
            var many = SupportTests.Grid(1);
            for (int j = 0; j < 64; j++) many.Grids.Add(SupportTests.Grid(j + 2).Grids[0]);
            Assert.Contains("oversized", LivePiece.Resolve(many, null, _content, new ClusterTable(), out _));
            _group.Grids[0].World = default;
            Assert.Contains("Invalid", LivePiece.Resolve(_group, null, _content, Table(), out _));
            Assert.Contains("tracking", LivePiece.Resolve(_group, null, _content, null, out _));
        }

        private static PlanetGround Plane()
        {
            return new PlanetGround { Centre = new Vector3D(0, -60000, 0), Terrain = new FlatTerrain() };
        }

        [Fact]
        public void GroundUsesTrackedRulesWithoutChangingTheDefinition()
        {
            _structure.GroundOffset = -1.5f;
            _structure.MaxSlope = 8;
            _structure.MaxHeightVariation = 2;
            _structure.Piece.Box = new BoundingBox(new Vector3(-1, -3, -1), new Vector3(1));
            _structure.Piece.HasStatic = true;
            Assert.Null(LivePiece.Resolve(_group, null, _content, Table(), out var piece));
            Assert.Null(GroundTrial.Create(piece, _content, 1.75f, -0.25f, out var trial));
            Assert.Equal(piece.World.Translation - 3 * piece.World.Up, trial.Site);
            Assert.Equal(-1.5f, trial.Effective);
            Assert.Equal(-0.25f, trial.Offset);
            Assert.Equal(0.5f, trial.Burial);
            Assert.Equal(8, trial.MaxSlope);
            Assert.Equal(2, trial.MaxVariation);
            Assert.Null(trial.Start(Plane(), out var preview));
            int calls = 10, reductions = 9;
            Assert.True(preview.Advance(ref calls, ref reductions));
            Assert.Equal(-0.5, preview.Result.Value.Bottom);
            Assert.Null(trial.StartFit(Plane(), false, out var inspect));
            calls = reductions = 100;
            Assert.True(inspect.Advance(ref calls, ref reductions));
            Assert.Equal(StandingLimit.Burial, inspect.Result.Value.Limit);
            Assert.Equal(-1.5, inspect.Fit.Evaluate(trial.Effective, out _).Bottom);
            Assert.Equal(trial.Site, inspect.Fit.Site);
            Assert.Equal(-1.5f, _structure.GroundOffset);
            _content.Structures.Remove(_structure.Key);
            Assert.NotNull(GroundTrial.Create(piece, _content, 1, null, out _));
        }

        [Fact]
        public void LiveGroundUsesWorldBurialAndTheRecoveredHeadingEvenIfTheNameMatches()
        {
            var group = SupportTests.Grid(10);
            group.Grids[0].Data.Large = group.Grids[0].Data.Static = true;
            group.Grids[0].Name = "Truck";
            group.Grids[0].World = MatrixD.CreateRotationY(1.42);
            Assert.Null(LivePiece.Resolve(group, null, _content, new ClusterTable(), out var piece));
            Assert.Null(GroundTrial.Create(piece, _content, 1.75f, null, out var trial));
            Assert.Equal(FrameSource.Live, trial.Source);
            Assert.Equal(0, trial.Offset);
            Assert.Equal(25, trial.MaxSlope);
            Assert.Equal(3, trial.MaxVariation);
            Assert.True(trial.Static);
            var planet = Plane();
            Assert.Null(trial.Start(planet, out var preview));
            int calls = 100, reductions = 100;
            Assert.True(preview.Advance(ref calls, ref reductions));
            var standing = preview.Result.Value;
            Assert.Equal(-1.75, standing.Bottom);
            Assert.Equal(standing.Samples + 1, ((FlatTerrain)planet.Terrain).Calls);
            Assert.Null(trial.StartFit(planet, true, out var copy));
            Assert.True(copy.Advance(ref calls, ref reductions));
            Assert.Equal(1.75f, copy.Fit.Burial);
            Assert.Equal(standing.World, copy.Fit.Evaluate(0, out _).World);
            Assert.True(Vector3D.Distance(piece.World.Forward, standing.World.Forward) < 1e-8);
            Assert.NotNull(trial.Start(null, out _));
            planet.Centre = new Vector3D(trial.Site.X, 0, trial.Site.Z);
            Assert.NotNull(trial.Start(planet, out _));
            group.Grids[0].World = MatrixD.CreateRotationX(Math.PI / 2);
            Assert.Null(LivePiece.Resolve(group, null, _content, new ClusterTable(), out piece));
            Assert.Null(GroundTrial.Create(piece, _content, 1, null, out trial));
            Assert.NotNull(trial.Start(Plane(), out _));
        }

        private sealed class LostSurface : FakeTerrain
        {
            public override Vector3D UpAt(Vector3D point)
            {
                Assert.True(point.IsValid());
                return Vector3D.Up;
            }

            protected override Vector3D Surface(Vector3D point)
            {
                Assert.True(point.IsValid());
                return Calls == 1 ? new Vector3D(0, 60000, 0) : Vector3D.Zero;
            }
        }

        [Fact]
        public void APlanetLostAfterMapSetupCannotReceiveInvalidQueriesOrProduceDrawing()
        {
            Assert.Null(LivePiece.Resolve(_group, null, _content, new ClusterTable(), out var piece));
            Assert.Null(GroundTrial.Create(piece, _content, 0.5f, null, out var trial));
            var terrain = new LostSurface();
            Assert.Null(trial.Start(new PlanetGround { Terrain = terrain }, out var preview));
            int calls = 500, reductions = 500;
            Assert.True(preview.Advance(ref calls, ref reductions));
            Assert.Equal(2, terrain.Calls);
            Assert.Equal(499, calls);
            Assert.Equal(500, reductions);
            Assert.Equal(1, preview.Result.Value.Samples);
            Assert.NotNull(preview.Result.Value.Failure);
            Assert.Null(preview.Trace);
        }
    }
}
