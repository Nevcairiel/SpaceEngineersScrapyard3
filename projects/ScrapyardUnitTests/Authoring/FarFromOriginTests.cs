using System;
using System.Collections.Generic;
using Scrapyard.Engine.Authoring;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    /// <summary>
    /// The authoring tools measure, send and draw the same far from the world's origin (see
    /// <see cref="FarRun"/>). The Ground result is in GroundDeliveryTests.Far.cs.
    /// </summary>
    public class FarFromOriginTests
    {
        private static readonly Vector3D Place = new Vector3D(-20000, 10000, 26000);
        private static readonly Guid Key = new Guid("03020100-0504-0706-0809-0a0b0c0d0e0f"), Id = LootTicket.NewId(1);

        // --- the wires --------------------------------------------------------------------------

        [Theory]
        [InlineData("measure")]
        [InlineData("ground")]
        [InlineData("loot")]
        public void TheRayOfARequestComesThroughTheWire(string tool)
        {
            FarRun.Check(run =>
            {
                var sent = new SelectionRay(run.At("eye", Place), Vector3D.Normalize(new Vector3D(0.3, -0.5, -0.8)));
                SelectionRay read = Read(tool, sent);
                Assert.Equal(sent.Origin, read.Origin);
                run.Place("eye", read.Origin);
                run.Direction("aim", read.Direction);
                Vector3D end;
                Assert.True(read.End(out end));
                run.Place("end", end);
            });
        }

        private static SelectionRay Read(string tool, SelectionRay ray)
        {
            switch (tool)
            {
                case "measure":
                    return MeasureWire.Read(MeasureWire.Request(new MeasureRequest { Connection = Key, Id = Id, Number = 1, Ray = ray, Action = MeasureAction.From }), Key).Ray;
                case "ground":
                    return GroundWire.Read(GroundWire.Request(new GroundTicket(Key, Id, new GroundRequest { Number = 1, Ray = ray, Offset = -0.5f })), Key).Request.Ray;
                default:
                    return LootWire.Read(LootWire.Request(new LootTicket(Key, Id, 1, LootOperation.Preview, ray, "Basic"))).Ray;
            }
        }

        // --- support ----------------------------------------------------------------------------

        // Here a rounding lifts the underside by almost half a metre, more than the low corners
        // of a tilted block differ.
        private static readonly Vector3D Resting = Place + new Vector3D(0, 0.4, 0);

        // Tilted, each place on the grid has a depth of its own. Under a single block every
        // place is probed, not only the lowest ones.
        [Theory]
        [InlineData(4, 0, 0)]
        [InlineData(4, 0.1, 0.07)]
        [InlineData(1, 0.1, 0.07)]
        public void TheSupportUnderAGrid(int width, double roll, double pitch)
        {
            MatrixD tilt = MatrixD.CreateRotationZ(roll) * MatrixD.CreateRotationX(pitch);
            FarRun.Check(run =>
            {
                LiveGroup group = SupportTests.Grid(5, width);
                group.Grids[0].World = run.At("grid", tilt * MatrixD.CreateTranslation(Resting));
                var deck = new Deck(run, group.Hit, tilt.Up);
                Support support = Support.Read(group, Vector3D.Down, deck);
                Assert.Equal(SupportKind.Floor, support.Kind);
                run.Exact("counts", support.Samples + " " + support.Casts + " " + support.Floor + " " + support.Misses);
                run.Distance("least gap", support.MinGap.Value);
                run.Distance("largest gap", support.MaxGap.Value);
                run.Place("from", deck.Bounds.Min);
                run.Place("to", deck.Bounds.Max);
            });
        }

        // The grid's underside and the deck it rests on, in one plane, wherever the engine
        // casts. Notes where each cast starts: on a level deck nothing else shows it.
        private sealed class Deck : ISupportRays
        {
            private readonly FarRun _run;
            private readonly long _grid;
            private readonly Vector3D _up;
            public BoundingBoxD Bounds;

            public Deck(FarRun run, long grid, Vector3D up)
            {
                _run = run;
                _grid = grid;
                _up = up;
            }

            public void Cast(Vector3D start, Vector3D end, List<SurfaceHit> hits)
            {
                bool up = start.Y < end.Y;
                Vector3D underside = Resting + _run.By - _up * 0.25;
                _run.Place("cast", start);
                double fraction = Vector3D.Dot(underside - start, _up) / Vector3D.Dot(end - start, _up);
                if (fraction < 0 || fraction > 1)
                    return;
                hits.Add(new SurfaceHit
                {
                    Kind = SurfaceKind.Grid, Id = up ? _grid : 9, Fraction = fraction, Normal = up ? -_up : _up,
                    Point = start + (end - start) * fraction
                });
            }

            public SupportArea Nearby(LiveGroup child, BoundingBoxD bounds, Vector3D down, SurfaceHit floor)
            {
                Bounds = bounds;
                return new SupportArea { Grids = { 9 } };
            }
        }

        // --- drawing ----------------------------------------------------------------------------

        [Fact]
        public void AMeasurementAndItsOutlines()
        {
            FarRun.Check(run => new Measured().MeasureAndDraw(run));
        }

        private sealed class Measured : SelectionTestBase
        {
            // The middle of the grid's box lies at whole metres.
            private static readonly MatrixD ParentWorld = MatrixD.CreateTranslation(Place - new Vector3D(0.75, 0, 0.75));
            private static readonly MatrixD ChildWorld = MatrixD.CreateTranslation(Place + new Vector3D(6, 1, -20));

            public void MeasureAndDraw(FarRun run)
            {
                _world.Target.Grids[0].World = _world.Parent.Grids[0].World = run.At("parent", ParentWorld);
                StartDelivery();
                Deliver("measure parent");
                _world.Target = SupportTests.Grid(2);
                _world.Target.Grids[0].World = run.At("child", ChildWorld);
                Deliver("measure fixed");
                run.Exact("measurement", Assert.Single(_copies));

                var view = new MeasureView(_client, Bind);
                view.Update(1);
                _bound[1].World = run.At("parent on the client", ParentWorld);
                _bound[2].World = run.At("child on the client", ChildWorld);
                foreach (double more in new[] { 0.1, -0.1 })
                {
                    // The tag of a grid behind the camera is not drawn. The parent's middle is
                    // 0.1 m in front of it, then behind.
                    var canvas = new Canvas();
                    view.Draw(canvas, 1, new Vector2(1280, 720), Vector2.Zero, run.At("camera", Place + new Vector3D(0, 0, more)), Vector3D.Forward);
                    Assert.NotEmpty(canvas.Lines);
                    run.Exact("tags", canvas.Projected.Count);
                    foreach (Vector3D tag in canvas.Projected)
                        run.Place("tag", tag);
                    foreach (var line in canvas.Lines)
                    {
                        run.Place("line start", line.A);
                        run.Place("line end", line.B);
                    }
                }
            }
        }

        [Fact]
        public void TheMarkersOfALootPreview()
        {
            FarRun.Check(run =>
            {
                Vector3D eye = Place + run.By;
                var preview = new LootPreview();
                var points = new Vector3D[3];
                for (int i = 0; i < points.Length; i++)
                {
                    preview.Markers.Add(new LootMarker { Matches = i });
                    points[i] = run.At("container", Place + new Vector3D(i * 3 - 3, 1, -20));
                }

                // The containers are 20 m away, 0.1 m behind the near plane, then before it.
                foreach (double near in new[] { 0.05, 19.9, 20.1 })
                {
                    var canvas = new SurfaceCanvas { Near = near, Projection = point => FarCamera.Project(eye, point) };
                    new LootView().Draw(canvas, preview, LootOperation.Preview, points, new Vector2(1920, 1080), Vector2.Zero,
                        run.At("camera", Place), Vector3D.Forward, default, default, default);
                    run.Exact("strokes", canvas.Lines.Count);
                    foreach (var line in canvas.Lines)
                        run.Exact("stroke", Math.Round(line.A.X) + " " + Math.Round(line.A.Y));
                }
            });
        }
    }
}
