using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Signals;
using Scrapyard.Engine.Tracking;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Signals
{
    /// <summary>Signals are found, sent and drawn the same far from the world's origin (see <see cref="FarRun"/>).</summary>
    public class FarFromOriginTests
    {
        private static readonly Vector3D Place = new Vector3D(-20000, 10000, 26000);

        [Fact]
        public void AClusterIsDiscoveredWithinTheRange()
        {
            // The player is 2500 m from the centre, of which the cluster's radius is 500.
            FarRun.Check(run => run.AtTheLimit("discovered", (side, more) =>
            {
                var table = new ClusterTable();
                var plan = new ClusterPlan { Theme = new ThemeDef { Mod = "A", Id = "Farm" }, Centre = run.At("centre", Place), Radius = 500 };
                plan.Pieces.Add(new PlannedPiece { Structure = new StructureDef { Mod = "A", Id = "Barn" } });
                ClusterRecord record = table.Open(table.TakeId(), plan);
                var scan = new SignalScan(table, new SignalSettings { Enabled = true, DiscoveryRange = 2000 + more },
                    players => players.Add(new SignalPlayer(1, run.At("player", Place + new Vector3D(1500, 2000, 0) * side))));
                Assert.True(scan.Update());
                return record.Discovered;
            }));
        }

        [Fact]
        public void AMarkerComesThroughTheWire()
        {
            FarRun.Check(run =>
            {
                var key = new Guid("03020100-0504-0706-0809-0a0b0c0d0e0f");
                var marker = new SignalMarker { Id = 1, Label = "Salvage", Colour = 0xffc341, Centre = run.At("centre", Place) };
                byte[] packet = Assert.Single(SignalWire.Pack(key, 1, 1, new SignalDisplay(new SignalSettings()), new List<SignalMarker> { marker }));
                SignalMarker read = Assert.Single(SignalWire.ReadReply(packet, key).Markers);
                Assert.Equal(marker.Centre, read.Centre);
                run.Place("centre", read.Centre);
            });
        }

        [Theory]
        [InlineData(-20)]
        [InlineData(20)]
        public void AMarkerNearTheCameraIsDrawnAtItsPlace(double z)
        {
            // Before the camera, then behind it, where an arrow at the edge points to it.
            FarRun.Check(run =>
            {
                Vector3D eye = Place + run.By;
                var frame = new SignalFrame
                {
                    Body = eye, Camera = run.At("camera", Place), Forward = Vector3D.Forward, Right = Vector3D.Right, Up = Vector3D.Up, Size = new Vector2(3440, 1440)
                };
                var markers = new[] { new SignalMarker { Id = 1, Label = "Salvage", Colour = 0xffc341, Centre = run.At("centre", Place + new Vector3D(3, 1, z)) } };
                int drawn = 0;
                new SignalView().Draw(0, 1, frame, new SignalDisplay(new SignalSettings()), markers, point => FarCamera.Project(eye, point), glyph =>
                {
                    drawn++;
                    run.Exact("glyph", glyph.X + " " + glyph.Y + " " + glyph.Distance);
                });
                Assert.Equal(1, drawn);
            });
        }
    }
}
