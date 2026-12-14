using System.Text;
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
            if (file.Created == _second || file.Bom != _second || result.Missing || !result.CanWrite ||
                result.Log.Messages.Count != 0 || file.Overrides != (_second ? 2 : 0))
                return "unexpected creation, BOM, diagnostics or override count";

            string text = _second
                ? "<ScrapyardSettings Version=\"1\">\n  <!-- Épave -->\n" +
                    "  <Director><MinGridClearance>321</MinGridClearance></Director>\n" +
                    "  <Spawn><SamplesPerTick>497</SamplesPerTick></Spawn>\n</ScrapyardSettings>\n"
                : SettingsTemplate.Render();
            byte[] expected = Encoding.UTF8.GetBytes((_second ? "\ufeff" : "") + text);
            if (file.Text != text || !SettingsFile.SameBytes(expected, file.Bytes))
                return "unexpected file snapshot";
            using (var input = MyAPIGateway.Utilities.ReadBinaryFileInWorldStorage(SettingsResolution.FileName, typeof(ScrapyardSession)))
                if (!SettingsFile.SameBytes(expected, input.ReadBytes(SettingsFile.MaxBytes + 1)))
                    return "unexpected stored bytes";

            foreach (Setting field in SettingsCatalogue.All)
            {
                bool supplied = _second && (field.Key == "Director.MinGridClearance" || field.Key == "Spawn.SamplesPerTick");
                if (supplied != (result.SourceOf(field) == SettingSource.WorldFile))
                    return "wrong source for " + field.Key;
            }

            var director = ScrapyardSession.Director;
            var runner = ScrapyardSession.Spawns;
            int clearance = _second ? 321 : 300;
            if (director == null || !director.Enabled || director.Settings.MinPlayerDistance != 2500 ||
                director.Settings.MinGridClearance != clearance || session.GridClearance.MinGridClearance != clearance)
                return "unexpected director or site check settings";
            if (runner == null || runner.SamplesPerTick != (_second ? 497 : 500) || runner.BlocksPerTick != 1000)
                return "unexpected runner budgets";
            if (session.SignalsEnabled) return "signals should default to off";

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
    }
}
