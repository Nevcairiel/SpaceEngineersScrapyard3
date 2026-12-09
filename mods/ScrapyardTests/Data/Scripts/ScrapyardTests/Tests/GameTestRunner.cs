using System;
using System.Collections.Generic;
using System.Text;

namespace Scrapyard.Tests
{
    /// <summary>
    /// Runs a list of in-game tests, one at a time and one call per tick, and builds the text
    /// of the result file. It makes no game calls itself, so it is unit-tested outside the game.
    /// </summary>
    public sealed class GameTestRunner
    {
        private readonly IList<IGameTest> _tests;
        private readonly List<string> _resultLines = new List<string>();
        private int _current;
        private GameTestContext _context = new GameTestContext();

        public GameTestRunner(IList<IGameTest> tests)
        {
            _tests = tests;
        }

        public bool IsDone
        {
            get { return _current >= _tests.Count; }
        }

        public int Passed { get; private set; }

        public int Failed { get; private set; }

        /// <summary>Calls the current test once. Does nothing when all tests have finished.</summary>
        public void Tick()
        {
            if (IsDone)
                return;

            IGameTest test = _tests[_current];
            GameTestStatus status;
            try
            {
                status = test.Update(_context);
            }
            catch (Exception e)
            {
                status = GameTestStatus.Failed;
                _context.Message = e.GetType().Name + ": " + e.Message;
            }

            _context.Tick++;
            if (status == GameTestStatus.Running && _context.Tick >= test.TimeoutTicks)
            {
                status = GameTestStatus.Failed;
                _context.Message = "timed out after " + test.TimeoutTicks + " ticks";
            }

            if (status == GameTestStatus.Running)
                return;

            if (status == GameTestStatus.Passed)
            {
                Passed++;
                _resultLines.Add("PASS " + test.Name);
            }
            else
            {
                Failed++;
                _resultLines.Add("FAIL " + test.Name + ": " + OneLine(_context.Message));
            }

            _current++;
            _context = new GameTestContext();
        }

        /// <summary>
        /// The text of the result file as it stands. The DONE line is there only when every
        /// test has finished, so a reader can tell a complete run from one still going.
        /// </summary>
        public string Report(string runId)
        {
            var text = new StringBuilder();
            text.Append("RUN ").Append(runId).Append('\n');
            foreach (string line in _resultLines)
                text.Append(line).Append('\n');
            if (IsDone)
                text.Append("DONE passed=").Append(Passed).Append(" failed=").Append(Failed).Append('\n');
            return text.ToString();
        }

        // The file has one line per test, so a message never spans lines.
        private static string OneLine(string message)
        {
            if (string.IsNullOrEmpty(message))
                return "(no message)";
            return message.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
        }
    }
}
