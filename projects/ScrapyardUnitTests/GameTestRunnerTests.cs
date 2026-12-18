using System;
using System.Collections.Generic;
using Scrapyard.Tests;
using Xunit;

namespace Scrapyard.UnitTests
{
    public class GameTestRunnerTests
    {
        /// <summary>A test that reports a scripted list of statuses, one per call.</summary>
        private class FakeTest : IGameTest
        {
            private readonly GameTestStatus[] _statuses;

            public FakeTest(string name, int timeoutTicks, params GameTestStatus[] statuses)
            {
                _name = name;
                _timeoutTicks = timeoutTicks;
                _statuses = statuses;
            }

            private readonly string _name;
            private readonly int _timeoutTicks;
            public bool NameThrows;
            public bool TimeoutThrows;

            /// <summary>How many reads of the timeout answer; the ones after them throw.</summary>
            public int TimeoutAnswers = int.MaxValue;
            public int TimeoutReads;

            public string Name
            {
                get
                {
                    if (NameThrows)
                        throw new InvalidOperationException("no name");
                    return _name;
                }
            }

            public int TimeoutTicks
            {
                get
                {
                    TimeoutReads++;
                    if (TimeoutThrows || TimeoutReads > TimeoutAnswers)
                        throw new InvalidOperationException("no timeout");
                    return _timeoutTicks;
                }
            }
            public string FailMessage;
            public Exception Throws;
            public int Calls;
            public List<int> SeenTicks = new List<int>();

            public GameTestStatus Update(GameTestContext context)
            {
                SeenTicks.Add(context.Tick);
                Calls++;
                if (Throws != null)
                    throw Throws;
                // The last status repeats, so a single Running never finishes.
                var status = _statuses[Math.Min(Calls - 1, _statuses.Length - 1)];
                if (status == GameTestStatus.Failed)
                    context.Message = FailMessage;
                return status;
            }
        }

        /// <summary>A scripted test that also counts the runner's calls to clean up.</summary>
        private sealed class AbandonableTest : FakeTest, IAbandonableGameTest
        {
            public AbandonableTest(string name, int timeoutTicks, params GameTestStatus[] statuses)
                : base(name, timeoutTicks, statuses)
            {
            }

            public Exception AbandonThrows;
            public int Abandons;
            public int CallsWhenAbandoned = -1;

            public void Abandon()
            {
                Abandons++;
                CallsWhenAbandoned = Calls;
                if (AbandonThrows != null)
                    throw AbandonThrows;
            }
        }

        /// <summary>An exception whose text cannot be read: its message throws.</summary>
        private sealed class BadTextException : Exception
        {
            public override string Message
            {
                get { throw new InvalidOperationException("no message"); }
            }
        }

        /// <summary>An exception whose message throws the exception itself again.</summary>
        private sealed class SelfThrowingTextException : Exception
        {
            public override string Message
            {
                get { throw this; }
            }
        }

        private static GameTestRunner Run(params IGameTest[] tests)
        {
            var runner = new GameTestRunner(tests);
            for (int i = 0; i < 1000 && !runner.IsDone; i++)
                runner.Tick();
            Assert.True(runner.IsDone);
            return runner;
        }

        // Ticks until the run is done and says whether anything left Tick(). What left it is
        // not handed on: an exception whose text throws would break the test's own report.
        private static bool AnythingEscaped(GameTestRunner runner)
        {
            bool escaped = false;
            for (int i = 0; i < 1000 && !runner.IsDone; i++)
            {
                try
                {
                    runner.Tick();
                }
                catch (Exception)
                {
                    escaped = true;
                }
            }

            return escaped;
        }

        [Fact]
        public void ReportBeforeTheEndHasNoDoneLine()
        {
            var runner = new GameTestRunner(new IGameTest[] { new FakeTest("a", 10, GameTestStatus.Running) });
            runner.Tick();
            Assert.Equal("RUN r1\n", runner.Report("r1"));
            Assert.False(runner.IsDone);
        }

