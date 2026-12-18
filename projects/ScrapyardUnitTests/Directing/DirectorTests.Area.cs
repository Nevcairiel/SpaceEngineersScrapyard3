using System;
using System.Linq;
using Scrapyard.Engine.Directing;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public partial class DirectorTests
    {
        // --- the area -----------------------------------------------------------------------

        [Fact]
        public void TheAreaCountsTheLiveClustersWithinItsRadius()
        {
            // Measured from the ground under the player, 2 m below them.
            _settings.MaxClustersPerArea = 1;
            OpenRecord(Top + East * 5000);
            OpenRecord(Top - East * 14900);
            OpenRecord(Top + Up * 15000);
            OpenRecord(Top + East * 15100);
            Put(Player(7, OnA(0)));

            To(60);

            PlayerTravel record = Rec(7);
            Assert.Equal("the area is full (3 of 1)", record.Outcome);
            Assert.Equal(60 + 3600, record.RetryAt);
            Assert.Empty(D.Jobs);
            Assert.False(record.Open);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void TheAreaCountsTheEndedClustersWithinItsRadius()
        {
            _settings.MaxClustersPerArea = 1;
            Vector3D at = OnA(0);
            _table.Placed(OpenRecord(at + East * 5000).Id);
            _table.Placed(OpenRecord(at + East * 20000).Id);
            Assert.Equal(2, _table.Ended.Count);
            Put(Player(7, at));

            To(60);

            Assert.Equal("the area is full (1 of 1)", Rec(7).Outcome);
            Assert.Empty(D.Jobs);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void AJobWithoutASiteCountsInTheAreaByTheGroundWhereItWasStarted()
        {
            _settings.MaxClustersPerArea = 1;
            _settings.MaxSpawnsInFlight = 5;
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(10)));
            Put(Player(3, OnA(Math.PI * RadiusA)));

            // All in one run: the first one's job has no site yet when the others are evaluated.
            // The second is next to it, the third on the other side of the planet.
            To(60);

            Assert.Equal(new long[] { 1, 3 }, D.Jobs.Select(j => j.Player));
            Assert.Equal("the area is full (1 of 1)", Rec(2).Outcome);
            Assert.Equal(60 + 3600, Rec(2).RetryAt);
            Assert.False(HasJob(2));
            Assert.Null(Rec(3).Outcome);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void APlayerHighOverAFullAreaIsCountedAtTheGroundUnderThem()
        {
            _settings.MaxClustersPerArea = 1;
            OpenRecord(Top);
            Put(Player(7, Top + Up * 20000));

            To(60);

            Assert.Equal("the area is full (1 of 1)", Rec(7).Outcome);
            Assert.Empty(D.Jobs);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void GroundThatIsNoNumberCountsTheAreaAroundThePlayer()
        {
            // Two clusters on the ground 20 km under the player, which do not count, and one
            // next to them up there, which does: counted on the ground at the average radius
            // the area would hold two.
            _settings.MaxClustersPerArea = 1;
            Vector3D at = Top + Up * 20000;
            OpenRecord(Top);
            OpenRecord(Top + East * 100);
            OpenRecord(at + East * 100);
            _terrainA.Fix(at, new Vector3D(double.NaN, 0, 0));
            Put(Player(7, at));

            To(60);

            Assert.Equal("the area is full (1 of 1)", Rec(7).Outcome);
            Assert.Empty(D.Jobs);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void AJobWithoutASiteCountsByTheGroundOfItsEvaluationNotThePlayersPlace()
        {
            // Player 1 flies 20 km over the top; player 2 flies over ground exactly the area's
            // radius from the top, and 25 km from player 1.
            _settings.MaxClustersPerArea = 1;
            _settings.MaxSpawnsInFlight = 5;
            Vector3D high = Top + Up * 20000;
            _terrainA.Fix(high, Top);
            Vector3D ground = Top + East * 15000;
            Vector3D at = ground + Up * 3000;
            _terrainA.Fix(at, ground);
            _settings.AreaRadius = ground.X - Top.X;
            Put(Player(1, high));
            Put(Player(2, at));

            To(60);

            Assert.Equal(1, D.Jobs.Single().Player);
            Assert.Null(D.Jobs.Single().Job);
            Assert.Equal("the area is full (1 of 1)", Rec(2).Outcome);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void TheGroundIsAskedOncePerEvaluationThatReachesTheArea()
        {
            _settings.MaxClustersPerArea = 0;
            Put(Player(7, OnA(0)));
            Put(Player(8, OnA(500), alive: false));

            To(60);
            Assert.StartsWith("the area is full", Rec(7).Outcome);
            Assert.Equal(1, _terrainA.Asked.Count(p => p == OnA(0)));
            Assert.DoesNotContain(OnA(500), _terrainA.Asked);

            // Waiting for the retry: the evaluation ends before the area.
            To(960);
            Assert.Equal(1, _terrainA.Asked.Count(p => p == OnA(0)));
            Assert.Equal(1, _terrainA.Calls);
        }

        [Fact]
        public void ATerrainThatThrowsAtTheAreaFailsTheEvaluation()
        {
            _terrainA.ThrowsUnder = OnA(0);
            Put(Player(7, OnA(0)));

            To(60);

            Assert.Empty(D.Jobs);
            Assert.Equal(960, Rec(7).EvaluateAt);
            Assert.Null(Rec(7).Outcome);
            Assert.Single(_log, line => line.StartsWith("Scrapyard: error: director: evaluating player 7 failed: ", StringComparison.Ordinal) && line.Contains("the terrain throws"));
        }

        [Fact]
        public void AJobWithASiteNearCountsInTheArea()
        {
            _settings.MaxClustersPerArea = 1;
            _settings.MaxSpawnsInFlight = 5;
            Put(Player(1, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(1);
            Vector3D centre = SpawnOf(job).Plan.Centre;

            // Flying over ground exactly at the area's radius from the site, which counts as within it.
            Vector3D ground = centre + East * 15000;
            Vector3D at = ground + Up * 3000;
            _terrainA.Fix(at, ground);
            _settings.AreaRadius = ground.X - centre.X;
            Put(Player(2, at));
            To(120);

            Assert.Equal("the area is full (1 of 1)", Rec(2).Outcome);
            Assert.Single(D.Jobs);
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void AJobWithASiteFarDoesNotCountInTheArea()
        {
            _settings.MaxClustersPerArea = 1;
            _settings.MaxSpawnsInFlight = 5;
            Put(Player(1, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(1);
            Vector3D centre = SpawnOf(job).Plan.Centre;

            Vector3D ground = centre + East * 15000;
            Vector3D at = ground + Up * 3000;
            _terrainA.Fix(at, ground);
            _settings.AreaRadius = ground.X - centre.X - 0.01;
            Put(Player(2, at));
            To(120);

            Assert.Null(Rec(2).Outcome);
            Assert.NotNull(JobOf(2));
            Assert.Equal(0, Errors());
        }

        [Fact]
        public void AJobWhoseClusterIsLiveAlreadyIsCountedOnce()
        {
            _settings.MaxClustersPerArea = 1;
            _settings.MaxSpawnsInFlight = 5;
            Put(Player(1, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(1);

            // The anchor has arrived: the tracker opened its record.
            Spawned spawned = SpawnOf(job);
            _table.Open(spawned.Job.Cluster, spawned.Plan);
            Put(Player(2, OnA(0)));
            To(120);

            Assert.Equal("the area is full (1 of 1)", Rec(2).Outcome);
            Assert.Equal(0, Errors());
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TwoReservedSitesAreEachCountedAtTheirOwnPlace(bool nearTheFirst)
        {
            // Two jobs on opposite sides of the planet hold their sites; a third player stands
            // on one of them. The area is made too small to take in either job's evaluation
            // point, so only the reservation found for each job at its own site can fill it.
            _settings.MaxClustersPerArea = 1;
            _settings.MaxSpawnsInFlight = 3;
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(Math.PI * RadiusA)));
            To(60);
            PlacementJob first = ToSpawning(1);
            PlacementJob second = ToSpawning(2);
            Vector3D site = SpawnOf(nearTheFirst ? first : second).Plan.Centre;
            Assert.True((SpawnOf(first).Plan.Centre - SpawnOf(second).Plan.Centre).Length() > 100000);
            _settings.AreaRadius = 100;
            Assert.True((site - OnA(0)).Length() > 1000);
            Assert.True((site - OnA(Math.PI * RadiusA)).Length() > 1000);

            Put(Player(3, site));
            To(120);

            Assert.Equal("the area is full (1 of 1)", Rec(3).Outcome);
            Assert.Null(JobOf(3));
            Assert.Equal(0, Errors());
        }

        // --- the director's own checks ------------------------------------------------------------

        [Fact]
        public void ThePlayersCheckComesFirstThenTheClustersThenTheGames()
        {
            // The player who triggered the job is nearer than 20 km to every candidate.
            _settings.MinPlayerDistance = 20000;
            _gameChecks.Add(new FakeCheck("grids"));
            Put(Player(7, OnA(0)));
            To(60);

            TickUntil(() => D.Jobs.Count == 0, 100);

            Assert.Equal("no site in 24 candidates: players 24, clusters 0, grids 0, the ground 0", Rec(7).Outcome);
        }

        [Fact]
        public void TheClustersCheckKeepsTheClearanceOffALiveCluster()
        {
            // A live cluster under the player, with a clearance wider than the ring.
            _settings.MinPlayerDistance = -1e9;
            _settings.MinGridClearance = 20000;
            OpenRecord(Top);
            _gameChecks.Add(new FakeCheck("grids"));
            Put(Player(7, OnA(0)));
            To(60);

            TickUntil(() => D.Jobs.Count == 0, 100);

            Assert.Equal("no site in 24 candidates: players 0, clusters 24, grids 0, the ground 0", Rec(7).Outcome);
        }

        // --- where a job starts ------------------------------------------------------------------

        [Fact]
        public void AJobStartsFromThePlayersPlaceNotTheGroundOfTheArea()
        {
            // The ground the area is counted at lies 5 km east of the point under the player.
            Vector3D at = Top + Up * 3000;
            Vector3D ground = OnA(5000);
            _terrainA.Fix(at, ground);
            Put(Player(7, at));
            To(60);
            PlacementJob job = JobOf(7);

            Vector3D asked = FirstAsked(_terrainA, () => Tick());

            Assert.InRange((asked - FirstCandidate(job, at, Vector3D.Zero, CentreA, RadiusA)).Length(), 0, 1e-6);
            Assert.True((asked - FirstCandidate(job, ground, Vector3D.Zero, CentreA, RadiusA)).Length() > 1);
        }
    }
}
