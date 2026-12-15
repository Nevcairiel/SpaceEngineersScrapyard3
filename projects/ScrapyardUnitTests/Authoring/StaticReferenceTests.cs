using System.Collections.Generic;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Tracking;
using Scrapyard.UnitTests.Prefabs;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public class StaticReferenceTests
    {
        private static PieceMeasure Load(PrefabData data, bool force = false, IList<ICollection<int>> removed = null)
        {
            var problems = new List<PieceProblem>();
            var piece = PieceMeasurer.Measure(data, new StructureDef { ForceStatic = force }, removed, null, problems);
            Assert.NotNull(piece);
            return piece;
        }

        [Theory]
        [InlineData(false, 0)]
        [InlineData(true, 1)]
        public void StaticRankingCountsOnlyKnownSurvivorsAndBreaksTiesInFileOrder(bool extra, int expected)
        {
            var b = new PrefabBuilder("Shed").Grid(isStatic: true).Armor(0, 0, 0).Armor(1, 0, 0)
                .Grid(isStatic: true).Armor(0, 0, 0).Block("Unknown", "", 0, 1, 0, x => x.Known = false);
            if (extra) b.Armor(1, 0, 0);
            var prefab = b.Grid().Armor(0, 0, 0).Armor(1, 0, 0).Armor(2, 0, 0).Armor(3, 0, 0)
                .Grid(isStatic: true).Armor(0, 0, 0).Build();
            var m = Load(prefab, removed: new ICollection<int>[] { new[] { 1 }, new int[0], new int[0], new[] { 0 } });
            Assert.Equal(2, LivePiece.SpawnReference(m));
            Assert.Equal(expected, LivePiece.MeasurementReference(m));
        }

        [Fact]
        public void IncludeExtraHoldersAndCyclesWithoutChangingParentTree()
        {
            var b = new PrefabBuilder("Crane").Grid(isStatic: true).Grid().Grid().Grid().Armor(0, 0, 0)
                .Link(0, 2).Link(1, 2, Vector3I.Zero, Vector3I.Up).Link(2, 0, Vector3I.Right, Vector3I.Right);
            var m = Load(b.Build());
            Assert.Equal(new[] { 0, 0, 0, 3 }, m.Components);
            Assert.Equal(-1, m.Grids[0].Parent);
            Assert.Equal(-1, m.Grids[1].Parent);
            Assert.Equal(0, m.Grids[2].Parent);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void SeparateOnlyWhenLinksAreKnown(int change)
        {
            var p = new PrefabBuilder("Building").Grid(isStatic: true).Armor(1, 0, 0)
                .Grid().Armor(1, 0, 0).Link(0, 1).Build();
            var holder = p.Grids[0].Blocks[1];
            if (change == 0) holder.TopBlockId = 9999;
            if (change == 1) holder.EntityId = holder.TopBlockId.Value;
            if (change == 2) holder.TopBlockId = null;
            var m = Load(p, removed: change == 3 ? new ICollection<int>[] { new int[0], new[] { 1 } } : null);
            if (change < 2) Assert.Null(m.Components);
            else Assert.Equal(new[] { 0, 1 }, m.Components);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void MovingMemberKeepsStaticReferenceAndAuthoredPose(bool force)
        {
            var p = new PrefabBuilder("Mill").Grid(isStatic: !force).Grid().Armor(1, 0, 0).Link(0, 1).Build();
            var m = Load(p, force);
            Assert.Equal(1, LivePiece.SpawnReference(m));
            Assert.Equal(0, LivePiece.MeasurementReference(m));
            var content = new ContentRegistry(new ContentLog());
            var def = new StructureDef { Mod = "T", Id = "Mill", Piece = m, ForceStatic = force };
            content.Structures.Add(def.Key, def);
            var record = new ClusterRecord { Id = 1 };
            var group = SupportTests.Grid(200);
            group.Grids.Add(SupportTests.Grid(100).Grids[0]);
            var expected = MatrixD.CreateRotationY(0.37) * MatrixD.CreateTranslation(230, 5, 800);
            for (int j = 0; j < 2; j++)
            {
                var member = group.Grids[j];
                member.Data.Large = true;
                member.Data.Static = j == 0;
                member.World = m.Grids[j].ToPiece * expected;
                record.Grids.Add(new TrackedGrid { EntityId = member.Id, Grid = j, Structure = def.Key });
            }
            var table = new ClusterTable(0, 2, new[] { record }, new EndedCluster[0]);
            var rotor = group.Grids[1];
            group.Hit = rotor.Id;
            for (int j = 0; j < 2; j++)
            {
                Assert.Null(LivePiece.Resolve(group, def.Key, content, table, out var selected));
                Assert.Equal(200, selected.Reference);
                Assert.Equal(def.Key, selected.Key);
                Assert.Equal(FrameSource.Tracked, selected.Source);
                Assert.True((expected.Translation - selected.World.Translation).Length() < 1e-7);
                Assert.True((expected.Forward - selected.World.Forward).Length() < 1e-7);
                group.Grids.Reverse();
                rotor.World = MatrixD.CreateRotationX(1.7) * rotor.World;
            }
        }
    }
}
