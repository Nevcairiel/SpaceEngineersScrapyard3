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
                "The director places clusters around players who travel. This says whether it runs after the "
                    + "world is loaded. A change in chat also switches it now.",
                s => s.DirectorEnabled, (s, v) => s.DirectorEnabled = v, 0, 1, timing: SettingTiming.Immediate));
            fields.Add(Field<int>(defaults, "Director.RunIntervalTicks", "ticks", SettingType.Integer,
                "How often the director runs. Each run looks at a few players.",
                s => s.Director.RunIntervalTicks, (s, v) => s.Director.RunIntervalTicks = v, 1, int.MaxValue));
            fields.Add(Field<int>(defaults, "Director.PlayersPerRun", "players", SettingType.Integer,
                "How many players one run looks at, at most.",
                s => s.Director.PlayersPerRun, (s, v) => s.Director.PlayersPerRun = v, 1, int.MaxValue));
            fields.Add(Field<int>(defaults, "Director.EvaluationIntervalTicks", "ticks", SettingType.Integer,
                "How long until the director looks at the same player again, at least. With 0 it can do so in "
                    + "every run.",
                s => s.Director.EvaluationIntervalTicks, (s, v) => s.Director.EvaluationIntervalTicks = v, 0, int.MaxValue));
            fields.Add(Field<double>(defaults, "Director.TravelDistanceTrigger", "metres", SettingType.Double,
                "How far a player has to get, along the ground and in a straight line, before a new cluster can "
                    + "come for them.",
                s => s.Director.TravelDistanceTrigger, (s, v) => s.Director.TravelDistanceTrigger = v, 0, MaxDistanceMetres, positive: true));
            fields.Add(Field<double>(defaults, "Director.SpawnChancePerTrigger", "", SettingType.Double,
                "The chance that a cluster comes once a player has gone that far. 0.6 is 60 %. If it says no, "
                    + "they have to go as far again.",
                s => s.Director.SpawnChancePerTrigger, (s, v) => s.Director.SpawnChancePerTrigger = v, 0, 1));
            fields.Add(Field<int>(defaults, "Director.RetryDelayTicks", "ticks", SettingType.Integer,
                "How long a player waits after an attempt that failed, for example because no place was found or "
                    + "the area is full. With 0 it is tried again the next time the director looks at them.",
                s => s.Director.RetryDelayTicks, (s, v) => s.Director.RetryDelayTicks = v, 0, int.MaxValue));
            fields.Add(Field<int>(defaults, "Director.SpawnCooldownTicks", "ticks", SettingType.Integer,
                "How long no new cluster comes for a player after one came. 0 means no pause.",
                s => s.Director.SpawnCooldownTicks, (s, v) => s.Director.SpawnCooldownTicks = v, 0, int.MaxValue));
            fields.Add(Field<double>(defaults, "Director.AreaRadius", "metres", SettingType.Double,
                "How far around a player the clusters are counted for MaxClustersPerArea. Keep it at least as "
                    + "large as MaxSpawnDistance.",
                s => s.Director.AreaRadius, (s, v) => s.Director.AreaRadius = v, 0, MaxDistanceMetres));
            fields.Add(Field<int>(defaults, "Director.MaxClustersPerArea", "clusters", SettingType.Integer,
                "With this many clusters around a player no new one comes for them. With 0 none ever comes.",
                s => s.Director.MaxClustersPerArea, (s, v) => s.Director.MaxClustersPerArea = v, 0, int.MaxValue));
            fields.Add(Field<int>(defaults, "Director.MaxSpawnsInFlight", "cluster", SettingType.Integer,
                "How many clusters the director places at the same time. Only 1 is possible.",
                s => s.Director.MaxSpawnsInFlight, (s, v) => s.Director.MaxSpawnsInFlight = v, 1, 1));
            fields.Add(Field<double>(defaults, "Director.MinSpawnDistance", "metres", SettingType.Double,
                "How far away the edge of a new cluster is, at least, from the player it comes for. Measured "
                    + "along the ground. To bring clusters closer, lower MinPlayerDistance too.",
                s => s.Director.MinSpawnDistance, (s, v) => s.Director.MinSpawnDistance = v, 0, MaxDistanceMetres, related: "Director.MaxSpawnDistance"));
            fields.Add(Field<double>(defaults, "Director.MaxSpawnDistance", "metres", SettingType.Double,
                "How far away the centre of a new cluster is, at most, from the player it comes for. Measured "
                    + "along the ground.",
                s => s.Director.MaxSpawnDistance, (s, v) => s.Director.MaxSpawnDistance = v, 0, MaxDistanceMetres, positive: true, related: "Director.MinSpawnDistance"));
            fields.Add(Field<double>(defaults, "Director.MinPlayerDistance", "metres", SettingType.Double,
                "How far the edge of a new cluster stays away from every player, not only from the one it comes "
                    + "for.",
                s => s.Director.MinPlayerDistance, (s, v) => s.Director.MinPlayerDistance = v, 0, MaxDistanceMetres));
            fields.Add(Field<double>(defaults, "Director.MinGridClearance", "metres", SettingType.Double,
                "How far the edge of a new cluster stays away from every grid in the world.",
                s => s.Director.MinGridClearance, (s, v) => s.Director.MinGridClearance = v, 0, MaxDistanceMetres));
            fields.Add(Field<int>(defaults, "Director.MaxCandidatesPerJob", "places", SettingType.Integer,
                "How many places are looked at for one cluster, at most. Raise it if clusters often find no "
                    + "place.",
                s => s.Director.MaxCandidatesPerJob, (s, v) => s.Director.MaxCandidatesPerJob = v, 1, int.MaxValue));
            fields.Add(Field<int>(defaults, "Director.CandidatesPerTick", "places", SettingType.Integer,
                "How many places that don't suit are passed over in one tick. Lower it if the server lags while "
                    + "a place is looked for.",
                s => s.Director.CandidatesPerTick, (s, v) => s.Director.CandidatesPerTick = v, 1, int.MaxValue));
            fields.Add(Field<int>(defaults, "Director.PlansPerJob", "places", SettingType.Integer,
                "How many good places are compared, at most, if some grids of the cluster find no room. With 1 "
                    + "the first good place is taken.",
                s => s.Director.PlansPerJob, (s, v) => s.Director.PlansPerJob = v, 1, int.MaxValue));
            fields.Add(Field<double>(defaults, "Director.TravelSeen", "metres", SettingType.Double,
                "How far a player has to move before the director knows which way they travel. Most clusters "
                    + "come ahead of them.",
                s => s.Director.TravelSeen, (s, v) => s.Director.TravelSeen = v, 0, MaxDistanceMetres));
            fields.Add(Field<int>(defaults, "Director.HeadingLifeTicks", "ticks", SettingType.Integer,
                "How long the director remembers which way a player travels. After that a cluster can come on "
                    + "any side. Keep it above EvaluationIntervalTicks. 0 means that it isn't remembered.",
                s => s.Director.HeadingLifeTicks, (s, v) => s.Director.HeadingLifeTicks = v, 0, int.MaxValue));
            fields.Add(Field<int>(defaults, "Spawn.BlocksPerTick", "blocks", SettingType.Integer,
                "How many blocks the grids have that are started in one tick, over all clusters. Lower it if the "
                    + "server lags while a cluster appears. The grids then come more slowly.",
                s => s.BlocksPerTick, (s, v) => s.BlocksPerTick = v, 1, int.MaxValue));
            fields.Add(Field<int>(defaults, "Spawn.SamplesPerTick", "samples", SettingType.Integer,
                "How many points of the terrain are read in one tick to plan clusters. Lower it if the server "
                    + "lags while a place is looked for. The search then takes longer.",
                s => s.SamplesPerTick, (s, v) => s.SamplesPerTick = v, 1, int.MaxValue));
            fields.Add(Field<int>(defaults, "Spawn.PieceTimeoutTicks", "ticks", SettingType.Integer,
                "How long a grid may take to appear before Scrapyard gives up on it. Raise it on a slow server.",
                s => s.PieceTimeoutTicks, (s, v) => s.PieceTimeoutTicks = v, 1, int.MaxValue - 1));
            fields.Add(Field<float>(defaults, "Spawn.StaticBurial", "metres", SettingType.Single,
                "How deep a building is sunk, at least, under the lowest ground below it. A higher value can let "
                    + "the ground come up through its floor. Keep it well below 2.5 m, the height of a large block.",
                s => s.StaticBurial, (s, v) => s.StaticBurial = v, 0, MaxDistanceMetres, positive: true));
            fields.Add(Field<bool>(defaults, "Spawn.ClearTrees", "", SettingType.Boolean,
                "Clear the trees where the grids of a cluster stand, if the server has loaded the ground there. "
                    + "They don't come back.",
                s => s.ClearTrees, (s, v) => s.ClearTrees = v, 0, 1));
            fields.Add(Field<long>(defaults, "Tracking.EndedClusterMemoryTicks", "ticks", SettingType.Long,
                "How long an ended cluster is remembered. Until then no new one comes there, and it still counts "
                    + "for MaxClustersPerArea.",
                s => s.EndedClusterMemoryTicks, (s, v) => s.EndedClusterMemoryTicks = v, 0, long.MaxValue));
            fields.Add(Field<int>(defaults, "Tracking.OwnSplitFrames", "frames", SettingType.Integer,
                "For how many frames after a grid appeared the parts that break off it still belong to the "
                    + "cluster. Loot waits as long. There is no reason to change it.",
                s => s.OwnSplitFrames, (s, v) => s.OwnSplitFrames = v, 1, 60));
            fields.Add(Field<int>(defaults, "Loot.ContainersPerTick", "containers", SettingType.Integer,
                "How many containers are worked on in one tick to fill them with loot. Lower it if the server "
                    + "lags just after a cluster has appeared. With 0 there is no loot.",
                s => s.Loot.ContainersPerTick, (s, v) => s.Loot.ContainersPerTick = v, 0, int.MaxValue));
            fields.Add(Field<bool>(defaults, "Signals.Enabled", "", SettingType.Boolean,
                "Show markers on the HUD that lead players to clusters nobody has visited yet.",
                s => s.Signals.Enabled, (s, v) => s.Signals.Enabled = v, 0, 1, timing: SettingTiming.Immediate));
            fields.Add(Field<double>(defaults, "Signals.VisibleRange", "metres", SettingType.Double,
                "From how far away a player sees a marker. It counts from the camera.",
                s => s.Signals.VisibleRange, (s, v) => s.Signals.VisibleRange = v, 0, MaxDistanceMetres, positive: true, timing: SettingTiming.NextScan));
            fields.Add(Field<double>(defaults, "Signals.DiscoveryRange", "metres", SettingType.Double,
                "How close a player has to come to the edge of a cluster for it to count as visited. Its marker "
                    + "is then gone for good, so a larger range can remove many markers at once. Also counts while "
                    + "signals are off.",
                s => s.Signals.DiscoveryRange, (s, v) => s.Signals.DiscoveryRange = v, 0, MaxDistanceMetres, timing: SettingTiming.NextScan));
            fields.Add(Field<int>(defaults, "Signals.IntervalSeconds", "seconds", SettingType.Integer,
                "How often a marker shows: once in this time. Can't be shorter than VisibleSeconds.",
                s => s.Signals.IntervalSeconds, (s, v) => s.Signals.IntervalSeconds = v, 1, int.MaxValue, related: "Signals.VisibleSeconds", timing: SettingTiming.NextScan));
            fields.Add(Field<int>(defaults, "Signals.VisibleSeconds", "seconds", SettingType.Integer,
                "How long it shows each time. Can't be longer than IntervalSeconds.",
                s => s.Signals.VisibleSeconds, (s, v) => s.Signals.VisibleSeconds = v, 1, int.MaxValue, related: "Signals.IntervalSeconds", timing: SettingTiming.NextScan));
            fields.Add(Field<bool>(defaults, "Logging.Debug", "", SettingType.Boolean,
                "Write more detail into the log, to find out why something doesn't work.",
                s => s.Debug, (s, v) => s.Debug = v, 0, 1, timing: SettingTiming.Immediate));
            return fields;
        }
    }
}