        [Fact]
        public void PassAndFailAreReportedInOrder()
        {
            var runner = Run(
                new FakeTest("a", 10, GameTestStatus.Running, GameTestStatus.Passed),
                new FakeTest("b", 10, GameTestStatus.Failed) { FailMessage = "height 3.2, expected 1.0" });
            Assert.Equal(
                "RUN r1\nPASS a\nFAIL b: height 3.2, expected 1.0\nDONE passed=1 failed=1\n",
                runner.Report("r1"));
            Assert.Equal(1, runner.Passed);
            Assert.Equal(1, runner.Failed);
        }

        [Fact]
        public void AFinishedTestIsReportedBeforeTheRunEnds()
        {
            var runner = new GameTestRunner(new IGameTest[]
            {
                new FakeTest("a", 10, GameTestStatus.Passed),
                new FakeTest("b", 10, GameTestStatus.Running),
            });
            runner.Tick();
            runner.Tick();
            Assert.Equal("RUN r1\nPASS a\n", runner.Report("r1"));
        }

        [Fact]
        public void AThrowingTestFailsAndTheRunGoesOn()
        {
            var runner = Run(
                new FakeTest("a", 10) { Throws = new InvalidOperationException("boom") },
                new FakeTest("b", 10, GameTestStatus.Passed));
            Assert.Equal(
                "RUN r1\nFAIL a: InvalidOperationException: boom\nPASS b\nDONE passed=1 failed=1\n",
                runner.Report("r1"));
        }

        [Fact]
        public void ATestThatNeverFinishesTimesOut()
        {
            var never = new FakeTest("a", 3, GameTestStatus.Running);
            var runner = Run(never, new FakeTest("b", 10, GameTestStatus.Passed));
            Assert.Contains("FAIL a: timed out after 3 ticks\n", runner.Report("r1"));
            Assert.Contains("PASS b\n", runner.Report("r1"));
            Assert.Equal(3, never.Calls);
        }

        [Fact]
        public void ATimedOutTestIsAbandonedOnceAndStillTimesOut()
        {
            var never = new AbandonableTest("a", 3, GameTestStatus.Running);
            var next = new FakeTest("b", 10, GameTestStatus.Passed);
            var runner = Run(never, next);
            runner.Tick();
            Assert.Equal("RUN r1\nFAIL a: timed out after 3 ticks\nPASS b\nDONE passed=1 failed=1\n", runner.Report("r1"));
            Assert.Equal(1, never.Abandons);
            Assert.Equal(3, never.CallsWhenAbandoned);
            Assert.Equal(3, never.Calls);
        }

        [Fact]
        public void ATestThatEndsByItselfIsNotAbandoned()
        {
            var passed = new AbandonableTest("a", 3, GameTestStatus.Running, GameTestStatus.Running, GameTestStatus.Passed);
            var failed = new AbandonableTest("b", 3, GameTestStatus.Running, GameTestStatus.Running, GameTestStatus.Failed) { FailMessage = "no" };
            var threw = new AbandonableTest("c", 3) { Throws = new InvalidOperationException("boom") };
            var runner = Run(passed, failed, threw);
            Assert.Equal("RUN r1\nPASS a\nFAIL b: no\nFAIL c: InvalidOperationException: boom\nDONE passed=1 failed=2\n", runner.Report("r1"));
            Assert.Equal(0, passed.Abandons);
            Assert.Equal(0, failed.Abandons);
            Assert.Equal(0, threw.Abandons);
        }

