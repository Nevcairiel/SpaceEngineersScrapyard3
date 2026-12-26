using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Directing;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public partial class DirectorTests
    {
        // --- a cluster that was asked for -----------------------------------------------------

        private const string StillPlacing = "a cluster is still being placed. Try again when it stands";
        private const string Nobody = "no player is alive on a planet and outside a safe zone";

        private readonly Random _requests = new Random(5);
        private readonly List<PlacementJob> _ended = new List<PlacementJob>();

        private string Ask()
        {
            return D.Request(_requests, _ended.Add);
        }

        /// <summary>What a failed request must leave alone.</summary>
        private static string Kept(PlayerTravel record)
        {
            return string.Join(" ", record.FirstUsed, record.Open, record.RetryAt, record.CooldownUntil, record.HasPoint, record.Point, record.Planet, record.WaitingSince);
        }

        // The first cluster lands at OnA(0): the player hasn't travelled since and is in the
        // cooldown. The chance would say no, and a pause after a failure is added.
        [Fact]
        public void ARequestNeedsNoTravelNoChanceAndWaitsForNothing()
        {
            _master = new ScriptedRandom();
            PlayerTravel record = FirstCluster(1, OnA(0));
            record.RetryAt = _table.Now + 100000;
            Assert.True(record.CooldownUntil > _table.Now + 1000);
            _settings.SpawnChancePerTrigger = 0;
            int draws = ((ScriptedRandom)_master).Draws;

            Assert.Null(Ask());

            PlacementJob job = Assert.Single(D.Jobs);
            Assert.Equal(1, job.Player);
            Assert.Equal(job.Id, record.LastJob);
            Assert.Equal(draws, ((ScriptedRandom)_master).Draws);
            Assert.Same(job, ToSpawning(1));
            Assert.Empty(_ended);
        }

        [Fact]
        public void ALandingThatWasAskedForCountsLikeAnyOtherAndIsToldOnce()
        {
            D.Enabled = false;
            Put(Player(1, OnA(0)));
            Assert.Null(Ask());
            PlacementJob job = ToSpawning(1);
            Put(Player(1, OnA(300)));
            EndSpawn(job);
            Assert.Empty(_ended);

            Tick();

            Assert.Empty(D.Jobs);
            Assert.Same(job, Assert.Single(_ended));
            Assert.Equal(PlacementState.Spawned, job.State);
            PlayerTravel record = Rec(1);
            Assert.True(record.FirstUsed);
            Assert.False(record.Open);
            Assert.Equal(OnA(300), record.Point);
            Assert.Equal(_table.Now + 7200, record.CooldownUntil);
            Assert.Equal(1, D.Themes[Camp].Spawned);

            To(_table.Now + 200);
            Assert.Single(_ended);
        }

        // Off, only the one job runs: nobody is evaluated and nobody else gets a record.
        [Fact]
        public void ARequestWorksWhileTheDirectorIsOffAndSwitchesNothing()
        {
            _master = new ScriptedRandom();
            D.Enabled = false;
            Put(Player(1, OnA(0)));
            Put(Player(2, Vector3D.Zero, alive: false));

            Assert.Null(Ask());
            PlacementJob job = ToSpawning(1);
            EndSpawn(job);
            To(_table.Now + 200);

            Assert.False(D.Enabled);
            Assert.Single(_ended);
            Assert.Equal(1, D.JobsStarted);
            Assert.Null(Rec(2));
            Assert.Equal(0, ((ScriptedRandom)_master).Draws);
        }

        [Fact]
        public void OnlyOneClusterIsPlacedAtATimeWhoeverAskedForIt()
        {
            Put(Player(1, OnA(0)));
            To(60);
            PlacementJob own = JobOf(1);
            Assert.NotNull(own);
            Assert.Equal(StillPlacing, Ask());
            Assert.Same(own, ToSpawning(1));
            Assert.Equal(StillPlacing, Ask());
            EndSpawn(own);
            Tick();
            Assert.Empty(_ended);

            Assert.Null(Ask());
            Assert.Equal(StillPlacing, Ask());
            PlacementJob asked = ToSpawning(1);
            EndSpawn(asked);
            Assert.Equal(StillPlacing, Ask());
            Tick();
            Assert.Same(asked, Assert.Single(_ended));
            Assert.Null(Ask());
        }

        [Fact]
        public void ARequestFromWithinTheDirectorsOwnCallIsRefused()
        {
            string answer = null;
            _world.OnPlayers = () =>
            {
                _world.OnPlayers = null;
                answer = Ask();
            };
            To(60);

            Assert.Equal(StillPlacing, answer);
            Assert.Empty(D.Jobs);
        }

        [Fact]
        public void WhoCanGetNoClusterIsNeverDrawn()
        {
            Assert.Equal(Nobody, Ask());

            Put(Player(1, OnA(0), alive: false));
            Assert.Equal(Nobody, Ask());
            Put(Player(1, OnA(0), planet: 0));
            Assert.Equal(Nobody, Ask());
            Put(Player(1, OnA(0), planet: 77));
            Assert.Equal(Nobody, Ask());
            Put(Player(1, OnA(0), safe: true));
            Assert.Equal(Nobody, Ask());
            Put(Player(1, CentreA));
            Assert.Equal(Nobody, Ask());

            Assert.Empty(D.Jobs);
            Assert.Empty(D.Players);

            Put(Player(2, OnA(0)));
            Assert.Null(Ask());
            Assert.Equal(2, Assert.Single(D.Jobs).Player);
        }

        // One request each from a director of its own for 40 seeds: with three players who can
        // get one, the chance that one of them is never drawn is below one in a million.
        [Fact]
        public void EveryPlayerWhoCanGetOneIsDrawn()
        {
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(20000)));
            Put(Player(3, OnB(0), planet: 2));
            Put(Player(4, OnA(40000), safe: true));
            // Listed twice, an identity has one lot.
            _world.States.Add(Player(1, OnB(0), planet: 2));
            D.Enabled = false;

            var drawn = new HashSet<long>();
            for (int seed = 0; seed < 40; seed++)
            {
                Assert.Null(D.Request(new Random(seed), _ended.Add));
                PlacementJob job = Assert.Single(D.Jobs);
                drawn.Add(job.Player);
                Assert.Equal(job.Player == 3 ? 2 : 1, job.Planet.Id);
                job.Cancel("the test ends it");
                Tick();
                Assert.Empty(D.Jobs);
            }

            Assert.Equal(new long[] { 1, 2, 3 }, drawn.OrderBy(id => id));
        }

        [Fact]
        public void AFullAreaIsPassedOverAndSaidOnlyWhenAllAreFull()
        {
            _settings.MaxClustersPerArea = 1;
            OpenRecord(Top);
            Put(Player(1, OnA(0)));
            Assert.Equal("the area is full: 1 clusters within 15000 m are the limit. Travel on to place more", Ask());
            Put(Player(2, OnA(100)));
            Assert.Equal("the area around every player is full: 1 clusters within 15000 m are the limit. Travel on to place more", Ask());
            Assert.Empty(D.Jobs);
            Assert.Empty(D.Players);

            Put(Player(3, OnA(40000)));
            for (int seed = 0; seed < 20; seed++)
            {
                Assert.Null(D.Request(new Random(seed), _ended.Add));
                PlacementJob job = Assert.Single(D.Jobs);
                Assert.Equal(3, job.Player);
                job.Cancel("the test ends it");
                Tick();
            }
        }

        [Fact]
        public void AFailedRequestCostsThePlayerNothing()
        {
            _gameChecks.Add(new FakeCheck("never", c => "no"));
            Put(Player(1, OnA(0)));
            D.Enabled = false;
            Assert.Null(Ask());
            Rec(1).Open = true;
            string before = Kept(Rec(1));

            TickUntil(() => D.Jobs.Count == 0);

            PlacementJob job = Assert.Single(_ended);
            Assert.Equal(PlacementState.Failed, job.State);
            Assert.StartsWith("no site in 24 candidates", job.Failure);
            Assert.Equal(before, Kept(Rec(1)));
            Assert.Equal(job.Failure, Rec(1).Outcome);
            Tick();
            Assert.Single(_ended);
        }

        [Fact]
        public void SwitchingOffEndsARequestAndTellsIt()
        {
            Put(Player(1, OnA(0)));
            Assert.Null(Ask());

            D.Enabled = false;

            Assert.Empty(D.Jobs);
            Assert.Equal("the director was switched off", Assert.Single(_ended).Failure);
            Assert.Equal(0, Rec(1).RetryAt);
        }

        [Fact]
        public void AnAnswerThatThrowsIsLoggedAndTheDirectorGoesOn()
        {
            Put(Player(1, OnA(0)));
            D.Enabled = false;
            Assert.Null(D.Request(_requests, job => { throw new InvalidOperationException("the answer throws"); }));
            EndSpawn(ToSpawning(1));
            Tick();

            Assert.Empty(D.Jobs);
            Assert.True(Rec(1).FirstUsed);
            Assert.Contains(_log, line => line.StartsWith("Scrapyard: error: director: answering who asked for job 1 failed: ", StringComparison.Ordinal));
            Assert.Null(Ask());
        }

        [Fact]
        public void AfterUnloadNothingIsStartedAndNobodyIsTold()
        {
            Put(Player(1, OnA(0)));
            Assert.Null(Ask());
            PlacementJob job = ToSpawning(1);

            D.Unload();
            EndSpawn(job);
            Tick();

            Assert.Empty(_ended);
            Assert.Equal("the director is not running in this session", Ask());
            Assert.Empty(D.Jobs);
        }

        [Fact]
        public void UnloadedWhileThePlayersAreReadStartsNothing()
        {
            Put(Player(1, OnA(0)));
            _world.OnPlayers = () => D.Unload();

            Assert.Equal("the director is not running in this session", Ask());
            Assert.Empty(D.Jobs);
        }

        // It goes to the one who asked; the director is left as it was and works on.
        [Fact]
        public void WhatTheWorldThrowsLeavesTheDirectorWorking()
        {
            Put(Player(1, OnA(0)));
            D.Enabled = false;
            _world.PlayersThrow = new InvalidOperationException("the world throws");
            Assert.Throws<InvalidOperationException>(() => Ask());
            _world.PlayersThrow = null;
            _terrainA.ThrowsUnder = OnA(0);
            Assert.Throws<InvalidOperationException>(() => Ask());
            _terrainA.ThrowsUnder = null;
            Assert.Empty(D.Jobs);

            Assert.Null(Ask());
            EndSpawn(ToSpawning(1));
            Tick();
            Assert.Single(_ended);
        }

        // The way east was seen long ago; the player came back somewhere else.
        [Fact]
        public void ARequestGoesByTheWayThePlayerTravelsNowNotByAnOldOne()
        {
            D.Enabled = false;
            Put(Player(1, OnA(0)));
            Assert.Null(Ask());
            Assert.Equal(Vector3D.Zero, Rec(1).Heading);
            D.Jobs[0].Cancel("the test ends it");
            To(600);

            Put(Player(1, OnA(500)));
            Assert.Null(Ask());
            Assert.True(Rec(1).Heading.Dot(East) > 0.9);
            PlacementJob job = D.Jobs[0];
            Assert.Equal(FirstCandidate(job, OnA(500), Rec(1).Heading, CentreA, RadiusA), FirstAsked(_terrainA, () => Tick(1)));
            job.Cancel("the test ends it");
            To(600 + 7200 + 10);

            Put(Player(1, OnA(-9000)));
            Assert.Null(Ask());
            Assert.Equal(Vector3D.Zero, Rec(1).Heading);
        }
    }
}
