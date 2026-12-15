using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Prefabs;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public class SupportTests : ISupportRays
    {
        private readonly LiveGroup _group = Grid(5);
        private Func<int, (SurfaceKind kind, double gap)[]> _contacts;
        private int _column;
        private bool _missingBottom;

        internal static LiveGroup Grid(long id, int width = 4)
        {
            var group = new LiveGroup { Hit = id, Cell = Vector3I.Zero, Block = "Armor" };
            var grid = new LiveGrid { Id = id, Name = "grid" + id, World = MatrixD.Identity };
            group.Grids.Add(grid);
            for (int x = 0; x < width; x++)
                for (int z = 0; z < width; z++)
                    grid.Data.Blocks.Add(new BlockData { Min = new Vector3I(x, 0, z), Type = "Armor" });
            return group;
        }

        void ISupportRays.Cast(Vector3D start, Vector3D end, List<SurfaceHit> hits)
        {
            void Add(SurfaceKind kind, double gap, long id)
            {
                double f = (-0.25 - gap - start.Y) / (end.Y - start.Y);
                hits.Add(new SurfaceHit { Point = start + f * (end - start), Kind = kind, Id = id, Fraction = f });
            }
            if (start.Y < end.Y)
            {
                if (!_missingBottom) Add(SurfaceKind.Grid, 0, _group.Hit);
                return;
            }
            Add(SurfaceKind.Grid, -0.07, _group.Hit);
            foreach (var hit in _contacts(_column++)) Add(hit.kind, hit.gap, hit.kind == SurfaceKind.Terrain ? 7 : 9);
        }

        private Support Read() => Support.Read(_group, Vector3D.Down, this);

        [Theory]
        [InlineData(-114, 0)]
        [InlineData(-102, 0)]
        [InlineData(-101, 0)]
        [InlineData(-100, 0)]
        [InlineData(-99, 0)]
        [InlineData(-85, 16)]
        [InlineData(0, 16)]
        [InlineData(51, 16)]
        [InlineData(85, 16)]
        [InlineData(99, 0)]
        [InlineData(100, 0)]
        [InlineData(101, 0)]
        [InlineData(114, 0)]
        public void SignedContactBand(int mm, int expected)
        {
            _contacts = _ => new[] { (SurfaceKind.Terrain, mm / 1000d) };
            var result = Read();
            Assert.Equal(16, result.Samples);
            Assert.Equal(expected, result.Terrain);
            Assert.Equal(expected == 0 ? SupportKind.Uncertain : SupportKind.Terrain, result.Kind);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void HighHitCannotMaskFloorAndTerrainBehindIt(bool reverse)
        {
            var contacts = new[] { (SurfaceKind.Other, -0.14), (SurfaceKind.Grid, 0.01), (SurfaceKind.Terrain, 0.06) };
            if (reverse) Array.Reverse(contacts);
            _contacts = _ => contacts;
            var result = Read();
            Assert.Equal(SupportKind.Floor, result.Kind);
            Assert.Equal(16, result.Floor);
            Assert.Equal(0, result.Terrain);
        }

        [Theory]
        [InlineData(-95, SupportKind.Floor)]
        [InlineData(-100, SupportKind.Uncertain)]
        [InlineData(-104, SupportKind.Uncertain)]
        [InlineData(-114, SupportKind.Uncertain)]
        [InlineData(-150, SupportKind.Uncertain)]
        public void DeckAboveTerrainCannotFlipToGround(int deckMm, SupportKind expected)
        {
            var contacts = new[] { (SurfaceKind.Grid, deckMm / 1000d), (SurfaceKind.Terrain, 0.085) };
            _contacts = _ => contacts;
            for (int order = 0; order < 2; order++)
            {
                var survey = Read();
                Assert.Equal(expected, survey.Kind);
                Assert.Equal(0, survey.Terrain);
                Assert.Equal(expected == SupportKind.Floor ? 16 : 0, survey.Floor);
                Array.Reverse(contacts);
            }
        }

        [Theory]
        [InlineData(SurfaceKind.Grid, SurfaceKind.Terrain, 0.085)]
        [InlineData(SurfaceKind.Terrain, SurfaceKind.Grid, 0.01)]
        [InlineData(SurfaceKind.Grid, SurfaceKind.Grid, 0.21)]
        public void OneOverlappingSurfacePreventsAutomaticPlacement(SurfaceKind high, SurfaceKind below, double gap)
        {
            _contacts = j => j == 0 ? new[] { (high, -0.114), (below, gap) } : new[] { (below, 0.01) };
            var survey = Read();
            Assert.Equal(SupportKind.Uncertain, survey.Kind);
            Assert.Contains("overlap", survey.Failure);
            Assert.Equal(15, survey.Floor + survey.Terrain);
        }

        [Fact]
        public void HighChildMemberCannotObscureTerrain()
        {
            _group.Grids.Add(Grid(9, 1).Grids[0]);
            _contacts = _ => new[] { (SurfaceKind.Grid, -0.114), (SurfaceKind.Terrain, 0.085) };
            Assert.Equal(SupportKind.Terrain, Read().Kind);
        }

        [Theory]
        [InlineData(SurfaceKind.Grid)]
        [InlineData(SurfaceKind.Terrain)]
        public void NineMissingRaysNeverBecomeAVote(SurfaceKind kind)
        {
            double[] mm = { 51, 0, 0, 50, 51, 0, 0, 51, 52, 0, 0, 0, 53, 0, 0, 50 };
            _contacts = j => mm[j] == 0 ? Array.Empty<(SurfaceKind, double)>() : new[] { (kind, mm[j] / 1000) };
            var result = Read();
            Assert.Equal(7, result.Floor + result.Terrain);
            Assert.Equal(SupportKind.Uncertain, result.Kind);
            Assert.Contains("no surface within 1 m", result.Failure);
        }

        [Fact]
        public void UnknownMixedTiedOrAbsentEvidenceCannotDecide()
        {
            _contacts = j => new[] { (j < 8 ? SurfaceKind.Grid : SurfaceKind.Terrain, 0.05) };
            Assert.Equal(SupportKind.Uncertain, Read().Kind);
            _contacts = _ => new[] { (SurfaceKind.Other, 0.05) };
            Assert.Equal(SupportKind.Uncertain, Read().Kind);
            _contacts = _ => new[] { (SurfaceKind.Terrain, 0.05), (SurfaceKind.Grid, 0.051) };
            Assert.Contains("Tied", Read().Failure);
            _contacts = _ => new[] { (SurfaceKind.Grid, double.NaN) };
            Assert.Contains("Invalid", Read().Failure);
            _missingBottom = true;
            Assert.Contains("underside", Read().Failure);
            Assert.Equal(0, Support.Read(_group, Vector3D.Zero, this).Samples);
        }

        [Theory]
        [InlineData(1, SupportKind.Uncertain)]
        [InlineData(2, SupportKind.Floor)]
        [InlineData(6, SupportKind.Floor)]
        public void MeasuredChassisGapsAreDistinctFromMissingReadings(int n, SupportKind kind)
        {
            _contacts = j => new[] { (SurfaceKind.Grid, j < n ? 0.004 : 0.21) };
            Assert.Equal(kind, Read().Kind);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void LowerBlockOverlappingTwoWheelColumnsCountsOnce(bool reverse)
        {
            _group.Grids.Clear();
            _group.Hit = 3;
            double[] x = { 0, 0.15, 0.09 };
            for (int j = 0; j < x.Length; j++)
            {
                var member = Grid(j + 1, 1).Grids[0];
                member.World = MatrixD.CreateTranslation(x[j], 1 - 0.5 * j, 0);
                if (j < 2) member.Wheels.Add(Vector3I.Zero);
                _group.Grids.Add(member);
            }
            if (reverse) _group.Grids.Reverse();
            _contacts = _ => new[] { (SurfaceKind.Grid, 0d) };
            var survey = Read();
            Assert.Equal(1, survey.Samples);
            Assert.Equal(1, survey.Floor);
            Assert.Equal(SupportKind.Uncertain, survey.Kind);
        }

        [Fact]
        public void WheelsArePrioritizedAndNeverSilentlyTruncated()
        {
            var grid = _group.Grids[0];
            foreach (var block in grid.Data.Blocks.Take(8)) grid.Wheels.Add(block.Min);
            _contacts = _ => new[] { (SurfaceKind.Grid, 0d) };
            Assert.Equal(16, Read().Samples);
            grid.Wheels.Add(grid.Data.Blocks.Last().Min);
            Assert.Contains("eight wheels", Read().Failure);
        }

        [Fact]
        public void ProtrudingWheelCanOwnAnOccupiedNeighboursHitDespiteMatchingCellChecks()
        {
            var bounds = new BoundingBoxD(new Vector3D(-0.75), new Vector3D(0.75));
            Assert.True(SelectionRay.Competes(bounds, new Vector3D(0.88, 0, 0), 0.5));
            Assert.False(SelectionRay.Competes(bounds, new Vector3D(10, 0, 0), 0.5));
        }

        [Fact]
        public void FirstObstructionWinsExceptTheCallerCharacter()
        {
            var start = Vector3D.Zero;
            var end = new Vector3D(150, 0, 0);
            SurfaceHit Hit(double f, SurfaceKind kind, long id) =>
                new SurfaceHit { Point = f * end, Fraction = f, Kind = kind, Id = id };
            var hits = new List<SurfaceHit> { Hit(1, SurfaceKind.Grid, 9), Hit(0.2, SurfaceKind.Self, 2) };
            Assert.Null(SelectionRay.First(hits, start, end, out int index));
            Assert.Equal(0, index);
            hits.Add(Hit(0.4, SurfaceKind.Grid, 3));
            Assert.Null(SelectionRay.First(hits, start, end, out index));
            Assert.Equal(2, index);
            hits.Add(Hit(0.4, SurfaceKind.Grid, 4));
            Assert.Contains("Aim farther from the edge", SelectionRay.First(hits, start, end, out _));
            hits.Add(Hit(0.3, SurfaceKind.Terrain, 1));
            Assert.Contains("blocks", SelectionRay.First(hits, start, end, out _));
            hits.Reverse();
            Assert.Contains("blocks", SelectionRay.First(hits, start, end, out _));
            hits.Add(Hit(double.NaN, SurfaceKind.Grid, 12));
            Assert.NotNull(SelectionRay.First(hits, start, end, out _));
            hits.Clear();
            Assert.NotNull(SelectionRay.First(hits, start, end, out _));
            hits.AddRange(Enumerable.Repeat(Hit(1.001, SurfaceKind.Grid, 9), 257));
            Assert.Contains("many", SelectionRay.First(hits, start, end, out _));
            hits.RemoveRange(1, 256);
            Assert.NotNull(SelectionRay.First(hits, start, end, out _));
        }
    }
}
