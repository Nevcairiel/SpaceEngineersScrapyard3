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
            // What most admins change comes first, in the file and in chat.
            fields.Add(Field<bool>(defaults, "Director.Enabled", "", SettingType.Boolean,
                "Switches the director on or off. The director is the part of Scrapyard that places clusters around "
                    + "players who travel. Clusters that are already there stay.",
                s => s.DirectorEnabled, (s, v) => s.DirectorEnabled = v, 0, 1, timing: SettingTiming.Immediate));
            fields.Add(Field<double>(defaults, "Director.TravelDistanceTrigger", "metres", SettingType.Double,
                "How far a player has to travel before a new cluster can spawn for them. Lower it for more clusters. "
                    + "Measured in a straight line, from where they were when the last cluster spawned or the chance "
                    + "said no. Their first cluster after each load of the world needs no travel.",
                s => s.Director.TravelDistanceTrigger, (s, v) => s.Director.TravelDistanceTrigger = v, 0, MaxDistanceMetres, positive: true));
            fields.Add(Field<double>(defaults, "Director.SpawnChancePerTrigger", "", SettingType.Double,
                "How likely it is that a cluster spawns once a player has travelled that far. 0.6 is 60 %. If the "
                    + "chance says no, the player has to travel the same distance again.",
                s => s.Director.SpawnChancePerTrigger, (s, v) => s.Director.SpawnChancePerTrigger = v, 0, 1));
            fields.Add(Field<int>(defaults, "Director.SpawnCooldownTicks", "ticks", SettingType.Integer,
                "How long a player has to wait after a cluster has spawned for them before they can get another one. "
                    + "Travel during this time counts. Players in fast vehicles are mostly held back by this and not "
                    + "by the distance. 0 means no pause.",
                s => s.Director.SpawnCooldownTicks, (s, v) => s.Director.SpawnCooldownTicks = v, 0, int.MaxValue));
            fields.Add(Field<double>(defaults, "Director.MaxPlayerAltitude", "metres", SettingType.Double,
                "How high above the ground a player can be and still get new clusters. Without this limit, long flights "
                    + "leave clusters behind that nobody has seen. Travel higher up still counts, so a cluster can "
                    + "spawn once the player comes down. 0 means no limit.",
                s => s.Director.MaxPlayerAltitude, (s, v) => s.Director.MaxPlayerAltitude = v, 0, MaxDistanceMetres));
            fields.Add(Field<double>(defaults, "Director.MinSpawnDistance", "metres", SettingType.Double,
                "The shortest distance between a new cluster and the player it spawns for. Measured along the ground to "
                    + "the edge of the cluster. Can't be above MaxSpawnDistance. To bring clusters closer, lower "
                    + "MinPlayerDistance too. Keep both above Signals.DiscoveryRange, or a cluster counts as visited "
                    + "as soon as it spawns.",
                s => s.Director.MinSpawnDistance, (s, v) => s.Director.MinSpawnDistance = v, 0, MaxDistanceMetres, related: "Director.MaxSpawnDistance"));
            fields.Add(Field<double>(defaults, "Director.MaxSpawnDistance", "metres", SettingType.Double,
                "The longest distance between a new cluster and the player it spawns for. Measured along the ground to "
                    + "the centre of the cluster. Can't be below MinSpawnDistance. Keep it at least a few hundred "
                    + "metres above that, or large clusters find no room.",
                s => s.Director.MaxSpawnDistance, (s, v) => s.Director.MaxSpawnDistance = v, 0, MaxDistanceMetres, positive: true, related: "Director.MinSpawnDistance"));
            fields.Add(Field<double>(defaults, "Director.MinPlayerDistance", "metres", SettingType.Double,
                "The shortest distance between a new cluster and any player, not only the one it spawns for. Measured in "
                    + "a straight line to the edge of the cluster. For the player it spawns for, MinSpawnDistance "
                    + "counts as well.",
                s => s.Director.MinPlayerDistance, (s, v) => s.Director.MinPlayerDistance = v, 0, MaxDistanceMetres));
            fields.Add(Field<double>(defaults, "Director.MinGridClearance", "metres", SettingType.Double,
                "How far the edge of a new cluster stays away from all grids, such as bases and parked vehicles, and "
                    + "from other clusters.",
                s => s.Director.MinGridClearance, (s, v) => s.Director.MinGridClearance = v, 0, MaxDistanceMetres));
            fields.Add(Field<int>(defaults, "Director.MaxClustersPerArea", "clusters", SettingType.Integer,
                "How many clusters there can be around a player. A player who already has this many gets no new ones. "
                    + "Visited clusters count too. A cluster only stops counting some time after it has ended, see "
                    + "Tracking.EndedClusterMemoryTicks. With 0, the director places none at all.",
                s => s.Director.MaxClustersPerArea, (s, v) => s.Director.MaxClustersPerArea = v, 0, int.MaxValue));
            fields.Add(Field<double>(defaults, "Director.AreaRadius", "metres", SettingType.Double,
                "How far around a player clusters are counted for MaxClustersPerArea. A larger radius means fewer "
                    + "clusters. Keep it at least as large as MaxSpawnDistance, or some clusters aren't counted.",
                s => s.Director.AreaRadius, (s, v) => s.Director.AreaRadius = v, 0, MaxDistanceMetres));
            fields.Add(Field<int>(defaults, "Director.RetryDelayTicks", "ticks", SettingType.Integer,
                "How long the director waits after a failed attempt before it tries again for the same player. They "
                    + "don't have to travel again. An attempt fails if there is no good spot or the area is full, for "
                    + "example. With 0, it tries again the next time it checks the player.",
                s => s.Director.RetryDelayTicks, (s, v) => s.Director.RetryDelayTicks = v, 0, int.MaxValue));
            fields.Add(Field<int>(defaults, "Director.MaxCandidatesPerJob", "spots", SettingType.Integer,
                "How many spots on the ground Scrapyard tries for one cluster, at most. This isn't the number of "
                    + "clusters. Raise it if clusters often find no room.",
                s => s.Director.MaxCandidatesPerJob, (s, v) => s.Director.MaxCandidatesPerJob = v, 1, int.MaxValue));
            fields.Add(Field<int>(defaults, "Director.PlansPerJob", "spots", SettingType.Integer,
                "How many good spots Scrapyard compares, at most, if parts of a cluster find no room. It takes the one "
                    + "where most of them fit, and leaves the others out. Raise it if clusters often look incomplete. "
                    + "With 1, it uses the first good spot.",
                s => s.Director.PlansPerJob, (s, v) => s.Director.PlansPerJob = v, 1, int.MaxValue));
            fields.Add(Field<int>(defaults, "Director.CandidatesPerTick", "spots", SettingType.Integer,
                "How many bad spots Scrapyard skips in one tick while it looks for a good one. If the server lags during "
                    + "the search, lower Spawn.SamplesPerTick first and then this.",
                s => s.Director.CandidatesPerTick, (s, v) => s.Director.CandidatesPerTick = v, 1, int.MaxValue));
            fields.Add(Field<double>(defaults, "Director.TravelSeen", "metres", SettingType.Double,
                "How far a player has to move before the director knows in which direction they travel. Most "
                    + "clusters spawn ahead of the player.",
                s => s.Director.TravelSeen, (s, v) => s.Director.TravelSeen = v, 0, MaxDistanceMetres));
            fields.Add(Field<int>(defaults, "Director.HeadingLifeTicks", "ticks", SettingType.Integer,
                "How long the director remembers in which direction a player travels. After that, a cluster can spawn on "
                    + "any side. Keep it above EvaluationIntervalTicks, or the direction is mostly unknown. With 0, "
                    + "the direction isn't remembered.",
                s => s.Director.HeadingLifeTicks, (s, v) => s.Director.HeadingLifeTicks = v, 0, int.MaxValue));
            fields.Add(Field<int>(defaults, "Director.RunIntervalTicks", "ticks", SettingType.Integer,
                "How often the director runs. Each time, it checks a few players. There is mostly no reason to change it.",
                s => s.Director.RunIntervalTicks, (s, v) => s.Director.RunIntervalTicks = v, 1, int.MaxValue));
            fields.Add(Field<int>(defaults, "Director.PlayersPerRun", "players", SettingType.Integer,
                "How many players the director checks each time it runs, at most. This only matters on servers with many "
                    + "players.",
                s => s.Director.PlayersPerRun, (s, v) => s.Director.PlayersPerRun = v, 1, int.MaxValue));
            fields.Add(Field<int>(defaults, "Director.EvaluationIntervalTicks", "ticks", SettingType.Integer,
                "How long the director waits, at least, before it checks the same player again. There is mostly no "
                    + "reason to change it. With 0, it can check them each time it runs.",
                s => s.Director.EvaluationIntervalTicks, (s, v) => s.Director.EvaluationIntervalTicks = v, 0, int.MaxValue));
            fields.Add(Field<int>(defaults, "Director.MaxSpawnsInFlight", "cluster", SettingType.Integer,
                "How many clusters the director places at the same time. Only 1 is possible, so there is nothing to "
                    + "change.",
                s => s.Director.MaxSpawnsInFlight, (s, v) => s.Director.MaxSpawnsInFlight = v, 1, 1));
            fields.Add(Field<bool>(defaults, "Signals.Enabled", "", SettingType.Boolean,
                "Shows markers on the HUD that lead players to clusters nobody has visited yet.",
                s => s.Signals.Enabled, (s, v) => s.Signals.Enabled = v, 0, 1, timing: SettingTiming.Immediate));
            fields.Add(Field<double>(defaults, "Signals.VisibleRange", "metres", SettingType.Double,
                "How far away a player can see a marker. Measured from the camera. To show every new cluster at once, "
                    + "set it at least 1 km higher than Director.MaxSpawnDistance.",
                s => s.Signals.VisibleRange, (s, v) => s.Signals.VisibleRange = v, 0, MaxDistanceMetres, positive: true, timing: SettingTiming.NextScan));
            fields.Add(Field<double>(defaults, "Signals.DiscoveryRange", "metres", SettingType.Double,
                "How close a player has to get to the edge of a cluster until it counts as visited. Its marker then "
                    + "disappears for everybody and for good. Lower it to lead players closer. Be careful when you "
                    + "raise it, as every cluster with a player within the new range loses its marker. This also "
                    + "counts while signals are off.",
                s => s.Signals.DiscoveryRange, (s, v) => s.Signals.DiscoveryRange = v, 0, MaxDistanceMetres, timing: SettingTiming.NextScan));
            fields.Add(Field<int>(defaults, "Signals.IntervalSeconds", "seconds", SettingType.Integer,
                "How often a marker shows: once in this time. Can't be shorter than VisibleSeconds. If both are the "
                    + "same, markers always show.",
                s => s.Signals.IntervalSeconds, (s, v) => s.Signals.IntervalSeconds = v, 1, int.MaxValue, related: "Signals.VisibleSeconds", timing: SettingTiming.NextScan));
            fields.Add(Field<int>(defaults, "Signals.VisibleSeconds", "seconds", SettingType.Integer,
                "How long a marker shows each time. Can't be longer than IntervalSeconds.",
                s => s.Signals.VisibleSeconds, (s, v) => s.Signals.VisibleSeconds = v, 1, int.MaxValue, related: "Signals.IntervalSeconds", timing: SettingTiming.NextScan));
            fields.Add(Field<int>(defaults, "Spawn.BlocksPerTick", "blocks", SettingType.Integer,
                "How many blocks Scrapyard starts to spawn in one tick, for all clusters together. Lower it if the "
                    + "server lags while a cluster spawns. The grids then spawn more slowly. A building or vehicle is "
                    + "always started whole, so a large one can still cause lag.",
                s => s.BlocksPerTick, (s, v) => s.BlocksPerTick = v, 1, int.MaxValue));
            fields.Add(Field<int>(defaults, "Spawn.SamplesPerTick", "samples", SettingType.Integer,
                "How many points of the ground Scrapyard reads in one tick to plan clusters. Lower it if the server lags "
                    + "while Scrapyard looks for a spot, before the cluster is there. The search then takes longer.",
                s => s.SamplesPerTick, (s, v) => s.SamplesPerTick = v, 1, int.MaxValue));
            fields.Add(Field<int>(defaults, "Spawn.PieceTimeoutTicks", "ticks", SettingType.Integer,
                "How long a grid may take to spawn before Scrapyard gives up on it. The cluster then stays without it, "
                    + "or doesn't spawn at all if it is the main grid. Raise it on a slow server.",
                s => s.PieceTimeoutTicks, (s, v) => s.PieceTimeoutTicks = v, 1, int.MaxValue - 1));
            fields.Add(Field<float>(defaults, "Spawn.StaticBurial", "metres", SettingType.Single,
                "How deep a building sinks into the ground, at least, measured from the lowest ground below it. "
                    + "With a higher value, the ground can come up through its floor. Keep it well below 2.5 m, the "
                    + "height of a large block.",
                s => s.StaticBurial, (s, v) => s.StaticBurial = v, 0, MaxDistanceMetres, positive: true));
            fields.Add(Field<bool>(defaults, "Spawn.ClearTrees", "", SettingType.Boolean,
                "Removes the trees where the grids of a cluster stand, if the server has loaded the ground there. "
                    + "The trees don't grow back.",
                s => s.ClearTrees, (s, v) => s.ClearTrees = v, 0, 1));
            fields.Add(Field<int>(defaults, "Loot.ContainersPerTick", "containers", SettingType.Integer,
                "How many containers Scrapyard works on in one tick when it fills them with loot. Lower it if the "
                    + "server lags just after a cluster has spawned. With 0, no loot is added.",
                s => s.Loot.ContainersPerTick, (s, v) => s.Loot.ContainersPerTick = v, 0, int.MaxValue));
            fields.Add(Field<long>(defaults, "Tracking.EndedClusterMemoryTicks", "ticks", SettingType.Long,
                "How long Scrapyard remembers where a cluster was after it has ended. A cluster ends when players have "
                    + "taken over or taken apart all its grids. During this time, no new cluster spawns there, and the "
                    + "old one still counts for Director.MaxClustersPerArea.",
                s => s.EndedClusterMemoryTicks, (s, v) => s.EndedClusterMemoryTicks = v, 0, long.MaxValue));
            fields.Add(Field<int>(defaults, "Tracking.OwnSplitFrames", "frames", SettingType.Integer,
                "For how many frames after a grid has spawned the parts that break off it still belong to the "
                    + "cluster. The loot also waits this long. There is no reason to change it.",
                s => s.OwnSplitFrames, (s, v) => s.OwnSplitFrames = v, 1, 60));
            fields.Add(Field<bool>(defaults, "Logging.Debug", "", SettingType.Boolean,
                "Writes more detail into the log. This helps to find out why something doesn't work.",
                s => s.Debug, (s, v) => s.Debug = v, 0, 1, timing: SettingTiming.Immediate));
            return fields;
        }
    }
}