        [Fact]
        public void AnAbandonThatThrowsIsToldAfterTheTimeoutAndTheRunGoesOn()
        {
            var never = new AbandonableTest("a", 3, GameTestStatus.Running) { AbandonThrows = new InvalidOperationException("still\nheld") };
            var next = new FakeTest("b", 10, GameTestStatus.Passed);
            var runner = Run(never, next);
            Assert.Equal(
                "RUN r1\nFAIL a: timed out after 3 ticks; cleaning up then threw InvalidOperationException: still held\nPASS b\nDONE passed=1 failed=1\n",
                runner.Report("r1"));
            Assert.Equal(1, never.Abandons);
            Assert.Equal(3, never.Calls);
            Assert.Equal(1, next.Calls);
        }

        [Fact]
        public void AnAbandonWhoseExceptionHasNoTextKeepsTheTimeout()
        {
            var never = new AbandonableTest("a", 3, GameTestStatus.Running) { AbandonThrows = new BadTextException() };
            var next = new FakeTest("b", 10, GameTestStatus.Passed);
            var runner = Run(never, next);
            Assert.Equal(
                "RUN r1\nFAIL a: timed out after 3 ticks; cleaning up then threw BadTextException (its text could not be read)\nPASS b\nDONE passed=1 failed=1\n",
                runner.Report("r1"));
            Assert.Equal(1, never.Abandons);
            Assert.Equal(1, next.Calls);
        }

        [Fact]
        public void AnAbandonWhoseExceptionTextThrowsItselfLeavesNothingToTick()
        {
            var never = new AbandonableTest("a", 3, GameTestStatus.Running) { AbandonThrows = new SelfThrowingTextException() };
            var next = new FakeTest("b", 10, GameTestStatus.Passed);
            var runner = new GameTestRunner(new IGameTest[] { never, next });
            Assert.False(AnythingEscaped(runner));
            Assert.Equal(
                "RUN r1\nFAIL a: timed out after 3 ticks; cleaning up then threw SelfThrowingTextException (its text could not be read)\nPASS b\nDONE passed=1 failed=1\n",
                runner.Report("r1"));
            Assert.Equal(1, never.Abandons);
        }

        [Fact]
        public void AnUpdateExceptionWithoutTextFailsTheTestAndTheRunGoesOn()
        {
            var runner = new GameTestRunner(new IGameTest[]
            {
                new FakeTest("a", 10) { Throws = new SelfThrowingTextException() },
                new FakeTest("b", 10) { Throws = new BadTextException() },
                new FakeTest("c", 10, GameTestStatus.Passed),
            });
            Assert.False(AnythingEscaped(runner));
            Assert.Equal(
                "RUN r1\nFAIL a: SelfThrowingTextException (its text could not be read)\nFAIL b: BadTextException (its text could not be read)\nPASS c\nDONE passed=1 failed=2\n",
                runner.Report("r1"));
        }

        [Fact]
        public void TheTimeoutIsReadOnceATick()
        {
            var never = new AbandonableTest("a", 1, GameTestStatus.Running) { TimeoutAnswers = 1 };
            var runner = Run(never, new FakeTest("b", 10, GameTestStatus.Passed));
            Assert.Equal("RUN r1\nFAIL a: timed out after 1 ticks\nPASS b\nDONE passed=1 failed=1\n", runner.Report("r1"));
            Assert.Equal(1, never.Abandons);
            Assert.Equal(1, never.TimeoutReads);
        }

        [Fact]
        public void ATestWithoutTheHookTimesOutAsBefore()
        {
            var never = new FakeTest("a", 3, GameTestStatus.Running);
            var runner = Run(never, new FakeTest("b", 10, GameTestStatus.Passed));
            runner.Tick();
            Assert.Equal("RUN r1\nFAIL a: timed out after 3 ticks\nPASS b\nDONE passed=1 failed=1\n", runner.Report("r1"));
            Assert.Equal(3, never.Calls);
        }

        [Fact]
        public void ATestMayFinishOnItsLastAllowedTick()
        {
            var runner = Run(new FakeTest("a", 3, GameTestStatus.Running, GameTestStatus.Running, GameTestStatus.Passed));
            Assert.Contains("PASS a\n", runner.Report("r1"));
        }

