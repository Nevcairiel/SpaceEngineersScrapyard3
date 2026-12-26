using System;
using System.Collections.Generic;

namespace Scrapyard.Engine.Settings
{
    /// <summary>Ordered for the template, diagnostics and future help.</summary>
    public static class SettingsCatalogue
    {
        public const int MaxDistanceMetres = 1000000000;
        private static readonly List<Setting> Fields = Build();

        public static IEnumerable<Setting> All
        {
            get { foreach (Setting field in Fields) yield return field; }
        }

        public static Setting Find(string key, bool ignoreCase = false)
        {
            foreach (Setting field in Fields)
                if (string.Equals(field.Key, key, ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                    return field;
            return null;
        }

        private static Setting Field<T>(WorldSettings defaults, string key, string units, SettingType type, string purpose,
            Func<WorldSettings, T> get, Action<WorldSettings, T> set, long min, long max,
            bool positive = false, string related = null, SettingTiming timing = SettingTiming.WorldLoad)
        {
            return new Setting(key, purpose, units, type, timing, min, max, positive, related, defaults,
                s => get(s), (s, value) => set(s, (T)value));
        }

        private static List<Setting> Build()
        {
            var fields = new List<Setting>();
            var defaults = new WorldSettings();
            fields.Add(Field<bool>(defaults, "Director.Enabled", "", SettingType.Boolean,
                "Start the director on world load. A chat edit also sets its running state.",
                s => s.DirectorEnabled, (s, v) => s.DirectorEnabled = v, 0, 1, timing: SettingTiming.Immediate));
            fields.Add(Field<int>(defaults, "Director.RunIntervalTicks", "ticks", SettingType.Integer,
                "Time between director runs.",
                s => s.Director.RunIntervalTicks, (s, v) => s.Director.RunIntervalTicks = v, 1, int.MaxValue));
            fields.Add(Field<int>(defaults, "Director.PlayersPerRun", "players", SettingType.Integer,
                "Maximum players evaluated per director run.",
                s => s.Director.PlayersPerRun, (s, v) => s.Director.PlayersPerRun = v, 1, int.MaxValue));
            fields.Add(Field<int>(defaults, "Director.EvaluationIntervalTicks", "ticks", SettingType.Integer,
                "Minimum time between evaluations of one player. Zero allows every run.",
                s => s.Director.EvaluationIntervalTicks, (s, v) => s.Director.EvaluationIntervalTicks = v, 0, int.MaxValue));
            fields.Add(Field<double>(defaults, "Director.TravelDistanceTrigger", "metres", SettingType.Double,
                "Surface travel needed to trigger a spawn attempt.",
                s => s.Director.TravelDistanceTrigger, (s, v) => s.Director.TravelDistanceTrigger = v, 0, MaxDistanceMetres, positive: true));
            fields.Add(Field<double>(defaults, "Director.SpawnChancePerTrigger", "", SettingType.Double,
                "Probability of an attempt after the travel trigger.",
                s => s.Director.SpawnChancePerTrigger, (s, v) => s.Director.SpawnChancePerTrigger = v, 0, 1));
            fields.Add(Field<int>(defaults, "Director.RetryDelayTicks", "ticks", SettingType.Integer,
                "Delay after a failed attempt. Zero allows the next evaluation.",
                s => s.Director.RetryDelayTicks, (s, v) => s.Director.RetryDelayTicks = v, 0, int.MaxValue));
            fields.Add(Field<int>(defaults, "Director.SpawnCooldownTicks", "ticks", SettingType.Integer,
                "Pause attempts for a player after a successful spawn. Zero disables the cooldown.",
                s => s.Director.SpawnCooldownTicks, (s, v) => s.Director.SpawnCooldownTicks = v, 0, int.MaxValue));
            fields.Add(Field<double>(defaults, "Director.AreaRadius", "metres", SettingType.Double,
                "Radius for counting nearby clusters against the area limit.",
                s => s.Director.AreaRadius, (s, v) => s.Director.AreaRadius = v, 0, MaxDistanceMetres));
            fields.Add(Field<int>(defaults, "Director.MaxClustersPerArea", "clusters", SettingType.Integer,
                "Cluster count that stops new attempts in an area. Zero stops all attempts.",
                s => s.Director.MaxClustersPerArea, (s, v) => s.Director.MaxClustersPerArea = v, 0, int.MaxValue));
            fields.Add(Field<int>(defaults, "Director.MaxSpawnsInFlight", "job", SettingType.Integer,
                "Concurrent director jobs. Limited to one to preserve grid clearance.",
                s => s.Director.MaxSpawnsInFlight, (s, v) => s.Director.MaxSpawnsInFlight = v, 1, 1));
            fields.Add(Field<double>(defaults, "Director.MinSpawnDistance", "metres", SettingType.Double,
                "Minimum surface distance to a cluster edge. Cannot exceed the maximum.",
                s => s.Director.MinSpawnDistance, (s, v) => s.Director.MinSpawnDistance = v, 0, MaxDistanceMetres, related: "Director.MaxSpawnDistance"));
            fields.Add(Field<double>(defaults, "Director.MaxSpawnDistance", "metres", SettingType.Double,
                "Maximum surface distance to a cluster centre. Must cover the minimum.",
                s => s.Director.MaxSpawnDistance, (s, v) => s.Director.MaxSpawnDistance = v, 0, MaxDistanceMetres, positive: true, related: "Director.MinSpawnDistance"));
            fields.Add(Field<double>(defaults, "Director.MinPlayerDistance", "metres", SettingType.Double,
                "Minimum clearance from a player to a cluster circle.",
                s => s.Director.MinPlayerDistance, (s, v) => s.Director.MinPlayerDistance = v, 0, MaxDistanceMetres));
            fields.Add(Field<double>(defaults, "Director.MinGridClearance", "metres", SettingType.Double,
                "Minimum clearance from a grid box to a cluster circle.",
                s => s.Director.MinGridClearance, (s, v) => s.Director.MinGridClearance = v, 0, MaxDistanceMetres));
            fields.Add(Field<int>(defaults, "Director.MaxCandidatesPerJob", "sites", SettingType.Integer,
                "Maximum sites tried per placement job.",
                s => s.Director.MaxCandidatesPerJob, (s, v) => s.Director.MaxCandidatesPerJob = v, 1, int.MaxValue));
            fields.Add(Field<int>(defaults, "Director.CandidatesPerTick", "sites", SettingType.Integer,
                "Maximum rejected candidates before a job yields for the tick.",
                s => s.Director.CandidatesPerTick, (s, v) => s.Director.CandidatesPerTick = v, 1, int.MaxValue));
            fields.Add(Field<int>(defaults, "Director.PlansPerJob", "sites", SettingType.Integer,
                "Maximum sites compared when pieces find no room. One takes the first site.",
                s => s.Director.PlansPerJob, (s, v) => s.Director.PlansPerJob = v, 1, int.MaxValue));
            fields.Add(Field<double>(defaults, "Director.TravelSeen", "metres", SettingType.Double,
                "Horizontal movement needed to establish a travel heading.",
                s => s.Director.TravelSeen, (s, v) => s.Director.TravelSeen = v, 0, MaxDistanceMetres));
            fields.Add(Field<int>(defaults, "Director.HeadingLifeTicks", "ticks", SettingType.Integer,
                "Time to remember a heading. Zero keeps it only for the current evaluation.",
                s => s.Director.HeadingLifeTicks, (s, v) => s.Director.HeadingLifeTicks = v, 0, int.MaxValue));
            fields.Add(Field<int>(defaults, "Spawn.BlocksPerTick", "blocks", SettingType.Integer,
                "Block budget for pieces started across all spawn jobs per tick.",
                s => s.BlocksPerTick, (s, v) => s.BlocksPerTick = v, 1, int.MaxValue));
            fields.Add(Field<int>(defaults, "Spawn.SamplesPerTick", "samples", SettingType.Integer,
                "Shared terrain sample budget per tick for director and manual planning.",
                s => s.SamplesPerTick, (s, v) => s.SamplesPerTick = v, 1, int.MaxValue));
            fields.Add(Field<int>(defaults, "Spawn.PieceTimeoutTicks", "ticks", SettingType.Integer,
                "Maximum time a piece may remain in progress after starting.",
                s => s.PieceTimeoutTicks, (s, v) => s.PieceTimeoutTicks = v, 1, int.MaxValue - 1));
            fields.Add(Field<float>(defaults, "Spawn.StaticBurial", "metres", SettingType.Single,
                "Minimum burial for static pieces. Values above one large block (2.5 m) can hide structures.",
                s => s.StaticBurial, (s, v) => s.StaticBurial = v, 0, MaxDistanceMetres, positive: true));
            fields.Add(Field<bool>(defaults, "Spawn.ClearTrees", "", SettingType.Boolean,
                "Clear trees where pieces spawn, if the ground is loaded.",
                s => s.ClearTrees, (s, v) => s.ClearTrees = v, 0, 1));
            fields.Add(Field<long>(defaults, "Tracking.EndedClusterMemoryTicks", "ticks", SettingType.Long,
                "Time to remember a former cluster site after the cluster ends.",
                s => s.EndedClusterMemoryTicks, (s, v) => s.EndedClusterMemoryTicks = v, 0, long.MaxValue));
            fields.Add(Field<int>(defaults, "Tracking.OwnSplitFrames", "frames", SettingType.Integer,
                "Frames to attribute splits to the engine. Its own parts come one frame after the piece. Loot waits until this window ends.",
                s => s.OwnSplitFrames, (s, v) => s.OwnSplitFrames = v, 1, 60));
            fields.Add(Field<int>(defaults, "Loot.ContainersPerTick", "containers", SettingType.Integer,
                "Container work budget per tick. Zero disables loot processing.",
                s => s.Loot.ContainersPerTick, (s, v) => s.Loot.ContainersPerTick = v, 0, int.MaxValue));
            fields.Add(Field<bool>(defaults, "Signals.Enabled", "", SettingType.Boolean,
                "Show periodic HUD markers for undiscovered sites.",
                s => s.Signals.Enabled, (s, v) => s.Signals.Enabled = v, 0, 1, timing: SettingTiming.Immediate));
            fields.Add(Field<double>(defaults, "Signals.VisibleRange", "metres", SettingType.Double,
                "Maximum marker distance from the active camera.",
                s => s.Signals.VisibleRange, (s, v) => s.Signals.VisibleRange = v, 0, MaxDistanceMetres, positive: true, timing: SettingTiming.NextScan));
            fields.Add(Field<double>(defaults, "Signals.DiscoveryRange", "metres", SettingType.Double,
                "Extra distance beyond a cluster radius for body discovery, even with markers off. Discovery is permanent.",
                s => s.Signals.DiscoveryRange, (s, v) => s.Signals.DiscoveryRange = v, 0, MaxDistanceMetres, timing: SettingTiming.NextScan));
            fields.Add(Field<int>(defaults, "Signals.IntervalSeconds", "seconds", SettingType.Integer,
                "Time between marker appearances. Must cover the visible duration.",
                s => s.Signals.IntervalSeconds, (s, v) => s.Signals.IntervalSeconds = v, 1, int.MaxValue, related: "Signals.VisibleSeconds", timing: SettingTiming.NextScan));
            fields.Add(Field<int>(defaults, "Signals.VisibleSeconds", "seconds", SettingType.Integer,
                "Duration of each appearance. Cannot exceed the interval.",
                s => s.Signals.VisibleSeconds, (s, v) => s.Signals.VisibleSeconds = v, 1, int.MaxValue, related: "Signals.IntervalSeconds", timing: SettingTiming.NextScan));
            fields.Add(Field<bool>(defaults, "Logging.Debug", "", SettingType.Boolean,
                "Enable detailed diagnostic logging.",
                s => s.Debug, (s, v) => s.Debug = v, 0, 1, timing: SettingTiming.Immediate));
            return fields;
        }
    }
}
