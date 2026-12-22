using System.Collections.Generic;
using Sandbox.ModAPI;
using Scrapyard.Engine.Reports;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Commands;
using VRage.Utils;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// The session of a world whose saved cluster table was cut in the middle of a line, by
    /// <c>Run-Tests.ps1 -DamagedTable</c>: it starts with no clusters and without the director,
    /// its commands answer, the error report names the fault, and a save keeps the damaged
    /// text beside the new table. The script checks the log's lines and the saved file.
    /// </summary>
    public sealed class DamagedTableTest : IGameTest
    {
        public string Name
        {
            get { return "damaged-table"; }
        }

        public int TimeoutTicks
        {
            get { return 10; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            context.Message = Wrong();
            return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        private static string Wrong()
        {
            // As the load left it: nothing sets it before the first save.
            string damaged, unread, error;
            if (!MyAPIGateway.Utilities.GetVariable(SavedTable.Variable, out damaged) || string.IsNullOrEmpty(damaged))
                return "the world has no " + SavedTable.Variable;
            if (TableText.Read(damaged, out error) != null)
                return "the world's " + SavedTable.Variable + " can be read, so this session shows nothing";
            if (MyAPIGateway.Utilities.GetVariable(SavedTable.UnreadVariable, out unread))
                return "the world has a " + SavedTable.UnreadVariable + " before its first save";

            if (ScrapyardSession.Tracking == null || ScrapyardSession.Spawns == null || ScrapyardSession.Commands == null)
                return "the engine did not start: it has " + (ScrapyardSession.Tracking == null ? "no tracker" : ScrapyardSession.Spawns == null ? "no spawn runner" : "no commands");
            ClusterTable table = ScrapyardSession.Tracking.Table;
            if (table.Live.Count != 0 || table.Ended.Count != 0)
                return "the session has " + table.Live.Count + " live and " + table.Ended.Count + " ended clusters, expected none";
            if (ScrapyardSession.Director != null)
                return "the session has a director";

            string wrong = Answers("/sy clusters", "0 live, 0 ended") ?? Answers("/sy director", CommandServer.NoDirector) ?? Answers("/sy help", "/sy theme");
            if (wrong != null)
                return wrong;

            ScrapyardSession session;
            if (!MyAPIGateway.Session.TryGetComponentByInterfaceType(out session))
                return "the session component was not found";
            ReportResult report = session.RenderReport(new ReportRequest { Operation = ReportOperation.Errors });
            if (report.Text == null || !report.Text.Contains("Cannot read the saved cluster table"))
                return "the error report does not name the table: " + (report.Text ?? report.Error ?? "(empty)");

            if (!MyAPIGateway.Session.Save())
                return "Session.Save() returned false";
            string saved;
            if (!MyAPIGateway.Utilities.GetVariable(SavedTable.UnreadVariable, out unread) || unread != damaged)
                return "after a save " + SavedTable.UnreadVariable + (unread == null ? " is not there" : " is not the damaged text");
            if (!MyAPIGateway.Utilities.GetVariable(SavedTable.Variable, out saved))
                return "after a save the world has no " + SavedTable.Variable;
            ClusterTable again = TableText.Read(saved, out error);
            if (again == null || again.Live.Count != 0 || again.Ended.Count != 0)
                return "after a save " + SavedTable.Variable + (again == null ? " can't be read: " + error : " has clusters");
            return null;
        }

        private static string Answers(string command, string expected)
        {
            var replies = new List<string>();
            ScrapyardSession.Commands.Run(command, 0, replies.Add);
            string all = string.Join(" / ", replies);
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: damaged-table: " + command + ": " + (all.Length > 200 ? all.Substring(0, 200) + " ..." : all).Replace("\n", "\\n"));
            return all.Contains(expected) ? null : command + " answered '" + all + "', expected '" + expected + "' in it";
        }
    }
}
