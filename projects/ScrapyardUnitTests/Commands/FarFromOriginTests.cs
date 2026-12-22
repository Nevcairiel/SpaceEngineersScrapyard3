using System.Collections.Generic;
using System.Globalization;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Tracking;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Commands
{
    /// <summary>Commands take and tell the same places far from the world's origin (see <see cref="FarRun"/>).</summary>
    public class FarFromOriginTests
    {
        private static readonly Vector3D Place = new Vector3D(-20000, 10000, 26000);

        [Fact]
        public void TheSiteAheadOfTheAdmin()
        {
            FarRun.Check(run => run.Place("site", SpawnPlace.Ahead(run.At("admin", Place), new Vector3D(0.6, 0.2, -0.7), Vector3D.Up, new BoundingBox(new Vector3(-5, 0, -8), new Vector3(5, 4, 8)))));
        }

        [Theory]
        [InlineData("/sy theme Farm at {0} {1} {2}")]
        [InlineData("/sy theme Farm at GPS:Far out:{0}:{1}:{2}:#FF75C9F1:")]
        public void AGivenPlace(string command)
        {
            FarRun.Check(run =>
            {
                Vector3D at = run.At("place", Place);
                AdminCommand parsed;
                string error;
                Assert.True(AdminCommands.TryParse(string.Format(CultureInfo.InvariantCulture, command, at.X, at.Y, at.Z), out parsed, out error), error);
                run.Place("place", parsed.At.Value);
            });
        }

        [Fact]
        public void TheClustersListedWithinADistance()
        {
            // The cluster is 2500 m away.
            FarRun.Check(run => run.AtTheLimit("listed", (side, more) =>
            {
                var table = new ClusterTable();
                Vector3D centre = run.At("centre", Place + new Vector3D(1500, 2000, 0) * side);
                var plan = new ClusterPlan { Theme = new ThemeDef { Mod = "A", Id = "Farm" }, Site = centre, Centre = centre, Radius = 60 };
                plan.Pieces.Add(new PlannedPiece { Structure = new StructureDef { Mod = "A", Id = "Barn" } });
                table.Open(table.TakeId(), plan);
                List<string> lines = ClusterList.Lines(table, run.At("admin", Place), new Vector3D(0, 0, 1), 2500 + more);
                Assert.InRange(lines.Count, 1, 2);
                return lines.Count == 2;
            }));
        }
    }
}
