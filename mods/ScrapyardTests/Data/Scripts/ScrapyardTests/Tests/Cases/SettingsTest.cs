using System;
using System.Collections.Generic;
using System.Text;
using Scrapyard.Engine.Commands;
using Scrapyard.Game.Settings;
using Sandbox.ModAPI;
using Scrapyard.Engine.Settings;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game.Tracking;
using Scrapyard.Game;

namespace Scrapyard.Tests.Cases
{
    /// <summary>Observe the session that loaded the disposable suite world, before and after restart.</summary>
    public sealed class SettingsTest : IGameTest
    {
        private readonly bool _second;

        public SettingsTest(bool second)
        {
            _second = second;
        }

        public string Name => _second ? "settings-second" : "settings-first";
        public int TimeoutTicks => 1;

        public GameTestStatus Update(GameTestContext context)
        {
            context.Message = Check();
            return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        private string Check()
        {
            ScrapyardSession session;
            if (!MyAPIGateway.Session.TryGetComponentByInterfaceType(out session) || session.Settings == null)
                return "missing session settings";
            SettingsFile file = session.Settings;
            SettingsResolution result = file.Resolution;
            if (file.Created == _second || file.Bom || result.Missing || !result.CanWrite ||
                result.Log.Messages.Count != 0 || file.Overrides != (_second ? 2 : 0))
                return "unexpected creation, BOM, diagnostics or override count";

            string pristine = SettingsTemplate.Render();
            string edited = pristine.Replace("<!-- <MinGridClearance>2000</MinGridClearance> -->", "<MinGridClearance>321</MinGridClearance>")
                .Replace("<!-- <SamplesPerTick>500</SamplesPerTick> -->", "<SamplesPerTick>497</SamplesPerTick>");
            string backup = edited.Replace("<!-- <MinPlayerDistance>2500</MinPlayerDistance> -->", "<MinPlayerDistance>2400</MinPlayerDistance>");
            if (!Stored(SettingsResolution.FileName, file, _second ? edited : pristine, false))
                return "unexpected file snapshot or stored bytes";

            foreach (Setting field in SettingsCatalogue.All)
            {
                bool supplied = _second && (field.Key == "Director.MinGridClearance" || field.Key == "Spawn.SamplesPerTick");
                if (supplied != (result.SourceOf(field) == SettingSource.WorldFile))
                    return "wrong source for " + field.Key;
            }

            var director = ScrapyardSession.Director;
            var runner = ScrapyardSession.Spawns;
            int clearance = _second ? 321 : 2000;
            if (director == null || !director.Enabled || director.Settings.MinPlayerDistance != 2500 ||
                director.Settings.MinGridClearance != clearance || session.GridClearance.MinGridClearance != clearance)
                return "unexpected director or site check settings";
            if (runner == null || runner.SamplesPerTick != (_second ? 497 : 500) || runner.BlocksPerTick != 1000)
                return "unexpected runner budgets";
            if (session.SignalsEnabled) return "signals should default to off";

            if (!_second)
            {
                var replies = new List<string>();
                Func<string, string> run = input =>
                {
                    replies.Clear();
                    ScrapyardSession.Commands.Run("/sy " + input, 0, replies.Add);
                    return replies.Count == 1 ? replies[0] : "unexpected reply count";
                };
                foreach (string change in new[] { "Signals.Enabled true", "Signals.Enabled false", "Signals.Enabled true", "reset Signals.Enabled" })
                {
                    string resultText = run("settings " + change);
                    if (!resultText.Contains("active now") || session.SignalsEnabled != change.EndsWith(" true", StringComparison.Ordinal))
                        return "signal switch " + change + " gave " + resultText;
                }
                if (!Stored(SettingsResolution.FileName, session.Settings, pristine, false))
                    return "signal reset did not restore the pristine template";
                if (!run("settings Director.Enabled false").Contains("active now") || director.Enabled ||
                    !run("settings reset Director.Enabled").Contains("active now") || !director.Enabled ||
                    !Stored(SettingsResolution.FileName, session.Settings, pristine, false))
                    return "director write/reset did not restore the director and pristine file";
                run("director off");
                if (director.Enabled || !run("settings Director.Enabled").Contains("= false (temporary, saved true from default)") ||
                    !run("settings reset Director.Enabled").Contains("already") || !director.Enabled ||
                    !Stored(SettingsResolution.FileName, session.Settings, pristine, false))
                    return "temporary switch or same-value saved reset failed";
                if (!run("debug on").Contains("active now") || !session.SettingsService.Active.Debug ||
                    !run("settings reset Logging.Debug").Contains("active now") || session.SettingsService.Active.Debug)
                    return "debug did not activate and reset immediately";
                if (!run("settings Director.MaxClustersPerArea 0").StartsWith("WARNING  ", StringComparison.Ordinal) ||
                    !run("settings reset Director.MaxClustersPerArea").Contains("saved for next world load") ||
                    !Stored(SettingsResolution.FileName, session.Settings, pristine, false))
                    return "warning or restoration after zero area limit failed";
                foreach (string edit in new[] { "Director.MinGridClearance 321", "Spawn.SamplesPerTick 497",
                    "Director.MinPlayerDistance 2400", "reset Director.MinPlayerDistance" })
                {
                    string reply = run("settings " + edit);
                    if (!reply.Contains("saved for next world load")) return edit + " gave " + reply;
                }
                if (director.Settings.MinGridClearance != 2000 || session.GridClearance.MinGridClearance != 2000
                    || runner.SamplesPerTick != 500 || director.Settings.MinPlayerDistance != 2500)
                    return "deferred change reached active services";
            }
            if (!Stored(SettingsResolution.FileName, session.Settings, edited, false) ||
                !Matches(SettingsResolution.FileName + ".bak", Encoding.UTF8.GetBytes(backup)) ||
                MyAPIGateway.Utilities.FileExistsInWorldStorage(SettingsResolution.FileName + ".pending", typeof(ScrapyardSession)))
                return "wrong main, backup or pending file";
            if (_second)
            {
                string error = CheckFixture();
                if (error != null) return error;
            }

            var table = new ClusterTable();
            var tracker = new ClusterTracker(table, id => false, memoryTicks: 1);
            try
            {
                var record = table.Open(table.TakeId(), new ClusterPlan());
                table.Placed(record.Id);
                tracker.Update();
                if (table.Ended.Count != 1) return "tracker forgot the ended cluster at the memory boundary";
                tracker.Update();
                if (table.Ended.Count != 0) return "tracker retained the ended cluster beyond the memory boundary";
            }
            finally
            {
                tracker.Unload();
            }
            return null;
        }

        private static bool Matches(string name, byte[] bytes)
        {
            using (var input = MyAPIGateway.Utilities.ReadBinaryFileInWorldStorage(name, typeof(ScrapyardSession)))
                return SettingsFile.SameBytes(bytes, input.ReadBytes(SettingsFile.MaxBytes + 1));
        }

        private static bool Stored(string name, SettingsFile file, string text, bool bom)
        {
            byte[] expected = Encoding.UTF8.GetBytes((bom ? "\ufeff" : "") + text);
            return file.Text == text && file.Bom == bom && file.Resolution.Editable &&
                file.Resolution.Log.Messages.Count == 0 && SettingsFile.SameBytes(expected, file.Bytes) && Matches(name, expected);
        }

        private static string CheckFixture()
        {
            const string name = "ScrapyardSettingsFixture.xml";
            const string original = "<ScrapyardSettings Version=\"1\">\n  <!-- Épave -->\n" +
                "  <Director><MinGridClearance>321</MinGridClearance></Director>\n" +
                "  <Spawn><SamplesPerTick>497</SamplesPerTick></Spawn>\n</ScrapyardSettings>\n";
            var log = new List<string>();
            var service = new SettingsService(GameSettingsFile.Load(log.Add, name), () => null, null);
            var file = service.File;
            if (file.Created || !Stored(name, file, original, true) || file.Overrides != 2 ||
                file.Resolution.SourceOf(SettingsCatalogue.Find("Director.MinGridClearance")) != SettingSource.WorldFile ||
                file.Resolution.SourceOf(SettingsCatalogue.Find("Spawn.SamplesPerTick")) != SettingSource.WorldFile ||
                service.Active.Director.MinGridClearance != 321 || service.Active.SamplesPerTick != 497)
                return "wrong BOM fixture or sources";
            // A second editor changes only the isolated fixture. The original must refuse stale writes.
            var stale = new SettingsService(GameSettingsFile.Load(log.Add, name), () => null, null);
            string[] edits = { "Spawn.SamplesPerTick 498", "reset Spawn.SamplesPerTick", "Spawn.SamplesPerTick 497" };
            string[] replacements = { "<SamplesPerTick>498</SamplesPerTick>", "<!-- <SamplesPerTick>500</SamplesPerTick> -->",
                "<SamplesPerTick>497</SamplesPerTick>" };
            for (int i = 0; i < edits.Length; i++)
            {
                AdminCommand command;
                string error;
                if (!AdminCommands.TryParse("/sy settings " + edits[i], out command, out error)) return error;
                var reply = service.Execute(command);
                if (i == 0)
                {
                    AdminCommand conflicting;
                    if (!AdminCommands.TryParse("/sy settings Spawn.SamplesPerTick 499", out conflicting, out error)) return error;
                    ReplySeverity severity;
                    var refusal = stale.Execute(conflicting, out severity);
                    if (severity != ReplySeverity.Error || !refusal[0].Contains("changed"))
                        return "external edit did not raise a conflict error";
                }
                string expected = original.Replace(replacements[2], replacements[i]);
                if (!Stored(name, service.File, expected, true) || log.Count != 0)
                    return "BOM edit " + edits[i] + " failed: " + reply[0];
            }
            return null;
        }
    }
}