        [Fact]
        public void ContextTickStartsAtZeroForEachTest()
        {
            var a = new FakeTest("a", 10, GameTestStatus.Running, GameTestStatus.Passed);
            var b = new FakeTest("b", 10, GameTestStatus.Passed);
            Run(a, b);
            Assert.Equal(new[] { 0, 1 }, a.SeenTicks);
            Assert.Equal(new[] { 0 }, b.SeenTicks);
        }

        [Fact]
        public void OneTestIsCalledPerTick()
        {
            var a = new FakeTest("a", 10, GameTestStatus.Passed);
            var b = new FakeTest("b", 10, GameTestStatus.Passed);
            var runner = new GameTestRunner(new IGameTest[] { a, b });
            runner.Tick();
            Assert.Equal(1, a.Calls);
            Assert.Equal(0, b.Calls);
        }

        [Fact]
        public void MessagesAreKeptOnOneLine()
        {
            var runner = Run(new FakeTest("a", 10, GameTestStatus.Failed) { FailMessage = "line1\r\nline2" });
            Assert.Contains("FAIL a: line1 line2\n", runner.Report("r1"));
        }

        [Fact]
        public void AFailureWithoutAMessageSaysSo()
        {
            var runner = Run(new FakeTest("a", 10, GameTestStatus.Failed));
            Assert.Contains("FAIL a: (no message)\n", runner.Report("r1"));
        }

        [Fact]
        public void AMessageFromAnEarlierTestDoesNotLeakIntoTheNext()
        {
            var runner = Run(
                new FakeTest("a", 10, GameTestStatus.Failed) { FailMessage = "first" },
                new FakeTest("b", 10, GameTestStatus.Failed));
            Assert.Contains("FAIL b: (no message)\n", runner.Report("r1"));
        }

        [Fact]
        public void ANullEntryFailsAndTheRunGoesOn()
        {
            var runner = Run(null, new FakeTest("b", 10, GameTestStatus.Passed));
            Assert.Equal("RUN r1\nFAIL (test 1): the test list holds no test here\nPASS b\nDONE passed=1 failed=1\n", runner.Report("r1"));
        }

        [Fact]
        public void ATestWhoseNameThrowsFailsAndTheRunGoesOn()
        {
            var runner = Run(
                new FakeTest("a", 10, GameTestStatus.Passed) { NameThrows = true },
                new FakeTest("b", 10, GameTestStatus.Passed));
            Assert.Equal("RUN r1\nFAIL (test 1): InvalidOperationException: no name\nPASS b\nDONE passed=1 failed=1\n", runner.Report("r1"));
        }

        [Fact]
        public void ATestWhoseTimeoutThrowsFailsAndTheRunGoesOn()
        {
            var runner = Run(
                new FakeTest("a", 10, GameTestStatus.Running) { TimeoutThrows = true },
                new FakeTest("b", 10, GameTestStatus.Passed));
            Assert.Equal("RUN r1\nFAIL a: InvalidOperationException: no timeout\nPASS b\nDONE passed=1 failed=1\n", runner.Report("r1"));
        }

        [Fact]
        public void ANameIsKeptOnOneLine()
        {
            var runner = Run(new FakeTest("a\nb", 10, GameTestStatus.Passed));
            Assert.Contains("PASS a b\n", runner.Report("r1"));
        }

        [Fact]
        public void FinishedCountsTestsAsTheyEnd()
        {
            var runner = new GameTestRunner(new IGameTest[]
            {
                new FakeTest("a", 10, GameTestStatus.Running, GameTestStatus.Passed),
                new FakeTest("b", 10, GameTestStatus.Failed),
            });
            Assert.Equal(0, runner.Finished);
            runner.Tick();
            Assert.Equal(0, runner.Finished);
            runner.Tick();
            Assert.Equal(1, runner.Finished);
            runner.Tick();
            Assert.Equal(2, runner.Finished);
        }

