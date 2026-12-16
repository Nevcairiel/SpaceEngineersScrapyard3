using System;
using System.Diagnostics;
using System.Globalization;
using VRage.Utils;
using Sandbox.ModAPI;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Reports;
using Scrapyard.Game;

namespace Scrapyard.Tests.Cases
{
    // Use real session data with a private presentation sink. The dedicated host has no clipboard.
    public sealed class ReportTest : IGameTest
    {
        public string Name => "report-delivery";
        public int TimeoutTicks => 1;

        public GameTestStatus Update(GameTestContext context)
        {
            ScrapyardSession session;
            if (!MyAPIGateway.Session.TryGetComponentByInterfaceType(out session) || !session.ReportsListening)
                return Fail(context, "missing report listener");
            int denied = session.ZeroReportRefusals;
            if (!MyAPIGateway.Multiplayer.SendMessageToServer(ReportWire.Channel,
                ReportWire.Control(ReportPacket.Ready, Guid.NewGuid()), true) || session.ZeroReportRefusals != denied + 1)
                return Fail(context, "expected refusal for dedicated sender zero");
            var key = Guid.NewGuid();
            var peer = new ReportPeer(key);
            int copies = 0, notices = 0;
            string text = null, error = null;
            ReportServer server = null;
            var client = new ReportClient(data => { server.Receive(7, true, 7, data); return true; },
                () => true, line => error = line, body => { copies++; text = body; }, line => notices++);
            server = new ReportServer(id => id == 7 ? peer : null, id => id == 7, id => false, () => false,
                session.RenderReport, (id, bytes) => { if (id != 7) return false; client.Receive(bytes, true); return true; });
            client.Update(key);

            foreach (var command in new[] { "diagnostics", "diag", "content", "errors", "show theme Farm", "show slot theme Farm anchor", "settings", "settings Director" })
            {
                AdminCommand parsed;
                string problem;
                if (!AdminCommands.TryParse("/sy " + command, out parsed, out problem))
                    return Fail(context, problem);
                int before = copies;
                client.Request(parsed);
                for (int i = 0; i < 10; i++) server.Update();
                if (command == "errors" && error == "No errors or warnings." && copies == before && notices == copies)
                {
                    error = null;
                    continue;
                }
                if (error != null || copies != before + 1 || notices != copies || string.IsNullOrEmpty(text))
                    return Fail(context, command + " failed: " + error);
                if ((command == "diagnostics" || command == "diag") && (!text.Contains("Session jobs started  0") || !text.Contains("Samples charged")
                    || !text.Contains("Blocks started") || text.Contains("[path withheld]")))
                    return Fail(context, "missing session director or work budgets");
                if (command == "content" && (!text.Contains("ScrapyardExample/BasicLoot  3 rules, 5 block selectors") ||
                    !text.Contains("ScrapyardExample/SettlerStories  2 datapads") ||
                    !text.Contains("ScrapyardExample/StripLegacyHelpers  3 rules (2 remove, 1 clear)") ||
                    !text.Contains("ScrapyardExample/FarmAnchors  5 entries") ||
                    !text.Contains("ScrapyardExample/Farm  1 anchor, 4 slots") ||
                    !text.Contains("ScrapyardExampleAddOn/DumpsterLoot  1 rule, 1 block selector")))
                    return Fail(context, "wrong resolved inventory counts");
                if (command == "settings Director" && (!text.Contains("Director.Enabled") || text.Contains("Spawn.SamplesPerTick")))
                    return Fail(context, "settings filter failed");
            }
            // Simulate one maximum-size handoff on the game thread, including all 64 packets.
            var watch = Stopwatch.StartNew();
            var large = new ReportText();
            string row = new string('x', 1023);
            for (int i = 0; i < 240; i++) large.Line(row);
            var result = ReportResult.Done(large);
            server.Unload();
            server = new ReportServer(id => peer, id => true, id => false, () => false, request => result,
                (id, bytes) => { client.Receive(bytes, true); return true; });
            AdminCommand full;
            string parseError;
            if (!AdminCommands.TryParse("/sy diagnostics", out full, out parseError)) return Fail(context, parseError);
            int previous = copies;
            client.Request(full);
            for (int tick = 0; tick < 8; tick++) server.Update();
            watch.Stop();
            if (copies != previous + 1 || notices != copies || text.Length != 245760 || text != result.Text)
                return Fail(context, "maximum report did not arrive intact");
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: report-delivery: 240 KiB assembled and delivered in " +
                watch.Elapsed.TotalMilliseconds.ToString("0.00", CultureInfo.InvariantCulture) + " ms (eight updates together)");
            server.Unload();
            client.Unload();
            if (session.WorldLog.Problem != null || session.WorldLog.Bytes == 0)
                return Fail(context, "missing world log: " + session.WorldLog.Problem);
            return GameTestStatus.Passed;
        }

        private static GameTestStatus Fail(GameTestContext context, string problem)
        {
            context.Message = problem;
            return GameTestStatus.Failed;
        }
    }
}
