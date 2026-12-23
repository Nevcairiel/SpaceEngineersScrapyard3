using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Sandbox.ModAPI;
using Scrapyard.Tests.Content;
using VRage.Game.Components;
using VRage.Utils;

namespace Scrapyard.Tests
{
    /// <summary>
    /// Runs the in-game tests when a world with the testing mod is loaded, on the server
    /// only, and writes the result file to the mod's local storage.
    /// <para>
    /// Which of the run's two sessions this is, the result file says: one that a first
    /// session finished ends with a NEXT line. <c>Run-Tests.ps1</c> deletes the file before
    /// a run, so a first session finds none. For the session on a damaged table the script
    /// writes a file of its own, and so does <c>Check-Content.ps1</c>, which has a content
    /// mod checked in place of the tests.
    /// </para>
    /// </summary>
    [MySessionComponentDescriptor(MyUpdateOrder.BeforeSimulation)]
    public class GameTestSession : MySessionComponentBase
    {
        public const string ResultFileName = "ScrapyardTestResults.txt";

        // Written by Run-Tests.ps1 before a session that is neither the first nor the second.
        private const string DamagedFileName = "ScrapyardTestDamaged.txt";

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
                _runner = CreateRunner();
                _runId = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                // Written before the first test runs, so a file left by an earlier run can't
                // be mistaken for this one.
                WriteReport();
            }

            int finishedBefore = _runner.Finished;
            _runner.Tick();

            // Written after every test, so a crash or hang shows how far the run got.
            if (_runner.Finished != finishedBefore)
            {
                if (_runner.IsDone)
                {
                    Scrapyard.Game.ScrapyardSession session;
                    if (MyAPIGateway.Session.TryGetComponentByInterfaceType(out session)) session.WorldLog?.Flush();
                    var director = Scrapyard.Game.ScrapyardSession.Director;
                    MyLog.Default.WriteLineAndConsole("Scrapyard tests: session jobs started=" +
                        (director == null ? "missing" : director.JobsStarted.ToString(CultureInfo.InvariantCulture)));
                }
                WriteReport();
            }

            if (_runner.IsDone)
            {
                _finished = true;
                MyLog.Default.WriteLineAndConsole(
                    "Scrapyard tests: passed=" + _runner.Passed + " failed=" + _runner.Failed);
            }
        }

        private static GameTestRunner CreateRunner()
        {
            if (MyAPIGateway.Utilities.FileExistsInLocalStorage(ContentRequest.FileName, typeof(GameTestSession)))
                return new GameTestRunner(ContentCases());

            if (MyAPIGateway.Utilities.FileExistsInLocalStorage(DamagedFileName, typeof(GameTestSession)))
                return new GameTestRunner(GameTestList.Damaged());

            string earlier = GameTestRunner.Earlier(ReadReport());
            if (earlier != null)
                return new GameTestRunner(GameTestList.Second(), earlier, true);
            return new GameTestRunner(GameTestList.First(), null, GameTestList.Second().Count == 0);
        }

        // A request that can't be read gives a case that fails.
        private static IList<IGameTest> ContentCases()
        {
            try
            {
                using (TextReader reader = MyAPIGateway.Utilities.ReadFileInLocalStorage(ContentRequest.FileName, typeof(GameTestSession)))
                    return GameTestList.Content(ContentRequest.Parse(reader.ReadToEnd()));
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole("Scrapyard tests: could not read " + ContentRequest.FileName + ": " + e);
                return new IGameTest[] { new ContentRequestUnread(e.Message) };
            }
        }

        // The report an earlier session left; null when there is none or it can't be read.
        private static string ReadReport()
        {
            try
            {
                if (!MyAPIGateway.Utilities.FileExistsInLocalStorage(ResultFileName, typeof(GameTestSession)))
                    return null;
                using (TextReader reader = MyAPIGateway.Utilities.ReadFileInLocalStorage(ResultFileName, typeof(GameTestSession)))
                    return reader.ReadToEnd();
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole("Scrapyard tests: could not read " + ResultFileName + ": " + e);
                return null;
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
