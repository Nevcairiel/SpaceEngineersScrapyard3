using System;
using System.Globalization;
using System.IO;
using Sandbox.ModAPI;
using VRage.Game.Components;
using VRage.Utils;

namespace Scrapyard.Tests
{
    /// <summary>
    /// Runs the in-game tests when a world with the testing mod is loaded, on the server
    /// only, and writes the result file to the mod's local storage.
    /// </summary>
    [MySessionComponentDescriptor(MyUpdateOrder.BeforeSimulation)]
    public class GameTestSession : MySessionComponentBase
    {
        public const string ResultFileName = "ScrapyardTestResults.txt";

        private GameTestRunner _runner;
        private string _runId;
        private bool _finished;

        public override void UpdateBeforeSimulation()
        {
            if (_finished)
                return;

            if (!MyAPIGateway.Session.IsServer)
            {
                _finished = true;
                return;
            }

            if (_runner == null)
            {
                _runner = new GameTestRunner(GameTestList.All());
                _runId = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                // Written before the first test runs, so a file left by an earlier run can't
                // be mistaken for this one.
                WriteReport();
            }

            int finishedBefore = _runner.Finished;
            _runner.Tick();

            // Written after every test, so a crash or hang shows how far the run got.
            if (_runner.Finished != finishedBefore)
                WriteReport();

            if (_runner.IsDone)
            {
                _finished = true;
                MyLog.Default.WriteLineAndConsole(
                    "Scrapyard tests: passed=" + _runner.Passed + " failed=" + _runner.Failed);
            }
        }

        private void WriteReport()
        {
            try
            {
                using (TextWriter writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(ResultFileName, typeof(GameTestSession)))
                    writer.Write(_runner.Report(_runId));
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole("Scrapyard tests: could not write " + ResultFileName + ": " + e);
            }
        }
    }
}
