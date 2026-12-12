using System;
using System.Collections.Generic;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Tracking;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public class SiteChecksTests
    {
        private static readonly Vector3D Site = new Vector3D(100000, 200000, -300000);
        private static readonly Vector3D Along = new Vector3D(1, 0, 0);

        // Players as the world gives them, appended as the game does.
        private sealed class FakeWorld : IDirectorWorld
        {
            public readonly List<PlayerState> Players = new List<PlayerState>();

            /// <summary>Thrown after the players are appended. Null: nothing is.</summary>
            public Exception Throws;

            void IDirectorWorld.Players(List<PlayerState> into)
            {
                into.AddRange(Players);
                if (Throws != null)
                    throw Throws;
            }

            public PlanetGround Planet(long id)
            {
                return null;
            }
        }

        private static SiteCandidate Candidate(double radius = 100, long job = 1)
        {
            return new SiteCandidate { Job = job, Player = 7, Centre = Site, Radius = radius };
        }

        private static PlayerState Player(long id, string name, double fromCentre, bool alive = true)
        {
            return new PlayerState { Id = id, Name = name, Alive = alive, Position = Site + Along * fromCentre, Planet = 1 };
        }

        // --- PlayersCheck ---

        [Fact]
        public void ThePlayersChecksNameIsPlayers()
        {
            Assert.Equal("players", new PlayersCheck(new FakeWorld(), 2500).Name);
        }

        [Fact]
        public void APlayerNearerToTheCircleThanTheDistanceRefuses()
        {
            var world = new FakeWorld();
            world.Players.Add(Player(3, "Someone", 100 + 2400));

            string why = new PlayersCheck(world, 2500).Refuse(Candidate());

            Assert.NotNull(why);
            Assert.Contains("2400 m", why);
            Assert.Contains("Someone", why);
        }

        [Fact]
        public void APlayerFurtherFromTheCircleDoesNotRefuse()
        {
            var world = new FakeWorld();
            world.Players.Add(Player(3, "Someone", 100 + 2600));

            Assert.Null(new PlayersCheck(world, 2500).Refuse(Candidate()));
        }

        [Fact]
        public void APlayerExactlyAtTheDistanceDoesNotRefuse()
        {
            var world = new FakeWorld();
            world.Players.Add(Player(3, "Someone", 100 + 2500));

            Assert.Null(new PlayersCheck(world, 2500).Refuse(Candidate()));
        }

        [Fact]
        public void ADeadPlayerNeverRefuses()
        {
            var world = new FakeWorld();
            world.Players.Add(Player(3, "Someone", 0, alive: false));

            Assert.Null(new PlayersCheck(world, 2500).Refuse(Candidate()));
        }

        [Fact]
        public void ThePlayerWhoTriggeredItIsMeasuredLikeAnyOther()
        {
            var world = new FakeWorld();
            world.Players.Add(Player(7, "Traveller", 100 + 1000));

            Assert.NotNull(new PlayersCheck(world, 2500).Refuse(Candidate()));
        }

        [Fact]
        public void AnyPlayerNearRefuses()
        {
            var world = new FakeWorld();
            world.Players.Add(Player(3, "Far", 100 + 9000));
            world.Players.Add(Player(4, "Near", 100 + 50));

            string why = new PlayersCheck(world, 2500).Refuse(Candidate());

            Assert.Contains("Near", why);
            Assert.Contains("50 m", why);
        }

        [Fact]
        public void APlayerInsideTheCircleRefusesAsInside()
        {
            var world = new FakeWorld();
            world.Players.Add(Player(3, "Inside", 20));

            string why = new PlayersCheck(world, 2500).Refuse(Candidate());

            Assert.Equal("player Inside is inside the circle, 80 m from its edge", why);
        }

        [Fact]
        public void WhatTheWorldThrowsComesThroughAndTheNextCallStartsClean()
        {
            var world = new FakeWorld();
            var check = new PlayersCheck(world, 2500);
            var thrown = new InvalidOperationException("no players today");
            world.Players.Add(Player(3, "Near", 100 + 50));
            world.Throws = thrown;

            Assert.Same(thrown, Assert.Throws<InvalidOperationException>(() => check.Refuse(Candidate())));

            world.Throws = null;
            world.Players.Clear();
            world.Players.Add(Player(4, "Far", 100 + 9000));
            Assert.Null(check.Refuse(Candidate()));
        }

        [Theory]
        [InlineData(double.NaN)]
        [InlineData(double.PositiveInfinity)]
        public void APlayerWhosePositionIsNoFiniteNumberRefusesNothing(double x)
        {
            var world = new FakeWorld();
            world.Players.Add(new PlayerState { Id = 3, Name = "Lost", Alive = true, Position = new Vector3D(x, Site.Y, Site.Z), Planet = 1 });

            Assert.Null(new PlayersCheck(world, 2500).Refuse(Candidate()));
        }

        [Fact]
        public void ACandidateWhoseCentreIsNoNumberRefusesNothing()
        {
            var world = new FakeWorld();
            world.Players.Add(Player(3, "Near", 0));
            SiteCandidate candidate = Candidate();
            candidate.Centre = new Vector3D(double.NaN, double.NaN, double.NaN);

            Assert.Null(new PlayersCheck(world, 2500).Refuse(candidate));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void APlayerWithoutANameIsNamedByTheirId(string name)
        {
            var world = new FakeWorld();
            world.Players.Add(Player(123456789, name, 100 + 2400));

            Assert.Contains("123456789", new PlayersCheck(world, 2500).Refuse(Candidate()));
        }

        [Fact]
        public void ThePlayersAreAskedAtEachCall()
        {
            var world = new FakeWorld();
            var check = new PlayersCheck(world, 2500);
            world.Players.Add(Player(3, "Someone", 100 + 2400));
            Assert.NotNull(check.Refuse(Candidate()));

            world.Players.Clear();
            world.Players.Add(Player(3, "Someone", 100 + 9000));

            Assert.Null(check.Refuse(Candidate()));
        }

        // --- ClustersCheck ---

        private static ClusterRecord Record(long id, Vector3D centre, double radius)
        {
            return new ClusterRecord { Id = id, Theme = "T/Farm", Centre = centre, Radius = radius };
        }

        private static ClusterTable Table(IList<ClusterRecord> live, IList<EndedCluster> ended)
        {
            return new ClusterTable(0, 1, live ?? new List<ClusterRecord>(), ended ?? new List<EndedCluster>());
        }

        private static ClusterTable Ended(Vector3D centre, double radius)
        {
            return Table(null, new List<EndedCluster> { new EndedCluster { Centre = centre, Radius = radius, Ended = 0 } });
        }

        private static ClusterTable Live(long id, Vector3D centre, double radius)
        {
            return Table(new List<ClusterRecord> { Record(id, centre, radius) }, null);
        }

        [Fact]
        public void TheClustersChecksNameIsClusters()
        {
            Assert.Equal("clusters", new ClustersCheck(new ClusterTable(), new Reservations(), 300).Name);
        }

        [Fact]
        public void AnEmptyWorldRefusesNothing()
        {
            Assert.Null(new ClustersCheck(new ClusterTable(), new Reservations(), 300).Refuse(Candidate()));
        }

        [Fact]
        public void AnOverlapWithAnEndedClusterRefuses()
        {
            ClusterTable table = Ended(Site + Along * 250, 200);

            string why = new ClustersCheck(table, new Reservations(), 300).Refuse(Candidate());

            Assert.NotNull(why);
            Assert.Contains("ended", why);
            Assert.Contains("250 m", why);
        }

        [Fact]
        public void ATouchAtExactlyTheSumOfTheRadiiDoesNotRefuse()
        {
            Assert.Null(new ClustersCheck(Ended(Site + Along * 300, 200), new Reservations(), 300).Refuse(Candidate()));

            var reservations = new Reservations();
            reservations.Reserve(2, Site + Along * 300, 200);
            Assert.Null(new ClustersCheck(new ClusterTable(), reservations, 300).Refuse(Candidate()));

            Assert.Null(new ClustersCheck(Live(5, Site + Along * 460, 60), new Reservations(), 300).Refuse(Candidate()));
        }

        [Fact]
        public void AnEndedClusterApartDoesNotRefuse()
        {
            Assert.Null(new ClustersCheck(Ended(Site + Along * 350, 200), new Reservations(), 300).Refuse(Candidate()));
        }

        [Fact]
        public void AnotherJobsReservationRefuses()
        {
            var reservations = new Reservations();
            reservations.Reserve(2, Site + Along * 250, 200);

            string why = new ClustersCheck(new ClusterTable(), reservations, 300).Refuse(Candidate(job: 1));

            Assert.NotNull(why);
            Assert.Contains("placement", why);
            Assert.Contains("250 m", why);
        }

        [Fact]
        public void TheJobsOwnReservationDoesNotRefuse()
        {
            var reservations = new Reservations();
            reservations.Reserve(1, Site, 100);

            Assert.Null(new ClustersCheck(new ClusterTable(), reservations, 300).Refuse(Candidate(job: 1)));
        }

        [Fact]
        public void ALiveClusterWithinTheClearanceRefuses()
        {
            // 100 + 60 + 300: anything nearer than 460 m is refused.
            ClusterTable table = Live(5, Site + Along * 450, 60);

            string why = new ClustersCheck(table, new Reservations(), 300).Refuse(Candidate());

            Assert.NotNull(why);
            Assert.Contains("live cluster 5", why);
            Assert.Contains("450 m", why);
        }

        [Fact]
        public void ALiveClusterBeyondTheClearanceDoesNotRefuse()
        {
            Assert.Null(new ClustersCheck(Live(5, Site + Along * 470, 60), new Reservations(), 300).Refuse(Candidate()));
        }

        [Fact]
        public void AClusterBeingPlacedCounts()
        {
            var table = new ClusterTable();
            var plan = new ClusterPlan { Centre = Site + Along * 450, Radius = 60 };
            ClusterRecord record = table.Open(table.TakeId(), plan);
            Assert.True(record.Placing);

            string why = new ClustersCheck(table, new Reservations(), 300).Refuse(Candidate());

            Assert.NotNull(why);
            Assert.Contains("live cluster " + record.Id, why);
        }

        [Fact]
        public void TheTableIsReadAsItIsWhenAsked()
        {
            var table = new ClusterTable();
            var reservations = new Reservations();
            var check = new ClustersCheck(table, reservations, 300);
            Assert.Null(check.Refuse(Candidate()));

            table.Open(table.TakeId(), new ClusterPlan { Centre = Site, Radius = 60 });
            Assert.NotNull(check.Refuse(Candidate()));
        }

        [Fact]
        public void TheCheckChangesNothing()
        {
            ClusterTable table = Table(
                new List<ClusterRecord> { Record(5, Site + Along * 450, 60) },
                new List<EndedCluster> { new EndedCluster { Centre = Site, Radius = 100, Ended = 0 } });
            var reservations = new Reservations();
            reservations.Reserve(2, Site, 100);

            new ClustersCheck(table, reservations, 300).Refuse(Candidate());

            Assert.Single(table.Live);
            Assert.Single(table.Ended);
            Assert.Single(reservations.All);
        }

        [Theory]
        [InlineData(true, double.NaN)]
        [InlineData(true, double.PositiveInfinity)]
        [InlineData(false, double.NaN)]
        [InlineData(false, double.PositiveInfinity)]
        public void AnEntryThatIsNoFiniteNumberRefusesNothing(bool inTheCentre, double value)
        {
            // Else right on the candidate's site.
            Vector3D centre = inTheCentre ? new Vector3D(value, Site.Y, Site.Z) : Site;
            double radius = inTheCentre ? 100 : value;

            var reservations = new Reservations();
            reservations.Reserve(2, centre, radius);

            Assert.Null(new ClustersCheck(Ended(centre, radius), new Reservations(), 300).Refuse(Candidate()));
            Assert.Null(new ClustersCheck(Live(5, centre, radius), new Reservations(), 300).Refuse(Candidate()));
            Assert.Null(new ClustersCheck(new ClusterTable(), reservations, 300).Refuse(Candidate()));
        }

        [Fact]
        public void AnEntryThatIsNoNumberDoesNotHideOneBehindIt()
        {
            ClusterTable table = Table(null, new List<EndedCluster>
            {
                new EndedCluster { Centre = Site, Radius = double.PositiveInfinity },
                new EndedCluster { Centre = Site + Along * 250, Radius = 200 },
            });

            Assert.NotNull(new ClustersCheck(table, new Reservations(), 300).Refuse(Candidate()));
        }

        // --- Reservations ---

        [Fact]
        public void AReservationIsKept()
        {
            var reservations = new Reservations();
            reservations.Reserve(3, Site, 120);

            Reservation only = Assert.Single(reservations.All);
            Assert.Equal(3, only.Job);
            Assert.Equal(Site, only.Centre);
            Assert.Equal(120, only.Radius);
        }

        [Fact]
        public void ReservingAgainReplacesTheJobsOwn()
        {
            var reservations = new Reservations();
            reservations.Reserve(3, Site, 120);
            reservations.Reserve(4, Site + Along * 5000, 80);
            reservations.Reserve(3, Site + Along * 1000, 150);

            Assert.Equal(2, reservations.All.Count);
            Reservation three = reservations.All[0].Job == 3 ? reservations.All[0] : reservations.All[1];
            Assert.Equal(3, three.Job);
            Assert.Equal(Site + Along * 1000, three.Centre);
            Assert.Equal(150, three.Radius);
        }

        [Fact]
        public void ReleaseTakesTheJobsReservation()
        {
            var reservations = new Reservations();
            reservations.Reserve(3, Site, 120);
            reservations.Reserve(4, Site, 80);

            reservations.Release(3);

            Assert.Equal(4, Assert.Single(reservations.All).Job);
        }

        [Fact]
        public void ReleasingAJobWithoutOneDoesNothing()
        {
            var reservations = new Reservations();
            reservations.Reserve(4, Site, 80);

            reservations.Release(3);
            reservations.Release(4);
            reservations.Release(4);

            Assert.Empty(reservations.All);
        }

        [Fact]
        public void AReleasedSiteIsFreeAgain()
        {
            var reservations = new Reservations();
            reservations.Reserve(2, Site, 100);
            var check = new ClustersCheck(new ClusterTable(), reservations, 300);
            Assert.NotNull(check.Refuse(Candidate(job: 1)));

            reservations.Release(2);

            Assert.Null(check.Refuse(Candidate(job: 1)));
        }
    }
}
