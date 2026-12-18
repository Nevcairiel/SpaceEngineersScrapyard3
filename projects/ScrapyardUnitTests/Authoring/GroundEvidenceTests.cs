using System;
using System.Collections.Generic;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Tracking;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public class GroundEvidenceTests : ISupportRays
    {
        private bool _gaps;
        private int _casts;

        public SupportArea Nearby(LiveGroup child, BoundingBoxD bounds, Vector3D down, SurfaceHit floor)
            => throw new InvalidOperationException("Wheel readings must stay separate from Measure.");

        void ISupportRays.Cast(Vector3D start, Vector3D end, List<SurfaceHit> hits)
        {
            _casts++;
            int wheel = (int)Math.Round(start.X / 4);
            bool bottom = start.Y < end.Y, floor = wheel % 2 == 0;
            double y = bottom ? -0.75 : (floor ? -0.75 : -0.8) - (_gaps ? 0.04 : 0);
            double fraction = (y - start.Y) / (end.Y - start.Y);
            var normal = _gaps ? Vector3D.Normalize(new Vector3D(0.35, 1, 0)) : Vector3D.Up;
            hits.Add(new SurfaceHit
            {
                Fraction = fraction, Point = start + fraction * (end - start),
                Normal = bottom ? Vector3D.Down : normal,
                Kind = bottom || floor ? SurfaceKind.Grid : SurfaceKind.Terrain,
                Id = bottom ? wheel + 20 : (floor ? 91 : 92)
            });
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void SeparateMixedHitsAndBoundRetries(bool gaps)
        {
            _gaps = gaps;
            var group = new LiveGroup { Hit = 20 };
            for (int i = 0; i < 9; i++)
            {
                var grid = SupportTests.Grid(i + 20, 1).Grids[0];
                grid.World = MatrixD.CreateTranslation(4 * i, 0, 0);
                var block = grid.Data.Blocks[0];
                block.Up = Base6Directions.Direction.Backward;
                block.Forward = Base6Directions.Direction.Down;
                block.Size = new Vector3I(3);
                block.Min = new Vector3I(-1);
                grid.Wheels.Add(block.Min);
                group.Grids.Add(grid);
            }

            var content = new ContentRegistry(new ContentLog());
            Assert.Null(LivePiece.Resolve(group, null, content, new ClusterTable(), out var piece));
            Assert.Null(GroundTrial.Create(piece, content, 1, null, out var trial));
            var planet = new PlanetGround { Centre = Vector3D.Down * 60000, Terrain = new FlatTerrain() };
            Assert.Null(trial.Start(planet, out var preview));
            int calls = 500, reductions = 500;
            Assert.True(preview.Advance(ref calls, ref reductions));

            var survey = Support.ReadWheels(group, Vector3D.Down, this);
            Assert.Equal(9, survey.Total);
            Assert.Equal(8, survey.Readings.Count);
            Assert.True(survey.Incomplete);
            Assert.Equal(_casts, survey.Casts);
            Assert.Equal(gaps ? 72 : 24, survey.Casts);
            Assert.Equal(gaps ? 24 : 8, survey.Samples);
            for (int i = 0; i < 8; i++)
            {
                var wheel = survey.Readings[i];
                Assert.Equal(i + 20, wheel.Grid);
                if (gaps)
                {
                    Assert.Null(wheel.Hit);
                    Assert.True(wheel.Gap > 0);
                    continue;
                }
                Assert.Equal(i % 2 == 0 ? SurfaceKind.Grid : SurfaceKind.Terrain, wheel.Hit.Value.Kind);
                Assert.Equal(i % 2 == 0 ? 91 : 92, wheel.Hit.Value.Id);
                Assert.Equal(i % 2 == 0 ? -0.75 : -0.8, wheel.Hit.Value.Point.Y, 10);
            }

            Assert.Null(trial.Start(planet, out var after));
            Assert.True(after.Advance(ref calls, ref reductions));
            Assert.Equal(preview.Result, after.Result);
            Assert.Equal(preview.Trace.Points, after.Trace.Points);
        }
    }
}
