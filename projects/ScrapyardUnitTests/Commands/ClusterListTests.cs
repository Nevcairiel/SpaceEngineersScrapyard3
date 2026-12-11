using System.Collections.Generic;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Tracking;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Commands
{
    public class ClusterListTests
    {
        // An admin on the equator, on the side of the planet that faces +X: north is +Y,
        // east is -Z (the right of one who faces north, Forward x Up).
        private static readonly Vector3D Admin = new Vector3D(60000, 0, 0);
        private static readonly Vector3D Up = new Vector3D(1, 0, 0);

        private readonly ClusterTable _table = new ClusterTable();

        private ClusterRecord Open(Vector3D centre, bool theme = true, int seed = 42)
        {
            var plan = new ClusterPlan
            {
                Theme = theme ? new ThemeDef { Mod = "ScrapyardExample", Id = "Farm" } : null,
                Seed = seed,
                Site = centre,
                Centre = centre,
                Radius = 60,
            };
            plan.Pieces.Add(new PlannedPiece { Structure = new StructureDef { Mod = "ScrapyardExample", Id = "(NPC-SY) KCLang Truck #03" } });
            return _table.Open(_table.TakeId(), plan);
        }

        private void Add(ClusterRecord record, long entityId, bool ownable)
        {
            _table.Add(record.Id, new TrackedGrid { EntityId = entityId, Structure = record.Structure, Ownable = ownable });
        }

        [Fact]
        public void ALineNamesTheClusterAndWhereItIs()
        {
            ClusterRecord record = Open(Admin + new Vector3D(0, 100, 0), seed: -7);
            Add(record, 10, true);
            Add(record, 11, false);
            _table.Placed(record.Id);

            List<string> lines = ClusterList.Lines(_table, Admin, Up, 10000);

            Assert.Equal(new[] { "cluster 1: Farm (ScrapyardExample), seed -7, 2 grids, 1 counting, 100 m N", "1 live, 0 ended within 10000 m" }, lines);
        }

        [Fact]
        public void AStructureSpawnedAloneIsNamedByItsStructure()
        {
            ClusterRecord record = Open(Admin + new Vector3D(0, 0, -250.4), theme: false, seed: 5);
            Add(record, 10, true);

            Assert.Equal("cluster 1: (NPC-SY) KCLang Truck #03 (ScrapyardExample), seed 5, 1 grids, 1 counting, 250 m E, being placed",
                ClusterList.Lines(_table, Admin, Up, 10000)[0]);
        }

        [Fact]
        public void TheGridsThatCountAreCountedByTheTablesRule()
        {
            ClusterRecord mixed = Open(Admin + new Vector3D(0, 100, 0));
            Add(mixed, 10, true);
            Add(mixed, 11, true);
            Add(mixed, 12, false);
            _table.Placed(mixed.Id);
            _table.SetClaimed(10, true);

            // Of unownable grids only: every grid counts.
            ClusterRecord fences = Open(Admin + new Vector3D(0, 200, 0));
            Add(fences, 20, false);
            Add(fences, 21, false);
            _table.Placed(fences.Id);

            List<string> lines = ClusterList.Lines(_table, Admin, Up, 10000);

            Assert.Contains("3 grids, 1 counting", lines[0]);
            Assert.Contains("2 grids, 2 counting", lines[1]);
        }

        // A cluster that has ended, with its entry at the centre: ids 1 and up.
        private void End(Vector3D centre)
        {
            _table.Placed(Open(centre).Id);
        }

        [Fact]
        public void NearestFirstAndTenAtMost()
        {
            End(Admin + new Vector3D(0, 500, 0));
            End(Admin + new Vector3D(0, 20000, 0));

            // Opened from the farthest to the nearest, the last two out of reach: ids 3 to 15.
            for (int i = 13; i >= 1; i--)
                Add(Open(Admin + new Vector3D(0, i * 1000.0, 0)), i, true);

            List<string> lines = ClusterList.Lines(_table, Admin, Up, 11000);

            Assert.Equal(11, lines.Count);
            for (int i = 0; i < 10; i++)
                Assert.EndsWith(", " + (i + 1) * 1000 + " m N, being placed", lines[i]);
            Assert.StartsWith("cluster 15: ", lines[0]);
            Assert.StartsWith("cluster 6: ", lines[9]);
            Assert.Equal("11 live, 1 ended within 11000 m", lines[10]);
        }

        [Fact]
        public void TheSameDistanceInTheOrderOfTheIds()
        {
            Open(Admin + new Vector3D(0, 100, 0));
            Open(Admin + new Vector3D(0, -100, 0));

            List<string> lines = ClusterList.Lines(_table, Admin, Up, 10000);

            Assert.StartsWith("cluster 1: ", lines[0]);
            Assert.StartsWith("cluster 2: ", lines[1]);
        }

        [Fact]
        public void TheDistanceIsTheStraightLine()
        {
            // 300 m up and 400 m north: 500 m away, and north.
            Open(Admin + new Vector3D(300, 400, 0));

            Assert.Contains(", 500 m N,", ClusterList.Lines(_table, Admin, Up, 10000)[0]);
        }

        [Fact]
        public void TheDistanceIsWithinAsGiven()
        {
            Open(Admin + new Vector3D(0, 2.4, 0));

            Assert.Equal(new[] { "0 live, 0 ended within 2.25 m" }, ClusterList.Lines(_table, Admin, Up, 2.25));
        }

        [Fact]
        public void NothingNearby()
        {
            Assert.Equal(new[] { "0 live, 0 ended within 10000 m" }, ClusterList.Lines(_table, Admin, Up, 10000));
        }

        [Fact]
        public void WithoutAPlaceEveryRecordInTheOrderItWasOpened()
        {
            End(new Vector3D(1e9, 0, 0));
            for (int i = 0; i < 12; i++)
                Open(Admin + new Vector3D(0, (12 - i) * 100000.0, 0), seed: i);

            List<string> lines = ClusterList.Lines(_table, null, Vector3D.Zero, 10000);

            Assert.Equal(13, lines.Count);
            Assert.Equal("cluster 2: Farm (ScrapyardExample), seed 0, 0 grids, 0 counting, being placed", lines[0]);
            Assert.StartsWith("cluster 13: ", lines[11]);
            Assert.Equal("12 live, 1 ended", lines[12]);
        }

        [Theory]
        [InlineData(0, 100, 0, "N")]
        [InlineData(0, 100, -100, "NE")]
        [InlineData(0, 0, -100, "E")]
        [InlineData(0, -100, -100, "SE")]
        [InlineData(0, -100, 0, "S")]
        [InlineData(0, -100, 100, "SW")]
        [InlineData(0, 0, 100, "W")]
        [InlineData(0, 100, 100, "NW")]
        // What is above or below is left out: the bearing is along the ground.
        [InlineData(5000, 100, 1, "N")]
        // Up to half way to the next point, the nearer one.
        [InlineData(0, 100, -41, "N")]
        [InlineData(0, 100, -42, "NE")]
        public void TheEightPoints(double up, double north, double west, string name)
        {
            Assert.Equal(name, ClusterList.Bearing(new Vector3D(up, north, west), Up));
        }

        [Fact]
        public void ElsewhereOnThePlanetNorthIsTowardsThePoleAtPlusY()
        {
            // At 45 degrees north on the side that faces -Z: north is up the slope towards +Y, east is -X.
            Vector3D up = Vector3D.Normalize(new Vector3D(0, 1, -1));
            Vector3D north = Vector3D.Normalize(new Vector3D(0, 1, 1));

            Assert.Equal("N", ClusterList.Bearing(north * 100, up));
            Assert.Equal("E", ClusterList.Bearing(new Vector3D(-100, 0, 0), up));
            Assert.Equal("S", ClusterList.Bearing(-north * 100, up));
        }

        [Fact]
        public void NoBearingAtAPoleNorRightBelowNorWithoutAPlanet()
        {
            Assert.Null(ClusterList.Bearing(new Vector3D(100, 0, 0), new Vector3D(0, 1, 0)));
            Assert.Null(ClusterList.Bearing(new Vector3D(-300, 0.5, 0.5), Up));
            Assert.Null(ClusterList.Bearing(new Vector3D(0, 100, 0), Vector3D.Zero));
        }

        [Fact]
        public void NoBearingForWhatIsNoNumber()
        {
            Assert.Null(ClusterList.Bearing(new Vector3D(double.NaN, 100, 0), Up));
            Assert.Null(ClusterList.Bearing(new Vector3D(0, 100, double.PositiveInfinity), Up));
            Assert.Null(ClusterList.Bearing(new Vector3D(0, 100, 0), new Vector3D(double.NaN, 0, 0)));
            Assert.Null(ClusterList.Bearing(new Vector3D(0, 100, 0), new Vector3D(1, double.NegativeInfinity, 0)));
        }

        [Fact]
        public void WithoutAPlaceOfTheirOwnAPlayerGetsTheFirstTenOpened()
        {
            End(new Vector3D(1e9, 0, 0));
            for (int i = 0; i < 12; i++)
                Open(Admin + new Vector3D(0, (12 - i) * 100000.0, 0), seed: i);

            List<string> lines = ClusterList.Unplaced(_table, false);

            Assert.Equal(12, lines.Count);
            Assert.Equal("cluster 2: Farm (ScrapyardExample), seed 0, 0 grids, 0 counting, being placed", lines[0]);
            Assert.StartsWith("cluster 11: ", lines[9]);
            Assert.Equal("12 live, 1 ended", lines[10]);
            Assert.Equal("you have no place in the world, so the clusters are listed as they were opened, without distances, the first 10; 2 more are not listed", lines[11]);
        }

        [Fact]
        public void WithoutAPlaceOfTheirOwnAPlayerIsToldWithinWasNotApplied()
        {
            Open(Admin);

            List<string> lines = ClusterList.Unplaced(_table, true);

            Assert.Equal(3, lines.Count);
            Assert.Equal("1 live, 0 ended", lines[1]);
            Assert.Equal("you have no place in the world, so the clusters are listed as they were opened, without distances. within needs a place and was not applied", lines[2]);
        }

        [Fact]
        public void WithoutAPlaceOfTheirOwnAndNoClusters()
        {
            Assert.Equal(new[] { "0 live, 0 ended", "you have no place in the world, so the clusters are listed as they were opened, without distances" },
                ClusterList.Unplaced(_table, false));
        }

        [Fact]
        public void ALineWithoutABearingHasTheDistanceAlone()
        {
            Open(Admin + new Vector3D(-40, 0, 0));

            Assert.EndsWith(", 40 m, being placed", ClusterList.Lines(_table, Admin, Up, 10000)[0]);
        }

        [Fact]
        public void AKeyWithoutAModIsShownAsItIs()
        {
            ClusterRecord record = Open(Admin);
            record.Theme = "Farm";

            Assert.StartsWith("cluster 1: Farm, seed 42,", ClusterList.Lines(_table, null, Vector3D.Zero, 10000)[0]);
        }

        [Fact]
        public void TheDefaultDistance()
        {
            Assert.Equal(10000, ClusterList.DefaultWithin);
            Assert.Equal(10, ClusterList.MostListed);
        }
    }
}
