using System;
using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public sealed partial class GroundDeliveryTests
    {
        // Whole metres, with the vehicle on the ground there.
        private static readonly Vector3D FarPlace = new Vector3D(-20000, 10000, 26000);

        /// <summary>A Ground result over the wire and its drawing, far from the world's origin (see <see cref="FarRun"/>).</summary>
        [Fact]
        public void AGroundResultFarFromTheOrigin()
        {
            FarRun.Check(run => new GroundDeliveryTests().InspectAndDraw(run));
        }

        private void InspectAndDraw(FarRun run)
        {
            _terrain = new MovedTerrain(new FlatTerrain(FarPlace.Y), run.By) { Given = point => run.At("ground", point) };
            SixWheels(place: world => run.At("grids", world * MatrixD.CreateTranslation(FarPlace)));

            GroundReply reply = Draft.Snapshot;
            run.Exact("decision", reply.Status + " " + reply.Decision + " " + reply.Reusable);
            run.Placed("standing", reply.Standing.World);
            run.Distance("low", reply.Standing.Low);
            run.Distance("high", reply.Standing.High);
            run.Place("ground", reply.Trace.Ground);
            for (int i = 0; i < reply.Trace.Count; i++)
                run.Place("sample " + i, reply.Trace.Points[i]);
            foreach (WheelReading wheel in reply.Wheels.Readings)
            {
                run.Place("hub", wheel.Hub);
                run.Exact("hit", wheel.Hit.HasValue);
                if (wheel.Hit.HasValue)
                    run.Place("hit", wheel.Hit.Value.Point);
            }

            Vector3D near = FarPlace + new Vector3D(1, 1, 20), eye = near + run.By;
            var canvas = new SurfaceCanvas { Projection = point => FarCamera.Project(eye, point) };
            new GroundView().Draw(canvas, Draft, new Vector2(1920, 1080), Vector2.Zero, run.At("camera", near), Vector3D.Forward, default, default, default);
            Assert.NotEmpty(canvas.Edges);
            Assert.NotEmpty(canvas.Labels);
            foreach (GroundEdge edge in canvas.Edges)
            {
                run.Exact("edge", edge.Kind);
                run.Place("edge start", edge.Start);
                run.Place("edge end", edge.End);
                run.Distance("depth", edge.StartDepth);
                run.Exact("pixels", Math.Round(edge.A.X) + " " + Math.Round(edge.A.Y) + " " + Math.Round(edge.B.X) + " " + Math.Round(edge.B.Y));
            }

            foreach (var label in canvas.Labels)
                run.Exact("label", label.Text + " " + Math.Round(label.At.X) + " " + Math.Round(label.At.Y));
        }
    }
}
