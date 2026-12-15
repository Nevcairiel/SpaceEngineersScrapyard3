using System;
using System.Collections.Generic;
using System.Globalization;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;
using Scrapyard.UnitTests.Content;
using Scrapyard.UnitTests.Planning;
using Scrapyard.UnitTests.Prefabs;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public class MeasurementTests
    {
        private static PiecePose Pose(MatrixD world, bool force = false)
        {
            return new PiecePose(PlanBuilder.Box(1, 1, 1).Build().Piece, 0, world, force);
        }

        private static PiecePose At(double x, double y, double z)
        {
            return Pose(MatrixD.CreateTranslation(x, y, z));
        }

        private static void Fails(MeasuredPin result, string reason)
        {
            Assert.Null(result.Xml);
            Assert.Null(result.Placement);
            Assert.Null(result.Note);
            Assert.Contains(reason, result.Failure);
        }

        private static PinnedPlacement Reload(MeasuredPin result)
        {
            Assert.Null(result.Failure);
            var log = new ContentLog();
            var content = TestContent.Build(log, "<Structure Prefab='P'><Slot Ref='C'>" + result.Xml + "</Slot></Structure>");
            Assert.Empty(log.Messages);
            var slot = Assert.Single(Assert.Single(content.Structures).Slots);
            var pin = Assert.IsType<PinnedPlacement>(slot.Values.Placement);
            Assert.Equal(result.Placement.Offset, pin.Offset);
            Assert.Equal(result.Placement.Forward, pin.Forward);
            Assert.Equal(result.Placement.Up, pin.Up);
            Assert.Equal(result.Placement.Yaw, pin.Yaw);
            return pin;
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1e8)]
        public void MeasuredReferenceCanDifferFromTheGridThatDefinesTheFrame(double origin)
        {
            var prefab = new PrefabBuilder("P").Grid(saved: MatrixD.CreateRotationY(0.7)).Armor(0, 0, 0).Armor(1, 0, 0)
                .Grid(isStatic: true, saved: MatrixD.CreateTranslation(2, 1, 1)).Armor(0, 0, 0).Build();
            var structure = new StructureDef
            {
                Pivot = new Vector3(0, 0, -1.25f), Up = Vector3.Up, Forward = Vector3.Right,
                Footprint = new BoxOverride { Min = new Vector3(-2, 0, -3), Max = new Vector3(4, 3, 5) }
            };
            var measure = PieceMeasurer.Measure(prefab, structure, null, null, new List<PieceProblem>());
            Assert.Equal(1, measure.SourceGrid);
            Assert.True(measure.HasStatic);
            var parent = MatrixD.CreateRotationZ(0.4) * MatrixD.CreateRotationX(0.6);
            parent.Translation = new Vector3D(origin, -origin, origin);
            var from = new PiecePose(measure, 0, measure.Grids[0].ToPiece * parent);
            var local = MatrixD.CreateRotationY(0.9) * MatrixD.CreateRotationX(-0.2) * MatrixD.CreateRotationZ(0.5);
            local.Translation = new Vector3D(-4.01, 3.25, 5);
            var child = PlanBuilder.Box(1, 2, 3).Build().Piece;
            child.Grids[0].ToPiece = MatrixD.CreateWorld(new Vector3D(1, 2, 3), Vector3D.Right, Vector3D.Up);
            var to = new PiecePose(child, 0, child.Grids[0].ToPiece * local * parent);
            var pin = Reload(MeasuredPin.Fixed(from, to, from));
            Assert.True((pin.Offset - local.Translation).Length() < 1e-6);
            Assert.True((pin.Forward.Value - local.Forward).Length() < 1e-6);
            Assert.True((pin.Up.Value - local.Up).Length() < 1e-6);
            var point = new Vector3D(2, 3, -1);
            var actual = MatrixD.CreateWorld(pin.Offset, pin.Forward.Value, pin.Up.Value);
            Assert.True(Vector3D.Distance(Vector3D.Transform(point, actual * parent), Vector3D.Transform(point, local * parent)) < 1e-5);
            Fails(MeasuredPin.Fixed(to, from), "static");
        }

        [Fact]
        public void ExactExamplesAndStaticPolicy()
        {
            var from = At(3, 4, 5);
            var turn = MatrixD.CreateWorld(new Vector3D(3, 7, 10), Vector3D.Right, Vector3D.Up);
            var fixedPin = MeasuredPin.Fixed(from, Pose(turn));
            Assert.Equal("<Pinned>\n  <Offset x=\"0\" y=\"3\" z=\"5\" />\n  <Forward x=\"1\" y=\"0\" z=\"0\" />\n  <Up x=\"0\" y=\"1\" z=\"0\" />\n</Pinned>", fixedPin.Xml);
            Assert.Null(fixedPin.Note);
            turn.Translation = new Vector3D(-19, 28, 2);
            var child = Pose(turn, true);
            Fails(MeasuredPin.Fixed(from, child), "static");
            var ground = MeasuredPin.Ground(from, child, GroundMap.Current(Vector3D.Zero, Vector3D.Up, null));
            Assert.Equal("<Pinned OnGround=\"true\" Yaw=\"90\">\n  <Offset x=\"-22\" z=\"-3\" />\n</Pinned>", ground.Xml);
            Assert.Contains("current pivots", ground.Note);
            Assert.True(Reload(ground).OnGround);
        }

        [Theory]
        [InlineData("de-DE")]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void DecimalOutputRoundTripsEvenAtTheSmallestFloat(string culture)
        {
            var saved = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                var from = At(0, 0, 0);
                var to = At(1e-7, -float.Epsilon, 3.125);
                var result = MeasuredPin.Fixed(from, to);
                Assert.Equal(new Vector3(1e-7f, -float.Epsilon, 3.125f), Reload(result).Offset);
                Assert.Contains("0.0000001", result.Xml);
                Assert.DoesNotContain("E-", result.Xml);
                Assert.DoesNotContain(",", result.Xml);
                Assert.Equal(result.Xml, MeasuredPin.Fixed(from, to).Xml);
                Assert.Contains("100000000", MeasuredPin.Fixed(from, At(1e8, -0.0, 0)).Xml);
                Assert.DoesNotContain("-0\"", MeasuredPin.Fixed(from, At(0, -0.0, 0)).Xml);
            }
            finally { CultureInfo.CurrentCulture = saved; }
        }

        [Fact]
        public void FloatPrecisionAndOverflowAreCheckedBeforeDelivery()
        {
            var from = At(0, 0, 0);
            Assert.Null(MeasuredPin.Fixed(from, At(65536.00099, 0, 0)).Failure);
            foreach (double x in new[] { 65536.00101, 1e8 + 0.1, 1e100 })
            {
                Fails(MeasuredPin.Fixed(from, At(x, 0, 0)), "offset");
                Fails(MeasuredPin.Ground(from, At(x, 0, 0), GroundMap.Current(Vector3D.Zero, Vector3D.Up, null)), "offset");
            }
        }

        [Fact]
        public void OnlyTheSuppliedSurvivingReferenceIsUsedEvenOnATie()
        {
            var m = new PieceMeasure();
            m.Grids.Add(new GridMeasure());
            m.Grids.Add(new GridMeasure { Blocks = 2, ToPiece = MatrixD.CreateTranslation(3, 0, 0) });
            m.Grids.Add(new GridMeasure { Blocks = 2, ToPiece = MatrixD.Identity });
            var from = At(0, 0, 0);
            foreach (int index in new[] { -1, 0, 3 })
                Fails(MeasuredPin.Fixed(from, new PiecePose(m, index, MatrixD.Identity)), "Child");
            Fails(MeasuredPin.Fixed(null, from), "Parent");
            Fails(MeasuredPin.Fixed(from, new PiecePose(null, 0, MatrixD.Identity)), "measure");
            Assert.Equal(-3, Reload(MeasuredPin.Fixed(from, new PiecePose(m, 1, MatrixD.Identity))).Offset.X);
        }

        [Fact]
        public void GroundNeedsOneUsablePlaneAndVertical()
        {
            var parent = At(0, 0, 0);
            var child = At(0, 10, 1);
            Fails(MeasuredPin.Ground(parent, child, null), "gravity");
            foreach (var up in new[] { Vector3D.Zero, 2 * Vector3D.Up, new Vector3D(double.NaN) })
                Fails(MeasuredPin.Ground(parent, child, GroundMap.Current(Vector3D.Zero, up, null)), "gravity");
            Fails(MeasuredPin.Ground(parent, child, GroundMap.Current(Vector3D.Zero, Vector3D.Up, Vector3D.Right)), "disagree");
            Fails(MeasuredPin.Ground(parent, child, GroundMap.Standing(Vector3D.Zero, Vector3D.Up, null, 0, double.NaN)), "Child");
            Fails(MeasuredPin.Ground(parent, child, GroundMap.Standing(Vector3D.Zero, Vector3D.Up, null, 0, 0, new PiecePose(null, 0, MatrixD.Identity))), "ancestor");
            var map = GroundMap.Current(Vector3D.Zero, Vector3D.Up, Vector3D.Down);
            Fails(MeasuredPin.Ground(parent, At(0, -1, 0), map), "Child");
            Fails(MeasuredPin.Ground(parent, At(20, 0, 0), map), "project");
            Assert.Null(MeasuredPin.Ground(parent, At(19, 0, 0), map).Failure);
            var vertical = Pose(MatrixD.CreateWorld(Vector3D.Zero, Vector3D.Up, Vector3D.Forward));
            Fails(MeasuredPin.Ground(vertical, child, map), "Parent");
            Fails(MeasuredPin.Ground(parent, vertical, map), "vertical");
        }

        [Theory]
        [InlineData(0.04999, true)]
        [InlineData(0.05001, false)]
        public void GroundHeadingNeedsEnoughHorizontalForward(double x, bool ambiguous)
        {
            var forward = new Vector3D(x, Math.Sqrt(1 - x * x), 0);
            var result = MeasuredPin.Ground(At(0, 0, 0), Pose(MatrixD.CreateWorld(Vector3D.Zero, forward, Vector3D.Forward)),
                GroundMap.Current(Vector3D.Zero, Vector3D.Up, null));
            if (ambiguous) Fails(result, "vertical");
            else Assert.Equal(90, Reload(result).Yaw);
        }

        [Fact]
        public void CurrentRadialMapIntersectsTheSurfacePlaneAndWrapsClockwise()
        {
            var map = GroundMap.Current(new Vector3D(0, 10, 0), Vector3D.Up, Vector3D.Zero);
            var parent = At(0, 18, 0);
            var left = Pose(MatrixD.CreateWorld(new Vector3D(6, 20, -8), Vector3D.Left, Vector3D.Up));
            var pin = Reload(MeasuredPin.Ground(parent, left, map));
            Assert.Equal(new Vector3(3, 0, -4), pin.Offset);
            Assert.Equal(270, pin.Yaw);
            var near = Pose(MatrixD.CreateWorld(new Vector3D(0, 10, 0), new Vector3D(-1e-8, 0, -1), Vector3D.Up));
            Assert.Equal(0, Reload(MeasuredPin.Ground(parent, near, map)).Yaw);
        }

        [Fact]
        public void BadMatricesFailOnEitherSideBeforeNormalization()
        {
            var from = At(0, 0, 0);
            MatrixD m = MatrixD.Identity;
            var bad = new List<MatrixD> { default };
            m.M11 = -1; bad.Add(m);
            m.M11 = 1.00002; bad.Add(m);
            m = MatrixD.Identity; m.M12 = 0.1; bad.Add(m);
            m = MatrixD.Identity; m.M14 = 1e-9; bad.Add(m);
            m = MatrixD.Identity; m.M44 = 0; bad.Add(m);
            m = MatrixD.Identity; m.M42 = double.NaN; bad.Add(m);
            m = MatrixD.Identity; m.M31 = double.PositiveInfinity; bad.Add(m);
            m = MatrixD.Identity; m.Up = m.Forward + 1e-9 * m.Up; bad.Add(m);
            foreach (var matrix in bad)
            {
                Fails(MeasuredPin.Fixed(Pose(matrix), from), "Parent");
                var child = At(0, 0, 0);
                child.Measure.Grids[0].ToPiece = matrix;
                Fails(MeasuredPin.Fixed(from, child), "Child");
            }
            m = MatrixD.Identity; m.M12 = 0.000009;
            Assert.Null(MeasuredPin.Fixed(from, Pose(m)).Failure);
        }

        [Theory]
        [InlineData(0, true)]
        [InlineData(0.04999998, true)]
        [InlineData(0.0499999999, false)]
        [InlineData(0.05000001, true)]
        public void CrossingThePlannerHeadingThresholdCanTurnADescendant(double x, bool stable)
        {
            var parent = At(0, 0, 0);
            var child = Pose(MatrixD.CreateWorld(Vector3D.Zero, new Vector3D(x, Math.Sqrt(1 - x * x), 0), Vector3D.Forward));
            Assert.Null(MeasuredPin.Fixed(parent, child).Failure);
            var result = MeasuredPin.Fixed(parent, child, parent);
            if (stable) Reload(result);
            else Fails(result, "dependent");
        }
    }
}
