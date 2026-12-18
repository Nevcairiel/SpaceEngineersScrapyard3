using System;
using System.Collections.Generic;
using System.Text;

namespace Scrapyard.Tests
{
    /// <summary>
    /// Runs a list of in-game tests, one at a time and one call per tick, and builds the text
    /// of the result file. It makes no game calls itself, so it is unit-tested outside the game.
    /// <para>
    /// A run can go over two sessions of the server, with the world saved in the first and
    /// loaded in the second. The first session's report ends with a NEXT line in place of
    /// DONE; the second is given the first's result lines and reports both.
    /// </para>
    /// </summary>
    public sealed class GameTestRunner
    {
        private readonly IList<IGameTest> _tests;
        private readonly List<string> _resultLines = new List<string>();
        private readonly List<string> _earlierLines = new List<string>();
        private readonly int _earlierPassed;
        private readonly int _earlierFailed;
        private readonly bool _last;
        private int _current;
        private GameTestContext _context = new GameTestContext();

        public GameTestRunner(IList<IGameTest> tests)
            : this(tests, null, true)
        {
        }

        /// <param name="earlier">
        /// The result lines of the session before this one, as <see cref="Earlier"/> gives
        /// them; null when there was none.
        /// </param>
        /// <param name="last">False when another session follows this one.</param>
        public GameTestRunner(IList<IGameTest> tests, string earlier, bool last)
        {
            _tests = tests;
            _last = last;
            if (earlier == null)
                return;

            foreach (string line in earlier.Split('\n'))
            {
                if (line.StartsWith("PASS ", StringComparison.Ordinal))
                    _earlierPassed++;
                else if (line.StartsWith("FAIL ", StringComparison.Ordinal))
                    _earlierFailed++;
                else
                    continue;
                _earlierLines.Add(line);
            }
        }

        /// <summary>
        /// The result lines of a report that a session left for the next one: its PASS and
        /// FAIL lines. Null when the report does not end with a NEXT line, which is the case
        /// for no report, one of a finished run and one of a session that did not get through.
        /// </summary>
        public static string Earlier(string report)
        {
            if (string.IsNullOrEmpty(report))
                return null;

            string[] lines = report.Replace("\r", "").Split('\n');
            int end = lines.Length - 1;
            while (end >= 0 && lines[end].Length == 0)
                end--;
            if (end < 0 || !lines[end].StartsWith("NEXT ", StringComparison.Ordinal))
                return null;

            var text = new StringBuilder();
            for (int i = 0; i < end; i++)
            {
                if (lines[i].StartsWith("PASS ", StringComparison.Ordinal) || lines[i].StartsWith("FAIL ", StringComparison.Ordinal))
                    text.Append(lines[i]).Append('\n');
            }
            return text.ToString();
        }

        public bool IsDone
        {
            get { return _current >= _tests.Count; }
        }

        /// <summary>How many tests of this session have passed.</summary>
        public int Passed { get; private set; }

        /// <summary>How many tests of this session have failed.</summary>
        public int Failed { get; private set; }

        /// <summary>How many tests have passed or failed so far.</summary>
        public int Finished
        {
            get { return Passed + Failed; }
        }

        /// <summary>Calls the current test once. Does nothing when all tests have finished.</summary>
        public void Tick()
        {
            if (IsDone)
                return;

            // Nothing a test does may throw out of here: this runs in the game's update loop,
            // and the same test would throw again on every tick.
            IGameTest test = _tests[_current];
            string name = "(test " + (_current + 1) + ")";
            GameTestStatus status;
            if (test == null)
            {
                status = GameTestStatus.Failed;
                _context.Message = "the test list holds no test here";
            }
            else
            {
                try
                {
                    string ownName = test.Name;
                    if (!string.IsNullOrEmpty(ownName))
                        name = OneLine(ownName);

                    status = test.Update(_context);
                    _context.Tick++;
                    if (status == GameTestStatus.Running)
                    {
                        // Read once: the comparison and the message use the same answer.
                        int timeoutTicks = test.TimeoutTicks;
                        if (_context.Tick >= timeoutTicks)
                        {
                            status = GameTestStatus.Failed;
                            _context.Message = "timed out after " + timeoutTicks + " ticks" + Abandon(test);
                        }
                    }
                }
                catch (Exception e)
                {
                    status = GameTestStatus.Failed;
                    _context.Message = Described(e);
                }
            }

            if (status == GameTestStatus.Running)
                return;

            if (status == GameTestStatus.Passed)
            {
                Passed++;
                _resultLines.Add("PASS " + name);
            }
            else
            {
                Failed++;
                _resultLines.Add("FAIL " + name + ": " + OneLine(_context.Message));
            }

            _current++;
            _context = new GameTestContext();
        }

        /// <summary>
        /// The text of the result file as it stands. The last line is there only when every
        /// test has finished, so a reader can tell a complete session from one still going:
        /// DONE with the counts of the whole run, or NEXT with this session's counts when
        /// another session follows.
        /// </summary>
        public string Report(string runId)
        {
            var text = new StringBuilder();
            text.Append("RUN ").Append(runId).Append('\n');
            foreach (string line in _earlierLines)
                text.Append(line).Append('\n');
            foreach (string line in _resultLines)
                text.Append(line).Append('\n');
            if (IsDone && _last)
                text.Append("DONE passed=").Append(_earlierPassed + Passed).Append(" failed=").Append(_earlierFailed + Failed).Append('\n');
            else if (IsDone)
                text.Append("NEXT passed=").Append(Passed).Append(" failed=").Append(Failed).Append('\n');
            return text.ToString();
        }

        // A test failed for its timeout is not called again, so this is its one chance to
        // clean up. The timeout stays the reason it failed; a clean-up that throws is told
        // after it. Returns what to add to the message: nothing, or what the clean-up threw.
        private static string Abandon(IGameTest test)
        {
            var abandonable = test as IAbandonableGameTest;
            if (abandonable == null)
                return "";

            try
            {
                abandonable.Abandon();
                return "";
            }
            catch (Exception e)
            {
                return "; cleaning up then threw " + Described(e);
            }
        }

        // An exception a test threw, as its type and message. Never throws: a message that
        // cannot be read leaves the type alone, as the core words it.
        private static string Described(Exception e)
        {
            try
            {
                return e.GetType().Name + ": " + e.Message;
            }
            catch (Exception)
            {
                return e.GetType().Name + " (its text could not be read)";
            }
        }

        // The file has one line per test, so a name or message never spans lines.
        private static string OneLine(string message)
        {
            if (string.IsNullOrEmpty(message))
                return "(no message)";
            return message.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
        }
    }
}
