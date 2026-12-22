using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Tracking;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Tracking
{
    /// <summary>The table keeps places far from the world's origin (see <see cref="FarRun"/>).</summary>
    public class FarFromOriginTests
    {
        private static readonly Vector3D Point = new Vector3D(-20000, 10000, 26000);

        private static ClusterRecord Open(ClusterTable table, Vector3D site, Vector3D centre)
        {
            var plan = new ClusterPlan { Theme = new ThemeDef { Mod = "A", Id = "Farm" }, Site = site, Centre = centre, Radius = 60 };
            plan.Pieces.Add(new PlannedPiece { Structure = new StructureDef { Mod = "A", Id = "Barn" } });
            ClusterRecord record = table.Open(table.TakeId(), plan);
            table.Add(record.Id, new TrackedGrid { EntityId = record.Id, Structure = "A/Barn", Ownable = true });
            table.Placed(record.Id);
            return record;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheClustersWithinADistanceAreCounted(bool ended)
        {
            FarRun.Check(run =>
            {
                // One on each side, both 2500 m away: a rounded point is nearer to one of them,
                // and a rounded centre is on one side of its limit or the other.
                var table = new ClusterTable();
                Vector3D away = new Vector3D(1500, 2000, 0);
                ClusterRecord there = Open(table, Point, run.At("centre there", Point + away));
                ClusterRecord here = Open(table, Point, run.At("centre here", Point - away));
                if (ended)
                {
                    table.Remove(there.Id);
                    table.Remove(here.Id);
                }

                Assert.Equal(ended ? 2 : 0, table.Ended.Count);
                Vector3D point = run.At("point", Point);
                run.Exact("within 0.1 m less", table.CountNear(point, 2499.9));
                run.Exact("within 0.1 m more", table.CountNear(point, 2500.1));
            });
        }

        [Fact]
        public void APlaceComesBackFromTheSavedText()
        {
            FarRun.Check(run =>
            {
                var table = new ClusterTable();
                Open(table, run.At("site", Point), run.At("centre", Point + new Vector3D(0.5, -2.25, 7)));
                ClusterRecord ended = Open(table, run.At("site", Point), run.At("ended centre", Point + new Vector3D(300, 20, 7)));
                table.Remove(ended.Id);
                Assert.Single(table.Ended);

                string error;
                ClusterTable read = TableText.Read(TableText.Write(table), out error);
                Assert.True(read != null, error);
                Assert.Equal(table.Live[0].Site, read.Live[0].Site);
                Assert.Equal(table.Live[0].Centre, read.Live[0].Centre);
                Assert.Equal(table.Ended[0].Centre, read.Ended[0].Centre);
                run.Place("site", read.Live[0].Site);
                run.Place("centre", read.Live[0].Centre);
                run.Place("ended centre", read.Ended[0].Centre);
            });
        }
    }
}
