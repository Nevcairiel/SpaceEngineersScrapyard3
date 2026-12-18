using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Directing;
using Scrapyard.UnitTests.Planning;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public partial class DirectorTests
    {
        // --- what throws ----------------------------------------------------------------------

        [Fact]
        public void AWorldWhosePlayersThrowsEvaluatesNoOneInThatRunAfterTheJobsWereLookedAt()
        {
            Put(Player(1, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(1);
            To(119);
            EndSpawn(job);

            Put(Player(2, OnA(30000)));
            _world.PlayersThrow = new InvalidOperationException("the world throws");
            Tick();

            Assert.Empty(D.Jobs);
            PlayerTravel record = Rec(1);
            Assert.False(HasJob(record.Id));
            Assert.True(record.FirstUsed);
            Assert.False(record.Open);
            Assert.Equal(OnA(0), record.Point);
            Assert.Null(Rec(2));
            Assert.Equal(1, Errors());
            Assert.Contains(_log, line => line.StartsWith("Scrapyard: error: director: ", StringComparison.Ordinal) && line.Contains("the world throws"));

            _world.PlayersThrow = null;
            To(180);
            Assert.NotNull(Rec(2));
            Assert.Equal(1, Errors());
        }

        [Fact]
        public void APlayerWhoCannotBeFoundAtTheLandingHasTheAttemptConsumedAndTheJobTakenOut()
        {
            // About what follows a landing, not the cooldown it begins.
            _settings.SpawnCooldownTicks = 0;
            _settings.SpawnChancePerTrigger = 1;
            Put(Player(1, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(1);
            EndSpawn(job);

            // Asked only by the landing: no run comes in this tick.
            Assert.NotEqual(0, (_table.Now + 1) % 60);
            _world.PlayersThrow = new InvalidOperationException("the world throws at the landing");
            Tick();

            // The attempt is consumed all the same, at the place kept for the job.
            Assert.Empty(D.Jobs);
            PlayerTravel record = Rec(1);
            Assert.False(HasJob(record.Id));
            Assert.True(record.FirstUsed);
            Assert.False(record.Open);
            Assert.Equal(OnA(0), record.Point);
            Assert.Equal(0, record.RetryAt);
            Assert.Equal(1, Errors());
            Assert.Single(_log, line => line.StartsWith("Scrapyard: error: director: finding player 1 for the landing of job 1 failed: ", StringComparison.Ordinal)
                && line.Contains("the world throws at the landing"));

            _world.PlayersThrow = null;
            Put(Player(1, OnA(6500)));
            To(960);
            Assert.Equal(1, D.Jobs.Single().Player);
            Assert.Equal(1, Errors());
        }

        [Fact]
        public void TwoThingsThatThrowInOneUpdateGiveOneErrorLine()
        {
            _world.PlanetThrows = new InvalidOperationException("the planet throws");
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(30000)));

            To(60);
            Assert.Equal(960, Rec(1).EvaluateAt);
            Assert.Equal(960, Rec(2).EvaluateAt);
            Assert.Equal(1, Errors());
            Assert.Contains(_log, line => line.StartsWith("Scrapyard: error: director: ", StringComparison.Ordinal) && line.Contains("the planet throws"));

            // The same kind again within the minute (ErrorRepeatTicks, 3600 ticks): held back.
            To(960);
            Assert.Equal(1, Errors());
            Assert.Empty(D.Jobs);

            // The line a minute on counts player 2's at 60, which the cap dropped, and the
            // three pairs held back at 960, 1860 and 2760.
            To(3660);
            Assert.Equal(2, Errors());
            Assert.StartsWith("Scrapyard: error: director: evaluating player 1 failed (7 more of this kind held back since its last line): ", _log.Last());
        }

        [Fact]
        public void AfterUnloadALateCallbackAnUpdateAndSwitchingOffChangeNothing()
        {
            _settings.MaxSpawnsInFlight = 2;
            Put(Player(1, OnA(0)));
            To(60);
            PlacementJob spawning = ToSpawning(1);
            Put(Player(2, OnA(-30000)));
            To(120);
            PlacementJob waiting = JobOf(2);
            Assert.NotNull(waiting);
            int lines = _log.Count;

            string records = RecordsText();
            D.Unload();

            Assert.Empty(D.Jobs);
            Assert.False(HasJob(1));
            Assert.False(HasJob(2));
            Assert.Equal(lines, _log.Count);

            EndSpawn(spawning);
            Assert.Equal(PlacementState.Running, spawning.State);
            Assert.True(spawning.Spawning);

            Put(Player(3, OnA(30000)));
            for (int i = 0; i < 200; i++)
                Assert.Equal(0, Tick());
            Assert.Null(Rec(3));
            Assert.Equal(0, waiting.Candidates);

            D.Enabled = false;
            Assert.True(D.Enabled);
            Assert.Equal(PlacementState.Running, waiting.State);
            Assert.False(Rec(1).FirstUsed);
            Assert.True(Rec(1).Open);
            Assert.Equal(lines, _log.Count);
            Assert.Equal(records, RecordsText());
        }

        [Fact]
        public void AJobThatThrowsFailsWithTheRetryDelayAndOneErrorLineAndTheOtherJobAndTheRunGoOn()
        {
            // Every candidate within a metre of the ground under its player, and no player
            // refuses one. The game's check throws at player 1's plan, after its site was
            // reserved; player 2's candidates all overlap that site. The jobs get no budget until
            // the update of the next run, in which player 3 is due.
            _settings.MaxSpawnsInFlight = 2;
            _settings.MinPlayerDistance = -1e9;
            _settings.MinSpawnDistance = -1e6;
            _settings.MaxSpawnDistance = 1;
            _gameChecks.Add(new FakeCheck("grids", c =>
            {
                if (c.Player == 1 && c.Plan != null)
                    throw new InvalidOperationException("the check throws");
                return null;
            }));
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(0)));
            To(60);
            PlacementJob first = JobOf(1), second = JobOf(2);
            To(119, 0);
            Put(Player(3, OnA(-30000)));
            Assert.Null(first.Theme);
            Assert.Null(second.Theme);

            Tick();

            Assert.Equal(120, _table.Now);
            Assert.Equal(PlacementState.Failed, first.State);
            Assert.Equal("failed unexpectedly: InvalidOperationException: the check throws", first.Failure);
            Assert.DoesNotContain(first, D.Jobs);
            PlayerTravel record = Rec(1);
            Assert.Equal(120 + 3600, record.RetryAt);
            Assert.Equal(first.Failure, record.Outcome);
            Assert.True(record.Open);
            Assert.False(record.FirstUsed);
            Assert.False(record.HasPoint);
            Assert.Equal(OnA(0), record.From);
            Assert.Single(_log, line => line.StartsWith("Scrapyard: error: director: job 1 for player 1 failed unexpectedly: ", StringComparison.Ordinal)
                && line.Contains("the check throws"));
            Assert.Equal(1, Errors());

            // The other job went on in the same update, on a site the failed one had reserved.
            Assert.True(second.Spawning);

            // And the run of that update evaluated player 3.
            Assert.Equal(120 + 900, Rec(3).EvaluateAt);
            Assert.NotNull(JobOf(3));
        }

        // --- error lines held back by kind ----------------------------------------------------

        /// <summary>Ticks to the tick given, setting before each tick what throws in it.</summary>
        private void ToThrowing(long now, Action<long> before)
        {
            while (_table.Now < now)
            {
                before(_table.Now + 1);
                Tick();
            }
        }

        private int Lines(string start)
        {
            return _log.Count(line => line.StartsWith("Scrapyard: error: director: " + start, StringComparison.Ordinal));
        }

        [Fact]
        public void AWorldThatThrowsInEveryRunWritesALineAMinute()
        {
            _world.PlayersThrow = new InvalidOperationException("the world throws");

            To(10000);

            Assert.Equal(3, Errors());
            Assert.StartsWith("Scrapyard: error: director: reading the players failed: ", _log[0]);
            Assert.StartsWith("Scrapyard: error: director: reading the players failed (59 more of this kind held back since its last line): ", _log[1]);
            Assert.StartsWith("Scrapyard: error: director: reading the players failed (59 more of this kind held back since its last line): ", _log[2]);
        }

        [Fact]
        public void TwoPlayersWhoseEvaluationsThrowInEveryRunWriteALineAMinute()
        {
            _settings.EvaluationIntervalTicks = 60;
            _world.PlanetThrows = new InvalidOperationException("the planet throws");
            Put(Player(1, OnA(0)));
            Put(Player(2, OnA(30000)));

            To(10000);

            Assert.Equal(3, Errors());
            Assert.Equal(3, Lines("evaluating player "));
        }

        [Fact]
        public void TwoKindsInAlternateRunsAreEachWrittenOnceAMinute()
        {
            _settings.EvaluationIntervalTicks = 60;
            Put(Player(1, OnA(0)));
            var players = new InvalidOperationException("the world throws");
            var planet = new InvalidOperationException("the planet throws");

            ToThrowing(10000, now =>
            {
                bool odd = now / 60 % 2 == 1;
                _world.PlayersThrow = odd ? players : null;
                _world.PlanetThrows = odd ? null : planet;
            });

            Assert.Equal(3, Lines("reading the players failed"));
            Assert.Equal(3, Lines("evaluating player 1 failed"));
            Assert.Equal(6, Errors());
        }

        [Fact]
        public void TheHeldBackCountOfAKindIsItsOwn()
        {
            _settings.EvaluationIntervalTicks = 60;
            Put(Player(1, OnA(0)));
            var players = new InvalidOperationException("the world throws");
            var planet = new InvalidOperationException("the planet throws");

            // The players at 60, the planet from 120 to 240, the players from 300 to 3660,
            // the planet again at 3720.
            ToThrowing(3720, now =>
            {
                bool planetThrows = now > 60 && now <= 240 || now > 3660;
                _world.PlayersThrow = planetThrows ? null : players;
                _world.PlanetThrows = planetThrows ? planet : null;
            });

            Assert.Equal(new[]
            {
                "reading the players failed: ",
                "evaluating player 1 failed: ",
                "reading the players failed (56 more of this kind held back since its last line): ",
                "evaluating player 1 failed (2 more of this kind held back since its last line): ",
            }, _log.Select(line => line.Substring("Scrapyard: error: director: ".Length, line.IndexOf(": System.", StringComparison.Ordinal) + 2 - "Scrapyard: error: director: ".Length)));
        }

        [Fact]
        public void TheSameErrorIsWrittenAgainAMinuteAfterItsLastLine()
        {
            _world.PlayersThrow = new InvalidOperationException("the world throws");
            To(60);
            Assert.Equal(1, Errors());

            _world.PlayersThrow = null;
            To(3599);
            _world.PlayersThrow = new InvalidOperationException("the world throws");
            Tick();
            Assert.Equal(1, Errors());

            To(3660);
            Assert.Equal(2, Errors());
            Assert.StartsWith("Scrapyard: error: director: reading the players failed (1 more of this kind held back since its last line): ", _log.Last());
        }

        [Fact]
        public void AnOutermostCallAfterAnUpdateWritesItsOwnErrorLine()
        {
            TwoHuts();
            Put(Player(1, OnA(0)));
            To(60);
            PlacementJob job = ToSpawning(1);

            // An update whose run writes a line.
            To((_table.Now / 60 + 1) * 60 - 1);
            _world.PlayersThrow = new InvalidOperationException("the world throws");
            Tick();
            Assert.Equal(1, Errors());

            // A call of its own, with an error of another kind.
            AnchorIn(job);
            D.Enabled = false;

            Assert.Equal(2, Errors());
        }

        // --- a log that is missing or throws ------------------------------------------------------

        /// <summary>
        /// A minute (3600 ticks) of ordinary work with a director made once with the log given: player 1
        /// walks across planet A and gets clusters, player 2's jobs on planet B fail; a planet
        /// throws at 960, the players at 1860 and at the tick after each spawn's callback.
        /// Returns the records, the jobs and the themes, as text.
        /// </summary>
        private static string AMinute(string logKind, bool noGameChecks, List<string> lines)
        {
            var t = new DirectorTests();
            t._logKind = logKind;
            t._noGameChecks = noGameChecks;
            t._camp.Conditions = PlanContent.Only("EarthLike");
            t._b.Info = PlanContent.Moon;
            t._settings.MaxSpawnsInFlight = 2;
            t._settings.SpawnChancePerTrigger = 0.5;
            t.Put(Player(1, OnA(0)));
            t.Put(Player(2, OnB(0), planet: 2));

            bool called = false;
            for (int i = 1; i <= 3600; i++)
            {
                t._world.PlanetThrows = i == 960 ? new InvalidOperationException("the planet throws") : null;
                t._world.PlayersThrow = i == 1860 || called ? new InvalidOperationException("the world throws") : null;
                t.Put(Player(1, OnA(7 * i)));
                t.Tick();

                called = false;
                PlacementJob job = t.JobOf(1);
                if (job != null && job.Spawning && job.State == PlacementState.Running)
                {
                    t.EndSpawn(job);
                    called = true;
                }
            }

            lines.AddRange(t._log);
            var text = new System.Text.StringBuilder();
            foreach (PlayerTravel r in t.D.Players)
            {
                text.Append(r.Id).Append(' ').Append(r.HasPoint).Append(' ').Append(r.Point).Append(' ').Append(r.Planet).Append(' ').Append(r.FirstUsed)
                    .Append(' ').Append(r.Open).Append(' ').Append(r.EvaluateAt).Append(' ').Append(r.RetryAt).Append(' ')
                    .Append(r.Heading).Append(' ').Append(r.Outcome).Append('\n');
            }
            foreach (PlacementJob job in t.D.Jobs)
                text.Append("job ").Append(job.Id).Append(' ').Append(job.Player).Append('\n');
            foreach (KeyValuePair<string, ThemeCount> theme in t.D.Themes)
                text.Append(theme.Key).Append(' ').Append(theme.Value.Attempts).Append(' ').Append(theme.Value.Spawned).Append('\n');
            return text.ToString();
        }

        [Fact]
        public void AMinuteWithALogThatIsMissingOrThrowsKeepsTheSameRecords()
        {
            var lines = new List<string>();
            string working = AMinute("working", false, lines);

            // It was a minute with spawns, failures and every error the collaborators can provoke.
            Assert.Contains(lines, line => line.Contains(": spawned as cluster "));
            Assert.Contains(lines, line => line.Contains(": failed: no theme"));
            foreach (string what in new[]
            {
                "evaluating player ",
                "reading the players failed",
                "finding player 1 for the landing of job ",
            })
                Assert.Contains(lines, line => line.StartsWith("Scrapyard: error: director: " + what, StringComparison.Ordinal));

            Assert.Equal(working, AMinute("none", false, new List<string>()));
            Assert.Equal(working, AMinute("throwing", false, new List<string>()));
            Assert.Equal(working, AMinute("working", true, new List<string>()));
        }

        // --- the debug trace ---------------------------------------------------------------------

        // The session gives the director Logging.Debug; the field is the core's own.
        private void Trace(bool on)
        {
            typeof(Director).GetField("TraceEnabled", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(D, (Func<bool>)(() => on));
        }

        [Fact]
        public void WithTheTraceOnTheThemesCountsAreWrittenAtTheLandingAndWhenTheJobIsTakenOut()
        {
            Trace(true);
            Put(Player(1, OnA(0)));
            PlacementJob job = ToSpawning(1);
            int lines = _log.Count;

            EndSpawn(job);
            Tick();

            Assert.Null(JobOf(1));
            Assert.Equal(new[]
            {
                "Scrapyard: director: job 1 for player 1: spawned as cluster " + job.Job.Cluster,
                "Scrapyard: director: T/Camp session anchors 1, completed attempts 0",
                "Scrapyard: director: T/Camp session anchors 1, completed attempts 1",
            }, _log.Skip(lines));
        }

        [Fact]
        public void WithTheTraceOffADirectorWritesNeitherItsJobsLinesNorTheThemesCounts()
        {
            // One job fails, as the theme's faction does not exist; the next one spawns.
            Trace(false);
            _camp.Owner = "GONE";
            Put(Player(1, OnA(0)));
            TickUntil(() => Rec(1) != null && Rec(1).Outcome != null);
            _camp.Owner = "SPRT";
            Rec(1).RetryAt = _table.Now;
            PlacementJob job = ToSpawning(1);
            EndSpawn(job);
            Tick();

            Assert.Equal(1, D.Themes[Camp].Spawned);
            Assert.Equal(2, D.Themes[Camp].Attempts);
            Assert.Empty(_log);
        }
    }
}
