using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Planning
{
    public sealed class StandingFitTests
    {
        private static readonly Vector3D Site = new Vector3D(0, 300, 0);
        private static readonly BoundingBox Small = new BoundingBox(new Vector3(11, 0, 9), new Vector3(17, 5, 14));

        private static StructureDef Building(float offset = -5) =>
            PlanBuilder.Box(6, 2, 6).Static().SmallGrid(Small, 3).SmallGrid(Small, 0.7f)
                .SmallGrid(Small, 1.5f).GroundOffset(offset).Build();

        private static StandingPreview Run(FakeTerrain terrain, StructureDef d, bool fresh = false, double heading = 0)
        {
            var frame = new MapFrame(terrain, Site);
            var job = StandingPreview.ForOffsets(terrain, frame, d, heading, Site, fresh);
            Finish(job);
            return job;
        }

        private static void Finish(StandingPreview job)
        {
            while (!job.Complete)
            {
                Assert.Null(job.Fit);
                int calls = 3, reductions = 2;
                job.Advance(ref calls, ref reductions);
                Assert.InRange(calls, 0, 3);
                Assert.InRange(reductions, 0, 2);
            }
        }

        private static void Same(Standing expected, Standing actual)
        {
            Assert.Equal(expected.Failure, actual.Failure);
            Assert.Equal(expected.Code, actual.Code);
            Assert.Equal(expected.Limit, actual.Limit);
            Assert.Equal(expected.CheckedGrids, actual.CheckedGrids);
            Assert.Equal(expected.Samples, actual.Samples);
            Assert.Equal(expected.World, actual.World);
            Assert.Equal(expected.Footprint, actual.Footprint);
            Assert.Equal(BitConverter.DoubleToInt64Bits(expected.Low), BitConverter.DoubleToInt64Bits(actual.Low));
            Assert.Equal(BitConverter.DoubleToInt64Bits(expected.High), BitConverter.DoubleToInt64Bits(actual.High));
            Assert.Equal(BitConverter.DoubleToInt64Bits(expected.Slope), BitConverter.DoubleToInt64Bits(actual.Slope));
            Assert.Equal(BitConverter.DoubleToInt64Bits(expected.Bottom), BitConverter.DoubleToInt64Bits(actual.Bottom));
        }

        [Theory]
        [InlineData(-5, 19, 1)]
        [InlineData(-1, 28, 2)]
        [InlineData(-0.75f, 37, 3)]
        public void ReplayStopsAtTheFirstObstructionWithoutSampling(float offset, int samples, int grids)
        {
            var terrain = new FlatTerrain { Asked = new List<Vector3D>() };
            var job = Run(terrain, Building(offset));
            Assert.Equal(38, terrain.Calls);
            var result = job.Fit.Evaluate(offset, out var peak);
            Same(job.Result.Value, result);
            Assert.Equal(samples, result.Samples);
            Assert.Equal(grids, result.CheckedGrids);
            Assert.Equal(grids < 3, peak.HasValue);
            Assert.Equal(peak, job.Trace.Obstruction);
            Assert.Equal(38, terrain.Calls);
            var fresh = Run(new FlatTerrain(), Building(offset), true);
            Same(fresh.Result.Value, result);
            Assert.Equal(fresh.Trace.Obstruction, peak);
            Assert.Equal(grids == 3, fresh.Fit != null);
            var zero = new FlatTerrain { Asked = new List<Vector3D>() };
            PieceStand.At(zero, new MapFrame(zero, Site), Building(0), Vector2D.Zero, 0, false);
            Assert.True(zero.Asked.SequenceEqual(terrain.Asked));
        }

        [Fact]
        public void ZeroObstructionProvesThePrefixForEveryOffset()
        {
            var d = Building();
            d.Piece.Grids[2].Box = Small;
            foreach (var fresh in new[] { false, true })
            {
                d.GroundOffset = 1;
                var fit = Run(new FlatTerrain(), d, fresh).Fit;
                Assert.Equal(3, fit.Rectangles);
                Assert.Equal(2, fit.Count);
                Assert.Equal(2, fit.Check(1).Index);
                Assert.Equal(Small, fit.Check(1).Box);
                Assert.Equal(2, fit.Evaluate(20, out _).CheckedGrids);
                Assert.Equal(1, fit.Evaluate(-5, out _).CheckedGrids);
            }
        }

        [Fact]
        public void FitOwnsTheOriginalBoxesRulesAndPoints()
        {
            var t = new FlatTerrain();
            var d = Building(-1);
            var job = StandingPreview.ForOffsets(t, new MapFrame(t, Site), d, 0, Site, false);
            d.Piece.Grids.Clear();
            d.Piece.Box = new BoundingBox(new Vector3(-3, -0.02f, -3), new Vector3(3));
            d.Piece.HasStatic = false;
            d.MaxSlope = 0;
            d.GroundOffset = 9;
            Finish(job);
            var fit = job.Fit;
            Assert.Equal(Site, fit.Site);
            Assert.Equal(3, fit.Count);
            var point = job.Trace.Points[0];
            job.Trace.Points[0] = Vector3D.One;
            Assert.Equal(point, fit.Point(0));
            Assert.Equal(StandingFailure.SmallGrid, fit.Evaluate(-1, out _).Code);
            Assert.Equal(StandingLimit.Burial, fit.Evaluate(-0.25f, out _).Limit);
            Assert.Equal(StandingLimit.Offset, fit.Evaluate(-0.5f, out _).Limit);
            Assert.Equal(StandingLimit.StaticLift, fit.Evaluate(1, out _).Limit);
            Assert.Throws<ArgumentException>(() => fit.Evaluate(float.NaN, out _));
        }

        [Fact]
        public void DynamicReachCanChangeWithTheDraft()
        {
            var t = new BumpTerrain(new SlopeTerrain(20, Vector3D.Forward), Vector3D.Zero, 2, 30);
            var d = PlanBuilder.Box(10, 4, 10).PivotAt(8, 0).Limits(25, 0.5f).Build();
            var fit = Run(t, d).Fit;
            Assert.Equal(StandingFailure.Reach, fit.Evaluate(8.5f, out _).Code);
            Assert.Equal(StandingFailure.None, fit.Evaluate(8.75f, out _).Code);
            Assert.Equal(StandingLimit.DynamicSink, fit.Evaluate(-1, out _).Limit);
            Assert.Equal(11, t.Calls);
        }

        [Fact]
        public void ReplayedDraftsMatchFreshPlannerAcrossTerrainAndHeadings()
        {
            foreach (var d in new[] { Building(), PlanBuilder.Box(42, 4, 20).PivotAt(65, 10).Build(),
                PlanBuilder.Box(55, 2, 48).Limits(1, 1000).Build(), PlanBuilder.Box(21, 2, 16).Static()
                    .Limits(90, 0.01f).SmallGrid(Small, 1).Build() })
            foreach (var t in new FakeTerrain[] { new FlatTerrain(), new SlopeTerrain(16, Vector3D.Right),
                new SphereTerrain(Vector3D.Zero, 9500), new BumpTerrain(new FlatTerrain(), new Vector3D(5, 0, 5), 2, -3) })
            foreach (double heading in new[] { 0, 0.431 })
            {
                var job = Run(t, d, false, heading);
                var frame = new MapFrame(t, Site);
                Assert.Equal(job.Trace.Count, job.Fit.PointCount);
                Assert.Equal(job.Trace.Points[job.Trace.Low], job.Fit.Point(job.Fit.Low));
                Assert.Equal(job.Trace.Points[job.Trace.High], job.Fit.Point(job.Fit.High));
                foreach (float offset in new[] { -5, -1.75f, -0.01f, 0, 0.25f, 9 })
                {
                    d.GroundOffset = offset;
                    var expected = PieceStand.At(t, frame, d, Vector2D.Zero, heading, false);
                    int n = t.Calls;
                    Same(expected, job.Fit.Evaluate(offset, out _));
                    Assert.Equal(n, t.Calls);
                }
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void FailedFillNeverReusesOrHidesAnEarlierRejection(bool oversized)
        {
            var d = Building(-5);
            var last = new BoundingBox(new Vector3(45, 0, 45), new Vector3(oversized ? 2000 : 50, 5, oversized ? 2000 : 50));
            d.Piece.Grids[3].Box = last;
            var plane = new FlatTerrain();
            var frame = new MapFrame(plane, Site);
            var t = new BumpTerrain(plane, frame.ToWorld(new Vector2D(47, 47)), 5, double.NaN);
            var job = Run(t, d);
            Assert.Null(job.Fit);
            Assert.Equal(StandingFailure.SmallGrid, job.Result.Value.Code);
            Assert.Equal(19, job.Result.Value.Samples);
            Assert.NotNull(job.Trace.Obstruction);
            d.GroundOffset = -0.75f;
            foreach (bool fresh in new[] { false, true })
            {
                job = Run(t, d, fresh);
                Assert.Null(job.Fit);
                Assert.Null(job.Trace);
                Assert.Equal(oversized ? StandingFailure.Oversized : StandingFailure.Unreadable, job.Result.Value.Code);
                Same(PieceStand.At(t, frame, d, Vector2D.Zero, 0, false), job.Result.Value);
            }
        }

        [Fact]
        public void AChangedBoxWithinTwoCentimetresCanStillChangeTheVerdict()
        {
            var d = Building(-0.75f);
            var prior = Run(new FlatTerrain(), d).Fit;
            var box = d.Piece.Box;
            box.Min.Y += 0.01f;
            d.Piece.Box = box;
            var fresh = Run(new FlatTerrain(), d, true);
            Assert.Equal(StandingFailure.SmallGrid, fresh.Result.Value.Code);
            Assert.Equal(StandingFailure.None, prior.Evaluate(-0.75f, out _).Code);
            Assert.Null(fresh.Fit);
        }

        [Fact]
        public void OnlyEligibleGridsAppearAndTheirOriginalIndicesSurvive()
        {
            var d = Building(0);
            d.Piece.Grids[1].Blocks = 0;
            d.Piece.Grids[2].Box = null;
            var fit = Run(new FlatTerrain(), d).Fit;
            Assert.Equal(1, fit.Rectangles);
            Assert.Equal(3, fit.Check(0).Index);
            Assert.Equal(1.5f, fit.Check(0).Box.Min.Y);
            Assert.Equal(StandingFailure.SmallGrid, fit.Evaluate(-2, out _).Code);
        }

        [Fact]
        public void FaultInCompletionCannotExposeOrResumeTheZeroFit()
        {
            var d = Building(-1.5f);
            var t = new FlatTerrain();
            var job = StandingPreview.ForOffsets(t, new MapFrame(t, Site), d, 0, Site, false);
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic;
            var trace = typeof(StandingPreview).GetField("_trace", flags).GetValue(job);
            var checks = (SmallStanding[])typeof(StandingTrace).GetField("Grids", flags).GetValue(trace);
            checks[1] = checks[0];
            int calls = 500, reductions = 500;
            Assert.Throws<InvalidOperationException>(() => job.Advance(ref calls, ref reductions));
            Assert.False(job.Complete);
            Assert.Null(job.Result);
            Assert.Null(job.Trace);
            Assert.Null(job.Fit);
            Assert.Throws<InvalidOperationException>(() => job.Advance(ref calls, ref reductions));
        }

        [Fact]
        public void FreshFitsAlsoReplayOtherDraftsWithVariedBurial()
        {
            var random = new Random(421);
            for (int i = 0; i < 100; i++)
            {
                var d = Building((float)(random.NextDouble() * 3 - 1));
                typeof(StructureDef).GetField("MinimumBurial",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .SetValue(d, (float)random.NextDouble());
                var t = new FlatTerrain();
                var job = Run(t, d, true);
                if (job.Fit == null)
                {
                    Assert.Equal(StandingFailure.SmallGrid, job.Result.Value.Code);
                    continue;
                }
                foreach (float offset in new[] { -5, -0.8f, 0, 0.25f })
                {
                    d.GroundOffset = offset;
                    Same(PieceStand.At(t, new MapFrame(t, Site), d, Vector2D.Zero, 0, false),
                        job.Fit.Evaluate(offset, out _));
                }
            }
        }

        [Fact]
        public void NegativeBurialCannotMakeZeroAnUnsafeUpperBound()
        {
            var d = Building();
            typeof(StructureDef).GetField("MinimumBurial",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(d, -1f);
            Assert.Throws<ArgumentException>(() => Run(new FlatTerrain(), d));
        }

        [Fact]
        public void RejectACorruptPrefixThatWouldAllowAnUnsampledTail()
        {
            var d = Building();
            d.Piece.Grids[1].Box = Small;
            var fit = Run(new FlatTerrain(), d).Fit;
            Assert.Equal(1, fit.Count);
            var checks = (SmallStanding[])typeof(StandingFit).GetField("_grids",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(fit);
            checks[0] = Run(new FlatTerrain(), Building()).Fit.Check(0);
            Assert.Throws<InvalidOperationException>(() => fit.Evaluate(0, out _));
        }

        [Fact]
        public void NearLimitFitRetainsOnlyTheDrawingAndReplaysWithoutWork()
        {
            var terrain = new FlatTerrain();
            var d = PlanBuilder.Box(1570, 1, 1580).Build();
            var job = StandingPreview.ForOffsets(terrain, new MapFrame(terrain, Site), d, 0, Site, false);
            int calls = 99856, reductions = 99855;
            Assert.True(job.Advance(ref calls, ref reductions));
            Assert.Equal(0, calls);
            Assert.Equal(0, reductions);
            Assert.Equal(64, job.Fit.PointCount);
            Assert.Equal(99856, job.Fit.Evaluate(0.25f, out _).Samples);
            Assert.Equal(99857, terrain.Calls);
        }

        [Fact]
        public void RefuseAggregateWorkBeforeAllocatingOrSampling()
        {
            var d = Building();
            var big = new BoundingBox(Vector3.Zero, new Vector3(1570, 2, 1580));
            d.Piece.Box = big;
            for (int i = 1; i < 4; i++) d.Piece.Grids[i].Box = big;
            var t = new FlatTerrain();
            var job = Run(t, d);
            Assert.Null(job.Fit);
            Assert.Equal(StandingFailure.Budget, job.Result.Value.Code);
            Assert.Equal(1, t.Calls);
        }
    }
}
