using System.Collections.Generic;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Signals;
using Scrapyard.Engine.Tracking;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>Real protocol in the game's script runtime, with a synthetic player and local byte transport.</summary>
    public sealed class SignalExchangeTest : IGameTest
    {
        public string Name { get { return "signal-exchange"; } }
        public int TimeoutTicks { get { return 1; } }

        public GameTestStatus Update(GameTestContext context)
        {
            context.Message = Check(false) ?? Check(true);
            return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        private static string Check(bool enabled)
        {
            var settings = new SignalSettings { Enabled = enabled };
            var content = new ContentRegistry(new ContentLog());
            var theme = new ThemeDef { Mod = "Test", Id = "Signal" };
            content.Themes.Add(theme.Key, theme);
            var table = new ClusterTable();
            var packets = new List<byte[]>();
            var warnings = new List<string>();
            var server = new SignalServer(settings, content, (recipient, bytes) =>
            {
                if (recipient != 123)
                    return false;
                packets.Add(bytes);
                return true;
            }, warnings.Add);
            var client = new SignalClient(bytes =>
            {
                server.Receive(SignalWire.Channel, bytes, 123, false);
                return true;
            }, warnings.Add);

            client.Update();
            if (packets.Count != 1)
                return "missing acknowledgement";
            client.Receive(SignalWire.Channel, packets[0], true);
            if (client.Enabled != enabled || server.Registrations != 1 || server.Confirmations != 1)
                return "incorrect registration state";
            packets.Clear();

            var scan = new SignalScan(table, settings, players => players.Add(new SignalPlayer(123, Vector3D.Zero)), server);
            var plan = new ClusterPlan { Theme = theme, Centre = new Vector3D(5000, 0, 0) };
            for (int i = 1; i <= 94; i++)
            {
                table.Open(table.TakeId(), plan);
                table.Add(i, new TrackedGrid { EntityId = i });
                table.Placed(i);
            }
            scan.Update();
            if (!enabled)
            {
                if (packets.Count != 0 || server.Selections != 0) return "disabled world sent or selected markers";
                server.SetEnabled(true);
                if (packets.Count != 1) return "missing switch";
                // Drop the first State and replay it only after the retry has been confirmed.
                for (int tick = 0; tick < 120; tick++) server.Update();
                if (packets.Count != 2) return "missing switch retry";
                client.Receive(SignalWire.Channel, packets[1], true);
                client.Receive(SignalWire.Channel, packets[0], true);
                if (client.Enabled != true || server.Confirmations != 3) return "switch not confirmed";
                packets.Clear();
                for (int i = 0; i < 120; i++) scan.Update();
            }
            if (packets.Count != 2)
                return "expected two parts";

            byte[] damaged = (byte[])packets[0].Clone();
            damaged[100] = 0xff; // First label byte in part zero.
            client.Receive(SignalWire.Channel, damaged, true);
            client.Receive(SignalWire.Channel, packets[1], true);
            if (client.Rejected != 1 || client.Markers != null)
                return "bad UTF-8 accepted or partial result applied";
            client.Receive(SignalWire.Channel, packets[0], true);
            if (client.Applied != 1 || client.Markers.Length != 94 || client.Markers[93].Id != 94)
                return "split set did not assemble in order";

            packets.Clear();
            for (int i = 1; i <= 94; i++)
                table.Remove(i);
            for (int i = 0; i < 120; i++)
                scan.Update();
            if (packets.Count != 1)
                return "expected a clear when the last record left";
            client.Receive(SignalWire.Channel, packets[0], true);
            if (client.Applied != 2 || client.Markers.Length != 0 || warnings.Count != 0)
                return "failed to clear or unexpected protocol warning";
            server.SetEnabled(false);
            if (packets.Count != 2) return "missing off state";
            client.Receive(SignalWire.Channel, packets[1], true);
            client.Receive(SignalWire.Channel, packets[0], true);
            if (client.Enabled != false || client.Markers != null || client.Rejected != 2)
                return "disabled client accepted stale data";
            client.Unload();
            server.Unload();
            return null;
        }
    }
}
