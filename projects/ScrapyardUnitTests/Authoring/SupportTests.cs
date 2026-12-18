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

        private SupportArea _area = new SupportArea { Grids = { 9 } };
        private Func<Vector3D, double?> _bottom = p => -0.25;
        private Func<Vector3D, (SurfaceKind kind, long id, double y)[]> _external =
            p => new[] { (SurfaceKind.Grid, 9L, -0.25) };
        private Vector3D _normal = Vector3D.Up;
        private Vector3D _underside = Vector3D.Down;
        private Vector3D? _otherFace, _repeat;
        private bool _reverse, _loseConfirmation;
        private int _downCasts;
        private readonly List<Vector3D> _points = new List<Vector3D>();

        public SupportArea Nearby(LiveGroup child, BoundingBoxD bounds, Vector3D down, SurfaceHit floor) => _area;

        void ISupportRays.Cast(Vector3D start, Vector3D end, List<SurfaceHit> hits)
        {
            void Add(SurfaceKind kind, long id, double y, Vector3D? normal = null)
            {
                double f = (y - start.Y) / (end.Y - start.Y);
                if (f < 0 || f > 1) return;
                hits.Add(new SurfaceHit { Point = start + f * (end - start), Kind = kind, Id = id,
                    Fraction = f, Normal = normal ?? _normal });
            }
            if (start.Y < end.Y)
            {
                _points.Add(start);
                _downCasts = 0;
                var y = _bottom(start);
                if (y.HasValue) Add(SurfaceKind.Grid, _group.Hit, y.Value, _underside);
                return;
            }
            if (++_downCasts == 2 && _loseConfirmation) return;
            Add(SurfaceKind.Grid, _group.Hit, -0.18);
            foreach (var hit in _external(start))
            {
                Add(hit.kind, hit.id, hit.y, _downCasts == 2 ? _repeat : null);
                if (_otherFace.HasValue) Add(hit.kind, hit.id, hit.y, _otherFace);
            }
            if (_reverse) hits.Reverse();
        }

        private Support Read()
        {
            _points.Clear();
            var s = Support.Read(_group, Vector3D.Down, this);
            Assert.InRange(s.Samples, 0, 24);
            Assert.InRange(s.Casts, 0, 72);
            if (s.Kind != SupportKind.Floor) Assert.Null(s.SupportingGrid);
            return s;
        }

        [Theory]
        [InlineData(SurfaceKind.Grid, -114, false)]
        [InlineData(SurfaceKind.Grid, -95, false)]
        [InlineData(SurfaceKind.Grid, -31, false)]
        [InlineData(SurfaceKind.Grid, -27, true)]
        [InlineData(SurfaceKind.Grid, -9, true)]
        [InlineData(SurfaceKind.Grid, 0, true)]
        [InlineData(SurfaceKind.Grid, 6, true)]
        [InlineData(SurfaceKind.Grid, 10, false)]
        [InlineData(SurfaceKind.Grid, 32, false)]
        [InlineData(SurfaceKind.Grid, 125, false)]
        [InlineData(SurfaceKind.Grid, 129, false)]
        [InlineData(SurfaceKind.Terrain, 0, false)]
        [InlineData(SurfaceKind.Terrain, 31, true)]
        [InlineData(SurfaceKind.Terrain, 50, true)]
        [InlineData(SurfaceKind.Terrain, 55, true)]
        [InlineData(SurfaceKind.Terrain, 60, false)]
        [InlineData(SurfaceKind.Terrain, 90, false)]
        public void NormalGapIsRelativeToTheRestingSurface(SurfaceKind kind, int mm, bool resting)
        {
            _area = kind == SurfaceKind.Grid ? _area : new SupportArea { Terrain = { 9 } };
            _external = _ => new[] { (kind, 9L, -0.25 - mm / 1000d) };
            var s = Read();
            Assert.Equal(resting ? kind == SurfaceKind.Grid ? SupportKind.Floor : SupportKind.Terrain
                : SupportKind.Uncertain, s.Kind);
            if (resting) Assert.Equal(72, s.Casts);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SettledInvertedPlateAllowsObservedPenetrationButNotDeeperOverlap(bool reverse)
        {
            _reverse = reverse;
            _group.Grids[0].World = MatrixD.CreateRotationZ(Math.PI);
            _external = p => new[] { (SurfaceKind.Grid, 9L, -0.25 + (p.X < -0.6 ? 0.026421 : 0.024761)) };
            Assert.Equal(9L, Read().SupportingGrid);
            _external = p => new[] { (SurfaceKind.Grid, 9L, -0.25 + (p.X < -0.6 ? 0.031 : 0.024761)) };
            Assert.Contains("overlap", Read().Failure);
        }

        [Theory]
        [InlineData(-95)]
        [InlineData(-100)]
        [InlineData(-104)]
        [InlineData(-114)]
        [InlineData(-150)]
        public void OverlapCannotRevealTerrainThroughADeck(int mm)
        {
            _external = _ => new[] { (SurfaceKind.Grid, 9L, -0.25 - mm / 1000d), (SurfaceKind.Terrain, 7L, -0.30) };
            _area = new SupportArea { Terrain = { 7 } };
            foreach (bool reverse in new[] { true, false })
            {
                _reverse = reverse;
                var s = Read();
                Assert.Equal(SupportKind.Uncertain, s.Kind);
                Assert.Equal(0, s.Terrain);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void NearbyTerrainRequiresIndependentClearance(bool reverse)
        {
            _reverse = reverse;
            _external = _ => new[] { (SurfaceKind.Other, 11L, -0.11), (SurfaceKind.Grid, 9L, -0.25), (SurfaceKind.Terrain, 7L, -0.32) };
            _area.Terrain.Add(7);
            Assert.Equal(SupportKind.Uncertain, Read().Kind);
            _area.TerrainClear = true;
            var result = Read();
            Assert.Equal(SupportKind.Floor, result.Kind);
            Assert.Equal(9L, result.SupportingGrid);
            Assert.Equal(0, result.Terrain);
            _area.Terrain.Add(8);
            Assert.Equal(SupportKind.Uncertain, Read().Kind);
        }

        [Fact]
        public void OnlyOneOverlappingColumnIsEnoughToPreventAutomaticPlacement()
        {
            _external = _ => _points.Count == 24 ? new[] { (SurfaceKind.Grid, 9L, -0.136) }
                : new[] { (SurfaceKind.Grid, 9L, -0.25) };
            var s = Read();
            Assert.True(s.Floor > 0);
            Assert.Equal(SupportKind.Uncertain, s.Kind);
            Assert.Contains("overlap", s.Failure);
        }

        [Fact]
        public void ChildMembersNeverCountAsSupport()
        {
            _group.Grids.Add(Grid(9, 1).Grids[0]);
            _external = _ => new[] { (SurfaceKind.Grid, 9L, -0.136), (SurfaceKind.Terrain, 7L, -0.30) };
            _area = new SupportArea { Terrain = { 7 } };
            var s = Read();
            Assert.Equal(SupportKind.Terrain, s.Kind);
            Assert.Equal(7, s.Body);
            Assert.Equal(GridSupport.Absent, s.GridEvidence);
        }

        [Fact]
        public void IncompleteCoverageWithNineMissesOrHiddenDeckRequiresAChoice()
        {
            _external = _ => _points.Count <= 9 ? Array.Empty<(SurfaceKind, long, double)>()
                : new[] { (SurfaceKind.Terrain, 7L, -0.30) };
            _area.Terrain.Add(7);
            var s = Read();
            Assert.True(s.Terrain > 0);
            Assert.Equal(9, s.Misses);
            Assert.Equal(SupportKind.Uncertain, s.Kind);
            _external = _ => new[] { (SurfaceKind.Terrain, 7L, -0.30) };
            Assert.Equal(SupportKind.Uncertain, Read().Kind);
            _area.Grids.Clear();
            Assert.Equal(SupportKind.Terrain, Read().Kind);
            _area.Terrain.Add(8);
            Assert.Equal(SupportKind.Uncertain, Read().Kind);
            _area = null;
            Assert.Equal(SupportKind.Uncertain, Read().Kind);
        }

        [Fact]
        public void MissingLowerFootCanHideTerrainUnderAnOtherwiseClearHull()
        {
            _bottom = p => p.X < 0.4 ? 0.25 : -0.25;
            _external = p => p.X < 0.4 ? new[] { (SurfaceKind.Terrain, 7L, -0.30) } : new[] { (SurfaceKind.Grid, 9L, -0.25) };
            _area.Terrain.Add(7);
            Assert.Equal(SupportKind.Uncertain, Read().Kind);
            _area.Terrain.Clear();
            _external = p => new[] { (SurfaceKind.Grid, 9L, -0.25) };
            Assert.Equal(SupportKind.Floor, Read().Kind);
        }

        [Theory]
        [InlineData(false, 0.5)]
        [InlineData(true, 0.5)]
        [InlineData(false, 0.77)]
        [InlineData(true, 0.77)]
        public void FlushStripNeverBecomesSingleSupport(bool invert, double centre)
        {
            _group.Grids[0] = Grid(5, 5).Grids[0];
            _area.Terrain.Add(7);
            _external = p => (Math.Abs(p.X - centre) <= 0.125) != invert
                ? new[] { (SurfaceKind.Terrain, 7L, -0.30) } : new[] { (SurfaceKind.Grid, 9L, -0.25) };
            Assert.Equal(SupportKind.Uncertain, Read().Kind);
            var first = _points.ToArray();
            _group.Grids[0].Data.Blocks.Reverse();
            Assert.Equal(SupportKind.Uncertain, Read().Kind);
            Assert.Equal(first, _points);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void NarrowFootNeedsCrossingConfirmation(bool terrain)
        {
            _bottom = p => Math.Abs(p.X) < 0.035 && Math.Abs(p.Z) < 0.035 ? -0.25 : (double?)null;
            _group.Grids[0] = Grid(5, 1).Grids[0];
            if (terrain)
            {
                _area = new SupportArea { Terrain = { 7 } };
                _external = _ => new[] { (SurfaceKind.Terrain, 7L, -0.30) };
            }
            var s = Read();
            Assert.Equal(1, s.Floor + s.Terrain);
            Assert.Equal(terrain ? SupportKind.Terrain : SupportKind.Floor, s.Kind);
            _loseConfirmation = true;
            Assert.Equal(SupportKind.Uncertain, Read().Kind);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void MoreThanOnePossibleGridWithholdsIdentityButKeepsFixed(bool reverse)
        {
            _area.ExtraGrids = true;
            var unknown = Read();
            Assert.Equal(SupportKind.Floor, unknown.Kind);
            Assert.Null(unknown.SupportingGrid);
            Assert.Equal(GridSupport.Unresolved, unknown.GridEvidence);
            _area.ExtraGrids = false;
            _area.Grids.Add(10);
            Assert.Null(Read().SupportingGrid);
            _reverse = reverse;
            _external = _ => new[] { (SurfaceKind.Grid, 9L, -0.25), (SurfaceKind.Grid, 10L, -0.25) };
            Assert.Null(Read().SupportingGrid);
            _external = p => new[] { (SurfaceKind.Grid, p.X < 0.5 ? 9L : 10L, -0.25) };
            var two = Read();
            Assert.Equal(SupportKind.Floor, two.Kind);
            Assert.Equal(GridSupport.Multiple, two.GridEvidence);
            Assert.Null(two.SupportingGrid);
            _area.Grids.Remove(10);
            _area.ExtraGrids = true;
            Assert.Equal(GridSupport.Multiple, Read().GridEvidence);
        }

        [Fact]
        public void UnknownMixedTiedOrAbsentEvidenceCannotDecide()
        {
            _external = p => p.X < 0.5 ? new[] { (SurfaceKind.Terrain, 7L, -0.30) } : new[] { (SurfaceKind.Grid, 9L, -0.25) };
            Assert.Contains("Both", Read().Failure);
            _external = _ => new[] { (SurfaceKind.Other, 11L, -0.25) };
            Assert.Contains("Unknown", Read().Failure);
            _external = _ => new[] { (SurfaceKind.Terrain, 7L, -0.30), (SurfaceKind.Grid, 9L, -0.301) };
            Assert.Contains("Tied", Read().Failure);
            _external = _ => new[] { (SurfaceKind.Grid, 9L, double.NaN) };
            Assert.Contains("Invalid", Read().Failure);
            _bottom = _ => null;
            Assert.Equal(SupportKind.Uncertain, Read().Kind);
            Assert.Equal(0, Support.Read(_group, Vector3D.Zero, this).Samples);
        }

        [Fact]
        public void FloodedCastEvenOnLastConfirmationStopsTheSurvey()
        {
            _external = _ => Enumerable.Repeat((SurfaceKind.Grid, 9L, -0.25),
                _points.Count == 24 && _downCasts == 2 ? SelectionRay.MaxHits : 1).ToArray();
            var s = Read();
            Assert.Equal(72, s.Casts);
            Assert.True(s.Floor > 0);
            Assert.Contains("Invalid", s.Failure);
            Assert.Equal(SupportKind.Uncertain, s.Kind);
        }

        [Fact]
        public void DistinctTerrainBodiesAndNearbyDifferentPatchesCannotBeCollapsed()
        {
            _area = new SupportArea { Terrain = { 7, 8 } };
            _external = p => new[] { (SurfaceKind.Terrain, p.X < 0.5 ? 7L : 8L, -0.30) };
            Assert.Contains("Different terrain", Read().Failure);
            _group.Grids[0] = Grid(5, 1).Grids[0];
            _bottom = p => Math.Abs(p.X - 0.2) < 0.06 && Math.Abs(p.Z) < 0.01 ? -0.25 : (double?)null;
            _external = p => p.X < 0.2 ? new[] { (SurfaceKind.Terrain, 7L, -0.30) } : new[] { (SurfaceKind.Grid, 9L, -0.25) };
            Assert.Contains("Both", Read().Failure);
        }

        [Fact]
        public void TiltedPartialModelsRetainCentreProbesAfterThinning()
        {
            var grid = _group.Grids[0] = Grid(5, 24).Grids[0];
            grid.World = MatrixD.CreateRotationZ(0.035);
            // Narrow strips at the centres of the low row. All the cell
            // corners and edges are empty, as on a tapered foot.
            _bottom = p => Math.Abs(p.X) < 0.03 && Math.Abs(p.Z - Math.Round(p.Z * 2) / 2) < 0.03
                ? -0.25 : (double?)null;
            Assert.Equal(9L, Read().SupportingGrid);
            grid.Data.Blocks.Reverse();
            Assert.Equal(9L, Read().SupportingGrid);
        }

        [Fact]
        public void SolidFootSurvivesThinningAmongLowerEmptySlopeCorners()
        {
            var grid = _group.Grids[0] = Grid(5, 30).Grids[0];
            var foot = new Vector3I(17, 0, 17);
            grid.SolidCells.Add(foot);
            grid.World = MatrixD.CreateRotationZ(0.001);
            _bottom = p => Math.Abs(p.X - 8.5) < 0.24 && Math.Abs(p.Z - 8.5) < 0.24 ? -0.25 : -0.125;
            Assert.Equal(9L, Read().SupportingGrid);
            grid.Data.Blocks.Reverse();
            Assert.Equal(9L, Read().SupportingGrid);
        }

        [Fact]
        public void SupportBoundsIncludeProtrudingModelsWithoutChangingCells()
        {
            var grid = _group.Grids[0];
            grid.AddModel(grid.Data.Blocks[0], new BoundingBoxD(new Vector3D(0, -0.6, 0), new Vector3D(0.5, 0.5, 2.2)));
            var bounds = grid.SupportBounds().Value;
            Assert.Equal(new Vector3D(-0.25, -0.6, -0.25), bounds.Min);
            Assert.Equal(new Vector3D(1.75, 0.5, 2.2), bounds.Max);
            Assert.Equal(-0.25f, GridBoxes.Of(grid.Data, null).Value.Min.Y);
        }

        [Fact]
        public void SingleRemotePatchOnLargeHullSurvivesMemberAndBlockReordering()
        {
            _group.Grids[0] = Grid(5, 89).Grids[0];
            var foot = Grid(6, 1).Grids[0];
            foot.World = MatrixD.CreateTranslation(44, -2, 44);
            _group.Grids.Add(foot);
            _bottom = p => p.X >= 43.75 && p.Z >= 43.75 ? -2.25 : -0.25;
            _external = _ => new[] { (SurfaceKind.Grid, 9L, -2.25) };
            Assert.Equal(9L, Read().SupportingGrid);
            var points = _points.ToArray();
            _group.Grids[0].Data.Blocks.Reverse();
            _group.Grids.Reverse();
            _group.Hit = foot.Id;
            Assert.Equal(9L, Read().SupportingGrid);
            Assert.Equal(points, _points);
        }

        [Fact]
        public void InvalidUndersideCannotSupportASinglePatch()
        {
            _group.Grids[0] = Grid(5, 1).Grids[0];
            _bottom = p => Math.Abs(p.X) < 0.035 && Math.Abs(p.Z) < 0.035 ? -0.25 : (double?)null;
            _underside = new Vector3D(double.NaN);
            Assert.Contains("Invalid underside", Read().Failure);
            _underside = Vector3D.Zero;
            Assert.Equal(SupportKind.Uncertain, Read().Kind);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void SameGridFacesAndBothApproachesMustAgreeOnRestingGap(bool reverse)
        {
            _reverse = reverse;
            _group.Grids[0] = Grid(5, 1).Grids[0];
            _bottom = p => Math.Abs(p.X) < 0.035 && Math.Abs(p.Z) < 0.035 ? -0.25 : (double?)null;
            _external = _ => new[] { (SurfaceKind.Grid, 9L, -0.265) };
            _normal = new Vector3D(Math.Sqrt(0.84), 0.4, 0);
            Assert.Equal(SupportKind.Floor, Read().Kind);
            _otherFace = Vector3D.Up;
            Assert.Contains("Conflicting", Read().Failure);
            _otherFace = null;
            _repeat = Vector3D.Up;
            Assert.Equal(SupportKind.Uncertain, Read().Kind);
        }

        [Fact]
        public void WallAndNonFiniteNormalsCannotConfirmAFloor()
        {
            _normal = Vector3D.Right;
            Assert.Equal(SupportKind.Uncertain, Read().Kind);
            _normal = new Vector3D(double.NaN);
            Assert.Equal(SupportKind.Uncertain, Read().Kind);
        }

        [Fact]
        public void WheelsArePrioritizedAndNeverSilentlyTruncated()
        {
            var grid = _group.Grids[0];
            foreach (var block in grid.Data.Blocks.Take(8)) grid.Wheels.Add(block.Min);
            Assert.Equal(24, Read().Samples);
            foreach (var wheel in grid.Wheels)
                Assert.Contains(_points, p => p.X == wheel.X * 0.5 && p.Z == wheel.Z * 0.5);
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
            Assert.Contains("Aim farther from the edge", SelectionRay.First(hits, start, end, out _).Detail);
            hits.Add(Hit(0.3, SurfaceKind.Terrain, 1));
            Assert.Contains("blocks", SelectionRay.First(hits, start, end, out _).Detail);
            hits.Reverse();
            Assert.Contains("blocks", SelectionRay.First(hits, start, end, out _).Detail);
            hits.Add(Hit(double.NaN, SurfaceKind.Grid, 12));
            Assert.NotNull(SelectionRay.First(hits, start, end, out _));
            hits.Clear();
            Assert.NotNull(SelectionRay.First(hits, start, end, out _));
            hits.AddRange(Enumerable.Repeat(Hit(1.001, SurfaceKind.Grid, 9), 257));
            Assert.Contains("many", SelectionRay.First(hits, start, end, out _).Detail);
            hits.RemoveRange(1, 256);
            Assert.NotNull(SelectionRay.First(hits, start, end, out _));
        }

        private WheelSurvey Wheels(int count = 1)
        {
            var grid = Grid(_group.Hit, 1).Grids[0];
            grid.Wheels.Add(Vector3I.Zero);
            grid.Data.Blocks[0].Up = Base6Directions.Direction.Backward;
            _group.Grids.Clear();
            _group.Grids.Add(grid);
            for (int i = 1; i < count; i++)
            {
                var other = Grid(100 + i, 1).Grids[0];
                other.World = MatrixD.CreateTranslation(i, 0, 0);
                other.Wheels.Add(Vector3I.Zero);
                _group.Grids.Add(other);
            }
            return Support.ReadWheels(_group, Vector3D.Down, this);
        }

        [Theory]
        [InlineData(SurfaceKind.Grid, -0.25)]
        [InlineData(SurfaceKind.Terrain, -0.30)]
        public void WheelMarkerUsesTheConfirmedExternalPoint(SurfaceKind kind, double height)
        {
            _external = _ => new[] { (kind, 91L, height) };
            var survey = Wheels();
            Assert.False(survey.Incomplete);
            Assert.Equal(3, survey.Casts);
            var wheel = Assert.Single(survey.Readings);
            Assert.Equal(5, wheel.Grid);
            Assert.Equal(Vector3I.Zero, wheel.Cell);
            var hit = wheel.Hit.Value;
            Assert.Equal(91, hit.Id);
            Assert.Equal(kind, hit.Kind);
            Assert.Equal(height, hit.Point.Y, 10);
            Assert.NotEqual(wheel.Hub, hit.Point);
            _loseConfirmation = true;
            Assert.Null(Assert.Single(Wheels().Readings).Hit);
        }

        [Fact]
        public void GapRequiresASecondReadingAndAMissIsUnresolved()
        {
            _external = _ => new[] { (SurfaceKind.Grid, 91L, -0.35) };
            var gap = Assert.Single(Wheels().Readings);
            Assert.Null(gap.Hit);
            Assert.Equal(0.1, gap.Gap.Value, 10);
            _loseConfirmation = true;
            Assert.Null(Assert.Single(Wheels().Readings).Gap);
            _bottom = _ => null;
            var missing = Wheels();
            Assert.True(missing.Incomplete);
            Assert.Null(Assert.Single(missing.Readings).Gap);
        }

        [Fact]
        public void WheelSurveyCannotClaimTheWrongGridOrAnAmbiguousCell()
        {
            var survey = Wheels(9);
            Assert.Equal(9, survey.Total);
            Assert.Equal(8, survey.Readings.Count);
            Assert.True(survey.Incomplete);
            Assert.Single(survey.Readings, w => w.Hit.HasValue);
            Assert.Contains("eight wheels", Read().Failure);
            _group.Grids[0].Data.Blocks.Add(new BlockData { Min = Vector3I.Up });
            var ambiguous = Support.ReadWheels(_group, Vector3D.Down, this);
            Assert.All(ambiguous.Readings, w => Assert.Null(w.Hit));
            Assert.InRange(ambiguous.Casts, 0, 72);
            Assert.InRange(ambiguous.Samples, 0, 24);
        }

        [Fact]
        public void TreadRetryCarriesTheWheelIdentityAndStopsAtOneHit()
        {
            _normal = Vector3D.Normalize(new Vector3D(0.4, 1, 0));
            _external = point => new[] { (SurfaceKind.Grid, 91L, point.X < -0.05 ? -0.25 : -0.35) };
            var survey = Wheels();
            Assert.Equal(2, survey.Samples);
            var wheel = Assert.Single(survey.Readings);
            Assert.Null(wheel.Gap);
            Assert.True(wheel.Hit.Value.Point.X < -0.05);
            Assert.Equal(5, wheel.Grid);
        }
    }
}