        [Fact]
        public void AnEmptyListIsDoneAtOnce()
        {
            var runner = new GameTestRunner(new IGameTest[0]);
            Assert.True(runner.IsDone);
            Assert.Equal("RUN r1\nDONE passed=0 failed=0\n", runner.Report("r1"));
        }

        [Fact]
        public void ARunThatIsNotTheLastEndsWithNext()
        {
            var runner = new GameTestRunner(new IGameTest[]
            {
                new FakeTest("a", 10, GameTestStatus.Passed),
                new FakeTest("b", 10, GameTestStatus.Failed) { FailMessage = "no" },
                new FakeTest("c", 10, GameTestStatus.Passed),
            }, null, false);
            for (int i = 0; i < 3; i++)
                runner.Tick();
            Assert.True(runner.IsDone);
            Assert.Equal("RUN r1\nPASS a\nFAIL b: no\nPASS c\nNEXT passed=2 failed=1\n", runner.Report("r1"));
        }

        [Fact]
        public void ARunThatIsNotTheLastHasNoLastLineWhileItRuns()
        {
            var runner = new GameTestRunner(new IGameTest[]
            {
                new FakeTest("a", 10, GameTestStatus.Passed),
                new FakeTest("b", 10, GameTestStatus.Passed),
            }, null, false);
            runner.Tick();
            Assert.Equal("RUN r1\nPASS a\n", runner.Report("r1"));
        }

        [Fact]
        public void OnlyResultLinesAreTakenFromWhatIsGivenAsEarlier()
        {
            var runner = new GameTestRunner(new IGameTest[0], "RUN r1\nPASS a\n\nNEXT passed=9 failed=9\nDONE passed=9 failed=9\n", true);
            Assert.Equal("RUN r2\nPASS a\nDONE passed=1 failed=0\n", runner.Report("r2"));
        }

        [Fact]
        public void EarlierLinesComeFirstAndAreCounted()
        {
            var runner = new GameTestRunner(new IGameTest[] { new FakeTest("c", 10, GameTestStatus.Passed) }, "PASS a\nFAIL b: no\n", true);
            Assert.Equal("RUN r2\nPASS a\nFAIL b: no\n", runner.Report("r2"));
            runner.Tick();
            Assert.Equal("RUN r2\nPASS a\nFAIL b: no\nPASS c\nDONE passed=2 failed=1\n", runner.Report("r2"));
            Assert.Equal(1, runner.Passed);
            Assert.Equal(0, runner.Failed);
        }

        [Fact]
        public void AnEmptyLastRunWithEarlierLinesIsDoneAtOnce()
        {
            var runner = new GameTestRunner(new IGameTest[0], "PASS a\n", true);
            Assert.Equal("RUN r2\nPASS a\nDONE passed=1 failed=0\n", runner.Report("r2"));
        }

        [Fact]
        public void EarlierLinesAreTakenFromAWholeReport()
        {
            // What a first session left in the result file.
            string earlier = GameTestRunner.Earlier("RUN r1\r\nPASS a\nFAIL b: no\nNEXT passed=1 failed=1\n");
            Assert.Equal("PASS a\nFAIL b: no\n", earlier);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("RUN r1\nPASS a\n")]
        [InlineData("RUN r1\nPASS a\nDONE passed=1 failed=0\n")]
        [InlineData("NEXT passed=1 failed=0\nPASS a\n")]
        public void AReportThatDoesNotEndWithNextIsNoFirstSession(string report)
        {
            Assert.Null(GameTestRunner.Earlier(report));
        }

        [Fact]
        public void TickAfterTheEndDoesNothing()
        {
            var a = new FakeTest("a", 10, GameTestStatus.Passed);
            var runner = Run(a);
            runner.Tick();
            Assert.Equal(1, a.Calls);
            Assert.Equal("RUN r1\nPASS a\nDONE passed=1 failed=0\n", runner.Report("r1"));
        }
    }
}
